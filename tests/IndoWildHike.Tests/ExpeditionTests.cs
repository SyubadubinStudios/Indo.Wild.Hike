using System.Text.Json;
using IndoWildHike.AI;
using IndoWildHike.Core;
using IndoWildHike.Gameplay;
using IndoWildHike.Physics;
using IndoWildHike.Persistence;
using Xunit;

namespace IndoWildHike.Tests;

/// <summary>Plays the story end to end through the same calls the interface makes.</summary>
public sealed class ExpeditionTests(ValleyFixture valley) : IClassFixture<ValleyFixture>
{
    [Fact]
    public void Returning_the_gong_brings_everyone_home()
    {
        var hiker = PlayToTheGong();
        hiker.GoTo(480, -495.5f, 480, -498);
        Assert.Equal("altar", hiker.Game.Focus?.Id);
        hiker.Game.Interact();
        Assert.True(hiker.Game.Weather.Lifted);
        FlyHome(hiker);
        Assert.Equal("pulang", hiker.Game.State.Ending);
        Assert.Null(hiker.Game.ObjectiveFor("kabut"));
    }

    [Fact]
    public void Keeping_the_gong_has_a_price()
    {
        var hiker = PlayToTheGong();
        FlyHome(hiker);
        Assert.Equal("harga", hiker.Game.State.Ending);
    }

    [Fact]
    public void Walking_the_whole_way_respectfully_makes_you_a_keeper()
    {
        var hiker = PlayToTheGong(offering: true);
        hiker.GoTo(480, -495.5f, 480, -498);
        hiker.Game.Interact();
        hiker.Tick(0.2f);
        Assert.Contains("Strike", hiker.Game.Focus!.Prompt.En);
        hiker.Game.Interact();
        hiker.GoTo(-612, 706, -620, 700);
        Assert.Equal(0, hiker.Game.State.Violations);
        Assert.Equal("penjaga", hiker.Game.State.Ending);
    }

    [Fact]
    public void A_save_resumes_exactly_where_it_stopped()
    {
        var path = Path.Combine(Path.GetTempPath(), $"iwh-{Guid.NewGuid():N}.db");
        try
        {
            var hiker = valley.NewHiker();
            Brief(hiker);
            using var store = new SaveStore(path);
            store.Save("1", hiker.Game.Save(), "x");
            var json = hiker.Game.State.Serialize();
            var resumed = new GameSession(valley.Content, valley.World, valley.Nav, store.Load("1")!);
            Assert.Equal(json, resumed.Save().Serialize());
            Assert.Equal("bambu", resumed.Current!.Stage.Id);
            var summary = Assert.Single(store.List());
            Assert.Equal(("1", "arga", 1), (summary.Slot, summary.Character, summary.Day));
            store.AddPhoto("p", [1, 2, 3]);
            Assert.Equal([1, 2, 3], store.Photo("p"));
            store.Delete("1");
            Assert.Null(store.Load("1"));
        }
        finally
        {
            foreach (var file in new[] { path, path + "-wal", path + "-shm" }) File.Delete(file);
        }
    }

    [Fact]
    public void Breaking_taboos_is_noticed_and_greeting_first_is_not()
    {
        var rude = valley.NewHiker();
        rude.GoTo(196, -608, 196, -621);
        Assert.Equal(1, rude.Game.State.Violations);

        var polite = valley.NewHiker();
        AskLeave(polite, "banyan");
        polite.GoTo(196, -608, 196, -621);
        Assert.Equal(0, polite.Game.State.Violations);

        polite.Game.Weather.Hour = 21;
        polite.Game.Whistle();
        Assert.Equal(1, polite.Game.State.Violations);
    }

    [Fact]
    public void Turning_horror_off_ends_a_scare_at_once()
    {
        var hiker = valley.NewHiker(HorrorLevel.Hardcore);
        var game = hiker.Game;
        hiker.GoTo(-392, -190, -380, -120);
        (game.Weather.Hour, game.State.Disturbance) = (22, 90);
        for (var i = 0; i < 300 && game.Spirits.Count == 0; i++)
        {
            if (i % 40 == 0) game.Whistle();
            hiker.Tick(1);
            game.Weather.Hour = 22;
        }
        Assert.NotEmpty(game.Spirits);

        game.SetComfort(HorrorLevel.Off, Guidance.Casual);
        for (var i = 0; i < 300; i++)
        {
            hiker.Tick(1);
            game.Weather.Hour = 22;
            Assert.Empty(game.Spirits);
        }
        Assert.True(game.Weather.Surge < 0.05f);
        Assert.Equal(HorrorLevel.Off, SaveData.Deserialize(game.Save().Serialize()).Rules.Horror);
    }

    [Fact]
    public void Each_hiker_starts_with_their_own_strengths()
    {
        GameSession Start(string who) => new(valley.Content, valley.World, valley.Nav, GameSession.NewGame(new SessionRules(who), valley.World));
        var (arga, kirana) = (Start("arga"), Start("kirana"));
        Assert.True(arga.Skill("endurance") > kirana.Skill("endurance"));
        Assert.True(kirana.Skill("photography") > arga.Skill("photography"));
    }

    [Fact]
    public void A_companion_waits_while_you_turn_to_talk()
    {
        var hiker = valley.NewHiker();
        hiker.GoTo(-560, 655, -520, 610); // on the trail: at a camp the companion would be off gathering wood
        hiker.Tick(8);
        var game = hiker.Game;
        for (var turn = 0; turn < 24; turn++)
        {
            hiker.Tick(0.3f, yaw: turn * MathF.Tau / 24);
            if (game.Focus?.Kind == "companion") break;
        }
        Assert.Equal("companion", game.Focus?.Kind);
        hiker.Tick(3);
        Assert.Equal("companion", game.Focus?.Kind);
    }

    [Fact]
    public void Fires_and_tents_belong_at_camps()
    {
        var hiker = valley.NewHiker();
        hiker.Game.Inventory.Add("firewood", 6);
        hiker.GoTo(-430, 330, -420, 330);
        hiker.Game.PitchTent();
        hiker.Game.BuildCampfire();
        Assert.Empty(hiker.Game.State.Camp);
        hiker.GoTo(190, 150, 180, 150);
        hiker.Game.PitchTent();
        hiker.GoTo(196, 150, 206, 150);
        hiker.Game.BuildCampfire();
        Assert.Equal(["tent", "campfire"], hiker.Game.State.Camp.Select(c => c.Kind));
    }

    [Fact]
    public void Collapsing_costs_time_but_not_the_expedition()
    {
        var hiker = valley.NewHiker();
        var before = hiker.Game.Weather.TotalHours;
        hiker.TickAt(valley.World.OnGround(-200, 380), 0.1f, impact: 40);
        Assert.InRange(hiker.Game.Vitals.Health, 40, 50);
        Assert.True(hiker.Game.Weather.TotalHours >= before + 5);
        Assert.Null(hiker.Game.State.Ending);
    }

    [Theory]
    [InlineData(HorrorLevel.Off)]
    [InlineData(HorrorLevel.Hardcore)]
    public void The_horror_setting_decides_whether_spirits_exist(HorrorLevel level)
    {
        var hiker = valley.NewHiker(level, seed: 11);
        hiker.Game.State.Disturbance = 100;
        var seen = false;
        for (var i = 0; i < 9000 && !(seen && level != HorrorLevel.Off); i++)
        {
            (hiker.Game.Weather.Hour, hiker.Game.Vitals.Health) = (23, 100);
            hiker.TickAt(valley.World.OnGround(150, -430));
            seen |= hiker.Game.Spirits.Count > 0;
        }
        Assert.Equal(level != HorrorLevel.Off, seen);
    }

    [Fact]
    public void Snapshots_stay_small_and_fast()
    {
        var hiker = valley.NewHiker(HorrorLevel.Adventure);
        hiker.TickAt(valley.World.OnGround(-450, 350), 30, 2, yaw: 1);
        Assert.InRange(hiker.LastSnapshot.Length, 48, 4096);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        const int ticks = 600;
        for (var i = 0; i < ticks; i++) hiker.Tick(0.1f, 2);
        Assert.True(timer.Elapsed.TotalMilliseconds / ticks < 10, $"{timer.Elapsed.TotalMilliseconds / ticks:F2} ms per tick");
    }

    [Fact]
    public void Protocol_ids_cover_every_model_and_clip()
    {
        using var protocol = JsonDocument.Parse(GameSession.ProtocolJson);
        var models = protocol.RootElement.GetProperty("models").EnumerateArray().Select(m => m.GetString()).ToHashSet();
        Assert.Superset(valley.Content.Npcs.Keys.ToHashSet<string?>(), models);
        Assert.Superset(Species.All.Select(s => (string?)s.Id).ToHashSet(), models);
        Assert.Equal(Enum.GetValues<Clip>().Length, protocol.RootElement.GetProperty("clips").GetArrayLength());
        Assert.Contains("crouch_walk", protocol.RootElement.GetProperty("clips").EnumerateArray().Select(c => c.GetString()));
    }

    /// <summary>Say punten at the edge of a sacred place, before stepping in.</summary>
    private static void AskLeave(Hiker hiker, string id)
    {
        var place = hiker.Game.World.Region.Poi(id);
        hiker.GoTo(place.X, place.Z + place.Radius * 1.2f, place.X, place.Z);
        hiker.Game.Greet();
        Assert.Contains($"greeted.{id}", hiker.Game.State.Facts);
    }

    private static void Brief(Hiker hiker)
    {
        hiker.Approach(-519, 606);
        hiker.TalkTo("rini", "I'm ready to go");
        hiker.Approach(-638, 690);
        hiker.TalkTo("karta", "I'm listening");
        hiker.Approach(-604, 718);
        hiker.TalkTo("imas", "full set");
        Assert.Equal("bambu", hiker.Game.Current!.Stage.Id);
    }

    private Hiker PlayToTheGong(bool offering = false)
    {
        var hiker = valley.NewHiker();
        var game = hiker.Game;
        Brief(hiker);
        hiker.Approach(-441, 341.5f);
        Assert.Equal("lenscap", game.Focus?.Id);
        game.Interact();
        Assert.Equal("sungai", game.Current!.Stage.Id);

        hiker.Approach(-207, 374);
        hiker.TalkTo("togar");
        hiker.GoTo(-148, 356, 0, 300);
        hiker.GoTo(190, 150, 180, 150);
        game.PitchTent();
        Assert.Equal("malam", game.Current!.Stage.Id);
        game.Inventory.Add("firewood", 3);
        hiker.GoTo(196, 150, 206, 150);
        game.BuildCampfire();

        game.Weather.Hour = 21;
        game.Sleep();
        for (var i = 0; i < 400 && !game.State.Facts.Contains("night.gamelan"); i++) hiker.Tick();
        Assert.Equal("kamera", game.Current!.Stage.Id);
        Assert.Equal(Activity.Free, game.Activity);

        hiker.Approach(160, 123.5f);
        Assert.Equal("film_camera", game.Focus?.Id);
        game.Interact();
        foreach (var echo in valley.Content.Story.Echoes)
        {
            if (echo.Id == "3")
            {
                AskLeave(hiker, "banyan");
                if (offering)
                {
                    game.Inventory.Add("coffee", 1); game.Inventory.Add("sugar", 1); game.Inventory.Add("herb", 1);
                    game.Craft("offering");
                    hiker.Approach(205, -604);
                    Assert.Equal("banyan-shrine", game.Focus?.Id);
                    game.Interact();
                    Assert.Contains("shrine.offering", game.State.Facts);
                }
            }
            hiker.GoTo(echo.X, echo.Z, echo.X, echo.Z);
            var result = game.TakePhoto(new Shot([], echo.X, 0, echo.Z, echo.Yaw * MathF.PI / 180, 0, 45, 0, 10));
            Assert.Equal(echo.Id, result.Echo?.Id);
        }
        Assert.Equal("suwung", game.Current!.Stage.Id);
        Assert.Contains("trail.suwung", game.State.Facts);

        AskLeave(hiker, "suwung");
        hiker.Approach(479, -516);
        Assert.Equal("ledger", game.Focus?.Id);
        game.Interact();
        hiker.GoTo(690, -650.5f, 690, -652.5f);
        hiker.TalkTo("dimas", "see to that leg", "bandage");
        Assert.True(game.Inventory.Has("gong"));
        Assert.Equal("gong", game.Current!.Stage.Id);
        return hiker;
    }

    private static void FlyHome(Hiker hiker)
    {
        hiker.GoTo(470, -490, 480, -500);
        hiker.Game.Weather.Set(WeatherKind.Clear, 9);
        (hiker.Game.Weather.Rain, hiker.Game.Weather.Surge, hiker.Game.Weather.SurgeTarget) = (0, 0, 0);
        hiker.Game.Use("flare");
    }
}
