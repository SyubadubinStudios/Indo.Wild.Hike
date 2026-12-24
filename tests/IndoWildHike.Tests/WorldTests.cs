using IndoWildHike.AI;
using IndoWildHike.Core;
using IndoWildHike.World;
using Xunit;

namespace IndoWildHike.Tests;

public sealed class WorldTests(ValleyFixture valley) : IClassFixture<ValleyFixture>
{
    [Fact]
    public void Baking_is_deterministic_and_matches_the_committed_terrain()
    {
        // The game ships the baked file. Maths libraries differ in the last digit, and erosion amplifies that.
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Terrain is baked on Windows.");
        var baked = TerrainBaker.Bake(valley.World.Region);
        Assert.Equal(valley.World.PackHeights(), baked.PackHeights());
        Assert.Equal(valley.World.PackPlants(), baked.PackPlants());
    }

    [Fact]
    public void Every_place_is_dry_level_ground()
    {
        Assert.All(valley.World.Region.Pois, poi =>
        {
            Assert.Equal(0, valley.World.WaterDepth(poi.X, poi.Z));
            Assert.InRange(valley.World.Terrain.SlopeDegrees(poi.X, poi.Z), 0, 12);
        });
    }

    [Fact]
    public void No_tree_grows_inside_a_building()
    {
        foreach (var structure in valley.World.Region.Structures.Where(s => s.Model.StartsWith("house") || s.Model.StartsWith("ruin")))
            Assert.DoesNotContain(valley.World.Plants, p => p.IsTree && MathF.Abs(p.X - structure.X) < 4 && MathF.Abs(p.Z - structure.Z) < 4);
    }

    [Theory]
    [InlineData("cikabut", "bridge")]
    [InlineData("far-bank", "lake-camp")]
    [InlineData("lake-camp", "waterfall")]
    [InlineData("waterfall", "banyan")]
    [InlineData("banyan", "suwung")]
    [InlineData("suwung", "cave")]
    [InlineData("meadow", "summit")]
    public void Every_leg_of_the_expedition_can_be_walked(string from, string to)
    {
        Poi a = valley.World.Region.Poi(from), b = valley.World.Region.Poi(to);
        var path = valley.Nav.Find(valley.World.OnGround(a.X, a.Z), valley.World.OnGround(b.X, b.Z), 200_000);
        Assert.NotNull(path);
        Assert.InRange(MathX.DistanceXZ(path[^1], valley.World.OnGround(b.X, b.Z)), 0, 1);
    }

    [Fact]
    public void Heights_agree_between_the_packed_and_live_grids()
    {
        var packed = valley.World.PackHeights();
        for (var i = 0; i < valley.World.Terrain.Heights.Length; i += 9973)
            Assert.Equal(valley.World.Terrain.Heights[i], BitConverter.ToUInt16(packed, i * 2) * WorldData.MaxHeight / 65535, 0.02f);
    }
}
