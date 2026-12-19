using Microsoft.Extensions.Logging;
using VRCFaceTracking.Core.Models;

namespace VRCFaceTracking.Core.Services;

public enum ModuleSetupState
{
    /// <summary>Nothing to install, no reset this start: no banner.</summary>
    None,
    Working,
    Done,
    /// <summary>Something didn't install, or the reset failed; the message says what.</summary>
    Problem,
}

/// <summary>
/// Installs the modules queued in pending-modules.json (<see cref="ResetToDefault"/>): after
/// a reset, or the starter modules on a brand-new install. Runs once at startup, before the
/// modules start. What it is doing is <see cref="State"/>, <see cref="Title"/> and
/// <see cref="Message"/>, which the banner above every page shows.
/// </summary>
public static class ModuleSetup
{
    /// <summary>The state or its text changed. Raised on whichever thread changed it.</summary>
    public static event Action? Changed;

    public static ModuleSetupState State { get; private set; }
    public static string Title { get; private set; } = string.Empty;
    public static string Message { get; private set; } = string.Empty;

    /// <summary>The reset's backup folder, for the banner's "Open backup folder".</summary>
    public static string? BackupPath { get; private set; }

    /// <summary>Modules this start installed.</summary>
    public static IReadOnlyList<PendingModule> Installed { get; private set; } = Array.Empty<PendingModule>();

    /// <summary>The banner was closed: it stays closed for this process.</summary>
    public static void Dismiss() => Set(ModuleSetupState.None, string.Empty, string.Empty);

    /// <summary>
    /// Installs what is pending. <paramref name="getRemote"/> lists the registry (empty when
    /// it can't be reached), <paramref name="isInstalled"/> tells a module that is already
    /// there, and <paramref name="install"/> installs one, false when it failed. What didn't
    /// install stays pending for the next start; a module the registry no longer has is dropped.
    /// </summary>
    public static async Task RunAsync(
        Func<Task<IEnumerable<TrackingModuleMetadata>>> getRemote,
        Func<Guid, bool> isInstalled,
        Func<TrackingModuleMetadata, Task<bool>> install,
        ILogger? logger = null)
    {
        var reset = ResetToDefault.LastResult;
        BackupPath = reset?.BackupPath;

        if (ResetToDefault.LastError is { } error)
        {
            logger?.LogError("Reset to default failed: {error}", error);
            Set(ModuleSetupState.Problem, "Reset to default didn't finish",
                $"It stopped with: {error} Anything it had already moved is in {ResetToDefault.BackupRoot}. " +
                "Close VRCFaceTracking and try again.");
            return;
        }

        if (reset != null)
        {
            logger?.LogInformation("Reset to default: the old setup is in {backup}. To install again: {modules}. " +
                                   "Not installed again: {local}. Left in place: {left}.",
                reset.BackupPath, ResetToDefault.Names(reset.Reinstall),
                reset.NotReinstalled.Count == 0 ? "none" : string.Join(", ", reset.NotReinstalled),
                reset.LeftBehind.Count == 0 ? "none" : string.Join(", ", reset.LeftBehind));
        }

        var pending = ResetToDefault.ReadPending();
        var already = pending.Where(p => isInstalled(p.ModuleId)).ToList();
        pending = pending.Except(already).ToList();
        if (already.Count > 0)
        {
            logger?.LogInformation("Module setup: already installed, skipped: {modules}", ResetToDefault.Names(already));
        }

        if (pending.Count == 0)
        {
            ResetToDefault.WritePending(pending);
            if (reset != null)
            {
                Set(ModuleSetupState.Done, ResetTitle, ResetDone(reset, Array.Empty<PendingModule>()));
            }
            return;
        }

        Set(ModuleSetupState.Working, reset != null ? ResetTitle : "Setting up your modules",
            $"Installing {ResetToDefault.Names(pending)} from the Module Registry...");
        logger?.LogInformation("Module setup: installing {modules} from the Module Registry", ResetToDefault.Names(pending));

        var remote = (await getRemote()).ToList();
        if (remote.Count == 0)
        {
            logger?.LogWarning("Module setup: the Module Registry can't be reached; {modules} stay queued for the next start",
                ResetToDefault.Names(pending));
            Set(ModuleSetupState.Problem, reset != null ? ResetTitle : "Modules not installed yet",
                (reset != null ? $"Your old setup is saved in {reset.BackupPath}. " : string.Empty) +
                $"The Module Registry can't be reached, so {ResetToDefault.Names(pending)} " +
                "install at the next start, or install them from the Module Registry page.");
            return;
        }

        var installed = new List<PendingModule>();
        var failed = new List<PendingModule>();
        var gone = new List<PendingModule>();
        foreach (var p in pending)
        {
            var module = remote.FirstOrDefault(r => r.ModuleId == p.ModuleId);
            if (module == null)
            {
                gone.Add(p);
                continue;
            }

            bool ok;
            try
            {
                ok = await install(module);
            }
            catch (Exception e)
            {
                logger?.LogWarning("Module setup: {module} failed: {message}", p.ModuleName, e.Message);
                ok = false;
            }

            (ok ? installed : failed).Add(new PendingModule(module.ModuleId, module.ModuleName));
        }

        ResetToDefault.WritePending(failed);
        Installed = installed;
        if (gone.Count > 0)
        {
            logger?.LogWarning("Module setup: no longer in the Module Registry, dropped: {modules}", ResetToDefault.Names(gone));
        }
        logger?.LogInformation("Module setup: installed {installed}; failed (queued again): {failed}",
            ResetToDefault.Names(installed), ResetToDefault.Names(failed));

        var problems = new List<string>();
        if (failed.Count > 0)
        {
            problems.Add($"{ResetToDefault.Names(failed)} didn't install and {(failed.Count == 1 ? "tries" : "try")} again at the next start.");
        }
        if (gone.Count > 0)
        {
            problems.Add($"{ResetToDefault.Names(gone)} {(gone.Count == 1 ? "is" : "are")} no longer in the Module Registry.");
        }

        var text = reset != null
            ? ResetDone(reset, installed)
            : $"{ResetToDefault.Names(installed)} {(installed.Count == 1 ? "is" : "are")} installed. " +
              "The Sources page starts the one your headset connects through.";
        if (installed.Count == 0 && reset == null)
        {
            text = string.Empty;
        }

        Set(problems.Count > 0 ? ModuleSetupState.Problem : ModuleSetupState.Done,
            reset != null ? ResetTitle : installed.Count > 0 ? "Modules installed" : "Modules not installed",
            string.Join(" ", new[] { text }.Concat(problems).Where(s => s.Length > 0)));
    }

    private const string ResetTitle = "Reset to default";

    private static string ResetDone(ResetResult reset, IReadOnlyList<PendingModule> installed)
    {
        var parts = new List<string> { "Every setting is back to its default." };
        if (installed.Count > 0)
        {
            parts.Add($"Installed fresh: {ResetToDefault.Names(installed)}.");
        }
        if (reset.NotReinstalled.Count > 0)
        {
            parts.Add($"Added from a file, so not installed again: {string.Join(", ", reset.NotReinstalled)}.");
        }
        if (reset.LeftBehind.Count > 0)
        {
            parts.Add($"In use, so left where it was: {string.Join(", ", reset.LeftBehind)}.");
        }
        parts.Add($"Your old setup is saved in {reset.BackupPath}.");
        return string.Join(" ", parts);
    }

    private static void Set(ModuleSetupState state, string title, string message)
    {
        State = state;
        Title = title;
        Message = message;
        Changed?.Invoke();
    }

    /// <summary>For the offline check: back to a fresh process.</summary>
    public static void ResetForCheck()
    {
        ResetToDefault.ForgetForCheck();
        State = ModuleSetupState.None;
        Title = Message = string.Empty;
        BackupPath = null;
        Installed = Array.Empty<PendingModule>();
    }
}
