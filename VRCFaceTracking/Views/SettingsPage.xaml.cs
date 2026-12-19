using System.ComponentModel;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;

using VRCFaceTracking.ViewModels;
using Windows.System;
using Microsoft.UI.Xaml.Media.Imaging;
using VRCFaceTracking.Core;
using VRCFaceTracking.Core.Contracts;
using VRCFaceTracking.Core.Contracts.Services;
using VRCFaceTracking.Core.Params.Data;
using VRCFaceTracking.Core.Services;
using VRCFaceTracking.Core.Services.Updates;
using VRCFaceTracking.Helpers;
using VrcftImage = VRCFaceTracking.Core.Types.Image;

namespace VRCFaceTracking.Views;

public sealed partial class SettingsPage : Page, INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public bool HasNoRestartEvents => ViewModel.AutoRestart.RecentEvents.Count == 0;

    private void ResetRestartStats_OnClick(object sender, RoutedEventArgs e) => ViewModel.AutoRestart.ResetStats();

    private bool _launchModeReady;

    /// <summary>
    /// SteamVR launches one binary (the lite exe), which hands over to the full app when this
    /// is set to Full. Writing the preference is all that's needed - no manifest changes.
    /// </summary>
    private void LaunchModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_launchModeReady)
        {
            return;
        }

        LaunchMode.Write(LaunchModeCombo.SelectedIndex == 1 ? AppLaunchMode.Lite : AppLaunchMode.Full);
    }

    /// <summary>Same live hand-off the navigation pane's Lite Console entry performs.</summary>
    private async void SwitchToLite_OnClick(object sender, RoutedEventArgs e)
    {
        if (!ModeSwitcher.LiteAvailable)
        {
            SwitchToLiteButton.Content = "Lite exe not found";
            return;
        }

        SwitchToLiteButton.IsEnabled = false;
        SwitchToLiteButton.Content = "Switching...";
        await ModeSwitcher.SwitchToLiteAsync();
    }

    /// <summary>Settings, "Reset to default": asks first, then restarts into the reset.</summary>
    private async void ResetToDefault_OnClick(object sender, RoutedEventArgs e)
    {
        if (!await ResetToDefaultDialog.ConfirmAsync(XamlRoot))
        {
            return;
        }

        ResetToDefaultButton.IsEnabled = false;
        ResetToDefaultButton.Content = "Restarting...";
        if (!await ResetRestarter.ResetAndRestartAsync())
        {
            ResetToDefaultButton.Content = "Reset...";
            ResetToDefaultButton.IsEnabled = true;
            await ResetToDefaultDialog.ShowFailedAsync(XamlRoot, ResetToDefault.IsRequested);
        }
    }

    public string LastCrashText =>
        ViewModel.CrashReports.LastCrashSummary ?? "Nothing recorded in this session.";

    public Visibility NoCrashReportsVisibility =>
        ViewModel.HasCrashReports ? Visibility.Collapsed : Visibility.Visible;

    private async void OpenCrashFolder_OnClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(CrashReportService.CrashDirectory);
            await Launcher.LaunchFolderPathAsync(CrashReportService.CrashDirectory);
        }
        catch (Exception)
        {
            // Explorer refusing to open is not worth crashing the settings page over
        }
    }

    /// <summary>
    /// The fork's release number plus the upstream release it is based on - never the
    /// bare assembly version, which is upstream's and would make this build look like
    /// stock VRCFaceTracking in screenshots and bug reports.
    /// </summary>
    public string Version => ForkVersion.Display;

    public SettingsViewModel ViewModel
    {
        get;
    }
    
    public IOscTarget OscTarget
    {
        get;
    }
    
    public RiskySettingsViewModel RiskySettingsViewModel
    {
        get;
    }

    public WriteableBitmap UpperImageSource => _upperImageStream;
    public WriteableBitmap LowerImageSource => _lowerImageStream;

    private WriteableBitmap _upperImageStream, _lowerImageStream;
    private Stream _upperStream, _lowerStream;
    
    public SettingsPage()
    {
        ViewModel = App.GetService<SettingsViewModel>();
        Updates = App.GetService<UpdateService>();
        RiskySettingsViewModel = App.GetService<RiskySettingsViewModel>();
        OscTarget = App.GetService<IOscTarget>();

        // Initialize hardware debug streams for upper and lower face tracking
        InitializeHardwareDebugStream(UnifiedTracking.EyeImageData, ref _upperImageStream, ref _upperStream);
        InitializeHardwareDebugStream(UnifiedTracking.LipImageData, ref _lowerImageStream, ref _lowerStream);

        // Attached only while the page shows, like the tracking handler below. RecentEvents
        // belongs to the singleton AutoRestartService, so the inline += that used to be in
        // the constructor kept every Settings page ever opened alive - tree, bitmaps and all.
        _onRestartEventsChanged = (_, _) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasNoRestartEvents)));
        Loaded += (_, _) =>
        {
            ViewModel.AutoRestart.RecentEvents.CollectionChanged -= _onRestartEventsChanged;
            ViewModel.AutoRestart.RecentEvents.CollectionChanged += _onRestartEventsChanged;
        };
        Unloaded += (_, _) => ViewModel.AutoRestart.RecentEvents.CollectionChanged -= _onRestartEventsChanged;

        Loaded += OnPageLoaded;
        Loaded += (_, _) =>
        {
            if (_revealOnLoad != null)
            {
                Reveal(_revealOnLoad);
                _revealOnLoad = null;
            }
        };

        // Subscribe only while the page is showing, with a stored delegate so the
        // unsubscribe actually matches. The old inline `+=` in the constructor meant
        // every visit to Settings added another permanent 100Hz handler (and kept the
        // dead page instance alive through the static event) for the rest of the session.
        _onUnifiedDataUpdated = _ => DispatcherQueue?.TryEnqueue(OnTrackingDataUpdated);
        Loaded += (_, _) => UnifiedTracking.OnUnifiedDataUpdated += _onUnifiedDataUpdated;
        Unloaded += (_, _) => UnifiedTracking.OnUnifiedDataUpdated -= _onUnifiedDataUpdated;
        InitializeComponent();
    }

    private readonly Action<UnifiedTrackingData> _onUnifiedDataUpdated;
    private readonly System.Collections.Specialized.NotifyCollectionChangedEventHandler _onRestartEventsChanged;

    private void InitializeHardwareDebugStream(VrcftImage image, ref WriteableBitmap bitmap, ref Stream targetStream)
    {
        var imageSize = image.ImageSize;

        if ( imageSize is { x: > 0, y: > 0 } )
        {
            bitmap = new WriteableBitmap(imageSize.x, imageSize.y);
            targetStream = bitmap.PixelBuffer.AsStream();
        }
    }

    private async void OnTrackingDataUpdated()
    {
        // Handle eye tracking

        var upperData = UnifiedTracking.EyeImageData.ImageData;
        if ( upperData != null )
        {
            // Handle device connected
            if ( _upperStream == null )
            {
                InitializeHardwareDebugStream(UnifiedTracking.EyeImageData, ref _upperImageStream, ref _upperStream);
            }
            // Handle device is valid and is providing data
            if ( _upperStream.CanWrite )
            {
                _upperStream.Position = 0;
                await _upperStream.WriteAsync(upperData, 0, upperData.Length);

                _upperImageStream.Invalidate();
            }
        }
        else
        {
            // Handle device getting unplugged / destroyed / disabled
            // Device is connected
            if ( _upperStream != null || _upperImageStream != null )
            {
                await _upperStream.DisposeAsync();
                _upperImageStream = null;
                _upperStream = null;
            }
        }

        // Handle lip tracking

        var lowerData = UnifiedTracking.LipImageData.ImageData;
        if ( lowerData != null )
        {
            // Handle device connected
            if ( _lowerStream == null )
            {
                InitializeHardwareDebugStream(UnifiedTracking.LipImageData, ref _lowerImageStream, ref _lowerStream);
            }
            // Handle device is valid and is providing data
            if ( _lowerStream.CanWrite )
            {
                _lowerStream.Position = 0;
                await _lowerStream.WriteAsync(lowerData, 0, lowerData.Length);

                _lowerImageStream.Invalidate();
            }
        }
        else
        {
            // Handle device getting unplugged / destroyed / disabled
            // Device is connected
            if ( _lowerStream != null || _lowerImageStream != null )
            {
                await _lowerStream.DisposeAsync();
                _lowerImageStream = null;
                _lowerStream = null;
            }
        }

        if ( _lowerStream == null || _upperStream == null )
        {
            HardwareDebugSeparator.Visibility = Visibility.Collapsed;
        }
        else
        {
            HardwareDebugSeparator.Visibility = Visibility.Visible;
        }
    }

    private void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        var currentTheme = ViewModel.ElementTheme;
        switch (currentTheme)
        {
            case ElementTheme.Light:
                themeMode.SelectedIndex = 0; break;
            case ElementTheme.Dark:
                themeMode.SelectedIndex = 1; break;
            case ElementTheme.Default:
                themeMode.SelectedIndex = 2; break;
        }

        // Set before arming the handler, so restoring the saved value isn't treated as an edit
        LaunchModeCombo.SelectedIndex = LaunchMode.Read() == AppLaunchMode.Lite ? 1 : 0;
        _launchModeReady = true;
    }

    // This build's bugs go to this fork, never to upstream: they didn't write the fork's
    // code and have asked not to get its reports.
    private async void bugRequestCard_Click(object sender, RoutedEventArgs e)
    => await Launcher.LaunchUriAsync(new Uri(ReleaseUpdater.IssuesPage));

    private async void privacyPolicyCard_Click(object sender, RoutedEventArgs e)
     => await Launcher.LaunchUriAsync(new Uri($"https://github.com/{ReleaseUpdater.Repository}/blob/master/PRIVACY.md"));

    public UpdateService Updates
    {
        get;
    }

    /// <summary>Where this copy lives and whether it can replace itself, for the Updates card.</summary>
    public string UpdateInstallText => Updates.CanSelfUpdate
        ? $"v{Updates.CurrentVersion} in {ReleaseUpdater.InstallDirectory}. Updates install into this folder by themselves."
        : $"v{Updates.CurrentVersion} in {ReleaseUpdater.InstallDirectory}. {Updates.SelfUpdateBlocker}";

    private async void UpdateNow_OnClick(object sender, RoutedEventArgs e) => await UpdateInstaller.UpdateNowAsync();

    private async void CheckForUpdates_OnClick(object sender, RoutedEventArgs e) => await Updates.CheckAsync(userInitiated: true);

    private async void ReleasesCard_OnClick(object sender, RoutedEventArgs e)
        => await Launcher.LaunchUriAsync(new Uri(Updates.ReleasesPage));

    private async void WhatsNewCard_OnClick(object sender, RoutedEventArgs e)
        => await WhatsNewDialog.ShowAllAsync(XamlRoot);

    private string? _revealOnLoad;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        // "Take me there" from What's new; done once the page has loaded
        _revealOnLoad = e.Parameter as string is WhatsNew.TargetUpdates or WhatsNew.TargetResetToDefault
            ? (string)e.Parameter
            : null;
    }

    /// <summary>
    /// Scrolls to a What's new target's card (the Updates card, opened, or Reset to default)
    /// and lights it up for a moment.
    /// </summary>
    public void Reveal(string target)
    {
        FrameworkElement card = target == WhatsNew.TargetResetToDefault ? ResetToDefaultCard : UpdatesExpander;
        if (card == UpdatesExpander)
        {
            UpdatesExpander.IsExpanded = true;
        }

        // Low priority: after the expand has been laid out, so the scroll lands on the real size
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            card.StartBringIntoView(new BringIntoViewOptions
            {
                VerticalAlignmentRatio = 0.1,
                AnimationDesired = true,
            });

            var pulse = new DoubleAnimation
            {
                From = 1,
                To = 0.35,
                Duration = TimeSpan.FromMilliseconds(280),
                AutoReverse = true,
                RepeatBehavior = new RepeatBehavior(2),
            };
            Storyboard.SetTarget(pulse, card);
            Storyboard.SetTargetProperty(pulse, "Opacity");
            var storyboard = new Storyboard();
            storyboard.Children.Add(pulse);
            storyboard.Begin();
        });
    }

    private void themeMode_SelectionChanged(object sender, RoutedEventArgs e)
    {
        var selectedTheme = ((ComboBoxItem)themeMode.SelectedItem)?.Tag?.ToString();

        if (selectedTheme != null)
        {
            var themeEnum = App.GetEnum<ElementTheme>(selectedTheme);
            if (themeEnum == ElementTheme.Default)
            {
                themeEnum = Application.Current.RequestedTheme == ApplicationTheme.Dark ? ElementTheme.Dark : ElementTheme.Light;
            }

            ViewModel.SwitchThemeCommand.Execute(themeEnum);
        }
    }

    private void AcceptToggle_OnToggled(object sender, RoutedEventArgs e)
    {
        RiskySettingsViewModel.Enabled = dangerAcceptToggle.IsOn;
        if (RiskySettingsViewModel.Enabled)
        {
            // Enable cards
            allParamsRelevant.IsEnabled = true;
            resetAvatarConfig.IsEnabled = true;
            forceReInit.IsEnabled = true;

            // Enable toggles/buttons
            allParamsRelevantToggle.IsEnabled = true;
            resetVRCAvatarConf.IsEnabled = true;
            forceReInitButton.IsEnabled = true;
        }
        else
        {
            // Disable cards
            allParamsRelevant.IsEnabled = false;
            resetAvatarConfig.IsEnabled = false;
            forceReInit.IsEnabled = false;

            // Disable toggles/buttons and set them to off
            allParamsRelevantToggle.IsEnabled = false;
            allParamsRelevantToggle.IsOn = false;
            resetVRCAvatarConf.IsEnabled = false;
            forceReInitButton.IsEnabled = false;
        }
    }

    private void forceReInitButton_OnClick(object sender, RoutedEventArgs e) => RiskySettingsViewModel.ForceReInit();

    private void resetVRCAvatarConf_OnClick(object sender, RoutedEventArgs e) => RiskySettingsViewModel.ResetAvatarOscManifests();
}
