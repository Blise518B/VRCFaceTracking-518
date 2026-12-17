using VRCFaceTracking.Core.Params.Data;
using VRCFaceTracking.Core.Params.Expressions;
using static VRCFaceTracking.Core.Params.Expressions.UnifiedExpressions;

namespace VRCFaceTracking.Core.Services;

/// <summary>What test mode simulates in the eye slot.</summary>
public enum SimEyeTracker
{
    /// <summary>Not simulated: the real eye module drives the slot as usual.</summary>
    Real,
    /// <summary>Simulated, but no tracker: eyes open and straight ahead, nothing else.</summary>
    None,
    QuestPro,
    ViveProEye,
    DreamAir,
    Babble,
}

/// <summary>What test mode simulates in the expression (face) slot.</summary>
public enum SimFaceTracker
{
    /// <summary>Not simulated: the real expression module drives the slot as usual.</summary>
    Real,
    /// <summary>Simulated, but no tracker: every face shape at rest.</summary>
    None,
    QuestPro,
    ViveFacialTracker,
    Babble,
}

/// <summary>A tracker test mode can stand in for, as the Test mode page shows it.</summary>
/// <param name="ModuleName">
/// The name its real module goes by, as far as <see cref="Params.Data.Mutation.TrackingCompatibility.DialectOf"/>
/// is concerned: Tracking Compatibility treats the simulated tracker as the real one.
/// </param>
public sealed record SimTrackerInfo(string Title, string Short, string ModuleName, string Summary, string[] Notes);

/// <summary>
/// Each tracker test mode simulates, ported from its real module: the tracker's own signals
/// are worked out from the wanted face (<see cref="TestFace"/>) the way its sensor sees a
/// face, then mapped into unified expressions with the same formulas as that module.
///
/// Sources, each in its module's own repository:
///  - Quest Pro: VirtualDesktop.VRCFaceTracking TrackingModule.cs (the Meta face API's
///    63 FACS weights), also what Steam Link and ALVR modules produce.
///  - Vive Pro Eye / Vive Facial Tracker: SRanipalTrackingModule SRanipalTrackingInterface.cs.
///  - Dream Air: ETVRTrackingModule (DreamAir518) EyeMixer.cs + TobiiGazeSource.cs in its
///    default variation A, SRanibro eyes + Babble squint.
///  - Babble: Baballonia VRCFaceTracking.Baballonia BabbleVRC.cs + BabbleExpressions.cs.
///
/// Writes only ever assign: a value a tracker never writes stays what the caller put there,
/// so the caller can tell "not tracked" (NaN left in place) from "tracked and 0".
/// </summary>
public static class SimulatedTrackers
{
    // Pupil range for trackers that measure the pupil: stands in for the range VRCFT learns
    // over a session, so the avatar's dilation follows the slider 0..1.
    private const float PupilMinMm = 2f, PupilMaxMm = 7f;

    public static SimTrackerInfo Info(SimEyeTracker tracker) => tracker switch
    {
        SimEyeTracker.QuestPro => new("Quest Pro", "QP", "Quest Pro (test mode)",
            "Meta face API through Virtual Desktop",
            new[]
            {
                "Squinting closes the lids: openness = 1 - (closed + cheek raise × lid tightener)",
                "Pupil is always 5 mm, so the avatar's dilation stays at 0.5",
                "Inner and outer brows are separate signals",
                "Gaze is an angle in radians",
            }),
        SimEyeTracker.ViveProEye => new("Vive Pro Eye", "Vive", "Vive Pro Eye SRanipal (test mode)",
            "SRanipal eye tracking",
            new[]
            {
                "No brow tracking: brows up copy eye wide, brows down copy eye squeeze",
                "Squint is SRanipal's eye squeeze, which means shut tight: it shows as the lids close",
                "Real pupil size",
                "Gaze is the normalised gaze vector, a little short of the angle at the edges",
            }),
        SimEyeTracker.DreamAir => new("Dream Air", "DA", "DreamAir518 (test mode)",
            "Tobii gaze and pupil, SRanibro lids, wide and brows, Babble squint (variation A)",
            new[]
            {
                "Inner and outer brows are always the same, and up and down can't happen together",
                "Lids pass straight through from SRanibro",
                "Cheek squint never reaches the avatar: the eye module can't write the face slot",
                "Real pupil size, gaze exactly as VRCFT expects it",
            }),
        SimEyeTracker.Babble => new("Babble eyes", "Babble", "Project Babble eyes (test mode)",
            "Babble eye cameras",
            new[]
            {
                "No squint and no brow raise: the module leaves both out",
                "Brows never lower: the module sends brow down as 0",
                "No pupil",
            }),
        SimEyeTracker.None => new("No eye tracker", "-", "", "Eyes open, looking ahead",
            new[] { "Nothing tracks the eyes: open, centred, every eye shape at rest. The eye stick does nothing." }),
        _ => new("Your eye tracker", "real", "", "The real eye module, not simulated",
            new[] { "Test mode leaves the eyes to whatever module runs. The eye stick does nothing." }),
    };

    public static SimTrackerInfo Info(SimFaceTracker tracker) => tracker switch
    {
        SimFaceTracker.QuestPro => new("Quest Pro", "QP", "Quest Pro (test mode)",
            "Meta face API through Virtual Desktop",
            new[]
            {
                "Corner slant copies the smile, upper deepen copies the upper lip",
                "Mouth left/right moves both lips together",
                "A sneer eats the upper lip raise (the module's upper-lip workaround)",
                "Tongue: out and tip up only",
            }),
        SimFaceTracker.ViveFacialTracker => new("Vive Facial Tracker", "Vive", "Vive Facial Tracker SRanipal (test mode)",
            "SRanipal lip tracking, 37 shapes",
            new[]
            {
                "Dimples, cheek squint and corner slant copy the smile",
                "Mouth stretch on both sides comes from the right sad shape (the module's own quirk)",
                "One pout for all four puckers, the upper overturn for all four funnels",
                "No nose, no press, no tightener",
            }),
        SimFaceTracker.Babble => new("Babble", "Babble", "Project Babble face (test mode)",
            "Babble mouth camera",
            new[]
            {
                "One funnel and one pucker value drive all four lip quarters",
                "Lip suck is upper and lower only, no left and right",
                "No cheek squint, corner slant, upper deepen or tightener",
                "The full tongue: roll, bend, curl, squish, flat, twist",
            }),
        SimFaceTracker.None => new("No face tracker", "-", "", "Every face shape at rest",
            new[] { "Nothing tracks the face: every shape stays 0. The mouth stick does nothing." }),
        _ => new("Your face tracker", "real", "", "The real face module, not simulated",
            new[] { "Test mode leaves the face to whatever module runs. The mouth stick does nothing." }),
    };

    /// <summary>
    /// The eye slot as a module process starts it: eyes open, centred, eye shapes 0. Pupil and
    /// dilation range keep what they were: a tracker without a pupil leaves them alone.
    /// </summary>
    public static void ResetEyeSlot(UnifiedTrackingData o)
    {
        o.Eye.Left.Openness = 1f;
        o.Eye.Right.Openness = 1f;
        o.Eye.Left.Gaze = new Types.Vector2(0f, 0f);
        o.Eye.Right.Gaze = new Types.Vector2(0f, 0f);
        for (var i = EyeSlotFirst; i <= EyeSlotLast; i++)
        {
            o.Shapes[i].Weight = 0f;
        }
    }

    /// <summary>Every shape of the expression slot at rest.</summary>
    public static void ResetFaceSlot(UnifiedTrackingData o)
    {
        for (var i = FaceSlotFirst; i < o.Shapes.Length; i++)
        {
            o.Shapes[i].Weight = 0f;
        }
    }

    /// <summary>
    /// Every value of both slots set to NaN. A tracker only assigns what it tracks, so after a
    /// <see cref="WriteEyes"/>/<see cref="WriteFace"/> a NaN still there means "not tracked".
    /// </summary>
    public static void FillNaN(UnifiedTrackingData o)
    {
        o.Eye.Left.Openness = o.Eye.Right.Openness = float.NaN;
        o.Eye.Left.PupilDiameter_MM = o.Eye.Right.PupilDiameter_MM = float.NaN;
        o.Eye.Left.Gaze = o.Eye.Right.Gaze = new Types.Vector2(float.NaN, float.NaN);
        for (var i = 0; i < o.Shapes.Length; i++)
        {
            o.Shapes[i].Weight = float.NaN;
        }
    }

    /// <summary>
    /// The shapes each slot owns, as the host copies them (ReplyUpdatePacket). The host's face
    /// copy also starts at BrowOuterUpLeft, an overlap from upstream; here that brow is the eye
    /// slot's, where its eye module puts it.
    /// </summary>
    public const int EyeSlotFirst = (int)EyeSquintRight, EyeSlotLast = (int)BrowOuterUpLeft, FaceSlotFirst = (int)BrowOuterUpLeft + 1;

    public static void WriteEyes(SimEyeTracker tracker, TestFace f, UnifiedTrackingData o)
    {
        switch (tracker)
        {
            case SimEyeTracker.QuestPro:
                QuestProEyes(f, o);
                break;
            case SimEyeTracker.ViveProEye:
                ViveProEyes(f, o);
                break;
            case SimEyeTracker.DreamAir:
                DreamAirEyes(f, o);
                break;
            case SimEyeTracker.Babble:
                BabbleEyes(f, o);
                break;
            case SimEyeTracker.None:
                ResetEyeSlot(o);
                break;
        }
    }

    public static void WriteFace(SimFaceTracker tracker, TestFace f, UnifiedTrackingData o)
    {
        switch (tracker)
        {
            case SimFaceTracker.QuestPro:
                QuestProFace(f, o);
                break;
            case SimFaceTracker.ViveFacialTracker:
                ViveFacialTracker(f, o);
                break;
            case SimFaceTracker.Babble:
                BabbleFace(f, o);
                break;
            case SimFaceTracker.None:
                ResetFaceSlot(o);
                break;
        }
    }

    // ---------------------------------------------------------------- Quest Pro (Virtual Desktop)

    private static void QuestProEyes(TestFace f, UnifiedTrackingData o)
    {
        // The Meta face API's own weights, as the headset's cameras would report this face
        var eyesClosedL = C(1f - f.OpenLeft);
        var eyesClosedR = C(1f - f.OpenRight);
        var lidTightenerL = f[EyeSquintLeft];
        var lidTightenerR = f[EyeSquintRight];
        var cheekRaiserL = f[CheekSquintLeft];
        var cheekRaiserR = f[CheekSquintRight];

        // TrackingModule.UpdateEyeData
        o.Eye.Left.Openness = 1f - C(eyesClosedL + cheekRaiserL * lidTightenerL);
        o.Eye.Right.Openness = 1f - C(eyesClosedR + cheekRaiserR * lidTightenerR);

        // Quaternion.Cartesian(): the eye's rotation as angles in radians
        var gaze = new Types.Vector2(Rad(f.YawDeg), Rad(f.PitchDeg));
        o.Eye.Left.Gaze = gaze;
        o.Eye.Right.Gaze = gaze;

        o.Eye.Left.PupilDiameter_MM = 5f;
        o.Eye.Right.PupilDiameter_MM = 5f;
        o.Eye._minDilation = 0f;
        o.Eye._maxDilation = 10f;

        // TrackingModule.UpdateEyeExpressions
        Set(o, EyeWideLeft, f[EyeWideLeft]);          // UpperLidRaiserL
        Set(o, EyeWideRight, f[EyeWideRight]);
        Set(o, EyeSquintLeft, lidTightenerL);
        Set(o, EyeSquintRight, lidTightenerR);

        Set(o, BrowInnerUpLeft, f[BrowInnerUpLeft]);  // InnerBrowRaiserL
        Set(o, BrowInnerUpRight, f[BrowInnerUpRight]);
        Set(o, BrowOuterUpLeft, f[BrowOuterUpLeft]);  // OuterBrowRaiserL
        Set(o, BrowOuterUpRight, f[BrowOuterUpRight]);

        var browLowererL = Math.Max(f[BrowLowererLeft], f[BrowPinchLeft]);
        var browLowererR = Math.Max(f[BrowLowererRight], f[BrowPinchRight]);
        Set(o, BrowPinchLeft, browLowererL);
        Set(o, BrowLowererLeft, browLowererL);
        Set(o, BrowPinchRight, browLowererR);
        Set(o, BrowLowererRight, browLowererR);
    }

    private static void QuestProFace(TestFace f, UnifiedTrackingData o)
    {
        // The Meta face API's weights for this face
        var jawDrop = f[JawOpen];
        var lipsToward = f[MouthClosed];
        var mouthLeft = Math.Max(f[MouthUpperLeft], f[MouthLowerLeft]);
        var mouthRight = Math.Max(f[MouthUpperRight], f[MouthLowerRight]);
        var cornerPullerL = Math.Max(f[MouthCornerPullLeft], f[MouthCornerSlantLeft]);
        var cornerPullerR = Math.Max(f[MouthCornerPullRight], f[MouthCornerSlantRight]);
        var noseWrinklerL = f[NoseSneerLeft];
        var noseWrinklerR = f[NoseSneerRight];
        // The upper lip raiser fires along with a nose wrinkle on the real sensor; that is what
        // the module's "upper lip up weird tracking quirk" workaround below takes back out.
        var upperLipRaiserL = C(f[MouthUpperUpLeft] + 0.5f * noseWrinklerL);
        var upperLipRaiserR = C(f[MouthUpperUpRight] + 0.5f * noseWrinklerR);
        var lipPuckerL = Math.Max(f[LipPuckerUpperLeft], f[LipPuckerLowerLeft]);
        var lipPuckerR = Math.Max(f[LipPuckerUpperRight], f[LipPuckerLowerRight]);

        // TrackingModule.UpdateMouthExpressions
        Set(o, JawOpen, jawDrop);
        Set(o, JawLeft, f[JawLeft]);
        Set(o, JawRight, f[JawRight]);
        Set(o, JawForward, f[JawForward]);

        Set(o, MouthClosed, lipsToward);

        Set(o, MouthUpperLeft, mouthLeft);
        Set(o, MouthLowerLeft, mouthLeft);
        Set(o, MouthUpperRight, mouthRight);
        Set(o, MouthLowerRight, mouthRight);

        Set(o, MouthCornerPullLeft, cornerPullerL);
        Set(o, MouthCornerSlantLeft, cornerPullerL);
        Set(o, MouthCornerPullRight, cornerPullerR);
        Set(o, MouthCornerSlantRight, cornerPullerR);
        Set(o, MouthFrownLeft, f[MouthFrownLeft]);
        Set(o, MouthFrownRight, f[MouthFrownRight]);

        Set(o, MouthLowerDownLeft, f[MouthLowerDownLeft]);
        Set(o, MouthLowerDownRight, f[MouthLowerDownRight]);

        var upperUpL = Math.Max(0f, upperLipRaiserL - noseWrinklerL);
        var upperUpR = Math.Max(0f, upperLipRaiserR - noseWrinklerR);
        Set(o, MouthUpperUpLeft, upperUpL);
        Set(o, MouthUpperDeepenLeft, upperUpL);
        Set(o, MouthUpperUpRight, upperUpR);
        Set(o, MouthUpperDeepenRight, upperUpR);

        Set(o, MouthRaiserUpper, f[MouthRaiserUpper]);  // ChinRaiserT
        Set(o, MouthRaiserLower, f[MouthRaiserLower]);  // ChinRaiserB

        Set(o, MouthDimpleLeft, f[MouthDimpleLeft]);
        Set(o, MouthDimpleRight, f[MouthDimpleRight]);
        Set(o, MouthTightenerLeft, f[MouthTightenerLeft]);
        Set(o, MouthTightenerRight, f[MouthTightenerRight]);
        Set(o, MouthPressLeft, f[MouthPressLeft]);
        Set(o, MouthPressRight, f[MouthPressRight]);
        Set(o, MouthStretchLeft, f[MouthStretchLeft]);
        Set(o, MouthStretchRight, f[MouthStretchRight]);

        Set(o, LipPuckerUpperRight, lipPuckerR);
        Set(o, LipPuckerLowerRight, lipPuckerR);
        Set(o, LipPuckerUpperLeft, lipPuckerL);
        Set(o, LipPuckerLowerLeft, lipPuckerL);

        Set(o, LipFunnelUpperLeft, f[LipFunnelUpperLeft]);
        Set(o, LipFunnelUpperRight, f[LipFunnelUpperRight]);
        Set(o, LipFunnelLowerLeft, f[LipFunnelLowerLeft]);
        Set(o, LipFunnelLowerRight, f[LipFunnelLowerRight]);

        Set(o, LipSuckUpperLeft, Math.Min(1f - MathF.Pow(upperLipRaiserL, 1f / 6f), f[LipSuckUpperLeft]));
        Set(o, LipSuckUpperRight, Math.Min(1f - MathF.Pow(upperLipRaiserR, 1f / 6f), f[LipSuckUpperRight]));
        Set(o, LipSuckLowerLeft, f[LipSuckLowerLeft]);
        Set(o, LipSuckLowerRight, f[LipSuckLowerRight]);

        Set(o, CheekPuffLeft, f[CheekPuffLeft]);
        Set(o, CheekPuffRight, f[CheekPuffRight]);
        Set(o, CheekSuckLeft, f[CheekSuckLeft]);
        Set(o, CheekSuckRight, f[CheekSuckRight]);
        Set(o, CheekSquintLeft, f[CheekSquintLeft]);    // CheekRaiserL
        Set(o, CheekSquintRight, f[CheekSquintRight]);

        Set(o, NoseSneerLeft, noseWrinklerL);
        Set(o, NoseSneerRight, noseWrinklerR);

        // The face API's two tongue weights: tongue out and tip to the teeth
        Set(o, TongueOut, f[TongueOut]);
        Set(o, TongueCurlUp, f[TongueCurlUp]);          // TongueTipAlveolar
    }

    // ---------------------------------------------------------------- Vive (SRanipal)

    private static void ViveProEyes(TestFace f, UnifiedTrackingData o)
    {
        // SRanipal's eye data for this face. Eye squeeze is the SDK's "how the eye is closed
        // tightly": it rises as the lid shuts, so a squint with open eyes barely shows.
        // Modelled from that definition, not measured on a headset.
        var wideL = f[EyeWideLeft];
        var wideR = f[EyeWideRight];
        var squeezeL = C(f[EyeSquintLeft] * (1f - C(f.OpenLeft)));
        var squeezeR = C(f[EyeSquintRight] * (1f - C(f.OpenRight)));

        // UpdateEyeParameters
        o.Eye.Left.Openness = C(f.OpenLeft);
        o.Eye.Right.Openness = C(f.OpenRight);

        var pupil = PupilMinMm + (PupilMaxMm - PupilMinMm) * C(f.Pupil);
        o.Eye.Left.PupilDiameter_MM = pupil;
        o.Eye.Right.PupilDiameter_MM = pupil;
        o.Eye._minDilation = PupilMinMm;
        o.Eye._maxDilation = PupilMaxMm;

        // gaze_direction_normalized, x flipped into VRCFT's convention
        var gaze = NormalisedGaze(f);
        o.Eye.Left.Gaze = gaze;
        o.Eye.Right.Gaze = gaze;

        // UpdateEyeExpressions
        Set(o, EyeWideLeft, wideL);
        Set(o, EyeWideRight, wideR);
        Set(o, EyeSquintLeft, squeezeL);
        Set(o, EyeSquintRight, squeezeR);

        Set(o, BrowInnerUpLeft, wideL);
        Set(o, BrowOuterUpLeft, wideL);
        Set(o, BrowInnerUpRight, wideR);
        Set(o, BrowOuterUpRight, wideR);

        Set(o, BrowPinchLeft, squeezeL);
        Set(o, BrowLowererLeft, squeezeL);
        Set(o, BrowPinchRight, squeezeR);
        Set(o, BrowLowererRight, squeezeR);
    }

    private static void ViveFacialTracker(TestFace f, UnifiedTrackingData o)
    {
        // SRanipal LipShape_v2 weights for this face
        var apeShape = Math.Min(f[JawOpen], f[MouthClosed]);  // jaw open behind closed lips
        var jawOpen = f[JawOpen] - apeShape;
        var upperOverturn = Avg(f[LipFunnelUpperLeft], f[LipFunnelUpperRight]);
        var lowerOverturn = Avg(f[LipFunnelLowerLeft], f[LipFunnelLowerRight]);
        var pout = Avg(f[LipPuckerUpperLeft], f[LipPuckerUpperRight], f[LipPuckerLowerLeft], f[LipPuckerLowerRight]);
        var smileL = Math.Max(f[MouthCornerPullLeft], f[MouthCornerSlantLeft]);
        var smileR = Math.Max(f[MouthCornerPullRight], f[MouthCornerSlantRight]);
        var sadL = f[MouthFrownLeft];
        var sadR = f[MouthFrownRight];
        var cheekSuck = Avg(f[CheekSuckLeft], f[CheekSuckRight]);
        var upperInside = Avg(f[LipSuckUpperLeft], f[LipSuckUpperRight]);
        var lowerInside = Avg(f[LipSuckLowerLeft], f[LipSuckLowerRight]);
        var lowerOverlay = f[MouthRaiserLower];
        var tongueLong = f[TongueOut];  // TongueLongStep1 and 2 alike

        // UpdateMouthExpressions, direct jaw
        Set(o, JawOpen, jawOpen + apeShape);
        Set(o, JawLeft, f[JawLeft]);
        Set(o, JawRight, f[JawRight]);
        Set(o, JawForward, f[JawForward]);
        Set(o, MouthClosed, apeShape);

        // Direct mouth and lip: the overturns are taken off upper up / lower down
        var upperUpR = C(f[MouthUpperUpRight] - upperOverturn);
        var upperUpL = C(f[MouthUpperUpLeft] - upperOverturn);
        Set(o, MouthUpperUpRight, upperUpR);
        Set(o, MouthUpperDeepenRight, upperUpR);
        Set(o, MouthUpperUpLeft, upperUpL);
        Set(o, MouthUpperDeepenLeft, upperUpL);

        Set(o, MouthLowerDownLeft, C(f[MouthLowerDownLeft] - lowerOverturn));
        Set(o, MouthLowerDownRight, C(f[MouthLowerDownRight] - lowerOverturn));

        Set(o, LipPuckerUpperLeft, pout);
        Set(o, LipPuckerLowerLeft, pout);
        Set(o, LipPuckerUpperRight, pout);
        Set(o, LipPuckerLowerRight, pout);

        // All four funnels from the UPPER overturn, as the module does
        Set(o, LipFunnelUpperLeft, upperOverturn);
        Set(o, LipFunnelUpperRight, upperOverturn);
        Set(o, LipFunnelLowerLeft, upperOverturn);
        Set(o, LipFunnelLowerRight, upperOverturn);

        Set(o, LipSuckUpperLeft, upperInside);
        Set(o, LipSuckUpperRight, upperInside);
        Set(o, LipSuckLowerLeft, lowerInside);
        Set(o, LipSuckLowerRight, lowerInside);

        Set(o, MouthUpperLeft, f[MouthUpperLeft]);
        Set(o, MouthUpperRight, f[MouthUpperRight]);
        Set(o, MouthLowerLeft, f[MouthLowerLeft]);
        Set(o, MouthLowerRight, f[MouthLowerRight]);

        Set(o, MouthCornerPullLeft, smileL);
        Set(o, MouthCornerPullRight, smileR);
        Set(o, MouthCornerSlantLeft, smileL);
        Set(o, MouthCornerSlantRight, smileR);
        Set(o, MouthFrownLeft, sadL);
        Set(o, MouthFrownRight, sadR);

        Set(o, MouthRaiserUpper, C(lowerOverlay - upperInside));
        Set(o, MouthRaiserLower, lowerOverlay);

        // Direct cheek
        Set(o, CheekPuffLeft, f[CheekPuffLeft]);
        Set(o, CheekPuffRight, f[CheekPuffRight]);
        Set(o, CheekSuckLeft, cheekSuck);
        Set(o, CheekSuckRight, cheekSuck);

        // Direct tongue
        Set(o, TongueOut, (tongueLong + tongueLong) / 2f);
        Set(o, TongueUp, f[TongueUp]);
        Set(o, TongueDown, f[TongueDown]);
        Set(o, TongueLeft, f[TongueLeft]);
        Set(o, TongueRight, f[TongueRight]);
        Set(o, TongueRoll, f[TongueRoll]);

        // Emulated: not tracked by SRanipal, made up from the shapes above
        Set(o, CheekSquintLeft, smileL);
        Set(o, CheekSquintRight, smileR);
        Set(o, MouthDimpleLeft, smileL);
        Set(o, MouthDimpleRight, smileR);
        Set(o, MouthStretchLeft, sadR);   // sic: both from the right sad shape
        Set(o, MouthStretchRight, sadR);
    }

    // ---------------------------------------------------------------- Dream Air (DreamAir518)

    private static void DreamAirEyes(TestFace f, UnifiedTrackingData o)
    {
        // Lids: SRanibro's openness, copied straight (EyeMixer.Write). The 0.1 blink gate
        // only applies to camera lids, which variation A doesn't use.
        o.Eye.Left.Openness = C(f.OpenLeft);
        o.Eye.Right.Openness = C(f.OpenRight);

        // Gaze: SRanibro's arrives already in VRCFT's tan(angle) convention
        var gaze = new Types.Vector2(MathF.Tan(Rad(f.YawDeg)), MathF.Tan(Rad(f.PitchDeg)));
        o.Eye.Left.Gaze = gaze;
        o.Eye.Right.Gaze = gaze;

        // Pupil: Tobii millimetres, session-learned minimum
        var pupil = PupilMinMm + (PupilMaxMm - PupilMinMm) * C(f.Pupil);
        o.Eye.Left.PupilDiameter_MM = pupil;
        o.Eye.Right.PupilDiameter_MM = pupil;
        o.Eye._minDilation = PupilMinMm;
        o.Eye._maxDilation = PupilMaxMm;

        // EyeMixer.Write: wide from SRanibro, squint from Babble
        Set(o, EyeWideLeft, f[EyeWideLeft]);
        Set(o, EyeWideRight, f[EyeWideRight]);
        Set(o, EyeSquintLeft, f[EyeSquintLeft]);
        Set(o, EyeSquintRight, f[EyeSquintRight]);

        // SranibroBrow: one signed brow value per eye
        DreamAirBrow(o, f, isRight: false);
        DreamAirBrow(o, f, isRight: true);
    }

    private static void DreamAirBrow(UnifiedTrackingData o, TestFace f, bool isRight)
    {
        var raiseIn = isRight ? Avg(f[BrowInnerUpRight], f[BrowOuterUpRight]) : Avg(f[BrowInnerUpLeft], f[BrowOuterUpLeft]);
        var lowerIn = isRight ? f[BrowLowererRight] : f[BrowLowererLeft];
        var frown = isRight ? f[BrowPinchRight] : f[BrowPinchLeft];
        var brow = Math.Clamp(raiseIn - lowerIn, -1f, 1f);

        var raise = Math.Max(brow, 0f);
        var lower = Math.Max(-brow, 0f);
        var pinch = Math.Max(lower, frown);

        if (isRight)
        {
            Set(o, BrowInnerUpRight, raise);
            Set(o, BrowOuterUpRight, raise);
            Set(o, BrowLowererRight, lower);
            Set(o, BrowPinchRight, pinch);
        }
        else
        {
            Set(o, BrowInnerUpLeft, raise);
            Set(o, BrowOuterUpLeft, raise);
            Set(o, BrowLowererLeft, lower);
            Set(o, BrowPinchLeft, pinch);
        }
    }

    // ---------------------------------------------------------------- Babble (Baballonia)

    private static void BabbleEyes(TestFace f, UnifiedTrackingData o)
    {
        // Gaze: the eye model's -1..1 over its calibrated range
        var gaze = new Types.Vector2(
            Math.Clamp(f.YawDeg / TestFace.MaxGazeDegrees, -1f, 1f),
            Math.Clamp(f.PitchDeg / TestFace.MaxGazeDegrees, -1f, 1f));
        o.Eye.Left.Gaze = gaze;
        o.Eye.Right.Gaze = gaze;

        o.Eye.Left.Openness = C(f.OpenLeft);
        o.Eye.Right.Openness = C(f.OpenRight);

        Set(o, EyeWideLeft, f[EyeWideLeft]);
        Set(o, EyeWideRight, f[EyeWideRight]);

        // "Eye Angry/Lower. This makes BrowDown": BabbleVRC writes brow down and pinch from the
        // eye's "lower" value, but BabbleOSC never fills it (its /LeftEyeLower and
        // /RightEyeLower cases are commented out), so they are always sent as 0
        Set(o, BrowLowererLeft, 0f);
        Set(o, BrowPinchLeft, 0f);
        Set(o, BrowLowererRight, 0f);
        Set(o, BrowPinchRight, 0f);
        // Squint is commented out in BabbleVRC.Update; brow raise and pupil are never written
    }

    private static void BabbleFace(TestFace f, UnifiedTrackingData o)
    {
        // The Babble app's OSC parameters for this face, each as BabbleExpressionMap maps it
        var funnel = Avg(f[LipFunnelUpperLeft], f[LipFunnelUpperRight], f[LipFunnelLowerLeft], f[LipFunnelLowerRight]);
        var pucker = Avg(f[LipPuckerUpperLeft], f[LipPuckerUpperRight], f[LipPuckerLowerLeft], f[LipPuckerLowerRight]);
        var mouthLeft = Math.Max(f[MouthUpperLeft], f[MouthLowerLeft]);
        var mouthRight = Math.Max(f[MouthUpperRight], f[MouthLowerRight]);
        var rollUpper = Avg(f[LipSuckUpperLeft], f[LipSuckUpperRight]);
        var rollLower = Avg(f[LipSuckLowerLeft], f[LipSuckLowerRight]);

        Set(o, CheekPuffLeft, f[CheekPuffLeft]);
        Set(o, CheekPuffRight, f[CheekPuffRight]);
        Set(o, CheekSuckLeft, f[CheekSuckLeft]);
        Set(o, CheekSuckRight, f[CheekSuckRight]);
        Set(o, JawOpen, f[JawOpen]);
        Set(o, JawForward, f[JawForward]);
        Set(o, JawLeft, f[JawLeft]);
        Set(o, JawRight, f[JawRight]);
        Set(o, NoseSneerLeft, f[NoseSneerLeft]);
        Set(o, NoseSneerRight, f[NoseSneerRight]);

        Set(o, LipFunnelLowerLeft, funnel);
        Set(o, LipFunnelLowerRight, funnel);
        Set(o, LipFunnelUpperLeft, funnel);
        Set(o, LipFunnelUpperRight, funnel);
        Set(o, LipPuckerLowerLeft, pucker);
        Set(o, LipPuckerLowerRight, pucker);
        Set(o, LipPuckerUpperLeft, pucker);
        Set(o, LipPuckerUpperRight, pucker);

        Set(o, MouthUpperLeft, mouthLeft);
        Set(o, MouthLowerLeft, mouthLeft);
        Set(o, MouthUpperRight, mouthRight);
        Set(o, MouthLowerRight, mouthRight);

        Set(o, LipSuckUpperLeft, rollUpper);
        Set(o, LipSuckUpperRight, rollUpper);
        Set(o, LipSuckLowerLeft, rollLower);
        Set(o, LipSuckLowerRight, rollLower);

        Set(o, MouthRaiserUpper, f[MouthRaiserUpper]);  // /mouthShrugUpper
        Set(o, MouthRaiserLower, f[MouthRaiserLower]);  // /mouthShrugLower
        Set(o, MouthClosed, f[MouthClosed]);

        Set(o, MouthCornerPullLeft, Math.Max(f[MouthCornerPullLeft], f[MouthCornerSlantLeft]));  // /mouthSmileLeft
        Set(o, MouthCornerPullRight, Math.Max(f[MouthCornerPullRight], f[MouthCornerSlantRight]));
        Set(o, MouthFrownLeft, f[MouthFrownLeft]);
        Set(o, MouthFrownRight, f[MouthFrownRight]);
        Set(o, MouthDimpleLeft, f[MouthDimpleLeft]);
        Set(o, MouthDimpleRight, f[MouthDimpleRight]);
        Set(o, MouthUpperUpLeft, f[MouthUpperUpLeft]);
        Set(o, MouthUpperUpRight, f[MouthUpperUpRight]);
        Set(o, MouthLowerDownLeft, f[MouthLowerDownLeft]);
        Set(o, MouthLowerDownRight, f[MouthLowerDownRight]);
        Set(o, MouthPressLeft, f[MouthPressLeft]);
        Set(o, MouthPressRight, f[MouthPressRight]);
        Set(o, MouthStretchLeft, f[MouthStretchLeft]);
        Set(o, MouthStretchRight, f[MouthStretchRight]);

        Set(o, TongueOut, f[TongueOut]);
        Set(o, TongueUp, f[TongueUp]);
        Set(o, TongueDown, f[TongueDown]);
        Set(o, TongueLeft, f[TongueLeft]);
        Set(o, TongueRight, f[TongueRight]);
        Set(o, TongueRoll, f[TongueRoll]);
        Set(o, TongueBendDown, f[TongueBendDown]);
        Set(o, TongueCurlUp, f[TongueCurlUp]);
        Set(o, TongueSquish, f[TongueSquish]);
        Set(o, TongueFlat, f[TongueFlat]);
        Set(o, TongueTwistLeft, f[TongueTwistLeft]);
        Set(o, TongueTwistRight, f[TongueTwistRight]);
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>
    /// Every shape value leaves here in 0..1. The real modules don't all clamp (SRanipal's
    /// upper up minus overturn can dip below 0), but a negative weight is a module bug, not
    /// something an avatar test should have to see.
    /// </summary>
    private static void Set(UnifiedTrackingData o, UnifiedExpressions shape, float value) =>
        o.Shapes[(int)shape].Weight = C(value);

    private static float C(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

    private static float Avg(float a, float b) => (a + b) * 0.5f;

    private static float Avg(float a, float b, float c, float d) => (a + b + c + d) * 0.25f;

    private static float Rad(float degrees) => degrees * (MathF.PI / 180f);

    /// <summary>The x and y of the unit gaze vector, as SRanipal reports gaze.</summary>
    private static Types.Vector2 NormalisedGaze(TestFace f)
    {
        var x = MathF.Tan(Rad(f.YawDeg));
        var y = MathF.Tan(Rad(f.PitchDeg));
        var length = MathF.Sqrt(x * x + y * y + 1f);
        return new Types.Vector2(x / length, y / length);
    }
}
