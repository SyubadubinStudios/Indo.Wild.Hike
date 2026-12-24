namespace IndoWildHike.Core;

/// <summary>Seeded 2D gradient noise in [-1, 1] with fractal and ridged variants.</summary>
public sealed class Noise
{
    private readonly byte[] _perm = new byte[512];

    public Noise(ulong seed)
    {
        var rng = new Rng(seed);
        for (var i = 0; i < 256; i++) _perm[i] = (byte)i;
        for (var i = 255; i > 0; i--)
        {
            var j = rng.Below(i + 1);
            (_perm[i], _perm[j]) = (_perm[j], _perm[i]);
        }
        Array.Copy(_perm, 0, _perm, 256, 256);
    }

    public float Sample(float x, float y)
    {
        var fx = MathF.Floor(x);
        var fy = MathF.Floor(y);
        int xi = (int)fx & 255, yi = (int)fy & 255;
        float dx = x - fx, dy = y - fy;
        float u = dx * dx * dx * (dx * (dx * 6 - 15) + 10), v = dy * dy * dy * (dy * (dy * 6 - 15) + 10);
        int a = _perm[xi] + yi, b = _perm[xi + 1] + yi;
        var top = MathX.Lerp(Gradient(_perm[a], dx, dy), Gradient(_perm[b], dx - 1, dy), u);
        var bottom = MathX.Lerp(Gradient(_perm[a + 1], dx, dy - 1), Gradient(_perm[b + 1], dx - 1, dy - 1), u);
        return MathX.Lerp(top, bottom, v) * 1.41f;
    }

    public float Fractal(float x, float y, int octaves, float gain = 0.5f)
    {
        float sum = 0, amplitude = 1, total = 0;
        for (var i = 0; i < octaves; i++)
        {
            sum += Sample(x, y) * amplitude;
            total += amplitude;
            amplitude *= gain;
            x = x * 2.03f + 17.1f;
            y = y * 2.03f - 9.7f;
        }
        return sum / total;
    }

    /// <summary>Sharp crests in [0, 1], the shape of eroded volcanic ridges.</summary>
    public float Ridged(float x, float y, int octaves)
    {
        float sum = 0, amplitude = 1, total = 0, previous = 1;
        for (var i = 0; i < octaves; i++)
        {
            var n = 1f - MathF.Abs(Sample(x, y));
            n *= n;
            sum += n * amplitude * previous;
            total += amplitude;
            previous = n;
            amplitude *= 0.5f;
            x = x * 2.07f + 31.4f;
            y = y * 2.07f + 11.9f;
        }
        return sum / total;
    }

    private static float Gradient(int hash, float x, float y) => (hash & 7) switch
    {
        0 => x,
        1 => -x,
        2 => y,
        3 => -y,
        4 => (x + y) * 0.7071f,
        5 => (x - y) * 0.7071f,
        6 => (-x + y) * 0.7071f,
        _ => (-x - y) * 0.7071f,
    };
}
