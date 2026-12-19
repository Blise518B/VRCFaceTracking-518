using System.Diagnostics;
using VRCFaceTracking.Core;
using VRCFaceTracking.Core.Contracts.Services;
using VRCFaceTracking.Core.Services;

namespace VRCFaceTracking.Helpers;

/// <summary>
/// Settings, "Reset to default": leaves the request and hands over to a fresh copy of the app,
/// which applies it before anything loads (<see cref="ResetToDefault"/>). The same ordered
/// shutdown as <see cref="ModeSwitcher"/>: the watchdog first (or it relaunches us), then a
/// clean teardown, then the new copy, which waits for us to be gone.
/// </summary>
internal static class ResetRestarter
{
    /// <summary>Doesn't return when it works. False if the request or the restart failed.</summary>
    public static async Task<bool> ResetAndRestartAsync()
    {
        if (!ResetToDefault.Request(ForkVersion.Display))
        {
            return false;
        }

        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
        {
            ResetToDefault.CancelRequest();
            return false;
        }

        try
        {
            App.GetService<AutoRestartService>().StopWatchdog();
            await App.GetService<IMainService>().Teardown();
            App.GetService<CrashReportService>().MarkCleanExit();
        }
        catch (Exception)
        {
            // The new copy stops whatever is left of us before it resets
        }

        try
        {
            Process.Start(new ProcessStartInfo(exe)
            {
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = true,
            });
        }
        catch (Exception)
        {
            // Tracking is already down: keep the request, so starting the app by hand finishes it
            return false;
        }

        Environment.Exit(0);
        return true;
    }
}
