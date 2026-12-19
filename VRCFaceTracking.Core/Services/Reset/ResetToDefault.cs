using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace VRCFaceTracking.Core.Services;

/// <summary>A module the app is to install from the Module Registry at its next start.</summary>
public sealed record PendingModule(Guid ModuleId, string ModuleName);

/// <summary>What one reset did, for the log and the banner after the restart.</summary>
public sealed class ResetResult
{
    /// <summary>Where everything that was in the data folder went.</summary>
    public string BackupPath { get; set; } = string.Empty;

    /// <summary>Registry modules that were installed, to be installed again.</summary>
    public List<PendingModule> Reinstall { get; } = new();

    /// <summary>Modules that can't come back by themselves: added from a file, or a bare dll.</summary>
    public List<string> NotReinstalled { get; } = new();

    /// <summary>Entries that were in use and stayed in the data folder.</summary>
    public List<string> LeftBehind { get; } = new();
}

/// <summary>
/// "Reset to default" (FORK-NOTES.md, "Reset to default and starter modules"): puts the app
/// back to how a fresh install starts, without losing anything.
///
/// The Settings button only writes a request file and restarts. The next start applies it
/// first thing, before any service has read a setting or loaded a module: everything in
/// %APPDATA%\VRCFaceTracking (settings, modules, the launch mode, small logs) moves into a
/// dated folder next to it. Then the registry modules that were installed, plus the starter
/// modules (Virtual Desktop and Steam Link), are queued to install fresh, which
/// <see cref="ModuleSetup"/> does once the registry can be reached.
/// </summary>
public static class ResetToDefault
{
    public const string RequestFileName = "reset-to-default.json";

    /// <summary>Upstream's Risky Settings marker, from an older build: honoured the same way.</summary>
    public const string LegacyRequestFileName = "reset";

    public const string PendingFileName = "pending-modules.json";

    /// <summary>Older backups beyond this many are deleted, so resets can't fill the disk.</summary>
    public const int BackupsKept = 3;

    /// <summary>
    /// Installed on a brand-new install and after every reset: the two ways a Quest Pro
    /// reaches a PC. The Sources page starts only the one whose connection is live.
    /// </summary>
    public static readonly IReadOnlyList<PendingModule> StarterModules = new[]
    {
        new PendingModule(Guid.Parse("91a90618-b020-4064-8832-809b2ca2b3bc"), "Virtual Desktop"),
        new PendingModule(Guid.Parse("2a8c8080-2a76-46af-bf76-1da7c0127ef8"), "SteamLink VRCFT Module"),
    };

    /// <summary>%APPDATA%\VRCFaceTracking. Settable so the offline check works on a scratch folder.</summary>
    public static string DataDirectory { get; set; } = Utils.PersistentDataDirectory;

    /// <summary>%APPDATA%\VRCFaceTracking-reset-backups: beside the data folder, never inside it.</summary>
    public static string BackupRoot =>
        Path.TrimEndingDirectorySeparator(DataDirectory) + "-reset-backups";

    private static string RequestPath => Path.Combine(DataDirectory, RequestFileName);
    private static string LegacyRequestPath => Path.Combine(DataDirectory, LegacyRequestFileName);
    private static string PendingPath => Path.Combine(DataDirectory, PendingFileName);
    private static string CustomLibs => Path.Combine(DataDirectory, "CustomLibs");

    /// <summary>The reset this process applied at its start, if any.</summary>
    public static ResetResult? LastResult { get; private set; }

    /// <summary>Why the reset this process tried at its start failed, if it did.</summary>
    public static string? LastError { get; private set; }

    public static bool IsRequested => File.Exists(RequestPath) || File.Exists(LegacyRequestPath);

    /// <summary>
    /// <see cref="Apply"/> for the app's start: never throws. A reset that fails is dropped,
    /// with the reason in <see cref="LastError"/>, so it can't fail again at every start.
    /// </summary>
    public static ResetResult? TryApply(DateTime now)
    {
        try
        {
            LastError = null;
            return Apply(now);
        }
        catch (Exception e)
        {
            LastError = e.Message;
            TryDeleteFile(RequestPath);
            TryDeleteFile(LegacyRequestPath);
            return null;
        }
    }

    /// <summary>For the offline check: as if this process had applied no reset.</summary>
    public static void ForgetForCheck()
    {
        LastResult = null;
        LastError = null;
    }

    /// <summary>Asks for a reset at the next start. False if the request couldn't be written.</summary>
    public static bool Request(string version)
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            File.WriteAllText(RequestPath, JsonConvert.SerializeObject(new
            {
                RequestedAt = DateTime.Now.ToString("O"),
                Version = version,
            }, Formatting.Indented));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Takes a request back, for when the restart that should apply it can't happen.</summary>
    public static void CancelRequest()
    {
        TryDeleteFile(RequestPath);
    }

    /// <summary>
    /// The registry modules installed now, whatever their state: a half-deleted one, or one
    /// stuck on "Please Restart VRCFT", counts. Modules added from a file can't be downloaded
    /// again and are listed in <paramref name="notReinstalled"/>, with bare dlls.
    /// </summary>
    public static List<PendingModule> InstalledRegistryModules(List<string>? notReinstalled = null)
    {
        var found = new List<PendingModule>();
        if (!Directory.Exists(CustomLibs))
        {
            return found;
        }

        foreach (var folder in SafeDirectories(CustomLibs))
        {
            var json = Path.Combine(folder, "module.json");
            if (!File.Exists(json))
            {
                continue;
            }

            try
            {
                var module = JObject.Parse(File.ReadAllText(json));
                var name = (string?)module["ModuleName"] ?? Path.GetFileName(folder);
                var isLocal = (bool?)module["IsLocal"] ?? false;
                if (!Guid.TryParse((string?)module["ModuleId"], out var id) || id == Guid.Empty || isLocal)
                {
                    notReinstalled?.Add(name);
                    continue;
                }

                if (found.All(m => m.ModuleId != id))
                {
                    found.Add(new PendingModule(id, name));
                }
            }
            catch (Exception)
            {
                notReinstalled?.Add(Path.GetFileName(folder));
            }
        }

        foreach (var dll in SafeFiles(CustomLibs, "*.dll"))
        {
            notReinstalled?.Add(Path.GetFileNameWithoutExtension(dll));
        }

        return found;
    }

    /// <summary>What a reset would install again: the registry modules there now, then the starters.</summary>
    public static List<PendingModule> ModulesAfterReset(List<string>? notReinstalled = null) =>
        Merge(InstalledRegistryModules(notReinstalled), StarterModules);

    /// <summary>
    /// Applies a pending reset. Call before anything reads a setting or loads a module, and
    /// with no other VRCFaceTracking process running (see the caller in App).
    /// </summary>
    public static ResetResult Apply(DateTime now)
    {
        var result = new ResetResult();
        var reinstall = ModulesAfterReset(result.NotReinstalled);
        result.Reinstall.AddRange(reinstall);

        var backup = Path.Combine(BackupRoot, now.ToString("yyyy-MM-dd_HH-mm-ss"));
        for (var n = 2; Directory.Exists(backup); n++)
        {
            backup = Path.Combine(BackupRoot, now.ToString("yyyy-MM-dd_HH-mm-ss") + "-" + n);
        }
        Directory.CreateDirectory(backup);
        result.BackupPath = backup;

        if (Directory.Exists(DataDirectory))
        {
            foreach (var entry in Directory.EnumerateFileSystemEntries(DataDirectory).ToList())
            {
                var name = Path.GetFileName(entry);
                if (name is RequestFileName or LegacyRequestFileName)
                {
                    continue;
                }

                if (!MoveIntoBackup(entry, Path.Combine(backup, name)))
                {
                    result.LeftBehind.Add(name);
                }
            }
        }

        // A module folder that stayed (a file in use) must not count as installed: without its
        // module.json it is skipped at startup, and installing again replaces the folder.
        foreach (var left in result.LeftBehind.ToList())
        {
            if (left == "CustomLibs")
            {
                foreach (var folder in SafeDirectories(CustomLibs))
                {
                    TryDeleteFile(Path.Combine(folder, "module.json"));
                }
            }
        }

        WritePending(reinstall);
        File.WriteAllText(Path.Combine(backup, "reset-to-default.txt"),
            $"VRCFaceTracking 518 Edition: reset to default on {now:yyyy-MM-dd HH:mm:ss}.\r\n" +
            "Everything below was in %APPDATA%\\VRCFaceTracking before the reset. To go back, close\r\n" +
            "VRCFaceTracking and copy it all back into that folder.\r\n\r\n" +
            $"Installed again: {Names(reinstall)}\r\n" +
            $"Not installed again (added from a file): {(result.NotReinstalled.Count == 0 ? "none" : string.Join(", ", result.NotReinstalled))}\r\n" +
            $"Left in place (in use): {(result.LeftBehind.Count == 0 ? "none" : string.Join(", ", result.LeftBehind))}\r\n");

        TryDeleteFile(RequestPath);
        TryDeleteFile(LegacyRequestPath);
        PruneBackups();

        LastResult = result;
        return result;
    }

    // ------------------------------------------------------------------ pending installs

    public static List<PendingModule> ReadPending()
    {
        try
        {
            if (File.Exists(PendingPath))
            {
                return JsonConvert.DeserializeObject<List<PendingModule>>(File.ReadAllText(PendingPath))
                       ?? new List<PendingModule>();
            }
        }
        catch (Exception)
        {
            // A broken list is dropped rather than retried forever
        }

        return new List<PendingModule>();
    }

    /// <summary>Saves what is still to install; an empty list removes the file.</summary>
    public static void WritePending(IEnumerable<PendingModule> modules)
    {
        var list = Merge(modules, Array.Empty<PendingModule>());
        if (list.Count == 0)
        {
            TryDeleteFile(PendingPath);
            return;
        }

        Directory.CreateDirectory(DataDirectory);
        File.WriteAllText(PendingPath, JsonConvert.SerializeObject(list, Formatting.Indented));
    }

    /// <summary>
    /// The first start of a brand-new install (no settings file when the app started, no
    /// module installed): queues the starter modules, once. Later starts never do, so a
    /// module uninstalled on purpose stays gone. True if it queued them.
    /// </summary>
    public static bool QueueStarterModulesIfNew(bool hadSettingsFile, bool anyModuleInstalled)
    {
        if (hadSettingsFile || anyModuleInstalled || File.Exists(PendingPath))
        {
            return false;
        }

        WritePending(StarterModules);
        return true;
    }

    // ------------------------------------------------------------------ helpers

    public static string Names(IEnumerable<PendingModule> modules)
    {
        var names = modules.Select(m => m.ModuleName).ToList();
        return names.Count switch
        {
            0 => "none",
            1 => names[0],
            _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
        };
    }

    private static List<PendingModule> Merge(IEnumerable<PendingModule> first, IEnumerable<PendingModule> then)
    {
        var list = new List<PendingModule>();
        foreach (var m in first.Concat(then))
        {
            if (m.ModuleId != Guid.Empty && list.All(x => x.ModuleId != m.ModuleId))
            {
                list.Add(m);
            }
        }
        return list;
    }

    /// <summary>
    /// A rename when it can (same drive, instant); else a copy, then the original deleted.
    /// False when the original couldn't be removed: it stays, and the copy is still in the backup.
    /// </summary>
    private static bool MoveIntoBackup(string source, string target)
    {
        try
        {
            if (Directory.Exists(source))
            {
                Directory.Move(source, target);
            }
            else
            {
                File.Move(source, target);
            }
            return true;
        }
        catch (Exception)
        {
            // In use, or another drive: copy what can be read, then clear what can be deleted
        }

        try
        {
            if (Directory.Exists(source))
            {
                CopyDirectory(source, target);
                return DeleteDirectoryContents(source) && TryDeleteDirectory(source);
            }

            File.Copy(source, target, overwrite: true);
            File.Delete(source);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in SafeFiles(source, "*"))
        {
            try
            {
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
            }
            catch (Exception)
            {
                // Unreadable (locked for reading too): it stays where it is
            }
        }
        foreach (var dir in SafeDirectories(source))
        {
            CopyDirectory(dir, Path.Combine(target, Path.GetFileName(dir)));
        }
    }

    private static bool DeleteDirectoryContents(string directory)
    {
        var all = true;
        foreach (var file in SafeFiles(directory, "*"))
        {
            all &= TryDeleteFile(file);
        }
        foreach (var dir in SafeDirectories(directory))
        {
            all &= DeleteDirectoryContents(dir) && TryDeleteDirectory(dir);
        }
        return all;
    }

    private static void PruneBackups()
    {
        try
        {
            var old = Directory.GetDirectories(BackupRoot)
                .OrderByDescending(d => Directory.GetCreationTimeUtc(d))
                .ThenByDescending(d => d, StringComparer.Ordinal)
                .Skip(BackupsKept);
            foreach (var dir in old)
            {
                try
                {
                    Directory.Delete(dir, recursive: true);
                }
                catch (Exception)
                {
                    // Tried again at the next reset
                }
            }
        }
        catch (Exception)
        {
        }
    }

    private static bool TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.SetAttributes(path, FileAttributes.Normal);
                File.Delete(path);
            }
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: false);
            }
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string[] SafeDirectories(string path)
    {
        try
        {
            return Directory.GetDirectories(path);
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    private static string[] SafeFiles(string path, string pattern)
    {
        try
        {
            return Directory.GetFiles(path, pattern);
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }
}
