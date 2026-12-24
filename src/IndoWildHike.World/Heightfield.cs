using System.Numerics;
using IndoWildHike.Core;

namespace IndoWildHike.World;

/// <summary>Square grid of heights centred on the origin, sampled bilinearly in world metres.</summary>
public sealed class Heightfield(int resolution, float size, float[] heights)
{
    public int Resolution { get; } = resolution;
    public float Size { get; } = size;
    public float Cell { get; } = size / (resolution - 1);
    public float[] Heights { get; } = heights;

    public float this[int x, int z]
    {
        get => Heights[z * Resolution + x];
        set => Heights[z * Resolution + x] = value;
    }

    public float WorldX(int x) => x * Cell - Size * 0.5f;

    public float Sample(float worldX, float worldZ)
    {
        var max = Resolution - 1.001f;
        var fx = Math.Clamp((worldX + Size * 0.5f) / Cell, 0, max);
        var fz = Math.Clamp((worldZ + Size * 0.5f) / Cell, 0, max);
        int x = (int)fx, z = (int)fz;
        float tx = fx - x, tz = fz - z;
        var row = z * Resolution + x;
        return MathX.Lerp(
            MathX.Lerp(Heights[row], Heights[row + 1], tx),
            MathX.Lerp(Heights[row + Resolution], Heights[row + Resolution + 1], tx), tz);
    }

    public Vector3 Normal(float x, float z)
    {
        var step = Cell;
        return Vector3.Normalize(new Vector3(
            Sample(x - step, z) - Sample(x + step, z), 2 * step, Sample(x, z - step) - Sample(x, z + step)));
    }

    /// <summary>Slope in degrees from horizontal.</summary>
    public float SlopeDegrees(float x, float z) => MathF.Acos(Math.Clamp(Normal(x, z).Y, -1f, 1f)) * (180f / MathF.PI);
}
