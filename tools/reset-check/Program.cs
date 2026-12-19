// Offline check: Settings, "Reset to default", and the starter modules a new install gets.
//
//   dotnet run --project tools/reset-check
//   dotnet run --project tools/reset-check -- --online   (also: are the starter modules in the registry?)
//
// Everything runs on a scratch copy of %APPDATA%\VRCFaceTracking in the temp folder, never on
// the real one. Part 1 applies a reset to a data folder with every kind of module in it (from
// the registry, stuck on "Please Restart VRCFT", added from a file, a bare dll, a broken one)
// and checks what moved into the backup, what is queued to install again and what is left.
// Part 2 covers a file in use, old backups, upstream's "reset" marker and a reset that fails.
// Part 3 is the first start of a new install. Part 4 drives ModuleSetup with a fake registry:
// installed, unreachable, failed, gone from the registry, already there. Exit code 0 when
// every check passes.

using Newtonsoft.Json;
using VRCFaceTracking.Core;
using VRCFaceTracking.Core.Models;
using VRCFaceTracking.Core.Services;

var c = new Checks();
var realData = Utils.PersistentDataDirectory;
c.That(ResetToDefault.DataDirectory == realData, "by default the reset works on %APPDATA%\\VRCFaceTracking");
c.That(ResetToDefault.BackupRoot == realData + "-reset-backups", "... and backs up beside it, to VRCFaceTracking-reset-backups");

var scratch = Path.Combine(Path.GetTempPath(), "vrcft-reset-check-" + Guid.NewGuid().ToString("N")[..8]);
try
{
    ResetChecks.Run(c, scratch);
    FirstStartChecks.Run(c, scratch);
    await SetupChecks.Run(c, scratch);
    if (args.Contains("--online"))
    {
        await OnlineChecks.Run(c);
    }
}
finally
{
    ResetToDefault.DataDirectory = realData;
    try
    {
        Directory.Delete(scratch, recursive: true);
    }
    catch (Exception)
    {
    }
}

c.That(ResetToDefault.DataDirectory == realData && !Directory.Exists(scratch), "scratch folder removed, the real data folder never used");

Console.WriteLine();
Console.WriteLine(c.Failed == 0 ? $"ALL {c.Passed} CHECKS PASSED" : $"{c.Failed} FAILED, {c.Passed} passed");
return c.Failed == 0 ? 0 : 1;

sealed class Checks
{
    public int Passed, Failed;

    public void That(bool ok, string what)
    {
        if (ok)
        {
            Passed++;
        }
        else
        {
            Failed++;
        }

        Console.WriteLine($"  [{(ok ? "PASS" : "FAIL")}] {what}");
    }
}

/// <summary>A scratch data folder laid out like the real one.</summary>
static class Fake
{
    public static readonly Guid VirtualDesktop = ResetToDefault.StarterModules[0].ModuleId;
    public static readonly Guid SteamLink = ResetToDefault.StarterModules[1].ModuleId;
    public static readonly Guid Babble = Guid.Parse("360b014b-b57b-450f-8f12-9904618ff370");
    public static readonly Guid FromFile = Guid.Parse("11111111-2222-3333-4444-555555555555");

    public static string NewDataFolder(string scratch, string name)
    {
        var data = Path.Combine(scratch, name, "VRCFaceTracking");
        Directory.CreateDirectory(data);
        ResetToDefault.DataDirectory = data;
        ResetToDefault.ForgetForCheck();
        return data;
    }

    public static string CustomLibs => Path.Combine(ResetToDefault.DataDirectory, "CustomLibs");

    public static void Module(Guid id, string name, InstallState state = InstallState.Installed, bool isLocal = false)
    {
        var folder = Path.Combine(CustomLibs, id.ToString());
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "module.json"), JsonConvert.SerializeObject(new InstallableTrackingModule
        {
            ModuleId = id,
            ModuleName = name,
            DllFileName = name.Replace(" ", "") + ".dll",
            InstallationState = state,
            IsLocal = isLocal,
        }));
        File.WriteAllText(Path.Combine(folder, name.Replace(" ", "") + ".dll"), "not really a dll");
    }

    public static void Settings(string json)
    {
        var folder = Path.Combine(ResetToDefault.DataDirectory, "VRCFaceTracking", "ApplicationData");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "LocalSettings.json"), json);
    }

    public static string[] Top() => Directory.EnumerateFileSystemEntries(ResetToDefault.DataDirectory)
        .Select(Path.GetFileName).OrderBy(n => n).ToArray()!;
}

/// <summary>Parts 1 and 2: what a reset moves, queues and leaves.</summary>
static class ResetChecks
{
    public static void Run(Checks c, string scratch)
    {
        Console.WriteLine("Part 1: a reset on a data folder with every kind of module");
        Fake.NewDataFolder(scratch, "full");
        Fake.Settings("{\"OSCOutPort\": 9999, \"Mutations\": {}}");
        Fake.Module(Fake.VirtualDesktop, "Virtual Desktop");
        Fake.Module(Fake.Babble, "VRCFT-Babble", InstallState.AwaitingRestart);
        Fake.Module(Fake.FromFile, "My Own Module", isLocal: true);
        Directory.CreateDirectory(Path.Combine(Fake.CustomLibs, "broken"));
        File.WriteAllText(Path.Combine(Fake.CustomLibs, "broken", "module.json"), "{ not json");
        Directory.CreateDirectory(Path.Combine(Fake.CustomLibs, "PimaxDeps"));
        File.WriteAllText(Path.Combine(Fake.CustomLibs, "PimaxDeps", "dep.dll"), "x");
        File.WriteAllText(Path.Combine(Fake.CustomLibs, "DualCamMouth.dll"), "legacy");
        File.WriteAllText(Path.Combine(ResetToDefault.DataDirectory, "launch-mode.txt"), "lite");
        File.WriteAllText(Path.Combine(ResetToDefault.DataDirectory, "update.log"), "log");

        c.That(!ResetToDefault.IsRequested, "nothing requested yet");
        c.That(ResetToDefault.Request("test"), "Request writes the request file");
        c.That(ResetToDefault.IsRequested, "... and a reset is now pending");

        var notAgain = new List<string>();
        var planned = ResetToDefault.ModulesAfterReset(notAgain);
        c.That(planned.Select(p => p.ModuleId).SequenceEqual(new[] { Fake.VirtualDesktop, Fake.Babble, Fake.SteamLink })
               || planned.Select(p => p.ModuleId).SequenceEqual(new[] { Fake.Babble, Fake.VirtualDesktop, Fake.SteamLink }),
            $"the dialog's list: the registry modules there now (VD, the stuck Babble), then Steam Link, VD once: {ResetToDefault.Names(planned)}");
        c.That(notAgain.Contains("My Own Module") && notAgain.Contains("DualCamMouth") && notAgain.Contains("broken"),
            $"not installed again: the one from a file, the bare dll, the broken one ({string.Join(", ", notAgain)})");

        var result = ResetToDefault.Apply(new DateTime(2026, 12, 19, 14, 30, 0));
        c.That(ResetToDefault.LastResult == result, "LastResult is the reset this process applied");
        c.That(Path.GetFileName(result.BackupPath) == "2026-12-19_14-30-00" && Path.GetDirectoryName(result.BackupPath) == ResetToDefault.BackupRoot,
            $"the backup is a dated folder in the backup root ({Path.GetFileName(result.BackupPath)})");
        c.That(Fake.Top().SequenceEqual(new[] { ResetToDefault.PendingFileName }),
            $"the data folder holds only the install queue now ({string.Join(", ", Fake.Top())})");
        c.That(!ResetToDefault.IsRequested, "the request is gone, so it runs once");
        c.That(result.LeftBehind.Count == 0, "nothing left behind");

        var b = result.BackupPath;
        c.That(File.ReadAllText(Path.Combine(b, "VRCFaceTracking", "ApplicationData", "LocalSettings.json")).Contains("9999"),
            "the settings are in the backup, as they were");
        c.That(File.Exists(Path.Combine(b, "CustomLibs", Fake.VirtualDesktop.ToString(), "module.json"))
               && File.Exists(Path.Combine(b, "CustomLibs", "DualCamMouth.dll"))
               && File.Exists(Path.Combine(b, "CustomLibs", "PimaxDeps", "dep.dll")),
            "every module, the bare dll and the dependency folder are in the backup");
        c.That(File.ReadAllText(Path.Combine(b, "launch-mode.txt")) == "lite" && File.Exists(Path.Combine(b, "update.log")),
            "the launch mode and the logs too, so the next start is the full app");
        var readme = File.ReadAllText(Path.Combine(b, "reset-to-default.txt"));
        c.That(readme.Contains("copy it all back") && readme.Contains("My Own Module"),
            "the backup says how to go back, and what wasn't installed again");

        var pending = ResetToDefault.ReadPending();
        c.That(pending.Count == 3 && pending.Select(p => p.ModuleId).ToHashSet().SetEquals(new[] { Fake.VirtualDesktop, Fake.Babble, Fake.SteamLink }),
            $"queued to install fresh: {ResetToDefault.Names(pending)}");
        c.That(!pending.Any(p => p.ModuleId == Fake.FromFile), "the module from a file isn't queued (the registry hasn't got it)");

        Console.WriteLine();
        Console.WriteLine("Part 2: a file in use, old backups, upstream's marker, a reset that fails");
        Fake.NewDataFolder(scratch, "locked");
        Fake.Settings("{}");
        Fake.Module(Fake.VirtualDesktop, "Virtual Desktop");
        var lockedDll = Path.Combine(Fake.CustomLibs, Fake.VirtualDesktop.ToString(), "VirtualDesktop.dll");
        for (var i = 1; i <= 4; i++)
        {
            var old = Path.Combine(ResetToDefault.BackupRoot, $"2020-01-0{i}_00-00-00");
            Directory.CreateDirectory(old);
            Directory.SetCreationTimeUtc(old, new DateTime(2020, 1, i));
        }
        ResetToDefault.Request("test");
        ResetResult locked;
        using (new FileStream(lockedDll, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            locked = ResetToDefault.Apply(new DateTime(2026, 12, 19, 15, 0, 0));
        }
        c.That(locked.LeftBehind.SequenceEqual(new[] { "CustomLibs" }), $"a module dll in use: CustomLibs is left behind ({string.Join(", ", locked.LeftBehind)})");
        c.That(File.Exists(lockedDll) && !File.Exists(Path.Combine(Path.GetDirectoryName(lockedDll)!, "module.json")),
            "... the dll in use stays, but its module.json is gone, so it doesn't count as installed");
        c.That(File.Exists(Path.Combine(locked.BackupPath, "CustomLibs", Fake.VirtualDesktop.ToString(), "module.json")),
            "... and what could be read is in the backup anyway");
        c.That(!File.Exists(Path.Combine(ResetToDefault.DataDirectory, "VRCFaceTracking", "ApplicationData", "LocalSettings.json")),
            "the settings still moved");
        c.That(ResetToDefault.ReadPending().Any(p => p.ModuleId == Fake.VirtualDesktop), "VD is still queued: installing replaces its folder");
        var backups = Directory.GetDirectories(ResetToDefault.BackupRoot).Select(Path.GetFileName).OrderBy(n => n).ToArray();
        c.That(backups.Length == ResetToDefault.BackupsKept && backups.Contains("2026-12-19_15-00-00") && !backups.Contains("2020-01-01_00-00-00"),
            $"old backups pruned to the newest {ResetToDefault.BackupsKept} ({string.Join(", ", backups)})");

        Fake.NewDataFolder(scratch, "legacy");
        File.WriteAllText(Path.Combine(ResetToDefault.DataDirectory, ResetToDefault.LegacyRequestFileName), "");
        c.That(ResetToDefault.IsRequested, "upstream's \"reset\" marker counts as a request");
        var legacy = ResetToDefault.Apply(new DateTime(2026, 12, 19, 16, 0, 0));
        c.That(!ResetToDefault.IsRequested && Fake.Top().SequenceEqual(new[] { ResetToDefault.PendingFileName }),
            "... and is removed with the reset; an empty folder still gets the starter modules queued");
        c.That(legacy.Reinstall.Select(p => p.ModuleId).SequenceEqual(ResetToDefault.StarterModules.Select(p => p.ModuleId)),
            "nothing installed before: the queue is the starter modules alone");

        Fake.NewDataFolder(scratch, "fails");
        File.WriteAllText(ResetToDefault.BackupRoot, "a file where the backup folder should be");
        ResetToDefault.Request("test");
        var failed = ResetToDefault.TryApply(DateTime.Now);
        c.That(failed == null && ResetToDefault.LastError != null, $"a reset that can't back up fails without throwing ({ResetToDefault.LastError})");
        c.That(!ResetToDefault.IsRequested, "... and is dropped, so it can't fail again at every start");
        File.Delete(ResetToDefault.BackupRoot);

        Fake.NewDataFolder(scratch, "cancel");
        ResetToDefault.Request("test");
        ResetToDefault.CancelRequest();
        c.That(!ResetToDefault.IsRequested, "CancelRequest takes a request back");
    }
}

/// <summary>Part 3: the first start of a brand-new install.</summary>
static class FirstStartChecks
{
    public static void Run(Checks c, string scratch)
    {
        Console.WriteLine();
        Console.WriteLine("Part 3: the first start of a new install");
        Fake.NewDataFolder(scratch, "new");
        c.That(!ResetToDefault.QueueStarterModulesIfNew(hadSettingsFile: true, anyModuleInstalled: false),
            "a settings file already there (an update, or stock VRCFT before): nothing queued");
        c.That(!ResetToDefault.QueueStarterModulesIfNew(hadSettingsFile: false, anyModuleInstalled: true),
            "a module already installed: nothing queued");
        c.That(ResetToDefault.ReadPending().Count == 0, "... the queue stays empty");
        c.That(ResetToDefault.QueueStarterModulesIfNew(hadSettingsFile: false, anyModuleInstalled: false),
            "no settings and no module: the starter modules are queued");
        c.That(ResetToDefault.ReadPending().Select(p => p.ModuleName).SequenceEqual(new[] { "Virtual Desktop", "SteamLink VRCFT Module" }),
            $"... Virtual Desktop and Steam Link ({ResetToDefault.Names(ResetToDefault.ReadPending())})");
        c.That(!ResetToDefault.QueueStarterModulesIfNew(hadSettingsFile: false, anyModuleInstalled: false),
            "asked again (offline at the first start): not queued twice");
        ResetToDefault.WritePending(Array.Empty<PendingModule>());
        c.That(!File.Exists(Path.Combine(ResetToDefault.DataDirectory, ResetToDefault.PendingFileName)), "an empty queue removes the file");
        File.WriteAllText(Path.Combine(ResetToDefault.DataDirectory, ResetToDefault.PendingFileName), "[ broken");
        c.That(ResetToDefault.ReadPending().Count == 0, "a broken queue reads as empty instead of throwing");
    }
}

/// <summary>Part 4: ModuleSetup against a fake registry.</summary>
static class SetupChecks
{
    private static readonly TrackingModuleMetadata Vd = new() { ModuleId = Fake.VirtualDesktop, ModuleName = "Virtual Desktop" };
    private static readonly TrackingModuleMetadata Sl = new() { ModuleId = Fake.SteamLink, ModuleName = "SteamLink VRCFT Module" };
    private static readonly TrackingModuleMetadata Bb = new() { ModuleId = Fake.Babble, ModuleName = "VRCFT-Babble" };

    public static async Task Run(Checks c, string scratch)
    {
        Console.WriteLine();
        Console.WriteLine("Part 4: installing the queue (ModuleSetup)");

        // A new install, the registry has both
        Fresh(scratch, "setup-new");
        ResetToDefault.WritePending(ResetToDefault.StarterModules);
        var installs = new List<string>();
        var states = new List<ModuleSetupState>();
        void Track() => states.Add(ModuleSetup.State);
        ModuleSetup.Changed += Track;
        await ModuleSetup.RunAsync(Registry(Vd, Sl, Bb), _ => false, Install(installs));
        ModuleSetup.Changed -= Track;
        c.That(installs.SequenceEqual(new[] { "Virtual Desktop", "SteamLink VRCFT Module" }), $"both starter modules installed ({string.Join(", ", installs)})");
        c.That(states.First() == ModuleSetupState.Working && ModuleSetup.State == ModuleSetupState.Done,
            "the banner says it is working, then done");
        c.That(ModuleSetup.Title == "Modules installed" && ModuleSetup.Message.Contains("Sources page"),
            $"... \"{ModuleSetup.Title}\": {ModuleSetup.Message}");
        c.That(ResetToDefault.ReadPending().Count == 0 && ModuleSetup.Installed.Count == 2, "the queue is empty afterwards");
        c.That(ModuleSetup.BackupPath == null, "no reset, so no backup button");

        // Nothing queued: no banner, nothing fetched
        Fresh(scratch, "setup-nothing");
        var fetched = false;
        await ModuleSetup.RunAsync(() => { fetched = true; return Task.FromResult<IEnumerable<TrackingModuleMetadata>>(new[] { Vd }); }, _ => false, Install(installs = new()));
        c.That(ModuleSetup.State == ModuleSetupState.None && !fetched && installs.Count == 0, "an empty queue: no banner, the registry isn't even asked");

        // The registry can't be reached
        Fresh(scratch, "setup-offline");
        ResetToDefault.WritePending(ResetToDefault.StarterModules);
        await ModuleSetup.RunAsync(Registry(), _ => false, Install(installs = new()));
        c.That(ModuleSetup.State == ModuleSetupState.Problem && installs.Count == 0, "registry unreachable: a warning, nothing installed");
        c.That(ResetToDefault.ReadPending().Count == 2, "... and the queue stays for the next start");
        c.That(ModuleSetup.Message.Contains("next start"), $"... \"{ModuleSetup.Message}\"");

        // One fails, one throws, one is gone from the registry, one is already installed
        Fresh(scratch, "setup-mixed");
        ResetToDefault.WritePending(new[]
        {
            new PendingModule(Fake.VirtualDesktop, "Virtual Desktop"),
            new PendingModule(Fake.SteamLink, "SteamLink VRCFT Module"),
            new PendingModule(Fake.Babble, "VRCFT-Babble"),
            new PendingModule(Guid.Parse("99999999-9999-9999-9999-999999999999"), "Gone Module"),
        });
        installs = new();
        await ModuleSetup.RunAsync(Registry(Vd, Sl, Bb), id => id == Fake.VirtualDesktop, m =>
        {
            installs.Add(m.ModuleName);
            if (m.ModuleId == Fake.Babble)
            {
                throw new IOException("disk full");
            }
            return Task.FromResult(m.ModuleId != Fake.SteamLink);
        });
        c.That(!installs.Contains("Virtual Desktop"), "already installed: not installed again");
        var left = ResetToDefault.ReadPending().Select(p => p.ModuleName).OrderBy(n => n).ToArray();
        c.That(left.SequenceEqual(new[] { "SteamLink VRCFT Module", "VRCFT-Babble" }),
            $"what failed (or threw) stays queued, what is gone is dropped ({string.Join(", ", left)})");
        c.That(ModuleSetup.State == ModuleSetupState.Problem
               && ModuleSetup.Message.Contains("try again at the next start")
               && ModuleSetup.Message.Contains("Gone Module is no longer in the Module Registry"),
            $"... a warning that says so: {ModuleSetup.Message}");

        // After a reset: the banner names the backup and what came back
        Fresh(scratch, "setup-reset");
        Fake.Module(Fake.Babble, "VRCFT-Babble");
        File.WriteAllText(Path.Combine(Fake.CustomLibs, "Legacy.dll"), "x");
        ResetToDefault.Request("test");
        var reset = ResetToDefault.Apply(new DateTime(2026, 12, 19, 17, 0, 0));
        await ModuleSetup.RunAsync(Registry(Vd, Sl, Bb), _ => false, Install(installs = new()));
        c.That(installs.Count == 3 && ModuleSetup.State == ModuleSetupState.Done, $"after a reset: Babble and both starters installed ({string.Join(", ", installs)})");
        c.That(ModuleSetup.Title == "Reset to default" && ModuleSetup.BackupPath == reset.BackupPath
               && ModuleSetup.Message.Contains(reset.BackupPath) && ModuleSetup.Message.Contains("Installed fresh")
               && ModuleSetup.Message.Contains("Legacy"),
            $"... the banner names the backup, what came back and what didn't: {ModuleSetup.Message}");

        // A reset that failed
        Fresh(scratch, "setup-failed");
        File.WriteAllText(ResetToDefault.BackupRoot, "blocks the backup");
        ResetToDefault.Request("test");
        ResetToDefault.TryApply(DateTime.Now);
        await ModuleSetup.RunAsync(Registry(Vd, Sl), _ => false, Install(installs = new()));
        c.That(ModuleSetup.State == ModuleSetupState.Problem && ModuleSetup.Title.Contains("didn't finish") && installs.Count == 0,
            $"a failed reset: a warning and nothing installed ({ModuleSetup.Title})");
        File.Delete(ResetToDefault.BackupRoot);

        ModuleSetup.Dismiss();
        c.That(ModuleSetup.State == ModuleSetupState.None, "closing the banner hides it");
    }

    private static void Fresh(string scratch, string name)
    {
        Fake.NewDataFolder(scratch, name);
        ModuleSetup.ResetForCheck();
    }

    private static Func<Task<IEnumerable<TrackingModuleMetadata>>> Registry(params TrackingModuleMetadata[] modules) =>
        () => Task.FromResult<IEnumerable<TrackingModuleMetadata>>(modules);

    private static Func<TrackingModuleMetadata, Task<bool>> Install(List<string> log) => m =>
    {
        log.Add(m.ModuleName);
        return Task.FromResult(true);
    };
}

/// <summary>--online: the starter modules' ids are really in the Module Registry.</summary>
static class OnlineChecks
{
    public static async Task Run(Checks c)
    {
        Console.WriteLine();
        Console.WriteLine("Online: the starter modules in the Module Registry");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("VRCFaceTracking");
        var json = await http.GetStringAsync("https://registry.vrcft.io/modules");
        var remote = JsonConvert.DeserializeObject<List<TrackingModuleMetadata>>(json) ?? new();
        foreach (var starter in ResetToDefault.StarterModules)
        {
            var found = remote.FirstOrDefault(r => r.ModuleId == starter.ModuleId);
            c.That(found != null, $"{starter.ModuleName} ({starter.ModuleId}) is in the registry{(found != null ? $" as \"{found.ModuleName}\" {found.Version}" : "")}");
        }
    }
}
