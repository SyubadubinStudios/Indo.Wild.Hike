using System.Numerics;
using IndoWildHike.AI;
using IndoWildHike.Core;
using IndoWildHike.Gameplay;
using IndoWildHike.Physics;
using IndoWildHike.World;
using Xunit;

namespace IndoWildHike.Tests;

public sealed class RulesTests(ValleyFixture valley) : IClassFixture<ValleyFixture>
{
    [Fact]
    public void Content_has_no_broken_references() => Assert.Empty(valley.Content.Validate(valley.World.Region));

    [Fact]
    public void Protected_animals_are_never_offered_as_food()
    {
        var species = valley.Content.Species.Keys;
        Assert.DoesNotContain(valley.Content.Items.Values, i => species.Contains(i.Id));
        Assert.DoesNotContain(valley.Content.Recipes.Values, r => r.Needs.Keys.Any(species.Contains));
    }

    [Fact]
    public void Carrying_more_never_makes_you_faster()
    {
        var speeds = Enumerable.Range(0, 20).Select(i => MovementRules.SpeedFactor(i * 0.1f, 80, 0, Surface.Trail, 0, 0)).ToArray();
        Assert.Equal(speeds.OrderDescending(), speeds);
        Assert.True(speeds[^1] < speeds[0] * 0.5f);
    }

    [Fact]
    public void Server_validation_stops_a_teleport_but_not_a_sprint()
    {
        var start = valley.World.OnGround(-600, 700);
        MovementRules.Validate(start, start with { X = start.X + 0.5f }, 0.1f, valley.World, out var sprint);
        var cheat = MovementRules.Validate(start, valley.World.OnGround(690, -650), 0.1f, valley.World, out var teleport);
        Assert.False(sprint);
        Assert.True(teleport);
        Assert.InRange(MathX.DistanceXZ(start, cheat), 0, 2);
    }

    [Fact]
    public void Starving_hurts_and_a_cold_wet_night_chills()
    {
        var vitals = new Vitals { Satiety = 0, Hydration = 0 };
        for (var i = 0; i < 60; i++) vitals.Advance(0.05f, 1, new Exposure(8, 1, 0, false, false, false, 0, false), false);
        Assert.InRange(vitals.Health, 0, 60);
        Assert.InRange(vitals.Warmth, 0, 30);
        Assert.True(vitals.Wetness > 0.9f);
    }

    [Fact]
    public void A_fire_dries_warms_and_calms()
    {
        var vitals = new Vitals { Wetness = 1, Warmth = 15, Spirit = 30 };
        for (var i = 0; i < 40; i++) vitals.Advance(0.05f, 1, new Exposure(12, 0, 0, false, true, false, 0, true), false);
        Assert.True(vitals is { Wetness: < 0.1f, Warmth: > 70, Spirit: > 40 });
    }

    [Fact]
    public void Weather_rains_more_in_the_afternoon_than_at_dawn()
    {
        var rng = new Rng(3);
        var weather = new Weather();
        float morning = 0, afternoon = 0;
        for (var i = 0; i < 60_000; i++)
        {
            weather.Advance(0.02f, rng);
            if (weather.Hour is > 6 and < 11) morning += weather.Rain;
            if (weather.Hour is > 14 and < 19) afternoon += weather.Rain;
        }
        Assert.True(afternoon > morning * 2, $"morning {morning}, afternoon {afternoon}");
    }

    [Fact]
    public void Fish_can_be_landed_with_care_and_lost_with_force()
    {
        int careful = 0, forceful = 0;
        for (ulong seed = 0; seed < 40; seed++)
        {
            careful += Fish(seed, game => game.Tension < 0.62f);
            forceful += Fish(seed, _ => true);
        }
        Assert.InRange(careful, 30, 40);
        Assert.InRange(forceful, 0, 12);

        static int Fish(ulong seed, Func<FishingGame, bool> reel)
        {
            var game = new FishingGame(new Rng(seed), 0, 7);
            for (var i = 0; i < 900 && game.Phase is not (FishingPhase.Landed or FishingPhase.Lost); i++)
                game.Advance(0.1f, game.Phase != FishingPhase.Waiting && reel(game));
            return game.Phase == FishingPhase.Landed ? 1 : 0;
        }
    }

    [Fact]
    public void Cooking_rewards_timing()
    {
        var recipe = valley.Content.Recipes["liwet"];
        var game = new CookingGame(recipe, 0);
        var raw = game.Finish();
        while (game.Needle < 0.75f) game.Advance(0.05f);
        Assert.True(game.Finish() > 1.2f);
        Assert.True(raw < 0.6f);
    }

    [Fact]
    public void A_well_framed_close_sharp_animal_beats_a_distant_blurred_one()
    {
        var good = Judge(new FramedSubject(1, "owa", 0.33f, 0.3f, 0.5f, 12, 0.9f), focus: 12);
        var poor = Judge(new FramedSubject(1, "owa", 0.95f, -0.9f, 0.05f, 90, -0.5f), focus: 5);
        Assert.True(good.Total >= 80, $"good {good}");
        Assert.True(poor.Total <= 40, $"poor {poor}");

        static PhotoScore Judge(FramedSubject subject, float focus) =>
            Photography.Judge(new Shot([subject], 0, 0, 0, 0, 0, 30, 0.6f, focus), 6.5f, 0.1f, 0, _ => true);
    }

    [Fact]
    public void An_echo_photo_only_matches_from_where_it_was_taken()
    {
        var echo = valley.Content.Story.Echoes[1];
        var yaw = echo.Yaw * MathF.PI / 180;
        Assert.True(Photography.MatchEcho(echo, At(echo.X + 1, echo.Z - 1, yaw + 0.05f)) >= 0.8f);
        Assert.True(Photography.MatchEcho(echo, At(echo.X + 12, echo.Z, yaw)) < 0.8f);
        Assert.True(Photography.MatchEcho(echo, At(echo.X, echo.Z, yaw + 1)) < 0.8f);

        static Shot At(float x, float z, float yaw) => new([], x, 0, z, yaw, 0, 45, 0, 0);
    }

    [Fact]
    public void The_planner_finds_the_cheapest_order_of_chores()
    {
        PlanAction[] actions = [new("gather", 0, 1, 4), new("build", 1, 2, 2), new("light", 3, 4, 1), new("wait for lightning", 0, 4, 99)];
        Assert.Equal(["gather", "build", "light"], Planner.Plan(0, 4, actions)!.Select(a => a.Name));
        Assert.Equal(["light"], Planner.Plan(3, 4, actions)!.Select(a => a.Name));
        Assert.Null(Planner.Plan(0, 8, actions));
    }

    [Fact]
    public void A_player_report_survives_the_trip_and_rejects_bad_sizes()
    {
        var report = PlayerReport.Read(Hiker.Report(new Vector3(1, 2, 3), 0.1f, 4, MoveFlags.Lamp | MoveFlags.Crouching, 1.5f, MoveMode.Climb, 6));
        Assert.Equal((new Vector3(1, 2, 3), 1.5f, 4f, 6f, MoveMode.Climb), (report.Position, report.Yaw, report.Speed, report.Impact, report.Mode));
        Assert.True(report.Has(MoveFlags.Lamp) && report.Has(MoveFlags.Crouching) && !report.Has(MoveFlags.Sprinting));
        Assert.Throws<ArgumentException>(() => PlayerReport.Read(new byte[12]));
    }
}
