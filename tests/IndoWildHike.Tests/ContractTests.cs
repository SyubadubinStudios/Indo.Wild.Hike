using System.Text.Json;
using IndoWildHike.AI;
using IndoWildHike.Gameplay;
using IndoWildHike.World;
using Xunit;

namespace IndoWildHike.Tests;

/// <summary>
/// C# and TypeScript never see each other's types, so both sides are held to the same committed bytes in tests/Contracts.
/// After a deliberate format change, run these with IWH_UPDATE_CONTRACTS=1 and then the renderer tests (npm test).
/// </summary>
public sealed class ContractTests
{
    [Fact]
    public void Snapshots_keep_the_byte_layout_the_renderer_decodes()
    {
        var weather = new Weather { Hour = 17.5f, Cloud = 0.25f, Rain = 0.5f, Fog = 0.75f, Surge = 0.125f, Wind = 0.375f };
        EntityState[] entities =
        [
            new(1, 3, Clip.Walk, AgentFlags.Lantern | AgentFlags.Companion, 10.5f, 64, -20.25f, 1.5f, 1.25f),
            new(230, 14, Clip.Roar, AgentFlags.Spirit, -300, 128.5f, 512, -3, 0),
        ];
        List<RendererEvent> events = [new("sound") { Name = "gong", Volume = 0.5f }, new("teleport") { X = 1, Y = 2, Z = 3, Yaw = 0.5f }];
        Matches("snapshot.bin", SnapshotWriter.Write(weather, 0.5f, new Frame(0.25f, 0.75f, 0.875f, true, false, Clip.Sit), entities, events));
    }

    [Fact]
    public void Terrain_heights_and_water_mean_the_same_on_both_sides()
    {
        // Baking differs in the last digit between systems. The renderer's tests read these same files everywhere.
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Terrain is baked on Windows.");
        var region = WorldData.Load("lembah-kabut").Region;
        // A coarse bake is enough: the point is the format and the interpolation, not the detail.
        var world = TerrainBaker.Bake(region, 129);
        Matches("heights.bin", world.PackHeights());
        Matches("river.bin", world.PackRiver());
        var samples = new List<float[]>();
        for (var i = 0; i < 60; i++)
        {
            float x = -930 + i * 31.7f, z = 900 - i * 61.3f % 1800;
            samples.Add([x, z, world.Ground(x, z), world.WaterDepth(x, z)]);
        }
        samples.Add([region.Lake.X, region.Lake.Z, world.Ground(region.Lake.X, region.Lake.Z), world.WaterDepth(region.Lake.X, region.Lake.Z)]);
        Matches("terrain-samples.json", JsonSerializer.SerializeToUtf8Bytes(new { region = new { size = region.Size, lake = new { x = region.Lake.X, z = region.Lake.Z, radius = region.Lake.Radius, level = region.Lake.Level } }, samples }));
    }

    [Fact]
    public void Reports_written_by_the_renderer_are_understood()
    {
        // Written by protocol.test.ts from the same values.
        var report = IndoWildHike.Physics.PlayerReport.Read(File.ReadAllBytes(Path.Combine(Folder, "report.bin")));
        Assert.Equal((12.5f, 90f, -300.25f), (report.Position.X, report.Position.Y, report.Position.Z));
        Assert.Equal((1.5f, -1f, 0.25f, 3.5f, 0.5f, 6f), (report.Yaw, report.CameraYaw, report.CameraPitch, report.Speed, report.WaterDepth, report.Impact));
        Assert.Equal((IndoWildHike.Physics.MoveMode.Climb, (IndoWildHike.Physics.MoveFlags)5), (report.Mode, report.Flags));
    }

    private static string Folder
    {
        get
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "tests", "Contracts"))) return Path.Combine(d.FullName, "tests", "Contracts");
            throw new DirectoryNotFoundException("tests/Contracts");
        }
    }

    private static void Matches(string name, byte[] actual)
    {
        var path = Path.Combine(Folder, name);
        if (Environment.GetEnvironmentVariable("IWH_UPDATE_CONTRACTS") == "1") File.WriteAllBytes(path, actual);
        Assert.True(File.ReadAllBytes(path).AsSpan().SequenceEqual(actual), $"{name} changed. If that was the intention, update the contract and the TypeScript side.");
    }
}
