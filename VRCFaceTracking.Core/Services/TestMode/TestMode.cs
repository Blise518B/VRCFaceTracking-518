using System.Diagnostics;
using Microsoft.Extensions.Logging;
using VRCFaceTracking.Core.Library;
using VRCFaceTracking.Core.Params.Data;
using static VRCFaceTracking.Core.Params.Expressions.UnifiedExpressions;

namespace VRCFaceTracking.Core.Services;

/// <summary>
/// What the Test mode page asks for. Immutable: the page swaps a new one in whole, the send
/// loop reads whichever is current.
/// </summary>
public sealed record TestModeInput
{
    public TestFacePreset Preset { get; init; } = TestFacePresets.Neutral;

    /// <summary>How strongly the fixed face shows, 0..1. The sticks are not scaled.</summary>
    public float Strength { get; init; } = 1f;

    /// <summary>Eye stick, -1..1 each, + = the avatar's right / up.</summary>
    public float EyeX { get; init; }
    public float EyeY { get; init; }

    /// <summary>Mouth stick: up = smile, down = frown, left/right = mouth to that side.</summary>
    public float MouthX { get; init; }
    public float MouthY { get; init; }

    /// <summary>Pupil dilation, 0..1 (only trackers that measure the pupil pass it on).</summary>
    public float Pupil { get; init; } = 0.5f;

    /// <summary>Blink every few seconds by itself.</summary>
    public bool AutoBlink { get; init; }
}

/// <summary>
/// Test mode: simulated trackers drive the avatar instead of the real ones, for testing an
/// avatar on desktop. Each slot (eyes, face) is simulated as a chosen tracker
/// (<see cref="SimulatedTrackers"/>) or left to the real module (<see cref="SimEyeTracker.Real"/>).
///
/// How it joins the pipeline: <see cref="Tick"/> runs on the send loop right before the
/// mutations (UnifiedTracking.UpdateData) and writes the simulated slots into the shared
/// tracking data; UnifiedLibManager.ApplyTrackingFrame drops real module frames for those
/// slots. So everything after that - mutations, curves, Tracking Compatibility, the legacy
/// parameters and native face tracking - sees a simulated tracker exactly like a real one.
///
/// It always starts off, and stopping puts the slots back to what they held before, so a
/// slot no module drives doesn't keep a test face.
///
/// <see cref="Start"/>, <see cref="Stop"/> and the tracker setters are for the UI thread
/// (<see cref="Changed"/> is raised on the caller's thread); <see cref="Tick"/> is the send
/// loop's alone.
/// </summary>
public static class TestMode
{
    private static volatile bool _active;
    private static volatile SimEyeTracker _eye = SimEyeTracker.QuestPro;
    private static volatile SimFaceTracker _face = SimFaceTracker.QuestPro;
    private static volatile TestModeInput _input = new();
    private static long _frames;
    private static volatile bool _drovenEye, _drovenFace;

    /// <summary>Test mode switched on or off, or a slot's tracker changed.</summary>
    public static event Action? Changed;

    /// <summary>Set by the app so starting and stopping land in latest.log.</summary>
    public static ILogger? Logger { get; set; }

    public static bool Active => _active;

    public static SimEyeTracker EyeTracker
    {
        get => _eye;
        set
        {
            if (_eye == value)
            {
                return;
            }
            _eye = value;
            if (_active)
            {
                Logger?.LogInformation("Test mode: eyes now {eyes}", SimulatedTrackers.Info(value).Title);
            }
            Changed?.Invoke();
        }
    }

    public static SimFaceTracker FaceTracker
    {
        get => _face;
        set
        {
            if (_face == value)
            {
                return;
            }
            _face = value;
            if (_active)
            {
                Logger?.LogInformation("Test mode: face now {face}", SimulatedTrackers.Info(value).Title);
            }
            Changed?.Invoke();
        }
    }

    /// <summary>The face and sticks; swapped whole by the page.</summary>
    public static TestModeInput Input
    {
        get => _input;
        set => _input = value ?? new TestModeInput();
    }

    /// <summary>Test mode writes the eye slot: real eye module frames are dropped.</summary>
    public static bool OwnsEyeSlot => _active && _eye != SimEyeTracker.Real;

    /// <summary>Test mode writes the expression slot: real face module frames are dropped.</summary>
    public static bool OwnsFaceSlot => _active && _face != SimFaceTracker.Real;

    /// <summary>
    /// The module name the simulated eye tracker stands in for, while test mode owns the eye
    /// slot (null otherwise, and for "no tracker"): Tracking Compatibility's dialect detection.
    /// </summary>
    public static string? SimulatedEyeModuleName
    {
        get
        {
            if (!OwnsEyeSlot)
            {
                return null;
            }
            var name = SimulatedTrackers.Info(_eye).ModuleName;
            return name.Length == 0 ? null : name;
        }
    }

    /// <summary>
    /// The avatar's EyeTrackingActive switch (eyes) or ExpressionTrackingActive and
    /// LipTrackingActive (face): its value, and whether to send it at all. A real module's
    /// status decides it as upstream does, except while test mode owns the slot: then it is
    /// on, or off for "no tracker", even when no module runs at all. Once test mode has
    /// driven a slot it keeps being sent, so a desk with no module gets the "off" after
    /// Stop instead of keeping test mode's last "on".
    /// </summary>
    public static (bool Value, bool Send) TrackingActive(bool eyes, ModuleState module)
    {
        if (eyes ? OwnsEyeSlot : OwnsFaceSlot)
        {
            if (eyes)
            {
                _drovenEye = true;
            }
            else
            {
                _drovenFace = true;
            }
            return (eyes ? _eye != SimEyeTracker.None : _face != SimFaceTracker.None, true);
        }
        return (module == ModuleState.Active,
            module != ModuleState.Uninitialized || (eyes ? _drovenEye : _drovenFace));
    }

    /// <summary>Simulated frames written since the app started.</summary>
    public static long FramesWritten => Interlocked.Read(ref _frames);

    public static void Start()
    {
        if (_active)
        {
            return;
        }
        _active = true;
        Logger?.LogInformation("Test mode ON: eyes {eyes}, face {face}. Real modules no longer drive the simulated slots.",
            SimulatedTrackers.Info(_eye).Title, SimulatedTrackers.Info(_face).Title);
        Changed?.Invoke();
    }

    public static void Stop()
    {
        if (!_active)
        {
            return;
        }
        _active = false;
        Logger?.LogInformation("Test mode OFF: the real modules drive the avatar again.");
        Changed?.Invoke();
    }

    /// <summary>The face <paramref name="input"/> asks for, before any tracker sees it.</summary>
    public static void BuildFace(TestModeInput input, TestFace face)
    {
        face.Reset();
        input.Preset.Build(face);

        var strength = Math.Clamp(input.Strength, 0f, 1f);
        if (strength < 1f)
        {
            for (var i = 0; i < face.Shapes.Length; i++)
            {
                face.Shapes[i] *= strength;
            }
            face.OpenLeft = 1f - (1f - face.OpenLeft) * strength;
            face.OpenRight = 1f - (1f - face.OpenRight) * strength;
        }

        // Mouth stick, on top of the fixed face. A smile is more than the corners: the
        // cheeks come up with it on a real face, which is what a Quest Pro sees.
        var smile = Math.Clamp(input.MouthY, 0f, 1f);
        var frown = Math.Clamp(-input.MouthY, 0f, 1f);
        var left = Math.Clamp(-input.MouthX, 0f, 1f);
        var right = Math.Clamp(input.MouthX, 0f, 1f);
        face.Raise(smile, MouthCornerPullLeft, MouthCornerPullRight);
        face.Raise(smile * 0.6f, MouthCornerSlantLeft, MouthCornerSlantRight);
        face.Raise(smile * 0.35f, CheekSquintLeft, CheekSquintRight);
        face.Raise(frown, MouthFrownLeft, MouthFrownRight);
        face.Raise(left, MouthUpperLeft, MouthLowerLeft);
        face.Raise(right, MouthUpperRight, MouthLowerRight);

        // Eye stick
        face.YawDeg = Math.Clamp(input.EyeX, -1f, 1f) * TestFace.MaxGazeDegrees;
        face.PitchDeg = Math.Clamp(input.EyeY, -1f, 1f) * TestFace.MaxGazeDegrees;
        face.Pupil = Math.Clamp(input.Pupil, 0f, 1f);
    }

    // ------------------------------------------------------------------ send loop only

    private static readonly TestFace Target = new(), Current = new(), Output = new();
    private static bool _ownedEye, _ownedFace, _eased;
    private static long _lastTick;

    // What the slots held when test mode took them, put back when it lets go
    private static UnifiedSingleEyeData _savedLeft, _savedRight;
    private static float _savedMinDilation, _savedMaxDilation;
    private static readonly float[] SavedEyeShapes = new float[SimulatedTrackers.EyeSlotLast - SimulatedTrackers.EyeSlotFirst + 1];
    private static readonly float[] SavedFaceShapes = new float[(int)Max + 1];

    // Auto blink
    private static readonly Random BlinkRandom = new();
    private static long _blinkStart, _nextBlink;

    /// <summary>
    /// One send-loop tick: writes the simulated slots into <paramref name="data"/>. Called by
    /// UnifiedTracking.UpdateData right before the mutations, on the send loop only.
    /// </summary>
    public static void Tick(UnifiedTrackingData data)
    {
        var active = _active;
        var eyeTracker = _eye;
        var faceTracker = _face;
        var ownsEye = active && eyeTracker != SimEyeTracker.Real;
        var ownsFace = active && faceTracker != SimFaceTracker.Real;

        if (ownsEye != _ownedEye)
        {
            if (ownsEye)
            {
                SaveEyeSlot(data);
            }
            else
            {
                RestoreEyeSlot(data);
            }
            _ownedEye = ownsEye;
        }

        if (ownsFace != _ownedFace)
        {
            if (ownsFace)
            {
                SaveFaceSlot(data);
            }
            else
            {
                RestoreFaceSlot(data);
            }
            _ownedFace = ownsFace;
        }

        if (!ownsEye && !ownsFace)
        {
            _eased = false;
            _lastTick = 0;
            return;
        }

        var now = Stopwatch.GetTimestamp();
        var dt = _lastTick == 0 ? 0f : (float)((now - _lastTick) / (double)Stopwatch.Frequency);
        _lastTick = now;
        if (dt > 0.1f)
        {
            dt = 0.1f;
        }

        var input = _input;
        BuildFace(input, Target);
        if (_eased)
        {
            Current.EaseToward(Target, dt);
        }
        else
        {
            Current.CopyFrom(Target);
            _eased = true;
        }

        Output.CopyFrom(Current);
        var closure = BlinkClosure(input.AutoBlink, now);
        if (closure > 0f)
        {
            Output.OpenLeft *= 1f - closure;
            Output.OpenRight *= 1f - closure;
        }

        if (ownsEye)
        {
            SimulatedTrackers.ResetEyeSlot(data);
            SimulatedTrackers.WriteEyes(eyeTracker, Output, data);
        }
        if (ownsFace)
        {
            SimulatedTrackers.ResetFaceSlot(data);
            SimulatedTrackers.WriteFace(faceTracker, Output, data);
        }

        // A simulated tracker is live even while the face holds still, so native face
        // tracking must not treat a fixed face as a stalled tracker (NativeFrameGate).
        TrackingFreshness.MarkFresh();
        Interlocked.Increment(ref _frames);
    }

    /// <summary>How far an auto blink has closed the lids right now, 0..1.</summary>
    private static float BlinkClosure(bool autoBlink, long now)
    {
        if (!autoBlink)
        {
            _nextBlink = 0;
            return 0f;
        }

        var f = Stopwatch.Frequency;
        if (_nextBlink == 0)
        {
            _nextBlink = now + (long)(f * 1.5);
        }
        if (now >= _nextBlink)
        {
            _blinkStart = now;
            _nextBlink = now + (long)(f * (2.5 + BlinkRandom.NextDouble() * 3.5));
        }

        // 70 ms down, 40 ms shut, 120 ms up
        var t = (now - _blinkStart) / (double)f;
        if (_blinkStart == 0 || t < 0 || t >= 0.23)
        {
            return 0f;
        }
        return t < 0.07 ? (float)(t / 0.07)
            : t < 0.11 ? 1f
            : (float)(1 - (t - 0.11) / 0.12);
    }

    private static void SaveEyeSlot(UnifiedTrackingData data)
    {
        _savedLeft = data.Eye.Left;
        _savedRight = data.Eye.Right;
        _savedMinDilation = data.Eye._minDilation;
        _savedMaxDilation = data.Eye._maxDilation;
        for (var i = 0; i < SavedEyeShapes.Length; i++)
        {
            SavedEyeShapes[i] = data.Shapes[SimulatedTrackers.EyeSlotFirst + i].Weight;
        }
    }

    private static void RestoreEyeSlot(UnifiedTrackingData data)
    {
        data.Eye.Left = _savedLeft;
        data.Eye.Right = _savedRight;
        data.Eye._minDilation = _savedMinDilation;
        data.Eye._maxDilation = _savedMaxDilation;
        for (var i = 0; i < SavedEyeShapes.Length; i++)
        {
            data.Shapes[SimulatedTrackers.EyeSlotFirst + i].Weight = SavedEyeShapes[i];
        }
    }

    private static void SaveFaceSlot(UnifiedTrackingData data)
    {
        for (var i = SimulatedTrackers.FaceSlotFirst; i < data.Shapes.Length && i < SavedFaceShapes.Length; i++)
        {
            SavedFaceShapes[i] = data.Shapes[i].Weight;
        }
    }

    private static void RestoreFaceSlot(UnifiedTrackingData data)
    {
        for (var i = SimulatedTrackers.FaceSlotFirst; i < data.Shapes.Length && i < SavedFaceShapes.Length; i++)
        {
            data.Shapes[i].Weight = SavedFaceShapes[i];
        }
    }
}
