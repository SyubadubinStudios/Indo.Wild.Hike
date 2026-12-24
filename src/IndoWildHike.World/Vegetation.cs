using IndoWildHike.Core;

namespace IndoWildHike.World;

/// <summary>Places plants on a jittered grid, so spacing is natural and no quadratic distance check is needed.</summary>
internal static class Vegetation
{
    private const float TreeSpacing = 9f;
    private const float UndergrowthSpacing = 6.5f;

    public static PlantInstance[] Scatter(RegionDefinition region, Heightfield field, byte[] splat, RiverSample[] river)
    {
        var plants = new List<PlantInstance>(60_000);
        var rng = new Rng(region.Seed ^ 0xF55);
        var clumps = new Noise(region.Seed ^ 0x166);
        ScatterLayer(TreeSpacing, trees: true);
        ScatterLayer(UndergrowthSpacing, trees: false);
        return [.. plants];

        void ScatterLayer(float spacing, bool trees)
        {
            var count = (int)(region.Size / spacing);
            for (var zi = 0; zi < count; zi++)
                for (var xi = 0; xi < count; xi++)
                {
                    var x = (xi + rng.Next()) * spacing - region.Size / 2;
                    var z = (zi + rng.Next()) * spacing - region.Size / 2;
                    float roll = rng.Next(), pick = rng.Next(), size = rng.Next();
                    byte yaw = (byte)rng.Below(256), variant = (byte)rng.Below(256);
                    if (MathF.Abs(x) > 990 || MathF.Abs(z) > 990) continue;

                    var ground = GroundAt(splat, region.Size, x, z);
                    if (ground.Bed > 0.25f || ground.Trail > (trees ? 0.12f : 0.35f)) continue;
                    if (field.Sample(x, z) < region.Lake.Level + 0.3f && Near(x, z, region.Lake.X, region.Lake.Z, region.Lake.Radius * 1.25f)) continue;
                    if (NearStructure(region, x, z, trees)) continue;
                    var settlement = Settlement(region, x, z);
                    if (settlement is null && InsidePad(region, x, z, trees ? 0.95f : 0.7f)) continue;

                    var slope = field.SlopeDegrees(x, z);
                    var height = field.Sample(x, z);
                    var clump = clumps.Fractal(x * 0.012f, z * 0.012f, 3);
                    var kind = settlement is not null ? PickGarden(settlement, trees, roll, pick) : trees
                        ? PickTree(region, x, z, height, slope, ground.Grass, clump, roll, pick)
                        : PickUndergrowth(height, slope, ground, clump, roll, pick);
                    if (kind is null) continue;
                    var scale = trees ? MathX.Lerp(0.72f, 1.35f, size * size) : MathX.Lerp(0.65f, 1.4f, size);
                    plants.Add(new PlantInstance((short)(x * 32), (short)(z * 32), kind.Value, yaw, (byte)((scale - 0.5f) * 128), variant));
                }
        }
    }

    private static PlantKind? PickTree(RegionDefinition region, float x, float z, float height, float slope, float grass, float clump, float roll, float pick)
    {
        if (slope > 46) return null;
        var bamboo = 0f;
        var mossy = 0f;
        foreach (var biome in region.Biomes)
        {
            var d = MathF.Sqrt((x - biome.X) * (x - biome.X) + (z - biome.Z) * (z - biome.Z)) / biome.Radius;
            var weight = 1 - MathX.SmoothStep(0.7f, 1.05f, d + clump * 0.3f);
            if (biome.Kind == "bamboo") bamboo = Math.Max(bamboo, weight);
            if (biome.Kind == "mossy") mossy = Math.Max(mossy, weight);
        }
        if (roll < bamboo * 0.8f) return PlantKind.Bamboo;
        var density = 0.68f + clump * 0.45f - grass * 0.62f - MathX.SmoothStep(250, 420, height) * 0.45f + mossy * 0.15f;
        if (roll > density) return null;
        if (mossy > 0.4f && pick < 0.12f) return PlantKind.DeadTree;
        return pick switch
        {
            < 0.42f => height > 330 ? PlantKind.Puspa : PlantKind.Rasamala,
            < 0.76f => PlantKind.Puspa,
            < 0.92f => PlantKind.TreeFern,
            _ => height < 200 ? PlantKind.Banana : PlantKind.TreeFern,
        };
    }

    private static PlantKind? PickUndergrowth(float height, float slope, (float Grass, float Rock, float Trail, float Bed) ground, float clump, float roll, float pick)
    {
        if (ground.Rock > 0.5f || slope > 44) return roll < 0.16f ? (pick < 0.4f ? PlantKind.Boulder : PlantKind.Stone) : null;
        if (ground.Grass > 0.5f) return roll < 0.55f + clump * 0.4f ? (pick < 0.86f ? PlantKind.AlangAlang : PlantKind.Stone) : null;
        if (roll > 0.52f + clump * 0.35f) return null;
        return pick switch
        {
            < 0.55f => PlantKind.FernBush,
            < 0.86f => PlantKind.Shrub,
            < 0.93f => PlantKind.Stone,
            < 0.96f => PlantKind.Boulder,
            _ => height < 260 ? PlantKind.Log : PlantKind.FernBush,
        };
    }

    /// <summary>What grows among houses: banana and shade trees in a tended village, whatever moves in once people leave.</summary>
    private static PlantKind? PickGarden(Poi settlement, bool trees, float roll, float pick)
    {
        var abandoned = settlement.Kind == "ruins";
        if (trees) return roll > (abandoned ? 0.2f : 0.13f) ? null : pick < 0.62f ? PlantKind.Banana : pick < 0.8f ? PlantKind.TreeFern : PlantKind.Puspa;
        if (roll > (abandoned ? 0.7f : 0.2f)) return null;
        return pick < 0.45f ? PlantKind.FernBush : pick < 0.75f ? PlantKind.Shrub : abandoned ? PlantKind.AlangAlang : PlantKind.Stone;
    }

    private static Poi? Settlement(RegionDefinition region, float x, float z)
    {
        foreach (var poi in region.Pois)
            if (poi.Kind is "village" or "ruins" && Near(x, z, poi.X, poi.Z, poi.Radius)) return poi;
        return null;
    }

    private static bool NearStructure(RegionDefinition region, float x, float z, bool tree)
    {
        foreach (var structure in region.Structures)
        {
            var clear = structure.Model switch
            {
                "cave" => 24f, "cliff" => 17f, "banyan" => 9f, "house_a" or "house_b" or "ruin_a" or "ruin_b" => 5.2f,
                "warung" => 4.5f, "leuit" or "leuit_ruin" or "shrine" or "tent" => 3.2f, _ => 1.4f,
            };
            if (Near(x, z, structure.X, structure.Z, clear + (tree ? 1.2f : 0))) return true;
        }
        return false;
    }

    private static bool Near(float x, float z, float cx, float cz, float radius) => (x - cx) * (x - cx) + (z - cz) * (z - cz) < radius * radius;

    private static bool InsidePad(RegionDefinition region, float x, float z, float factor)
    {
        foreach (var poi in region.Pois)
            if (poi.Kind is not ("meadow" or "forest") && Near(x, z, poi.X, poi.Z, poi.Radius * factor)) return true;
        return false;
    }

    private static (float Grass, float Rock, float Trail, float Bed) GroundAt(byte[] splat, float size, float x, float z)
    {
        const int n = WorldData.SplatResolution;
        var u = Math.Clamp((int)((x / size + 0.5f) * n), 0, n - 1);
        var v = Math.Clamp((int)((z / size + 0.5f) * n), 0, n - 1);
        var i = (v * n + u) * 4;
        return (splat[i] / 255f, splat[i + 1] / 255f, splat[i + 2] / 255f, splat[i + 3] / 255f);
    }
}
