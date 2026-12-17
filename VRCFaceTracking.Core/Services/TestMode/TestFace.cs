using VRCFaceTracking.Core.Params.Expressions;

namespace VRCFaceTracking.Core.Services;

/// <summary>
/// The face test mode wants on the avatar, before any tracker has looked at it: what a
/// perfect tracker would report. The simulated trackers (<see cref="SimulatedTrackers"/>)
/// read it the way their sensors would and hand on what their modules make of that.
///
/// Conventions: <see cref="OpenLeft"/>/<see cref="OpenRight"/> are the lids alone (1 = open
/// as usual, 0 = shut); squint, widen and cheek raise are their own shapes, as on a real face.
/// Gaze is an angle in degrees, + = the avatar looks to its right / up. Left and right are
/// the avatar's own, so the avatar in a mirror moves the way you push the stick.
/// </summary>
public sealed class TestFace
{
    public const float MaxGazeDegrees = 45f;

    public readonly float[] Shapes = new float[(int)UnifiedExpressions.Max + 1];

    public float OpenLeft = 1f;
    public float OpenRight = 1f;

    /// <summary>Gaze, degrees. + = looking to the avatar's right.</summary>
    public float YawDeg;

    /// <summary>Gaze, degrees. + = looking up.</summary>
    public float PitchDeg;

    /// <summary>Pupil dilation, 0 = smallest, 1 = widest.</summary>
    public float Pupil = 0.5f;

    public float this[UnifiedExpressions shape]
    {
        get => Shapes[(int)shape];
        set => Shapes[(int)shape] = value;
    }

    /// <summary>Sets every shape given to <paramref name="value"/>.</summary>
    public TestFace Set(float value, params UnifiedExpressions[] shapes)
    {
        foreach (var shape in shapes)
        {
            Shapes[(int)shape] = value;
        }
        return this;
    }

    /// <summary>Raises every shape given to at least <paramref name="value"/>.</summary>
    public void Raise(float value, params UnifiedExpressions[] shapes)
    {
        foreach (var shape in shapes)
        {
            if (Shapes[(int)shape] < value)
            {
                Shapes[(int)shape] = value;
            }
        }
    }

    public TestFace Eyes(float open)
    {
        OpenLeft = open;
        OpenRight = open;
        return this;
    }

    public void Reset()
    {
        Array.Clear(Shapes);
        OpenLeft = 1f;
        OpenRight = 1f;
        YawDeg = 0f;
        PitchDeg = 0f;
        Pupil = 0.5f;
    }

    public void CopyFrom(TestFace other)
    {
        other.Shapes.AsSpan().CopyTo(Shapes);
        OpenLeft = other.OpenLeft;
        OpenRight = other.OpenRight;
        YawDeg = other.YawDeg;
        PitchDeg = other.PitchDeg;
        Pupil = other.Pupil;
    }

    /// <summary>
    /// Moves this face toward <paramref name="target"/> the way a tracker's filter does: a
    /// new face settles in about a tenth of a second instead of snapping, the eyes faster.
    /// </summary>
    public void EaseToward(TestFace target, float dt)
    {
        var k = Ease(dt, 0.06f);
        var kGaze = Ease(dt, 0.03f);

        for (var i = 0; i < Shapes.Length; i++)
        {
            Shapes[i] += (target.Shapes[i] - Shapes[i]) * k;
        }

        OpenLeft += (target.OpenLeft - OpenLeft) * k;
        OpenRight += (target.OpenRight - OpenRight) * k;
        Pupil += (target.Pupil - Pupil) * k;
        YawDeg += (target.YawDeg - YawDeg) * kGaze;
        PitchDeg += (target.PitchDeg - PitchDeg) * kGaze;
    }

    private static float Ease(float dt, float timeConstant) =>
        dt <= 0f ? 0f : 1f - MathF.Exp(-dt / timeConstant);
}
