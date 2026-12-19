using System.Reflection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using VRCFaceTracking.Activation;
using VRCFaceTracking.Contracts.Services;
using VRCFaceTracking.Core;
using VRCFaceTracking.Core.Contracts.Services;
using VRCFaceTracking.Core.Models;
using VRCFaceTracking.Core.OSC;
using VRCFaceTracking.Core.Services;
using VRCFaceTracking.Views;

namespace VRCFaceTracking.Services;

public class ActivationService : IActivationService
{
    private readonly ActivationHandler<LaunchActivatedEventArgs> _defaultHandler;
    private readonly IEnumerable<IActivationHandler> _activationHandlers;
    private readonly IThemeSelectorService _themeSelectorService;
    private readonly OscQueryService _parameterOutputService;
    private readonly IMainService _mainService;
    private readonly IModuleDataService _moduleDataService;
    private readonly ModuleInstaller _moduleInstaller;
    private readonly ILibManager _libManager;
    private readonly ILogger<ActivationService> _logger;
    private readonly OpenVRService _openVrService;
    private UIElement? _shell;

    public ActivationService(
        ActivationHandler<LaunchActivatedEventArgs> defaultHandler, 
        IEnumerable<IActivationHandler> activationHandlers, 
        IThemeSelectorService themeSelectorService, 
        OscQueryService parameterOutputService,
        IMainService mainService, 
        IModuleDataService moduleDataService, 
        ModuleInstaller moduleInstaller, 
        ILibManager libManager,
        ILogger<ActivationService> logger,
        OpenVRService openVrService)
    {
        _defaultHandler = defaultHandler;
        _activationHandlers = activationHandlers;
        _themeSelectorService = themeSelectorService;
        _parameterOutputService = parameterOutputService;
        _mainService = mainService;
        _moduleDataService = moduleDataService;
        _moduleInstaller = moduleInstaller;
        _libManager = libManager;
        _logger = logger;
        _openVrService = openVrService;
    }

    public async Task ActivateAsync(object activationArgs)
    {
        // Execute tasks before activation.
        await InitializeAsync();

        // Set the MainWindow Content.
        if (App.MainWindow.Content == null)
        {
            _shell = App.GetService<ShellPage>();
            App.MainWindow.Content = _shell ?? new Frame();
        }

        // Handle activation via ActivationHandlers.
        await HandleActivationAsync(activationArgs);

        // Activate the MainWindow.
        App.MainWindow.Activate();

        // Execute tasks after activation.
        await StartupAsync();
    }

    private async Task HandleActivationAsync(object activationArgs)
    {
        var activationHandler = _activationHandlers.FirstOrDefault(h => h.CanHandle(activationArgs));

        if (activationHandler != null)
        {
            await activationHandler.HandleAsync(activationArgs);
        }

        if (_defaultHandler.CanHandle(activationArgs))
        {
            await _defaultHandler.HandleAsync(activationArgs);
        }
    }

    private async Task InitializeAsync()
    {
        await _themeSelectorService.InitializeAsync().ConfigureAwait(false);

        await Task.CompletedTask;
    }

    private async Task StartupAsync()
    {
        await _themeSelectorService.SetRequestedThemeAsync();
        
        // Fork version, not the assembly version: the first line of a shared log must
        // make it obvious which build produced everything below it.
        _logger.LogInformation("VRCFaceTracking {version} initializing...", ForkVersion.Display);
        
        _logger.LogInformation("Initializing OSC...");
        await _parameterOutputService.InitializeAsync().ConfigureAwait(false);

        _logger.LogInformation("Initializing main service...");
        await _mainService.InitializeAsync().ConfigureAwait(false);
        
        _logger.LogInformation("Initializing OpenVR...");
        if (!_openVrService.Initialize())
        {
            _logger.LogWarning("Failed to initialize OpenVR during ActivationService startup. Skipping.");
        }

        // Before we initialize, we need to delete pending restart modules and check for updates for all our installed modules
        _logger.LogDebug("Checking for deletion requests for installed modules...");
        var needsDeleting = _moduleDataService.GetInstalledModules().Concat(_moduleDataService.GetLegacyModules())
            .Where(m => m.InstallationState == InstallState.AwaitingRestart);
        foreach (var deleteModule in needsDeleting)
        {
            _moduleInstaller.UninstallModule(deleteModule);
        }

        // 518 fork: install what is queued (after a reset to default, or the starter modules on
        // a brand-new install), before the update check and before any module starts
        await SetUpModulesAsync();

        _logger.LogInformation("Checking for updates for installed modules...");
        var localModules = _moduleDataService.GetInstalledModules().Where(m => m.ModuleId != Guid.Empty);
        var remoteModules = await _moduleDataService.GetRemoteModules();
        var outdatedModules = remoteModules.Where(rm => localModules.Any(lm =>
        {
            if (rm.ModuleId != lm.ModuleId || lm.IsLocal) 
                return false;
            
            try
            {
                var remoteVersion = new Version(rm.Version);
                var localVersion = new Version(lm.Version);

                return remoteVersion.CompareTo(localVersion) > 0;
            }
            catch
            {
                // Fall back to just string matching
                return string.CompareOrdinal(rm.Version, lm.Version) > 0;
            }
        }));
        foreach (var outdatedModule in outdatedModules)
        {
            _logger.LogInformation($"Updating {outdatedModule.ModuleName} from {localModules.First(rm => rm.ModuleId == outdatedModule.ModuleId).Version} to {outdatedModule.Version}");
            await _moduleInstaller.InstallRemoteModule(outdatedModule);
        }
        
        _logger.LogInformation("Initializing modules...");
        App.MainWindow.DispatcherQueue.TryEnqueue(() => _libManager.Initialize());

        await Task.CompletedTask;
    }

    /// <summary>
    /// The modules in pending-modules.json (FORK-NOTES, "Reset to default and starter
    /// modules"). A brand-new install queues the starter modules here first: no settings file
    /// when the app started, and no module installed. Never throws: a setup that fails leaves
    /// the queue for the next start and the app starts as it would have.
    /// </summary>
    private async Task SetUpModulesAsync()
    {
        try
        {
            var hadSettings = App.GetService<ILocalSettingsService>() is not LocalSettingsService local || local.HadSettingsFile;
            var anyInstalled = _moduleDataService.GetInstalledModules().Any(m => m.InstallationState != InstallState.AwaitingRestart)
                               || _moduleDataService.GetLegacyModules().Any();
            if (ResetToDefault.QueueStarterModulesIfNew(hadSettings, anyInstalled))
            {
                _logger.LogInformation("First start of a new install: queued the starter modules ({modules})",
                    ResetToDefault.Names(ResetToDefault.StarterModules));
            }

            await ModuleSetup.RunAsync(
                async () => (IEnumerable<TrackingModuleMetadata>)await _moduleDataService.GetRemoteModules(),
                id => _moduleDataService.GetInstalledModules().Any(m =>
                    m.ModuleId == id && m.InstallationState != InstallState.AwaitingRestart && File.Exists(m.AssemblyLoadPath)),
                async module =>
                {
                    var path = await _moduleInstaller.InstallRemoteModule(module);
                    if (path == null)
                    {
                        return false;
                    }

                    // As a click on Install does: the registry counts it
                    // (only a count, so a failure is no reason for a crash report)
                    _ = _moduleDataService.IncrementDownloadsAsync(module).ContinueWith(
                        t => _logger.LogDebug("Download count for {Module} not sent: {Error}", module.ModuleName, t.Exception?.GetBaseException().Message),
                        TaskContinuationOptions.OnlyOnFaulted);
                    return true;
                },
                _logger);
        }
        catch (Exception e)
        {
            _logger.LogWarning("Module setup failed: {message}", e.Message);
        }
    }
}
