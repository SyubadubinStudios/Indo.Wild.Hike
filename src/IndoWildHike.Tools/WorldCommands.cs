using System.Diagnostics;
using System.Numerics;
using IndoWildHike.Gameplay;
using IndoWildHike.World;

namespace IndoWildHike.Tools;

internal static class WorldCommands
{
    public static int Bake(string regionId)
    {
        var directory = RegionDirectory(regionId);
        var timer = Stopwatch.StartNew();
        var world = TerrainBaker.Bake(LoadRegion(directory));
        var path = Path.Combine(directory, "terrain.iwh");
        using (var output = File.Create(path)) world.Write(output);
        Console.WriteLine($"Baked {regionId}: {world.Plants.Count(p => p.IsTree)} trees, {world.Plants.Count(p => !p.IsTree)} undergrowth, " +
                          $"{new FileInfo(path).Length / 1024} KiB in {timer.Elapsed.TotalSeconds:F1} s");
        foreach (var poi in world.Region.Pois)
            Console.WriteLine($"  {poi.Id,-14} ground {world.Ground(poi.X, poi.Z),6:F1} m  slope {world.Terrain.SlopeDegrees(poi.X, poi.Z),4:F1} deg  water {world.WaterDepth(poi.X, poi.Z):F1} m");
        foreach (var trail in world.Region.Trails) Console.WriteLine($"  trail {trail.Id,-12} steepest {Steepest(world, trail):F0} deg");
        return 0;
    }

    /// <summary>What an author can break without the compiler noticing. Exit code 1 when anything is wrong.</summary>
    public static int Validate(string regionId)
    {
        var directory = RegionDirectory(regionId);
        using var baked = File.OpenRead(Path.Combine(directory, "terrain.iwh"));
        var world = WorldData.Read(LoadRegion(directory), baked);
        var content = GameContent.Load();
        var problems = content.Validate(world.Region).ToList();

        // The player's steepest walkable slope is 52 degrees; trails should stay comfortable.
        problems.AddRange(world.Region.Trails.Where(t => Steepest(world, t) > 42).Select(t => $"trail {t.Id}: {Steepest(world, t):F0} degrees is too steep"));
        problems.AddRange(world.Region.Pois.Where(p => MathF.Abs(world.Ground(p.X, p.Z) - p.Y) > 0.5f).Select(p => $"place {p.Id}: the baked ground is at {world.Ground(p.X, p.Z):F1}, not {p.Y}. Run bake."));

        var assets = Path.Combine(directory, "..", "..", "src", "IndoWildHike.Renderer", "wwwroot", "assets", "models");
        var models = Directory.EnumerateFiles(assets, "*.glb", SearchOption.AllDirectories).Select(f => Path.GetFileNameWithoutExtension(f)!).ToHashSet();
        problems.AddRange(content.Npcs.Keys.Concat(content.Species.Keys).Where(id => !models.Contains(id)).Select(id => $"model {id}.glb is missing"));

        foreach (var problem in problems) Console.Error.WriteLine(problem);
        Console.WriteLine(problems.Count == 0 ? $"{regionId}: no problems" : $"{regionId}: {problems.Count} problems");
        return problems.Count == 0 ? 0 : 1;
    }

    private static float Steepest(WorldData world, Trail trail)
    {
        var path = TerrainBaker.DensifyTrail(trail);
        return MathF.Atan(path.Zip(path.Skip(1), (a, b) =>
            MathF.Abs(world.Ground(b.X, b.Z) - world.Ground(a.X, a.Z)) / Math.Max(0.1f, Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z)))).Max()) * 57.3f;
    }

    public static int Export(string regionId, string output)
    {
        var directory = RegionDirectory(regionId);
        using var baked = File.OpenRead(Path.Combine(directory, "terrain.iwh"));
        var world = WorldData.Read(LoadRegion(directory), baked);
        Directory.CreateDirectory(output);
        File.Copy(Path.Combine(directory, "region.json"), Path.Combine(output, "region.json"), overwrite: true);
        File.WriteAllBytes(Path.Combine(output, "heights.bin"), world.PackHeights());
        File.WriteAllBytes(Path.Combine(output, "splat.bin"), world.Splat);
        File.WriteAllBytes(Path.Combine(output, "plants.bin"), world.PackPlants());
        File.WriteAllBytes(Path.Combine(output, "river.bin"), world.PackRiver());
        return 0;
    }

    public static int Preview(string regionId, string output)
    {
        var directory = RegionDirectory(regionId);
        using var baked = File.OpenRead(Path.Combine(directory, "terrain.iwh"));
        var world = WorldData.Read(LoadRegion(directory), baked);
        const int n = 1000;
        var pixels = new byte[n * n * 3];
        var sun = Vector3.Normalize(new Vector3(-0.6f, 0.7f, -0.5f));
        Vector3[] palette = [new(70, 84, 48), new(128, 146, 74), new(122, 118, 112), new(150, 98, 62), new(140, 136, 124), new(52, 98, 132)];
        Parallel.For(0, n, row =>
        {
            for (var column = 0; column < n; column++)
            {
                var x = (column + 0.5f) * world.Region.Size / n - world.Region.Size / 2;
                var z = (row + 0.5f) * world.Region.Size / n - world.Region.Size / 2;
                var light = 0.35f + 0.85f * Math.Max(0, Vector3.Dot(world.Terrain.Normal(x, z), sun));
                var height = world.Ground(x, z);
                if (height % 25 < 0.9f) light *= 0.8f;
                var color = palette[(int)world.SurfaceAt(x, z)] * light;
                var i = (row * n + column) * 3;
                (pixels[i], pixels[i + 1], pixels[i + 2]) = ((byte)Math.Min(255, color.X), (byte)Math.Min(255, color.Y), (byte)Math.Min(255, color.Z));
            }
        });
        foreach (var plant in world.Plants.Where(p => p.IsTree))
        {
            int px = (int)((plant.X / world.Region.Size + 0.5f) * n), pz = (int)((plant.Z / world.Region.Size + 0.5f) * n);
            var i = (Math.Clamp(pz, 0, n - 1) * n + Math.Clamp(px, 0, n - 1)) * 3;
            (pixels[i], pixels[i + 1], pixels[i + 2]) = plant.Kind == PlantKind.Bamboo ? ((byte)150, (byte)190, (byte)60) : ((byte)26, (byte)54, (byte)28);
        }
        foreach (var poi in world.Region.Pois)
            for (var a = 0; a < 360; a += 3)
            {
                int px = (int)((poi.X / world.Region.Size + 0.5f) * n + MathF.Cos(a / 57.3f) * 8), pz = (int)((poi.Z / world.Region.Size + 0.5f) * n + MathF.Sin(a / 57.3f) * 8);
                var i = (Math.Clamp(pz, 0, n - 1) * n + Math.Clamp(px, 0, n - 1)) * 3;
                (pixels[i], pixels[i + 1], pixels[i + 2]) = (255, 220, 40);
            }
        using var stream = File.Create(output);
        stream.Write("P6\n1000 1000\n255\n"u8);
        stream.Write(pixels);
        return 0;
    }

    private static RegionDefinition LoadRegion(string directory)
    {
        using var json = File.OpenRead(Path.Combine(directory, "region.json"));
        return RegionDefinition.Parse(json);
    }

    private static string RegionDirectory(string regionId)
    {
        for (var directory = new DirectoryInfo(Environment.CurrentDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "worlds", regionId);
            if (File.Exists(Path.Combine(candidate, "region.json"))) return candidate;
        }
        throw new DirectoryNotFoundException($"No worlds/{regionId}/region.json found above {Environment.CurrentDirectory}.");
    }
}
