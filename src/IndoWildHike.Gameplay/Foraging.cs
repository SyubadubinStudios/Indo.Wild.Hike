using IndoWildHike.Core;
using IndoWildHike.World;

namespace IndoWildHike.Gameplay;

/// <summary>Scatters things to find beside the trails. The same seed always gives the same valley.</summary>
internal static class Foraging
{
    private static readonly (string Item, string Model, int Count, float Near, float Far)[] Table =
    [
        ("herb", "herb", 26, 2, 7), ("mushroom", "mushroom", 34, 4, 14), ("fern", "fernshoot", 22, 3, 9),
        ("firewood", "branches", 46, 3, 12), ("trash", "trash", 16, 1.4f, 3.5f),
    ];

    public static IEnumerable<Placement> Scatter(WorldData world, ulong seed)
    {
        var rng = new Rng(seed ^ 0xF0A6);
        var trail = world.Region.Trails.Where(t => !t.Hidden).SelectMany(t => t.Points.Zip(t.Points.Skip(1))).ToArray();
        foreach (var (item, model, count, near, far) in Table)
            for (int i = 0, tries = 0; i < count && tries < count * 20; tries++)
            {
                var (a, b) = rng.Pick(trail);
                float t = rng.Next(), side = rng.Range(near, far) * (rng.Chance(0.5f) ? 1 : -1);
                float dx = b[0] - a[0], dz = b[1] - a[1], length = MathF.Sqrt(dx * dx + dz * dz);
                float x = a[0] + dx * t - dz / length * side, z = a[1] + dz * t + dx / length * side;
                if (world.WaterDepth(x, z) > 0 || world.Terrain.SlopeDegrees(x, z) > 32 || world.PlaceAt(x, z)?.Kind == "village") continue;
                if (item == "mushroom" && world.SurfaceAt(x, z) != Surface.Forest) continue;
                yield return new Placement($"{item}-{i++}", "gather", model, x, z, rng.Range(0, 360), 0, item, item == "firewood" ? 2 : 1, null, null, 0);
            }
        // Deadwood is always within reach of a legal camp, so a cold player is never stuck.
        foreach (var camp in world.Region.Pois.Where(p => p.Camp))
            for (var i = 0; i < 7; i++)
            {
                float angle = rng.Range(0, MathF.Tau), r = camp.Radius * rng.Range(0.6f, 1.05f);
                float x = camp.X + MathF.Cos(angle) * r, z = camp.Z + MathF.Sin(angle) * r;
                if (world.WaterDepth(x, z) > 0) continue;
                yield return new Placement($"wood-{camp.Id}-{i}", "gather", "branches", x, z, rng.Range(0, 360), 0, "firewood", 2, null, null, 0);
            }
    }
}
