using System.Numerics;

namespace IndoWildHike.Core;

/// <summary>
/// xoshiro128** generator. Unlike <see cref="Random"/>, its sequence is ours to guarantee,
/// which the baked world, saves and tests rely on.
/// </summary>
public sealed class Rng
{
    private uint _a, _b, _c, _d;

    public Rng(ulong seed)
    {
        _a = (uint)Mix(ref seed);
        _b = (uint)Mix(ref seed);
        _c = (uint)Mix(ref seed);
        _d = (uint)Mix(ref seed) | 1u;
    }

    private Rng(uint a, uint b, uint c, uint d) => (_a, _b, _c, _d) = (a, b, c, d);

    public (uint A, uint B, uint C, uint D) State => (_a, _b, _c, _d);

    public static Rng Restore((uint A, uint B, uint C, uint D) state) => new(state.A, state.B, state.C, state.D);

    public uint NextUInt()
    {
        var result = BitOperations.RotateLeft(_b * 5, 7) * 9;
        var t = _b << 9;
        _c ^= _a;
        _d ^= _b;
        _b ^= _c;
        _a ^= _d;
        _c ^= t;
        _d = BitOperations.RotateLeft(_d, 11);
        return result;
    }

    /// <summary>Uniform in [0, 1).</summary>
    public float Next() => (NextUInt() >> 8) * (1f / (1 << 24));

    public float Range(float min, float max) => min + (max - min) * Next();

    /// <summary>Uniform integer in [0, max).</summary>
    public int Below(int max) => (int)(((ulong)NextUInt() * (uint)max) >> 32);

    public bool Chance(float probability) => Next() < probability;

    public T Pick<T>(IReadOnlyList<T> items) => items[Below(items.Count)];

    private static ulong Mix(ref ulong state)
    {
        state += 0x9E3779B97F4A7C15;
        var z = state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
        return z ^ (z >> 31);
    }
}
