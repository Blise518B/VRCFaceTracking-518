using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using VRCFaceTracking.Core.Services;

namespace VRCFaceTracking.Views;

/// <summary>
/// The question before Settings, "Reset to default" (FORK-NOTES, "Reset to default and
/// starter modules"): says exactly what goes back to default and which modules come back,
/// and that everything is backed up first. Cancel is the default button.
/// </summary>
public static class ResetToDefaultDialog
{
    /// <summary>True when the person chose "Reset and restart".</summary>
    public static async Task<bool> ConfirmAsync(XamlRoot root)
    {
        var notReinstalled = new List<string>();
        var modules = ResetToDefault.ModulesAfterReset(notReinstalled);

        var body = new StackPanel { Spacing = 10, Width = 520 };
        body.Children.Add(Line("Back to how a fresh install starts. Use it when the app is in a state you can't get out of."));
        body.Children.Add(Point("Settings",
            "Every setting goes back to its default: sources and launch buttons, OSC ports, calibration, curves and mutations."));
        body.Children.Add(Point("Modules",
            $"Removed, then installed again fresh from the Module Registry: {ResetToDefault.Names(modules)}." +
            (notReinstalled.Count > 0
                ? $" Added from a file, so not installed again: {string.Join(", ", notReinstalled)}."
                : string.Empty)));
        body.Children.Add(Point("Backup",
            $"Everything is moved to {ResetToDefault.BackupRoot} first, so nothing is lost. The last {ResetToDefault.BackupsKept} resets are kept."));
        body.Children.Add(Line("VRCFaceTracking restarts, and face tracking stops for a few seconds."));

        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = "Reset to default?",
            Content = body,
            PrimaryButtonText = "Reset and restart",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        dialog.Resources["ContentDialogMaxWidth"] = 600.0;

        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    /// <summary>When the request or the restart couldn't happen.</summary>
    public static async Task ShowFailedAsync(XamlRoot root, bool requested)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = "Couldn't restart",
            Content = Line(requested
                ? "The reset is saved but VRCFaceTracking couldn't start again by itself. Close it and start it again to finish the reset."
                : $"The reset request couldn't be written to {ResetToDefault.DataDirectory}. Nothing was changed."),
            CloseButtonText = "OK",
            DefaultButton = ContentDialogButton.Close,
        };
        await dialog.ShowAsync();
    }

    private static TextBlock Line(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.WrapWholeWords,
    };

    private static UIElement Point(string title, string text)
    {
        var panel = new StackPanel { Spacing = 2 };
        panel.Children.Add(new TextBlock
        {
            Text = title,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("Cat518Red"),
        });
        panel.Children.Add(new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.WrapWholeWords,
            Foreground = Brush("Neon518TextDimColor"),
        });

        return new Border
        {
            Child = panel,
            Padding = new Thickness(12, 8, 12, 8),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            BorderBrush = Brush("Cat518RedEdge"),
            Background = Brush("Cat518RedTint"),
        };
    }

    private static Brush? Brush(string key) =>
        Application.Current.Resources.TryGetValue(key, out var value)
            ? value switch
            {
                Brush brush => brush,
                Windows.UI.Color color => new SolidColorBrush(color),
                _ => null,
            }
            : null;
}
