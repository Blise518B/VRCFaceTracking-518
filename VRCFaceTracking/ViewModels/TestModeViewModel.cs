using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using VRCFaceTracking.Contracts.Services;
using VRCFaceTracking.Core.Contracts.Services;
using VRCFaceTracking.Core.Params.Data;
using VRCFaceTracking.Core.Params.Expressions;
using VRCFaceTracking.Core.Services;

namespace VRCFaceTracking.ViewModels;

/// <summary>One tracker chip of the Test mode page (eye row or face row).</summary>
public partial class TrackerChoice : ObservableObject
{
    private readonly TestModeViewModel _owner;

    public TrackerChoice(TestModeViewModel owner, bool isEye, int value, SimTrackerInfo info)
    {
        _owner = owner;
        IsEye = isEye;
        Value = value;
        Title = info.Title;
        Summary = info.Summary;
    }

    public bool IsEye { get; }
    public int Value { get; }
    public string Title { get; }
    public string Summary { get; }

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private Brush? _background;
    [ObservableProperty] private Brush? _edge;
    [ObservableProperty] private Brush? _foreground;
    [ObservableProperty] private Visibility _checkVisibility = Visibility.Collapsed;

    public void Pick() => _owner.Pick(this);
}

/// <summary>One fixed-face button.</summary>
public partial class FaceButton : ObservableObject
{
    private readonly TestModeViewModel _owner;

    public FaceButton(TestModeViewModel owner, TestFacePreset preset)
    {
        _owner = owner;
        Preset = preset;
    }

    public TestFacePreset Preset { get; }
    public string Glyph => Preset.Glyph;
    public string Name => Preset.Name;
    public string Detail => Preset.Detail;

    [ObservableProperty] private Brush? _background;
    [ObservableProperty] private Brush? _edge;
    [ObservableProperty] private Brush? _foreground;

    public void Apply() => _owner.ApplyFace(this);
}

/// <summary>
/// One row of the comparison table: a signal, and what each tracker sends for it with the
/// face as set. "-" = that tracker doesn't send it at all.
/// </summary>
public partial class CompareRow : ObservableObject
{
    public CompareRow(string label, bool isEye, Func<UnifiedTrackingData, float> get, string format = "0.00")
    {
        Label = label;
        IsEye = isEye;
        Get = get;
        Format = format;
    }

    public string Label { get; }
    public bool IsEye { get; }
    public Func<UnifiedTrackingData, float> Get { get; }
    public string Format { get; }
    public Brush? LabelBrush { get; set; }

    [ObservableProperty] private string _v0 = "";
    [ObservableProperty] private string _v1 = "";
    [ObservableProperty] private string _v2 = "";
    [ObservableProperty] private string _v3 = "";
    [ObservableProperty] private Brush? _b0;
    [ObservableProperty] private Brush? _b1;
    [ObservableProperty] private Brush? _b2;
    [ObservableProperty] private Brush? _b3;
}

/// <summary>
/// The Test mode page: simulated trackers (TestMode in Core) drive the avatar for desktop
/// testing. Fixed faces, an eye stick and a mouth stick, and which tracker each slot
/// simulates, with what that tracker does differently and a table of what every tracker
/// would send for the face as set.
/// </summary>
public partial class TestModeViewModel : ObservableObject
{
    private const string EyeSettingKey = "TestModeEyeTracker";
    private const string FaceSettingKey = "TestModeFaceTracker";

    private static readonly SimEyeTracker[] EyeOrder =
        { SimEyeTracker.QuestPro, SimEyeTracker.ViveProEye, SimEyeTracker.DreamAir, SimEyeTracker.Babble, SimEyeTracker.None, SimEyeTracker.Real };

    private static readonly SimFaceTracker[] FaceOrder =
        { SimFaceTracker.QuestPro, SimFaceTracker.ViveFacialTracker, SimFaceTracker.Babble, SimFaceTracker.None, SimFaceTracker.Real };

    // Comparison table columns, left to right
    private static readonly SimEyeTracker[] EyeColumns =
        { SimEyeTracker.QuestPro, SimEyeTracker.ViveProEye, SimEyeTracker.DreamAir, SimEyeTracker.Babble };

    private static readonly SimFaceTracker?[] FaceColumns =
        { SimFaceTracker.QuestPro, SimFaceTracker.ViveFacialTracker, null, SimFaceTracker.Babble };

    private readonly ILocalSettingsService _settings;
    private readonly DispatcherQueue? _dispatcher;
    private DispatcherQueueTimer? _refresh;
    private DispatcherQueueTimer? _cycle;

    private readonly TestFace _compareFace = new();
    private readonly UnifiedTrackingData[] _compareEyes = EyeColumns.Select(_ => new UnifiedTrackingData()).ToArray();
    private readonly UnifiedTrackingData[] _compareFaces = FaceColumns.Select(_ => new UnifiedTrackingData()).ToArray();
    private bool _compareDirty = true;

    private FaceButton? _face;
    private double _eyeX, _eyeY, _mouthX, _mouthY;

    /// <summary>The sticks as last set, for a page that comes back to put its knobs there.</summary>
    public (double X, double Y) EyeStick => (_eyeX, _eyeY);
    public (double X, double Y) MouthStick => (_mouthX, _mouthY);

    public ObservableCollection<TrackerChoice> EyeChoices { get; } = new();
    public ObservableCollection<TrackerChoice> FaceChoices { get; } = new();
    public ObservableCollection<FaceButton> Faces { get; } = new();
    public ObservableCollection<string> EyeNotes { get; } = new();
    public ObservableCollection<string> FaceNotes { get; } = new();
    public ObservableCollection<CompareRow> EyeRows { get; } = new();
    public ObservableCollection<CompareRow> FaceRows { get; } = new();

    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private string _statusTitle = "";
    [ObservableProperty] private string _statusDetail = "";
    [ObservableProperty] private string _startStopText = "";
    [ObservableProperty] private bool _canToggle = true;
    [ObservableProperty] private Brush? _statusBackground;
    [ObservableProperty] private Brush? _statusEdge;
    [ObservableProperty] private Brush? _statusForeground;

    [ObservableProperty] private double _strength = 100;
    [ObservableProperty] private double _pupil = 50;
    [ObservableProperty] private bool _autoBlink;
    [ObservableProperty] private bool _cycleFaces;
    [ObservableProperty] private bool _holdEyes;
    [ObservableProperty] private bool _holdMouth;

    [ObservableProperty] private string _eyeReadout = "";
    [ObservableProperty] private string _mouthReadout = "";
    [ObservableProperty] private bool _eyeStickEnabled = true;
    [ObservableProperty] private bool _mouthStickEnabled = true;
    [ObservableProperty] private string _eyeStickHint = "";
    [ObservableProperty] private string _mouthStickHint = "";
    [ObservableProperty] private string _eyeTitle = "";
    [ObservableProperty] private string _faceTitle = "";

    public TestModeViewModel()
    {
        _settings = App.GetService<ILocalSettingsService>();
        _dispatcher = DispatcherQueue.GetForCurrentThread();

        foreach (var tracker in EyeOrder)
        {
            EyeChoices.Add(new TrackerChoice(this, isEye: true, (int)tracker, SimulatedTrackers.Info(tracker)));
        }
        foreach (var tracker in FaceOrder)
        {
            FaceChoices.Add(new TrackerChoice(this, isEye: false, (int)tracker, SimulatedTrackers.Info(tracker)));
        }
        foreach (var preset in TestFacePresets.All)
        {
            Faces.Add(new FaceButton(this, preset));
        }
        _face = Faces[0];

        BuildCompareRows();

        TestMode.Changed += OnTestModeChanged;
        _ = LoadAsync();
        RefreshAll();
    }

    // ------------------------------------------------------------------ page lifetime

    /// <summary>The comparison table only refreshes while the page is on screen.</summary>
    public void Start()
    {
        if (_dispatcher is null || _refresh is not null)
        {
            return;
        }

        _refresh = _dispatcher.CreateTimer();
        _refresh.Interval = TimeSpan.FromMilliseconds(200);
        _refresh.Tick += (_, _) => RefreshCompare();
        _refresh.Start();
        _compareDirty = true;
        RefreshCompare();
    }

    public void Stop()
    {
        _refresh?.Stop();
        _refresh = null;
    }

    // ------------------------------------------------------------------ actions

    public void ToggleActive()
    {
        if (TestMode.Active)
        {
            TestMode.Stop();
        }
        else if (TestMode.EyeTracker != SimEyeTracker.Real || TestMode.FaceTracker != SimFaceTracker.Real)
        {
            PushInput();
            TestMode.Start();
        }
    }

    public void Pick(TrackerChoice choice)
    {
        if (choice.IsEye)
        {
            TestMode.EyeTracker = (SimEyeTracker)choice.Value;
            _ = _settings.SaveSettingAsync(EyeSettingKey, ((SimEyeTracker)choice.Value).ToString());
        }
        else
        {
            TestMode.FaceTracker = (SimFaceTracker)choice.Value;
            _ = _settings.SaveSettingAsync(FaceSettingKey, ((SimFaceTracker)choice.Value).ToString());
        }
        RefreshAll();
    }

    public void ApplyFace(FaceButton face)
    {
        _face = face;
        PushInput();
        RefreshFaces();
    }

    public void SetEyeStick(double x, double y)
    {
        _eyeX = x;
        _eyeY = y;
        PushInput();
        RefreshReadouts();
    }

    public void SetMouthStick(double x, double y)
    {
        _mouthX = x;
        _mouthY = y;
        PushInput();
        RefreshReadouts();
    }

    public void OpenTrackingDebug() =>
        App.GetService<INavigationService>().NavigateTo(typeof(TrackingDebugViewModel).FullName!);

    partial void OnStrengthChanged(double value) => PushInput();
    partial void OnPupilChanged(double value) => PushInput();
    partial void OnAutoBlinkChanged(bool value) => PushInput();

    partial void OnCycleFacesChanged(bool value)
    {
        if (!value)
        {
            _cycle?.Stop();
            return;
        }

        if (_dispatcher is null)
        {
            return;
        }

        // Runs whether or not the page is on screen: cycling while you watch Tracking
        // Debug or VRChat is the point
        if (_cycle is null)
        {
            _cycle = _dispatcher.CreateTimer();
            _cycle.Interval = TimeSpan.FromSeconds(2.5);
            _cycle.Tick += (_, _) =>
            {
                var next = _face is null ? 0 : (Faces.IndexOf(_face) + 1) % Faces.Count;
                ApplyFace(Faces[next]);
            };
        }
        _cycle.Start();
    }

    // ------------------------------------------------------------------ state

    private async Task LoadAsync()
    {
        try
        {
            var eye = await _settings.ReadSettingAsync<string>(EyeSettingKey, nameof(SimEyeTracker.QuestPro));
            var face = await _settings.ReadSettingAsync<string>(FaceSettingKey, nameof(SimFaceTracker.QuestPro));
            if (Enum.TryParse<SimEyeTracker>(eye, out var eyeTracker))
            {
                TestMode.EyeTracker = eyeTracker;
            }
            if (Enum.TryParse<SimFaceTracker>(face, out var faceTracker))
            {
                TestMode.FaceTracker = faceTracker;
            }
        }
        catch (Exception)
        {
            // A missing or odd setting keeps the default Quest Pro
        }
        RefreshAll();
    }

    private void PushInput()
    {
        TestMode.Input = new TestModeInput
        {
            Preset = _face?.Preset ?? TestFacePresets.Neutral,
            Strength = (float)(Strength / 100.0),
            EyeX = (float)_eyeX,
            EyeY = (float)_eyeY,
            MouthX = (float)_mouthX,
            MouthY = (float)_mouthY,
            Pupil = (float)(Pupil / 100.0),
            AutoBlink = AutoBlink,
        };
        _compareDirty = true;
    }

    private void OnTestModeChanged()
    {
        if (_dispatcher is not null && !_dispatcher.HasThreadAccess)
        {
            _dispatcher.TryEnqueue(RefreshAll);
            return;
        }
        RefreshAll();
    }

    private void RefreshAll()
    {
        RefreshStatus();
        RefreshChoices();
        RefreshFaces();
        RefreshReadouts();
        _compareDirty = true;
        RefreshCompare();
    }

    private void RefreshStatus()
    {
        var eye = SimulatedTrackers.Info(TestMode.EyeTracker);
        var face = SimulatedTrackers.Info(TestMode.FaceTracker);
        var eyeSimulated = TestMode.EyeTracker != SimEyeTracker.Real;
        var faceSimulated = TestMode.FaceTracker != SimFaceTracker.Real;

        IsActive = TestMode.Active;
        var canStart = eyeSimulated || faceSimulated;
        CanToggle = IsActive || canStart;
        EyeTitle = eye.Title;
        FaceTitle = face.Title;

        var eyePhrase = TestMode.EyeTracker switch
        {
            SimEyeTracker.QuestPro => "Quest Pro eyes",
            SimEyeTracker.ViveProEye => "Vive Pro Eye eyes",
            SimEyeTracker.DreamAir => "Dream Air eyes",
            SimEyeTracker.Babble => "Babble eyes",
            _ => "still eyes",
        };
        var facePhrase = TestMode.FaceTracker switch
        {
            SimFaceTracker.QuestPro => "a Quest Pro face",
            SimFaceTracker.ViveFacialTracker => "a Vive Facial Tracker face",
            SimFaceTracker.Babble => "a Babble face",
            _ => "a face at rest",
        };
        var what = (eyeSimulated, faceSimulated) switch
        {
            (true, true) => $"{eyePhrase} and {facePhrase}",
            (true, false) => $"{eyePhrase} (the face stays with your own face tracker)",
            (false, true) => $"{facePhrase} (the eyes stay with your own eye tracker)",
            _ => "nothing",
        };

        if (IsActive)
        {
            StatusTitle = "Test mode is ON";
            StatusDetail = $"VRChat gets simulated {what}. Your real trackers don't move what is simulated until you stop.";
            StartStopText = "Stop test mode";
            StatusBackground = Res("Cat518CyanTint");
            StatusEdge = Res("Cat518Cyan");
            StatusForeground = Res("Cat518Cyan");
        }
        else
        {
            StatusTitle = "Test mode is off";
            StatusDetail = canStart
                ? $"Your trackers drive the avatar. Start to send simulated {what} instead."
                : "Both slots are set to your own trackers, so there is nothing to simulate. Pick a tracker below.";
            StartStopText = "Start test mode";
            StatusBackground = Res("Neon518CardBrush");
            StatusEdge = Res("Neon518EdgeBrush");
            StatusForeground = Res("TextFillColorPrimaryBrush");
        }

        EyeStickEnabled = TestMode.EyeTracker is not (SimEyeTracker.Real or SimEyeTracker.None);
        MouthStickEnabled = TestMode.FaceTracker is not (SimFaceTracker.Real or SimFaceTracker.None);
        EyeStickHint = EyeStickEnabled ? $"Drives the {eye.Title} gaze." : $"{eye.Title}: no simulated gaze to move.";
        MouthStickHint = MouthStickEnabled ? $"Drives the {face.Title} mouth." : $"{face.Title}: no simulated mouth to move.";

        Replace(EyeNotes, eye.Notes);
        Replace(FaceNotes, face.Notes);
    }

    private void RefreshChoices()
    {
        foreach (var choice in EyeChoices)
        {
            Style(choice, choice.Value == (int)TestMode.EyeTracker, "Cyan");
        }
        foreach (var choice in FaceChoices)
        {
            Style(choice, choice.Value == (int)TestMode.FaceTracker, "Purple");
        }
    }

    private static void Style(TrackerChoice choice, bool selected, string hue)
    {
        choice.IsSelected = selected;
        choice.Background = selected ? Res($"Cat518{hue}Tint") : Res("Neon518CardBrush");
        choice.Edge = selected ? Res($"Cat518{hue}") : Res($"Cat518{hue}Edge");
        choice.Foreground = selected ? Res($"Cat518{hue}") : Res("TextFillColorPrimaryBrush");
        choice.CheckVisibility = selected ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshFaces()
    {
        foreach (var face in Faces)
        {
            var selected = ReferenceEquals(face, _face);
            face.Background = selected ? Res("Cat518GreenTint") : Res("Neon518CardBrush");
            face.Edge = selected ? Res("Cat518Green") : Res("Cat518GreenEdge");
            face.Foreground = selected ? Res("Cat518Green") : Res("TextFillColorPrimaryBrush");
        }
    }

    private void RefreshReadouts()
    {
        var yaw = _eyeX * TestFace.MaxGazeDegrees;
        var pitch = _eyeY * TestFace.MaxGazeDegrees;
        EyeReadout = Math.Abs(yaw) < 0.5 && Math.Abs(pitch) < 0.5
            ? "looking straight ahead"
            : $"looking {Math.Abs(yaw):0}° {(yaw >= 0 ? "right" : "left")}, {Math.Abs(pitch):0}° {(pitch >= 0 ? "up" : "down")}";

        var parts = new List<string>();
        if (_mouthY > 0)
        {
            parts.Add($"smile {_mouthY:0.00}");
        }
        else if (_mouthY < 0)
        {
            parts.Add($"frown {-_mouthY:0.00}");
        }
        if (_mouthX < 0)
        {
            parts.Add($"mouth left {-_mouthX:0.00}");
        }
        else if (_mouthX > 0)
        {
            parts.Add($"mouth right {_mouthX:0.00}");
        }
        MouthReadout = parts.Count == 0 ? "mouth at rest" : string.Join(" · ", parts);
    }

    // ------------------------------------------------------------------ comparison table

    private void BuildCompareRows()
    {
        var eyeHue = Res("Cat518Cyan");
        var faceHue = Res("Cat518Purple");

        void Eye(string label, Func<UnifiedTrackingData, float> get, string format = "0.00") =>
            EyeRows.Add(new CompareRow(label, true, get, format) { LabelBrush = eyeHue });
        void EyeShape(string label, UnifiedExpressions shape) => Eye(label, d => d.Shapes[(int)shape].Weight);
        void Face(string label, UnifiedExpressions shape) =>
            FaceRows.Add(new CompareRow(label, false, d => d.Shapes[(int)shape].Weight) { LabelBrush = faceHue });

        Eye("Openness left", d => d.Eye.Left.Openness);
        Eye("Openness right", d => d.Eye.Right.Openness);
        Eye("Gaze x", d => d.Eye.Left.Gaze.x, "+0.00;-0.00;0.00");
        Eye("Gaze y", d => d.Eye.Left.Gaze.y, "+0.00;-0.00;0.00");
        Eye("Pupil (mm)", d => d.Eye.Left.PupilDiameter_MM, "0.0");
        EyeShape("Eye squint left", UnifiedExpressions.EyeSquintLeft);
        EyeShape("Eye wide left", UnifiedExpressions.EyeWideLeft);
        EyeShape("Brow inner up left", UnifiedExpressions.BrowInnerUpLeft);
        EyeShape("Brow outer up left", UnifiedExpressions.BrowOuterUpLeft);
        EyeShape("Brow down left", UnifiedExpressions.BrowLowererLeft);
        EyeShape("Brow pinch left", UnifiedExpressions.BrowPinchLeft);

        Face("Smile left (corner pull)", UnifiedExpressions.MouthCornerPullLeft);
        Face("Corner slant left", UnifiedExpressions.MouthCornerSlantLeft);
        Face("Cheek squint left", UnifiedExpressions.CheekSquintLeft);
        Face("Dimple left", UnifiedExpressions.MouthDimpleLeft);
        Face("Frown left", UnifiedExpressions.MouthFrownLeft);
        Face("Stretch left", UnifiedExpressions.MouthStretchLeft);
        Face("Mouth left (upper lip)", UnifiedExpressions.MouthUpperLeft);
        Face("Mouth right (upper lip)", UnifiedExpressions.MouthUpperRight);
        Face("Jaw open", UnifiedExpressions.JawOpen);
        Face("Mouth closed", UnifiedExpressions.MouthClosed);
        Face("Upper lip up left", UnifiedExpressions.MouthUpperUpLeft);
        Face("Funnel upper left", UnifiedExpressions.LipFunnelUpperLeft);
        Face("Funnel lower left", UnifiedExpressions.LipFunnelLowerLeft);
        Face("Pucker upper left", UnifiedExpressions.LipPuckerUpperLeft);
        Face("Press left", UnifiedExpressions.MouthPressLeft);
        Face("Nose sneer left", UnifiedExpressions.NoseSneerLeft);
        Face("Cheek puff left", UnifiedExpressions.CheekPuffLeft);
        Face("Tongue out", UnifiedExpressions.TongueOut);
        Face("Tongue roll", UnifiedExpressions.TongueRoll);
    }

    private void RefreshCompare()
    {
        if (!_compareDirty)
        {
            return;
        }
        _compareDirty = false;

        TestMode.BuildFace(TestMode.Input, _compareFace);
        for (var i = 0; i < EyeColumns.Length; i++)
        {
            SimulatedTrackers.FillNaN(_compareEyes[i]);
            SimulatedTrackers.WriteEyes(EyeColumns[i], _compareFace, _compareEyes[i]);
        }
        for (var i = 0; i < FaceColumns.Length; i++)
        {
            SimulatedTrackers.FillNaN(_compareFaces[i]);
            if (FaceColumns[i] is { } tracker)
            {
                SimulatedTrackers.WriteFace(tracker, _compareFace, _compareFaces[i]);
            }
        }

        var highlight = Res("Cat518CyanTint");
        var eyeColumn = Array.IndexOf(EyeColumns, TestMode.EyeTracker);
        foreach (var row in EyeRows)
        {
            Fill(row, _compareEyes, eyeColumn, highlight);
        }

        var faceHighlight = Res("Cat518PurpleTint");
        var faceColumn = Array.IndexOf(FaceColumns, (SimFaceTracker?)TestMode.FaceTracker);
        foreach (var row in FaceRows)
        {
            Fill(row, _compareFaces, faceColumn, faceHighlight);
        }
    }

    private static void Fill(CompareRow row, UnifiedTrackingData[] columns, int selected, Brush? highlight)
    {
        string Text(int i)
        {
            var v = row.Get(columns[i]);
            return float.IsNaN(v) ? "-" : v.ToString(row.Format);
        }

        row.V0 = Text(0);
        row.V1 = Text(1);
        row.V2 = Text(2);
        row.V3 = Text(3);
        row.B0 = selected == 0 ? highlight : null;
        row.B1 = selected == 1 ? highlight : null;
        row.B2 = selected == 2 ? highlight : null;
        row.B3 = selected == 3 ? highlight : null;
    }

    // ------------------------------------------------------------------ helpers

    private static void Replace(ObservableCollection<string> target, IEnumerable<string> items)
    {
        var list = items.ToList();
        if (target.SequenceEqual(list))
        {
            return;
        }
        target.Clear();
        foreach (var item in list)
        {
            target.Add(item);
        }
    }

    private static Brush? Res(string key) =>
        Application.Current.Resources.TryGetValue(key, out var value) ? value as Brush : null;
}
