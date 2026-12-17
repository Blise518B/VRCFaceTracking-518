// Offline check: the Test mode page's simulated trackers and how test mode sits in the pipeline.
//
//   dotnet run --project tools/test-mode-check
//
// Part 1 runs every fixed face through every simulated tracker and checks what each one sends
// against its real module's mapping. Part 2 checks every output stays finite and in range over
// every face and stick extreme. Part 3 drives module frames through
// UnifiedLibManager.ApplyTrackingFrame and TestMode.Tick on the app's own tracking data: owned
// slots ignore module frames, the head still follows, stopping puts the real values back.
// Part 4 checks calibration doesn't learn from a test face, dialect detection, and that
// UnifiedTracking.UpdateData runs the hook. Exit code 0 when every check passes.

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using VRCFaceTracking;
using VRCFaceTracking.Core.Library;
using VRCFaceTracking.Core.Params.Data;
using VRCFaceTracking.Core.Params.Data.Mutation;
using VRCFaceTracking.Core.Params.Expressions;
using VRCFaceTracking.Core.Sandboxing;
using VRCFaceTracking.Core.Sandboxing.IPC;
using VRCFaceTracking.Core.Services;
using static VRCFaceTracking.Core.Params.Expressions.UnifiedExpressions;

var checks = new Checks();

DeviceChecks.Run(checks);
RangeChecks.Run(checks);
PipelineChecks.Run(checks);
OtherChecks.Run(checks);

Console.WriteLine();
Console.WriteLine(checks.Failed == 0
    ? $"ALL {checks.Passed} CHECKS PASSED"
    : $"{checks.Failed} OF {checks.Passed + checks.Failed} CHECKS FAILED");
return checks.Failed == 0 ? 0 : 1;

sealed class Checks
{
    public int Passed, Failed;

    public void That(bool ok, string what)
    {
        if (ok)
        {
            Passed++;
        }
        else
        {
            Failed++;
        }

        Console.WriteLine($"  [{(ok ? "PASS" : "FAIL")}] {what}");
    }

    public void Near(float actual, float expected, string what, float tolerance = 0.001f) =>
        That(Math.Abs(actual - expected) <= tolerance, $"{what}: {actual:0.###} (want {expected:0.###})");

    /// <summary>A value the tracker doesn't send: still the NaN <see cref="SimulatedTrackers.FillNaN"/> left.</summary>
    public void NotSent(float actual, string what) =>
        That(float.IsNaN(actual), $"{what}: {(float.IsNaN(actual) ? "not sent" : actual.ToString("0.###"))} (want not sent)");
}

/// <summary>What one simulated tracker sends for one face, as the page's table builds it.</summary>
static class Sim
{
    public static TestFacePreset Preset(string key) => TestFacePresets.All.First(p => p.Key == key);

    public static TestFace Face(string key, float strength = 1f) => Face(new TestModeInput { Preset = Preset(key), Strength = strength });

    public static TestFace Face(TestModeInput input)
    {
        var face = new TestFace();
        TestMode.BuildFace(input, face);
        return face;
    }

    public static UnifiedTrackingData Eyes(SimEyeTracker tracker, TestFace face)
    {
        var o = new UnifiedTrackingData();
        SimulatedTrackers.FillNaN(o);
        SimulatedTrackers.WriteEyes(tracker, face, o);
        return o;
    }

    public static UnifiedTrackingData Mouth(SimFaceTracker tracker, TestFace face)
    {
        var o = new UnifiedTrackingData();
        SimulatedTrackers.FillNaN(o);
        SimulatedTrackers.WriteFace(tracker, face, o);
        return o;
    }

    public static float W(this UnifiedTrackingData o, UnifiedExpressions e) => o.Shapes[(int)e].Weight;
}

/// <summary>Part 1: each tracker against its real module's mapping.</summary>
static class DeviceChecks
{
    public static void Run(Checks c)
    {
        Console.WriteLine("Part 1: each simulated tracker against its module");

        Console.WriteLine(" Quest Pro (Virtual Desktop TrackingModule)");
        var smile = Sim.Face("smile");
        var qp = Sim.Eyes(SimEyeTracker.QuestPro, smile);
        // 1 - (closed 0.15 + cheek raiser 0.4 * lid tightener 0.2)
        c.Near(qp.Eye.Left.Openness, 0.77f, "Smile: openness takes the lid tightener times the cheek raiser off");
        c.Near(qp.Eye.Left.PupilDiameter_MM, 5f, "pupil is the module's constant 5 mm");
        c.That(qp.Eye._minDilation == 0f && qp.Eye._maxDilation == 10f, "dilation range 0..10, so the pupil reads 0.5");
        var qpf = Sim.Mouth(SimFaceTracker.QuestPro, smile);
        c.Near(qpf.W(MouthCornerSlantLeft), qpf.W(MouthCornerPullLeft), "corner slant is the corner puller");
        c.Near(qpf.W(MouthCornerPullLeft), 0.7f, "corner puller is the stronger of pull and slant");
        var disgust = Sim.Mouth(SimFaceTracker.QuestPro, Sim.Face("disgust"));
        // raiser = upper up 0.6 + half the 0.9 nose wrinkle = 1, minus the wrinkle = 0.1
        c.Near(disgust.W(MouthUpperUpLeft), 0.1f, "Disgust: upper lip up has the nose wrinkle taken off it");
        c.Near(disgust.W(MouthUpperDeepenLeft), disgust.W(MouthUpperUpLeft), "upper deepen is upper up");
        c.Near(disgust.W(NoseSneerLeft), 0.9f, "nose sneer is the wrinkler");
        var tongue = Sim.Mouth(SimFaceTracker.QuestPro, Sim.Face("tongue"));
        c.Near(tongue.W(TongueOut), 1f, "Tongue out: tongue out tracked");
        c.NotSent(tongue.W(TongueDown), "tongue down (the face API has none)");
        var gaze = Sim.Eyes(SimEyeTracker.QuestPro, Sim.Face(new TestModeInput { EyeX = 1f }));
        c.Near(gaze.Eye.Left.Gaze.x, MathF.PI / 4f, "eye stick right: gaze in radians (45 deg = 0.785)");

        Console.WriteLine(" Vive Pro Eye (SRanipal eye)");
        var surprised = Sim.Face("surprised");
        var vive = Sim.Eyes(SimEyeTracker.ViveProEye, surprised);
        c.Near(vive.W(BrowInnerUpLeft), 0.9f, "Surprised: brows up are eye wide, not the brows themselves");
        c.Near(vive.W(BrowOuterUpLeft), 0.9f, "outer brow too");
        var angry = Sim.Eyes(SimEyeTracker.ViveProEye, Sim.Face("angry"));
        // Eye squeeze is "shut tight": the squint 0.5 at openness 0.75 leaves 0.5 * 0.25
        c.Near(angry.W(BrowLowererLeft), 0.125f, "Angry: brows down are eye squeeze (0.125 with open eyes), not the 0.9 brow");
        c.Near(angry.W(BrowPinchLeft), 0.125f, "brow pinch too");
        c.Near(angry.W(EyeSquintLeft), 0.125f, "squint is the same eye squeeze");
        c.Near(angry.Eye.Left.Openness, 0.75f, "openness passes straight through");
        var shutTight = Sim.Eyes(SimEyeTracker.ViveProEye, new TestFace { OpenLeft = 0f, OpenRight = 0f }.Set(1f, EyeSquintLeft, EyeSquintRight));
        c.Near(shutTight.W(EyeSquintLeft), 1f, "eyes squeezed shut: full eye squeeze");
        var viveGaze = Sim.Eyes(SimEyeTracker.ViveProEye, Sim.Face(new TestModeInput { EyeX = 1f }));
        c.Near(viveGaze.Eye.Left.Gaze.x, MathF.Sqrt(0.5f), "eye stick right: a normalised direction (0.707 at 45 deg)");
        var pupilLow = Sim.Eyes(SimEyeTracker.ViveProEye, Sim.Face(new TestModeInput { Pupil = 0f }));
        var pupilHigh = Sim.Eyes(SimEyeTracker.ViveProEye, Sim.Face(new TestModeInput { Pupil = 1f }));
        c.That(pupilLow.Eye.Left.PupilDiameter_MM == 2f && pupilHigh.Eye.Left.PupilDiameter_MM == 7f, "live pupil 2..7 mm");

        Console.WriteLine(" Vive Facial Tracker (SRanipal lip)");
        var sad = Sim.Mouth(SimFaceTracker.ViveFacialTracker, Sim.Face("sad"));
        c.Near(sad.W(MouthStretchLeft), 0.8f, "Sad: stretch left is emulated from the RIGHT sad shape");
        c.Near(sad.W(MouthStretchRight), 0.8f, "stretch right too");
        var viveSmile = Sim.Mouth(SimFaceTracker.ViveFacialTracker, smile);
        c.Near(viveSmile.W(MouthDimpleLeft), 0.7f, "Smile: dimple is emulated from the smile");
        c.Near(viveSmile.W(CheekSquintLeft), 0.7f, "cheek squint is emulated from the smile");
        var ooh = Sim.Face("ooh");
        var funnels = new TestFace().Set(0.6f, LipFunnelUpperLeft, LipFunnelUpperRight).Set(0.2f, LipFunnelLowerLeft, LipFunnelLowerRight);
        var viveFunnel = Sim.Mouth(SimFaceTracker.ViveFacialTracker, funnels);
        c.Near(viveFunnel.W(LipFunnelLowerLeft), 0.6f, "upper funnel 0.6, lower 0.2: all four funnels from the upper overturn");
        var puff = Sim.Mouth(SimFaceTracker.ViveFacialTracker, Sim.Face("puff"));
        // Jaw 0 behind closed 0.2: no ape shape
        c.Near(puff.W(MouthClosed), 0f, "Cheek puff: no jaw open, so no ape shape");
        c.NotSent(puff.W(MouthPressLeft), "mouth press (SRanipal has none)");

        Console.WriteLine(" Dream Air (DreamAir518 EyeMixer, Tobii + SRanibro + Babble)");
        var da = Sim.Eyes(SimEyeTracker.DreamAir, surprised);
        c.Near(da.W(BrowInnerUpLeft), da.W(BrowOuterUpLeft), "Surprised: one brow value, inner = outer");
        c.Near(da.W(BrowInnerUpLeft), 1f, "brows up 1");
        var suspicious = Sim.Eyes(SimEyeTracker.DreamAir, Sim.Face("squint"));
        c.Near(suspicious.W(BrowLowererLeft), 0.6f, "Suspicious: left brow down 0.6");
        c.Near(suspicious.W(BrowInnerUpLeft), 0f, "... and so not up at all");
        c.Near(suspicious.W(BrowOuterUpRight), 0.2f, "right brow: the outer raise averaged with the inner (0.4 / 2)");
        var lids = new TestFace { OpenLeft = 0.1f, OpenRight = 0.6f };
        var daLids = Sim.Eyes(SimEyeTracker.DreamAir, lids);
        c.That(Math.Abs(daLids.Eye.Left.Openness - 0.1f) < 1e-6f && Math.Abs(daLids.Eye.Right.Openness - 0.6f) < 1e-6f,
            "lids straight from SRanibro: 0.1 stays 0.1 (the blink gate is for camera lids only)");
        var daGaze = Sim.Eyes(SimEyeTracker.DreamAir, Sim.Face(new TestModeInput { EyeX = 1f }));
        c.Near(daGaze.Eye.Left.Gaze.x, 1f, "eye stick right: tan(45 deg) = 1");

        Console.WriteLine(" Babble (Baballonia BabbleVRC)");
        var babbleOoh = Sim.Mouth(SimFaceTracker.Babble, ooh);
        c.That(new[] { LipFunnelUpperLeft, LipFunnelUpperRight, LipFunnelLowerLeft, LipFunnelLowerRight }
                .All(e => Math.Abs(babbleOoh.W(e) - 0.7f) < 0.001f), "Ooh: one funnel value in all four quarters (0.7)");
        c.Near(babbleOoh.W(LipPuckerLowerRight), 0.25f, "pucker 0.25 in all four");
        var babbleGrin = Sim.Mouth(SimFaceTracker.Babble, Sim.Face("grin"));
        c.NotSent(babbleGrin.W(MouthCornerSlantLeft), "corner slant");
        c.NotSent(babbleGrin.W(MouthUpperDeepenLeft), "upper deepen");
        c.NotSent(babbleGrin.W(CheekSquintLeft), "cheek squint");
        var babbleTongue = Sim.Mouth(SimFaceTracker.Babble, Sim.Face("tongue"));
        c.Near(babbleTongue.W(TongueDown), 0.2f, "Tongue out: the full tongue set (down 0.2)");
        var babbleEyes = Sim.Eyes(SimEyeTracker.Babble, Sim.Face("angry"));
        c.NotSent(babbleEyes.W(EyeSquintLeft), "Babble eyes: squint (commented out in the module)");
        c.NotSent(babbleEyes.Eye.Left.PupilDiameter_MM, "pupil");
        c.That(new[] { BrowLowererLeft, BrowPinchLeft, BrowLowererRight, BrowPinchRight }.All(e => babbleEyes.W(e) == 0f),
            "Angry: brows down and pinch sent as 0 (the module never fills the eye's 'lower')");
        var babbleGaze = Sim.Eyes(SimEyeTracker.Babble, Sim.Face(new TestModeInput { EyeX = -0.5f }));
        c.Near(babbleGaze.Eye.Left.Gaze.x, -0.5f, "eye stick half left: -0.5 over the calibrated range");

        Console.WriteLine(" The face itself");
        var half = Sim.Face("closed", 0.5f);
        c.Near(half.OpenLeft, 0.5f, "Eyes closed at strength 0.5: lids half shut");
        var none = Sim.Face("grin", 0f);
        c.That(none.Shapes.All(s => s == 0f) && none.OpenLeft == 1f, "strength 0: neutral");
        var stick = Sim.Face(new TestModeInput { MouthY = 1f, MouthX = -1f });
        c.That(stick[MouthCornerPullLeft] == 1f && stick[MouthUpperLeft] == 1f && stick[MouthUpperRight] == 0f,
            "mouth stick up-left: full smile, mouth to the left");
        var frown = Sim.Face(new TestModeInput { MouthY = -0.6f });
        c.That(Math.Abs(frown[MouthFrownLeft] - 0.6f) < 1e-6f && frown[MouthCornerPullLeft] == 0f, "mouth stick down: frown, no smile");

        var eased = new TestFace();
        var target = Sim.Face("grin");
        for (var i = 0; i < 50; i++)
        {
            eased.EaseToward(target, 0.01f);
        }
        c.That(Math.Abs(eased[MouthCornerPullLeft] - 1f) < 0.001f && Math.Abs(eased.OpenLeft - 0.6f) < 0.001f,
            "easing reaches the face within half a second");
        var oneTick = new TestFace();
        oneTick.EaseToward(target, 0.01f);
        c.That(oneTick[MouthCornerPullLeft] is > 0.05f and < 0.5f, $"... but not in one tick ({oneTick[MouthCornerPullLeft]:0.##} after 10 ms)");
    }
}

/// <summary>Part 2: finite, in-range output for every face, tracker and stick extreme.</summary>
static class RangeChecks
{
    public static void Run(Checks c)
    {
        Console.WriteLine();
        Console.WriteLine("Part 2: every face x tracker x stick extreme stays finite and in range");

        var sticks = new (float X, float Y)[] { (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1), (0.7071f, 0.7071f), (-0.7071f, -0.7071f) };
        var eyeTrackers = new[] { SimEyeTracker.QuestPro, SimEyeTracker.ViveProEye, SimEyeTracker.DreamAir, SimEyeTracker.Babble, SimEyeTracker.None };
        var faceTrackers = new[] { SimFaceTracker.QuestPro, SimFaceTracker.ViveFacialTracker, SimFaceTracker.Babble, SimFaceTracker.None };

        var cases = 0;
        var bad = new List<string>();
        var signs = new List<string>();
        foreach (var preset in TestFacePresets.All)
        {
            foreach (var eye in sticks)
            {
                foreach (var mouth in sticks)
                {
                    foreach (var pupil in new[] { 0f, 1f })
                    {
                        var face = Sim.Face(new TestModeInput
                        {
                            Preset = preset, EyeX = eye.X, EyeY = eye.Y, MouthX = mouth.X, MouthY = mouth.Y, Pupil = pupil,
                        });

                        foreach (var t in eyeTrackers)
                        {
                            cases++;
                            // As Tick writes it: the slot reset, then the tracker
                            var o = new UnifiedTrackingData();
                            SimulatedTrackers.ResetEyeSlot(o);
                            SimulatedTrackers.WriteEyes(t, face, o);
                            foreach (var (side, e) in new[] { ("left", o.Eye.Left), ("right", o.Eye.Right) })
                            {
                                if (!InUnit(e.Openness))
                                {
                                    bad.Add($"{t} {preset.Key}: {side} openness {e.Openness}");
                                }
                                if (!float.IsFinite(e.Gaze.x) || !float.IsFinite(e.Gaze.y) || Math.Abs(e.Gaze.x) > 1.0001f || Math.Abs(e.Gaze.y) > 1.0001f)
                                {
                                    bad.Add($"{t} {preset.Key}: {side} gaze {e.Gaze.x},{e.Gaze.y}");
                                }
                                if (!float.IsFinite(e.PupilDiameter_MM))
                                {
                                    bad.Add($"{t} {preset.Key}: {side} pupil {e.PupilDiameter_MM}");
                                }
                                // Every tracker agrees which way is which
                                if (eye.X != 0 && Math.Sign(e.Gaze.x) != Math.Sign(eye.X) && t != SimEyeTracker.None)
                                {
                                    signs.Add($"{t}: stick x {eye.X} -> gaze x {e.Gaze.x}");
                                }
                                if (eye.Y != 0 && Math.Sign(e.Gaze.y) != Math.Sign(eye.Y) && t != SimEyeTracker.None)
                                {
                                    signs.Add($"{t}: stick y {eye.Y} -> gaze y {e.Gaze.y}");
                                }
                            }
                            AddShapes(bad, o, $"{t} {preset.Key}");
                        }

                        foreach (var t in faceTrackers)
                        {
                            cases++;
                            var o = new UnifiedTrackingData();
                            SimulatedTrackers.ResetFaceSlot(o);
                            SimulatedTrackers.WriteFace(t, face, o);
                            AddShapes(bad, o, $"{t} {preset.Key}");
                        }
                    }
                }
            }
        }

        c.That(bad.Count == 0, $"{cases} combinations: every value finite, shapes and lids in 0..1, gaze in -1..1"
            + (bad.Count == 0 ? "" : $" - {bad.Count} bad, first: {bad[0]}"));
        c.That(signs.Count == 0, "eye stick right/up is gaze +x/+y on every tracker" + (signs.Count == 0 ? "" : $" - {signs[0]}"));

        // Pupil never sticks outside its own dilation range (what the pupil parameter divides by)
        var ok = true;
        foreach (var t in new[] { SimEyeTracker.QuestPro, SimEyeTracker.ViveProEye, SimEyeTracker.DreamAir })
        {
            foreach (var pupil in new[] { 0f, 0.5f, 1f })
            {
                var o = Sim.Eyes(t, Sim.Face(new TestModeInput { Pupil = pupil }));
                ok &= o.Eye.Left.PupilDiameter_MM >= o.Eye._minDilation && o.Eye.Left.PupilDiameter_MM <= o.Eye._maxDilation
                      && o.Eye._maxDilation > o.Eye._minDilation;
            }
        }
        c.That(ok, "every pupil inside its tracker's dilation range");

        // The eye tracker leaves the face slot alone and the face tracker the eye slot
        var leak = new List<string>();
        var grin = Sim.Face("grin");
        foreach (var t in eyeTrackers)
        {
            var o = Sim.Eyes(t, grin);
            for (var i = SimulatedTrackers.FaceSlotFirst; i < o.Shapes.Length; i++)
            {
                if (!float.IsNaN(o.Shapes[i].Weight))
                {
                    leak.Add($"{t} wrote {(UnifiedExpressions)i}");
                }
            }
        }
        foreach (var t in faceTrackers)
        {
            var o = Sim.Mouth(t, grin);
            for (var i = SimulatedTrackers.EyeSlotFirst; i <= SimulatedTrackers.EyeSlotLast; i++)
            {
                if (!float.IsNaN(o.Shapes[i].Weight))
                {
                    leak.Add($"{t} wrote {(UnifiedExpressions)i}");
                }
            }
            if (!float.IsNaN(o.Eye.Left.Openness) || !float.IsNaN(o.Eye.Left.Gaze.x))
            {
                leak.Add($"{t} wrote eye data");
            }
        }
        c.That(leak.Count == 0, "each tracker writes only its own slot's shapes" + (leak.Count == 0 ? "" : $" - {leak[0]}"));
    }

    private static bool InUnit(float v) => float.IsFinite(v) && v >= 0f && v <= 1f;

    private static void AddShapes(List<string> bad, UnifiedTrackingData o, string what)
    {
        for (var i = 0; i < o.Shapes.Length; i++)
        {
            if (!InUnit(o.Shapes[i].Weight))
            {
                bad.Add($"{what}: {(UnifiedExpressions)i} {o.Shapes[i].Weight}");
            }
        }
    }
}

/// <summary>IPC frames as a module process sends them, decoded the way the app decodes them.</summary>
static class Ipc
{
    public const int HeaderFloats = 16;
    public const int LeftOpenness = 5, RightOpenness = 9, LeftGazeX = 2, HeadYaw = 10;
    public static readonly int ExpressionCount = (int)UnifiedExpressions.Max + 1;
    private static readonly byte[] Magic = { 0xAF, 0xEC, 0x00, 0x8D };

    public static int Shape(UnifiedExpressions e) => HeaderFloats + (int)e;

    public static float[] Frame(float openness, float jaw, float headYaw, float gazeX = 0f, float browOuterLeft = 0f)
    {
        var f = new float[HeaderFloats + ExpressionCount];
        f[LeftOpenness] = openness;
        f[RightOpenness] = openness;
        f[LeftGazeX] = gazeX;
        f[HeadYaw] = headYaw;
        f[Shape(JawOpen)] = jaw;
        f[Shape(BrowOuterUpLeft)] = browOuterLeft;
        return f;
    }

    public static ReplyUpdatePacket Decode(float[] frame)
    {
        var bytes = new byte[12 + frame.Length * sizeof(float)];
        Magic.CopyTo(bytes, 0);
        BitConverter.TryWriteBytes(bytes.AsSpan(4), (uint)IpcPacket.PacketType.ReplyUpdate);
        BitConverter.TryWriteBytes(bytes.AsSpan(8), frame.Length * sizeof(float));
        Buffer.BlockCopy(frame, 0, bytes, 12, frame.Length * sizeof(float));
        return VrcftPacketDecoder.TryDecodePacket(bytes, out var packet) && packet is ReplyUpdatePacket reply
            ? reply
            : throw new InvalidOperationException("The frame did not decode as a ReplyUpdatePacket");
    }

    public static ModuleRuntimeInfo Module(string name, bool eye = true, bool expression = true) => new()
    {
        ModuleClassName = name,
        Status = ModuleState.Active,
        ModuleInformation = new ModuleMetadataInternal { Name = name, UsingEye = eye, UsingExpression = expression },
    };
}

/// <summary>Part 3: test mode on the app's own tracking data, between real module frames.</summary>
static class PipelineChecks
{
    public static void Run(Checks c)
    {
        Console.WriteLine();
        Console.WriteLine("Part 3: test mode between real module frames (ApplyTrackingFrame + TestMode.Tick)");

        var data = UnifiedTracking.Data;
        var module = Ipc.Module("RealTracker");
        var changes = 0;
        TestMode.Changed += () => changes++;

        // The host's own slot split, test mode off: one eye module, one face module
        TestMode.Stop();
        var eyeModule = Ipc.Module("EyeOnly", eye: true, expression: false);
        var faceModule = Ipc.Module("FaceOnly", eye: false, expression: true);
        UnifiedLibManager.ApplyTrackingFrame(eyeModule, Ipc.Decode(Ipc.Frame(openness: 0.5f, jaw: 0f, headYaw: 0f, browOuterLeft: 0.6f)));
        UnifiedLibManager.ApplyTrackingFrame(faceModule, Ipc.Decode(Ipc.Frame(openness: 1f, jaw: 0.5f, headYaw: 0f, browOuterLeft: 0f)));
        c.That(data.W(BrowOuterUpLeft) == 0.6f && data.W(JawOpen) == 0.5f && data.Eye.Left.Openness == 0.5f,
            "host: a face module's frame leaves the eye module's left outer brow alone (0.6 stays)");

        // Off: the module drives everything
        TestMode.EyeTracker = SimEyeTracker.QuestPro;
        TestMode.FaceTracker = SimFaceTracker.Babble;
        TestMode.Input = new TestModeInput { Preset = Sim.Preset("closed") };
        UnifiedLibManager.ApplyTrackingFrame(module, Ipc.Decode(Ipc.Frame(openness: 0.4f, jaw: 0.3f, headYaw: 0.1f, gazeX: 0.2f)));
        TestMode.Tick(data);
        c.That(data.Eye.Left.Openness == 0.4f && data.W(JawOpen) == 0.3f, "off: the module's frame is the face (openness 0.4, jaw 0.3)");
        var framesBefore = TestMode.FramesWritten;

        // On: both slots simulated
        changes = 0;
        TestMode.Start();
        c.That(changes == 1 && TestMode.Active && TestMode.OwnsEyeSlot && TestMode.OwnsFaceSlot, "Start: active, owns both slots, raises Changed once");
        TrackingFreshness.MarkLost();
        TestMode.Tick(data);
        c.That(data.Eye.Left.Openness == 0f && data.W(JawOpen) == 0f, "on: the test face (eyes closed, jaw shut) replaces it");
        c.That(TrackingFreshness.LastFresh != 0, "a simulated frame marks tracking fresh (native FT keeps sending a still face)");
        c.That(TestMode.FramesWritten == framesBefore + 1, "one frame counted per tick");

        UnifiedLibManager.ApplyTrackingFrame(module, Ipc.Decode(Ipc.Frame(openness: 0.9f, jaw: 0.8f, headYaw: 0.5f, gazeX: 0.6f)));
        c.That(data.Eye.Left.Openness == 0f && data.Eye.Left.Gaze.x == 0f && data.W(JawOpen) == 0f,
            "a module frame while test mode owns both slots changes neither");
        c.That(data.Head.HeadYaw == 0.5f, "... but the head still follows the module");

        // A tracker switch mid-run
        TestMode.Input = new TestModeInput { Preset = Sim.Preset("ooh") };
        TestMode.FaceTracker = SimFaceTracker.QuestPro;
        TestMode.Tick(data);
        TestMode.Tick(data);
        c.That(data.W(LipFunnelLowerLeft) > 0f, "switching the face tracker mid-run keeps simulating");

        // Real face, simulated eyes: the module drives the face slot only
        TestMode.FaceTracker = SimFaceTracker.Real;
        c.That(TestMode.OwnsEyeSlot && !TestMode.OwnsFaceSlot, "\"Your face tracker\": the face slot goes back to the module");
        TestMode.Tick(data);
        c.Near(data.W(JawOpen), 0.3f, "... with the face it had before test mode (jaw 0.3) until the module's next frame");
        UnifiedLibManager.ApplyTrackingFrame(module, Ipc.Decode(Ipc.Frame(openness: 0.9f, jaw: 0.8f, headYaw: 0.5f, browOuterLeft: 0.7f)));
        TestMode.Tick(data);
        c.That(data.W(JawOpen) == 0.8f, "a module frame drives the face again (jaw 0.8)");
        c.That(data.Eye.Left.Openness < 0.9f, "... while its eye data is still dropped");
        c.That(data.W(BrowOuterUpLeft) != 0.7f, "the left outer brow stays the simulated eye tracker's");

        // Stop: the slots come back as they were when test mode took them
        changes = 0;
        TestMode.Stop();
        TestMode.Tick(data);
        c.That(changes == 1 && !TestMode.Active && !TestMode.OwnsEyeSlot, "Stop: inactive, raises Changed once");
        c.That(data.Eye.Left.Openness == 0.4f && data.Eye.Left.Gaze.x == 0.2f, "Stop puts the eyes back (openness 0.4, gaze 0.2)");
        var frames = TestMode.FramesWritten;
        TestMode.Tick(data);
        c.That(TestMode.FramesWritten == frames, "no frames written while off");
        UnifiedLibManager.ApplyTrackingFrame(module, Ipc.Decode(Ipc.Frame(openness: 0.65f, jaw: 0.25f, headYaw: 0f)));
        c.That(data.Eye.Left.Openness == 0.65f && data.W(JawOpen) == 0.25f, "after Stop the module drives both slots again");

        // Simulated face, real eyes
        TestMode.EyeTracker = SimEyeTracker.Real;
        TestMode.FaceTracker = SimFaceTracker.ViveFacialTracker;
        TestMode.Input = new TestModeInput { Preset = Sim.Preset("aah") };
        TestMode.Start();
        TestMode.Tick(data);
        UnifiedLibManager.ApplyTrackingFrame(module, Ipc.Decode(Ipc.Frame(openness: 0.55f, jaw: 0.1f, headYaw: 0f)));
        TestMode.Tick(data);
        c.That(data.Eye.Left.Openness == 0.55f && data.W(JawOpen) == 1f, "\"Your eye tracker\" + Vive FT: real eyes (0.55), test jaw (1)");
        c.That(TestMode.SimulatedEyeModuleName is null, "no simulated eye module name while the real eyes run");
        TestMode.Stop();
        TestMode.Tick(data);
        c.Near(data.W(JawOpen), 0.25f, "Stop puts the face back too (jaw 0.25)");

        // "No tracker"
        TestMode.EyeTracker = SimEyeTracker.None;
        TestMode.FaceTracker = SimFaceTracker.None;
        TestMode.Input = new TestModeInput { Preset = Sim.Preset("grin"), EyeX = 1f };
        TestMode.Start();
        TestMode.Tick(data);
        c.That(data.Eye.Left.Openness == 1f && data.Eye.Left.Gaze.x == 0f && data.W(MouthCornerPullLeft) == 0f,
            "\"No tracker\" in both: eyes open and ahead, the face at rest, whatever the face asks");
        TestMode.Stop();
        TestMode.Tick(data);

        // Auto blink actually closes the lids at some point
        TestMode.EyeTracker = SimEyeTracker.ViveProEye;
        TestMode.FaceTracker = SimFaceTracker.Real;
        TestMode.Input = new TestModeInput { AutoBlink = true };
        TestMode.Start();
        var closed = false;
        var end = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < end && !closed)
        {
            TestMode.Tick(data);
            closed = data.Eye.Left.Openness < 0.2f;
            Thread.Sleep(10);
        }
        c.That(closed, "auto blink closes the lids within 8 s");
        var reopened = false;
        end = DateTime.UtcNow.AddSeconds(1);
        while (DateTime.UtcNow < end && !reopened)
        {
            TestMode.Tick(data);
            reopened = data.Eye.Left.Openness > 0.99f;
            Thread.Sleep(10);
        }
        c.That(reopened, "... and opens them again within a second");
        TestMode.Stop();
        TestMode.Tick(data);
    }
}

/// <summary>Part 4: calibration, dialect detection, the hook in UpdateData.</summary>
static class OtherChecks
{
    public static void Run(Checks c)
    {
        Console.WriteLine();
        Console.WriteLine("Part 4: calibration, dialect detection, UpdateData");

        var cal = new Calibration { Logger = NullLogger.Instance };
        var d = new UnifiedTrackingData();
        cal.Initialize(d);
        TestMode.EyeTracker = SimEyeTracker.QuestPro;
        TestMode.FaceTracker = SimFaceTracker.QuestPro;
        TestMode.Start();
        for (var i = 0; i < 40; i++)
        {
            d.Shapes[(int)JawOpen].Weight = i % 2 == 0 ? 0.9f : 0.1f;
            cal.MutateData(ref d);
        }
        var jaw = cal.calData.Shapes[(int)JawOpen];
        c.That(jaw.progress == 0f && jaw.max == 0f, $"calibration learns nothing from a test face (progress {jaw.progress}, max {jaw.max})");
        TestMode.Stop();
        for (var i = 0; i < 40; i++)
        {
            d.Shapes[(int)JawOpen].Weight = i % 2 == 0 ? 0.9f : 0.1f;
            cal.MutateData(ref d);
        }
        c.That(jaw.progress > 0f, $"... and learns again once it stops (progress {jaw.progress:0.##})");

        c.That(TrackingCompatibility.DialectOf(SimulatedTrackers.Info(SimEyeTracker.QuestPro).ModuleName) == "questpro", "Quest Pro eyes read as the questpro dialect");
        c.That(TrackingCompatibility.DialectOf(SimulatedTrackers.Info(SimEyeTracker.ViveProEye).ModuleName) == "vive", "Vive Pro Eye reads as vive");
        c.That(TrackingCompatibility.DialectOf(SimulatedTrackers.Info(SimEyeTracker.DreamAir).ModuleName) == "dreamair", "Dream Air reads as dreamair");
        c.That(TrackingCompatibility.DialectOf(SimulatedTrackers.Info(SimEyeTracker.Babble).ModuleName) == "dreamair", "Babble eyes read as dreamair (as the real Babble module does)");
        TestMode.Start();
        c.That(TestMode.SimulatedEyeModuleName == SimulatedTrackers.Info(SimEyeTracker.QuestPro).ModuleName, "the simulated eye module name is what the resolver gets");
        TestMode.EyeTracker = SimEyeTracker.None;
        c.That(TestMode.SimulatedEyeModuleName is null, "... and none for \"No eye tracker\"");
        TestMode.Stop();

        // EyeTrackingActive / ExpressionTrackingActive / LipTrackingActive: (value, send)
        c.That(TestMode.TrackingActive(true, ModuleState.Uninitialized) == (false, false),
            "tracking switches: no module and test mode never on: not sent (as upstream)");
        c.That(TestMode.TrackingActive(true, ModuleState.Active) == (true, true) && TestMode.TrackingActive(false, ModuleState.Idle) == (false, true),
            "... a real module's status decides them (active on, idle off)");
        TestMode.EyeTracker = SimEyeTracker.QuestPro;
        TestMode.FaceTracker = SimFaceTracker.Babble;
        TestMode.Start();
        c.That(TestMode.TrackingActive(true, ModuleState.Uninitialized) == (true, true) && TestMode.TrackingActive(false, ModuleState.Uninitialized) == (true, true),
            "test mode on with no module running: eye and face switches on");
        TestMode.EyeTracker = SimEyeTracker.None;
        c.That(TestMode.TrackingActive(true, ModuleState.Active) == (false, true), "\"No eye tracker\": eye switch off, even over an active module");
        TestMode.FaceTracker = SimFaceTracker.Real;
        c.That(TestMode.TrackingActive(false, ModuleState.Idle) == (false, true), "\"Your face tracker\": the real module decides");
        TestMode.Stop();
        c.That(TestMode.TrackingActive(true, ModuleState.Uninitialized) == (false, true) && TestMode.TrackingActive(false, ModuleState.Uninitialized) == (false, true),
            "after Stop with no module: sent as off, not left on");
        c.That(TestMode.TrackingActive(true, ModuleState.Active) == (true, true), "... and a module started later decides again");

        UnifiedTracking.Mutator = new UnifiedTrackingMutator(NullLogger<UnifiedTrackingMutator>.Instance, null!, null!);
        UnifiedLibManager.ApplyTrackingFrame(Ipc.Module("RealTracker2"), Ipc.Decode(Ipc.Frame(openness: 0.3f, jaw: 0.6f, headYaw: 0f)));
        TestMode.EyeTracker = SimEyeTracker.QuestPro;
        TestMode.FaceTracker = SimFaceTracker.QuestPro;
        TestMode.Input = new TestModeInput { Preset = Sim.Preset("surprised") };
        UnifiedTrackingData? seen = null;
        UnifiedTracking.OnUnifiedDataUpdated += m => seen = m;
        TestMode.Start();
        UnifiedTracking.UpdateData(CancellationToken.None).Wait();
        c.That(seen is not null && seen.Shapes[(int)EyeWideLeft].Weight > 0.8f && seen.Eye.Left.Openness == 1f,
            "UnifiedTracking.UpdateData runs the hook: the mutated output carries the test face");
        TestMode.Stop();
        UnifiedTracking.UpdateData(CancellationToken.None).Wait();
        c.That(seen is not null && Math.Abs(seen.Eye.Left.Openness - 0.3f) < 0.001f && Math.Abs(seen.Shapes[(int)JawOpen].Weight - 0.6f) < 0.001f,
            "... and after Stop the real frame again");
    }
}
