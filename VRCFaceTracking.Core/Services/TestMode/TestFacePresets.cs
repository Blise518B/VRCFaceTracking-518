using static VRCFaceTracking.Core.Params.Expressions.UnifiedExpressions;

namespace VRCFaceTracking.Core.Services;

/// <summary>One fixed face for test mode.</summary>
public sealed record TestFacePreset(string Key, string Name, string Glyph, string Detail, Action<TestFace> Build);

/// <summary>
/// The fixed faces of the Test mode page. Each is written as a real face would show it (a
/// smile raises the cheeks and narrows the eyes a little), not as one tracker's dialect: the
/// simulated tracker decides what of it reaches the avatar.
/// </summary>
public static class TestFacePresets
{
    public static readonly TestFacePreset Neutral = new("neutral", "Neutral", "😐", "relaxed, eyes open", _ => { });

    public static readonly IReadOnlyList<TestFacePreset> All = new[]
    {
        Neutral,
        new TestFacePreset("smile", "Smile", "🙂", "corners up, cheeks a little", f =>
        {
            f.Set(0.7f, MouthCornerPullLeft, MouthCornerPullRight);
            f.Set(0.5f, MouthCornerSlantLeft, MouthCornerSlantRight);
            f.Set(0.4f, CheekSquintLeft, CheekSquintRight);
            f.Set(0.2f, EyeSquintLeft, EyeSquintRight);
            f.Eyes(0.85f);
        }),
        new TestFacePreset("grin", "Big grin", "😁", "teeth, cheeks up, eyes narrow", f =>
        {
            f.Set(1f, MouthCornerPullLeft, MouthCornerPullRight);
            f.Set(0.8f, MouthCornerSlantLeft, MouthCornerSlantRight, CheekSquintLeft, CheekSquintRight);
            f.Set(0.45f, MouthUpperUpLeft, MouthUpperUpRight, MouthLowerDownLeft, MouthLowerDownRight);
            f.Set(0.3f, MouthStretchLeft, MouthStretchRight, MouthDimpleLeft, MouthDimpleRight);
            f.Set(0.2f, JawOpen);
            f.Set(0.5f, EyeSquintLeft, EyeSquintRight);
            f.Eyes(0.6f);
        }),
        new TestFacePreset("sad", "Sad", "🙁", "corners down, inner brows up", f =>
        {
            f.Set(0.8f, MouthFrownLeft, MouthFrownRight);
            f.Set(0.7f, BrowInnerUpLeft, BrowInnerUpRight);
            f.Set(0.3f, BrowPinchLeft, BrowPinchRight);
            f.Set(0.4f, MouthRaiserLower);
            f.Set(0.2f, MouthStretchLeft, MouthStretchRight);
            f.Eyes(0.8f);
        }),
        new TestFacePreset("angry", "Angry", "😠", "brows down, lips pressed", f =>
        {
            f.Set(0.9f, BrowLowererLeft, BrowLowererRight, BrowPinchLeft, BrowPinchRight);
            f.Set(0.5f, EyeSquintLeft, EyeSquintRight, MouthTightenerLeft, MouthTightenerRight);
            f.Set(0.6f, MouthPressLeft, MouthPressRight);
            f.Set(0.4f, MouthFrownLeft, MouthFrownRight);
            f.Set(0.3f, NoseSneerLeft, NoseSneerRight);
            f.Eyes(0.75f);
        }),
        new TestFacePreset("surprised", "Surprised", "😮", "brows up, eyes wide, jaw open", f =>
        {
            f.Set(1f, BrowInnerUpLeft, BrowInnerUpRight, BrowOuterUpLeft, BrowOuterUpRight);
            f.Set(0.9f, EyeWideLeft, EyeWideRight);
            f.Set(0.5f, JawOpen);
            f.Set(0.2f, LipFunnelUpperLeft, LipFunnelUpperRight, LipFunnelLowerLeft, LipFunnelLowerRight);
        }),
        new TestFacePreset("ooh", "Ooh", "😲", "round open mouth", f =>
        {
            f.Set(0.65f, JawOpen);
            f.Set(0.7f, LipFunnelUpperLeft, LipFunnelUpperRight, LipFunnelLowerLeft, LipFunnelLowerRight);
            f.Set(0.25f, LipPuckerUpperLeft, LipPuckerUpperRight, LipPuckerLowerLeft, LipPuckerLowerRight);
            f.Set(0.6f, BrowInnerUpLeft, BrowInnerUpRight, BrowOuterUpLeft, BrowOuterUpRight);
            f.Set(0.5f, EyeWideLeft, EyeWideRight);
        }),
        new TestFacePreset("aah", "Aah", "😃", "jaw wide open", f =>
        {
            f.Set(1f, JawOpen);
            f.Set(0.3f, MouthLowerDownLeft, MouthLowerDownRight);
            f.Set(0.2f, MouthUpperUpLeft, MouthUpperUpRight);
        }),
        new TestFacePreset("closed", "Eyes closed", "😌", "both lids shut", f => f.Eyes(0f)),
        new TestFacePreset("winkL", "Wink left", "😉", "left eye shut, smirk", f =>
        {
            f.OpenLeft = 0f;
            f.Set(0.5f, EyeSquintLeft, CheekSquintLeft);
            f.Set(0.6f, MouthCornerPullLeft);
            f.Set(0.4f, MouthCornerSlantLeft);
            f.Set(0.3f, BrowLowererLeft);
        }),
        new TestFacePreset("winkR", "Wink right", "😉", "right eye shut, smirk", f =>
        {
            f.OpenRight = 0f;
            f.Set(0.5f, EyeSquintRight, CheekSquintRight);
            f.Set(0.6f, MouthCornerPullRight);
            f.Set(0.4f, MouthCornerSlantRight);
            f.Set(0.3f, BrowLowererRight);
        }),
        new TestFacePreset("sleepy", "Sleepy", "😪", "lids half down", f =>
        {
            f.Eyes(0.35f);
            f.Set(0.15f, BrowLowererLeft, BrowLowererRight);
            f.Set(0.08f, JawOpen);
        }),
        new TestFacePreset("squint", "Suspicious", "🤨", "squint, one brow down", f =>
        {
            f.Set(0.8f, EyeSquintLeft, EyeSquintRight);
            f.Eyes(0.45f);
            f.Set(0.6f, BrowLowererLeft, BrowPinchLeft);
            f.Set(0.4f, BrowOuterUpRight);
            f.Set(0.35f, MouthPressLeft, MouthPressRight);
            f.Set(0.3f, MouthCornerPullRight, MouthCornerSlantRight);
        }),
        new TestFacePreset("smug", "Smug", "😏", "one-sided smile, half lids", f =>
        {
            f.Set(0.65f, MouthCornerPullRight, MouthCornerSlantRight);
            f.Set(0.35f, MouthDimpleRight, CheekSquintRight);
            f.Set(0.3f, BrowOuterUpLeft, BrowInnerUpLeft);
            f.Eyes(0.6f);
        }),
        new TestFacePreset("kiss", "Kiss", "😘", "lips puckered", f =>
        {
            f.Set(0.9f, LipPuckerUpperLeft, LipPuckerUpperRight, LipPuckerLowerLeft, LipPuckerLowerRight);
            f.Set(0.3f, LipFunnelUpperLeft, LipFunnelUpperRight, LipFunnelLowerLeft, LipFunnelLowerRight);
            f.Set(0.25f, CheekSuckLeft, CheekSuckRight);
            f.Eyes(0.5f);
        }),
        new TestFacePreset("tongue", "Tongue out", "😛", "jaw open, tongue out", f =>
        {
            f.Set(0.4f, JawOpen);
            f.Set(1f, TongueOut);
            f.Set(0.2f, TongueDown);
            f.Set(0.3f, MouthCornerPullLeft, MouthCornerPullRight);
        }),
        new TestFacePreset("puff", "Cheek puff", "🐡", "both cheeks blown up", f =>
        {
            f.Set(1f, CheekPuffLeft, CheekPuffRight);
            f.Set(0.4f, MouthPressLeft, MouthPressRight);
            f.Set(0.2f, MouthClosed);
        }),
        new TestFacePreset("disgust", "Disgust", "🤢", "nose up, upper lip up", f =>
        {
            f.Set(0.9f, NoseSneerLeft, NoseSneerRight);
            f.Set(0.6f, MouthUpperUpLeft, MouthUpperUpRight);
            f.Set(0.5f, BrowLowererLeft, BrowLowererRight);
            f.Set(0.4f, EyeSquintLeft, EyeSquintRight);
            f.Set(0.3f, MouthFrownLeft, MouthFrownRight, CheekSquintLeft, CheekSquintRight);
            f.Eyes(0.7f);
        }),
        new TestFacePreset("grimace", "Grimace", "😬", "teeth clenched, stretched", f =>
        {
            f.Set(0.8f, MouthStretchLeft, MouthStretchRight);
            f.Set(0.6f, MouthUpperUpLeft, MouthUpperUpRight, MouthLowerDownLeft, MouthLowerDownRight);
            f.Set(0.4f, MouthTightenerLeft, MouthTightenerRight, EyeSquintLeft, EyeSquintRight);
            f.Set(0.3f, BrowPinchLeft, BrowPinchRight);
            f.Eyes(0.7f);
        }),
    };
}
