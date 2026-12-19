using System.Diagnostics;
using System.Reflection;
using System.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Sentry.Protocol;
using VRCFaceTracking.Activation;
using VRCFaceTracking.Contracts.Services;
using VRCFaceTracking.Core;
using VRCFaceTracking.Core.Contracts;
using VRCFaceTracking.Core.Contracts.Services;
using VRCFaceTracking.Core.Library;
using VRCFaceTracking.Core.mDNS;
using VRCFaceTracking.Core.Models;
using VRCFaceTracking.Core.OSC.Query.mDNS;
using VRCFaceTracking.Core.Params.Data;
using VRCFaceTracking.Core.Params.Data.Mutation;
using VRCFaceTracking.Core.Services;
using VRCFaceTracking.Core.Services.Updates;
using VRCFaceTracking.Models;
using VRCFaceTracking.Services;
using VRCFaceTracking.ViewModels;
using VRCFaceTracking.Views;
using UnhandledExceptionEventArgs = Microsoft.UI.Xaml.UnhandledExceptionEventArgs;

namespace VRCFaceTracking;

// To learn more about WinUI 3, see https://docs.microsoft.com/windows/apps/winui/winui3/.
public partial class App : Application
{
    // The .NET Generic Host provides dependency injection, configuration, logging, and other services.
    // https://docs.microsoft.com/dotnet/core/extensions/generic-host
    // https://docs.microsoft.com/dotnet/core/extensions/dependency-injection
    // https://docs.microsoft.com/dotnet/core/extensions/configuration
    // https://docs.microsoft.com/dotnet/core/extensions/logging
    public IHost Host
    {
        get;
    }
    
    private ILogger? _logger;

    /// <summary>
    /// Crash reporter, resolved defensively: it must still work if DI itself is the thing
    /// that broke, which is exactly when a crash report matters most.
    /// </summary>
    private static CrashReportService? CrashReporter
    {
        get
        {
            try
            {
                return GetService<CrashReportService>();
            }
            catch (Exception)
            {
                return null;
            }
        }
    }

    public static T GetService<T>()
        where T : class
    {
        if ((App.Current as App)!.Host.Services.GetService(typeof(T)) is not T service)
        {
            throw new ArgumentException($"{typeof(T)} needs to be registered in ConfigureServices within App.xaml.cs.");
        }

        return service;
    }

    public static WindowEx MainWindow { get; } = new MainWindow();

    public App()
    {
        InitializeComponent();

        // Before anything configures logging: LogFileProvider opens latest.log with
        // FileMode.Create, so the previous run's log has to be archived first or the
        // watchdog's automatic relaunch destroys the crash evidence within seconds.
        CrashReportService.EarlyStartup();

        // Reset to default (518 fork, FORK-NOTES "Reset to default and starter modules"): the
        // Settings button left a request and restarted us. Applied here, before any service has
        // read a setting or loaded a module, once nothing else of ours holds a file. Upstream
        // deleted every file in place, with no backup, and threw on the first one in use.
        if (ResetToDefault.IsRequested)
        {
            StopEverythingElseForReset();
            ResetToDefault.TryApply(DateTime.Now);
        }

        Host = Microsoft.Extensions.Hosting.Host.
        CreateDefaultBuilder().
        ConfigureLogging(logging =>
        {
            logging.ClearProviders();
            logging.AddDebug();
            logging.AddConsole();
            // NO Sentry in this fork. Upstream's DSN was still hardcoded here, so every
            // crash in this heavily-modified build - including bugs that exist only in
            // fork code - was filed into the upstream maintainer's error tracker as a
            // VRCFaceTracking crash, and every user's crash telemetry went to a third
            // party they never agreed to. CrashReportService writes a far more useful
            // local report to Documents\VRCFaceTracking\crashes\ instead.
            logging.AddProvider(new OutputLogProvider(DispatcherQueue.GetForCurrentThread()));
            logging.AddProvider(new LogFileProvider());
        }).
        UseContentRoot(AppContext.BaseDirectory).
        ConfigureServices((context, services) =>
        {
            // Default Activation Handler
            services.AddTransient<ActivationHandler<LaunchActivatedEventArgs>, DefaultActivationHandler>();

            services.AddSingleton<ILocalSettingsService, LocalSettingsService>();
            services.AddSingleton<IThemeSelectorService, ThemeSelectorService>();
            services.AddTransient<INavigationViewService, NavigationViewService>();

            services.AddSingleton<IActivationService, ActivationService>();
            services.AddSingleton<IPageService, PageService>();
            services.AddSingleton<INavigationService, NavigationService>();
            services.AddSingleton<IDispatcherService, DispatcherService>();

            // Core Services
            services.AddTransient<IIdentityService, IdentityService>();
            services.AddSingleton<ModuleInstaller>();
            services.AddSingleton<IModuleDataService, ModuleDataService>();
            services.AddTransient<IFileService, FileService>();
            services.AddSingleton<OscQueryService>();
            services.AddSingleton<MulticastDnsService>();
            services.AddSingleton<IMainService, MainStandalone>();
            services.AddTransient<AvatarConfigParser>();
            services.AddTransient<OscQueryConfigParser>();
            services.AddSingleton<UnifiedTracking>();
            services.AddSingleton<ILibManager, UnifiedLibManager>();
            services.AddSingleton<OpenVRService>();
            services.AddSingleton<IOscTarget, OscTarget>();
            services.AddSingleton<HttpHandler>();
            services.AddSingleton<OscSendService>();
            services.AddSingleton<OscRecvService>();
            services.AddSingleton<ParameterSenderService>();
            services.AddSingleton<NativeFaceTrackingSender>();
            services.AddSingleton<UnifiedTrackingMutator>();
            services.AddSingleton<AutoRestartService>();
            services.AddSingleton<CrashReportService>();
            services.AddSingleton<TrackingSourceDetector>();
            services.AddSingleton<ModuleActivationService>();
            services.AddSingleton<ModuleHotSwapService>();
            services.AddSingleton<CompanionAppService>();
            services.AddSingleton<OscRouterClient>();
            services.AddSingleton<UpdateService>();
            services.AddTransient<GithubService>();

            // Views and ViewModels
            services.AddTransient<ModuleRegistryViewModel>();
            services.AddTransient<ModuleRegistryPage>();
            services.AddTransient<ParameterViewModel>();
            services.AddTransient<ParametersViewModel>();
            services.AddTransient<ParametersPage>();
            services.AddTransient<MutatorViewModel>();
            services.AddTransient<MutatorPage>();
            // Singleton so open curve editors survive navigating away and back
            services.AddSingleton<CurvesViewModel>();
            services.AddTransient<CurvesPage>();
            services.AddSingleton<TrackingDebugViewModel>();
            services.AddTransient<TrackingDebugPage>();
            services.AddSingleton<DreamAirEyesViewModel>();
            services.AddTransient<DreamAirEyesPage>();
            services.AddSingleton<UtilitiesViewModel>();
            services.AddTransient<UtilitiesPage>();
            services.AddSingleton<VrcOutputViewModel>();
            services.AddTransient<VrcOutputPage>();
            services.AddSingleton<CompatibilityViewModel>();
            services.AddTransient<CompatibilityPage>();
            // Singleton: the chosen trackers, face and sticks survive navigating away
            services.AddSingleton<TestModeViewModel>();
            services.AddTransient<TestModePage>();
            services.AddTransient<SourcesViewModel>();
            services.AddTransient<SourcesPage>();
            services.AddTransient<OutputViewModel>();
            services.AddTransient<OutputPage>();
            services.AddTransient<SettingsViewModel>();
            services.AddTransient<RiskySettingsViewModel>();
            services.AddTransient<SettingsPage>();
            services.AddTransient<MainViewModel>();
            services.AddTransient<MainPage>();
            services.AddTransient<ShellPage>();
            services.AddTransient<ShellViewModel>();
            
            services.AddHostedService<ParameterSenderService>(provider => provider.GetService<ParameterSenderService>());
            services.AddHostedService<OscRecvService>(provider => provider.GetService<OscRecvService>());
            services.AddHostedService<NativeFaceTrackingSender>(provider => provider.GetService<NativeFaceTrackingSender>());

            // Configuration
            services.Configure<LocalSettingsOptions>(context.Configuration.GetSection(nameof(LocalSettingsOptions)));
        }).
        Build();
        
        var logBuilder = App.GetService<ILoggerFactory>();
        _logger = logBuilder.CreateLogger("App");
    }

    protected async override void OnLaunched(LaunchActivatedEventArgs args)
    {
        base.OnLaunched(args);

        // Before anything that can start background work: see DispatcherService.UiQueue
        DispatcherService.UiQueue = DispatcherQueue.GetForCurrentThread();

        // Deliberately no SentrySdk.Init - see the logging configuration for why this
        // fork does not report to upstream's Sentry project. Crashes are captured
        // locally by CrashReportService, which knows about this fork's own subsystems.
        Current.UnhandledException += ExceptionHandler;

        // Current.UnhandledException only covers exceptions reaching the UI thread.
        // Background threads and faulted tasks bypass it entirely, and those are exactly
        // where tracking code runs - so hook them too or their crashes go unexplained.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            CrashReporter?.ReportException(e.ExceptionObject as Exception, "AppDomain.UnhandledException");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            e.SetObserved();

            // Aborted socket receives are routine teardown, not crashes: swapping
            // headsets cycles network interfaces and VR runtimes, every pending
            // ReceiveAsync dies with "I/O operation aborted" (error 995), and one
            // evening of headset switching wrote seven scary "crash" reports that
            // all said exactly this. Log and move on; report everything else.
            var benign = e.Exception.Flatten().InnerExceptions.Count > 0
                && e.Exception.Flatten().InnerExceptions.All(ex =>
                    ex is System.Net.Sockets.SocketException
                        {
                            SocketErrorCode: System.Net.Sockets.SocketError.OperationAborted
                                          or System.Net.Sockets.SocketError.Interrupted
                        }
                        or ObjectDisposedException
                        or OperationCanceledException);
            if (benign)
            {
                _logger?.LogDebug("Ignored an abandoned socket task from connection teardown: {message}",
                    e.Exception.InnerException?.Message);
                return;
            }

            // Not fatal: we observe it and keep running, so it must not be recorded as this
            // session's explanation - a later hard crash still needs to be reported.
            CrashReporter?.ReportException(e.Exception, "TaskScheduler.UnobservedTaskException", fatal: false);
        };

        // Kill any other instances of VRCFaceTracking.exe and our module processes.
        // The lite build binds the same OSC ports, so a lingering one silently breaks
        // all OSC traffic - it must die here too.
        Core.Utils.KillAllProcessesOfName("VRCFaceTracking");
        Core.Utils.KillAllProcessesOfName("VRCFaceTracking.Lite");
        Core.Utils.KillAllProcessesOfName("VRCFaceTracking.ModuleProcess");

        await StartCrashWatchdogAsync();

        // Now that logging is live, explain any previous session that died silently
        CrashReporter?.ReportPreviousRunIfCrashed();

        // Must load before ActivationService reaches _libManager.Initialize(), since that's
        // where the per-module start decisions get applied
        await App.GetService<ModuleActivationService>().InitializeAsync();

        // Companion app launch commands for the Sources page buttons, then bring up
        // anything marked "launch with VRCFT". The Dream Air stack is gated on
        // SteamVR's active headset actually being a Pimax; while the headset is
        // still unknown the pass defers and the hot-swap watcher retries later.
        // Survive SteamVR restarts: drain its event queue while connected (a Quit
        // event means disconnect cleanly instead of being force-killed) and reconnect
        // once vrserver is back, so the headset identity below keeps resolving.
        GetService<OpenVRService>().StartConnectionWatch();

        CompanionAppService.HmdResolver = () =>
        {
            try
            {
                return GetService<OpenVRService>().GetHmdIdentity();
            }
            catch (Exception)
            {
                return null;
            }
        };
        // Steam Link is told apart from Virtual Desktop by the driver behind the headset;
        // the identity above can read the same for both.
        TrackingSourceDetector.HmdDriverResolver = () =>
        {
            try
            {
                return GetService<OpenVRService>().GetHmdDriver();
            }
            catch (Exception)
            {
                return null;
            }
        };
        var companions = App.GetService<CompanionAppService>();
        await companions.InitializeAsync();
        companions.LaunchConfiguredAtStartup();

        // Re-initialize modules automatically when the live tracking sources
        // change (headset swap) instead of waiting for a manual restart
        App.GetService<ModuleHotSwapService>().Start();

        // 518 OSC Fallback Standard client: receives VRChat's stream via OSC Router 518
        // when VRChat's own discovery can no longer see us (dead after long sessions)
        await App.GetService<OscRouterClient>().InitializeAsync();

        // Tracking Compatibility gates its transforms on which module actually
        // owns the eye slot (e.g. no double openness-coupling on a real Quest
        // Pro). Same static-wiring pattern as the curve profiles below.
        TrackingCompatibility.EyeOwnerResolver = () =>
        {
            // In test mode the simulated eye tracker is the eye owner, dialect and all
            if (TestMode.OwnsEyeSlot)
            {
                return TestMode.SimulatedEyeModuleName;
            }

            try
            {
                return GetService<ILibManager>().LoadedModulesMetadata
                    .FirstOrDefault(m => m.UsingEye)?.Name;
            }
            catch (Exception)
            {
                return null;
            }
        };

        // Let curve profiles follow whichever source is actually streaming. Mutations are
        // built by reflection with no constructor args, so this is wired statically.
        //
        // ScanCached, never Scan: this resolver is invoked from inside MutateData on the
        // 100Hz tracking thread. A blocking Scan() here made the tracking thread pay for
        // the full probe sweep (~430ms measured) every time the cache expired - the
        // "avatar freezes for half a second every few seconds" bug. ScanCached returns
        // instantly and refreshes in the background.
        CurveCalibration.SourceNameResolver = () =>
        {
            try
            {
                return GetService<TrackingSourceDetector>()
                    .ScanCached()
                    .FirstOrDefault(s => s.Strong)?.Name;
            }
            catch (Exception)
            {
                return null;
            }
        };

        // Give the pipeline performance watch a logger so stall warnings (with their
        // stage breakdown) land in latest.log instead of vanishing.
        PipelineWatch.Logger = GetService<ILoggerFactory>().CreateLogger("PipelineWatch");
        TestMode.Logger = GetService<ILoggerFactory>().CreateLogger("TestMode");

        // Same for the window: every UI-thread freeze (a page switch that hangs) is logged
        // with its length and its cause - busy, GC, or starved of CPU at low priority.
        UiWatch.Start(GetService<ILoggerFactory>().CreateLogger("UiWatch"), GetService<INavigationService>());

        // Before the shell exists, so the banner can report how an update the previous
        // session started went
        var updates = App.GetService<UpdateService>();
        try
        {
            await updates.InitializeAsync();
        }
        catch (Exception e)
        {
            _logger?.LogWarning("Update settings could not be loaded: {message}", e.Message);
        }

        await App.GetService<IActivationService>().ActivateAsync(args);
        await Host.StartAsync();

        // Once per start, after startup has settled; never installs by itself
        _ = updates.StartupCheckAsync();
    }

    /// <summary>
    /// Before a reset: the copy that asked for it is finishing its clean shutdown, so give it a
    /// few seconds, then stop whatever is left of ours (a watchdog first, so it can't relaunch
    /// the app it watched). Nothing may hold a file in the data folder while it moves.
    /// </summary>
    private static void StopEverythingElseForReset()
    {
        static bool OthersRunning() =>
            Process.GetProcessesByName("VRCFaceTracking").Any(p => p.Id != Environment.ProcessId);

        try
        {
            for (var waited = 0; waited < 8000 && OthersRunning(); waited += 200)
            {
                Thread.Sleep(200);
            }
        }
        catch (Exception)
        {
        }

        foreach (var name in new[] { "VRCFaceTracking.Watchdog", "VRCFaceTracking", "VRCFaceTracking.Lite", "VRCFaceTracking.ModuleProcess" })
        {
            try
            {
                Core.Utils.KillAllProcessesOfName(name);
            }
            catch (Exception)
            {
                // A survivor shows up as "left in place" in the reset's result
            }
        }
    }

    /// <summary>
    /// Initializes the auto-restart service, records a relaunch if the watchdog brought us
    /// back after a crash, and spawns a fresh watchdog for this instance (if enabled).
    /// Any watchdog attached to an instance we just killed notices us running and exits
    /// on its own, so it's safe to always spawn a fresh one for ourselves.
    /// </summary>
    private async Task StartCrashWatchdogAsync()
    {
        try
        {
            var autoRestart = App.GetService<AutoRestartService>();
            await autoRestart.InitializeAsync();

            // If we were just relaunched by a watchdog, it passed us the consecutive restart count
            var restartCount = 0;
            var cmdArgs = Environment.GetCommandLineArgs();
            for (var i = 0; i < cmdArgs.Length - 1; i++)
            {
                if (cmdArgs[i] == "--restarted-count" && int.TryParse(cmdArgs[i + 1], out var parsed))
                {
                    restartCount = parsed;
                    break;
                }
            }

            if (restartCount > 0)
            {
                _logger?.LogInformation("VRCFaceTracking was automatically relaunched after a crash (restart {count}).", restartCount);
                autoRestart.RecordAppRelaunch(restartCount);
            }

            if (autoRestart.Enabled)
            {
                autoRestart.StartWatchdog(restartCount);
            }
            else
            {
                _logger?.LogInformation("Auto-restart is disabled in settings; crash watchdog not started.");
            }
        }
        catch (Exception e)
        {
            _logger?.LogWarning("Failed to start crash watchdog: {message}. Auto-relaunch is disabled.", e.Message);
        }
    }
    
    [SecurityCritical]
    internal void ExceptionHandler(object sender, UnhandledExceptionEventArgs e)
    {
        // We need to hold the reference, because the Exception property is cleared when accessed.
        var exception = e.Exception;

        // Write our own report first: Sentry needs the network and the user needs a file
        // on disk they can actually read and send on.
        CrashReporter?.ReportException(exception, "Application.UnhandledException");

        if (exception != null)
        {
            // Tells Sentry this was an Unhandled Exception
            exception.Data[Mechanism.HandledKey] = false;
            exception.Data[Mechanism.MechanismKey] = "Application.UnhandledException";
            SentrySdk.CaptureException(exception);
            // Make sure the event is flushed to disk or to Sentry
            SentrySdk.FlushAsync(TimeSpan.FromSeconds(3)).Wait();
            
            _logger?.LogError(exception, "Unhandled exception");
            _logger?.LogCritical("Stacktrace: {0}", exception.StackTrace);
            _logger?.LogCritical("Inner exception: {0}", exception.InnerException);
            _logger?.LogCritical("Message: {0}", exception.Message);
        }
    }

    public static TEnum GetEnum<TEnum>(string text) where TEnum : struct
    {
        if (!typeof(TEnum).GetTypeInfo().IsEnum)
        {
            throw new InvalidOperationException("Generic parameter 'TEnum' must be an enum.");
        }
        return (TEnum)Enum.Parse(typeof(TEnum), text);
    }
}
