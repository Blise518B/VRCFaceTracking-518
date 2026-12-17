using Microsoft.UI.Xaml.Controls;
using VRCFaceTracking.ViewModels;

namespace VRCFaceTracking.Views;

/// <summary>Test mode: simulated trackers, fixed faces and two sticks, for desktop avatar tests.</summary>
public sealed partial class TestModePage : Page
{
    public TestModeViewModel ViewModel { get; }

    public TestModePage()
    {
        ViewModel = App.GetService<TestModeViewModel>();
        InitializeComponent();

        EyeStick.ValueChanged += (_, _) => ViewModel.SetEyeStick(EyeStick.X, EyeStick.Y);
        MouthStick.ValueChanged += (_, _) => ViewModel.SetMouthStick(MouthStick.X, MouthStick.Y);

        Loaded += (_, _) =>
        {
            // A held stick keeps steering while you are on other pages; show it where it is
            var (eyeX, eyeY) = ViewModel.EyeStick;
            var (mouthX, mouthY) = ViewModel.MouthStick;
            EyeStick.MoveKnob(eyeX, eyeY);
            MouthStick.MoveKnob(mouthX, mouthY);
            ViewModel.Start();
        };
        Unloaded += (_, _) => ViewModel.Stop();
    }

    public string StrengthHeader(double strength) => $"Strength  {strength:0} %";

    public string PupilHeader(double pupil) => $"Pupil size  {pupil:0} %";
}
