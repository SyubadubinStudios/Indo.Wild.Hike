using System.Numerics;
using System.Runtime.CompilerServices;

namespace IndoWildHike.Core;

public static class MathX
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Lerp(float a, float b, float t) => a + (b - a) * t;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Saturate(float v) => Math.Clamp(v, 0f, 1f);

    public static float SmoothStep(float edge0, float edge1, float v)
    {
        var t = Saturate((v - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    /// <summary>Moves toward a target at a bounded rate, never overshooting.</summary>
    public static float Approach(float current, float target, float maxDelta) =>
        current < target ? Math.Min(current + maxDelta, target) : Math.Max(current - maxDelta, target);

    /// <summary>Shortest signed angle from one heading to another, in radians.</summary>
    public static float DeltaAngle(float from, float to)
    {
        var delta = (to - from) % MathF.Tau;
        if (delta > MathF.PI) delta -= MathF.Tau;
        else if (delta < -MathF.PI) delta += MathF.Tau;
        return delta;
    }

    public static float DistanceXZ(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>Heading in radians whose forward vector is (sin, cos) on XZ, matching the renderer.</summary>
    public static float Heading(Vector3 from, Vector3 to) => MathF.Atan2(to.X - from.X, to.Z - from.Z);

    public static (float Distance, float T) DistanceToSegment(float px, float pz, float ax, float az, float bx, float bz)
    {
        float dx = bx - ax, dz = bz - az;
        var lengthSq = dx * dx + dz * dz;
        var t = lengthSq < 1e-6f ? 0f : Saturate(((px - ax) * dx + (pz - az) * dz) / lengthSq);
        float qx = ax + dx * t - px, qz = az + dz * t - pz;
        return (MathF.Sqrt(qx * qx + qz * qz), t);
    }
}
