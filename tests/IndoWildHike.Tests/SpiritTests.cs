using System.Numerics;
using IndoWildHike.AI;
using IndoWildHike.Core;
using Xunit;

namespace IndoWildHike.Tests;

public sealed class SpiritTests(ValleyFixture valley) : IClassFixture<ValleyFixture>
{
    private readonly AgentWorld _ai = new(valley.World, valley.Nav, new Rng(5)) { Hour = 22 };
    private static readonly Vector2 Clearing = new(190, 150);

    private void Stand(bool lamp = false, bool crouch = false, float lookYaw = 0, float speed = 0) =>
        _ai.Player = new Presence(valley.World.OnGround(Clearing.X, Clearing.Y), speed, false, crouch, lamp, lookYaw);

    private float Run(Spirit spirit, float seconds, Func<bool>? until = null)
    {
        for (var t = 0f; t < seconds; t += 0.1f)
        {
            if (spirit.Gone || until?.Invoke() == true) return t;
            _ai.Time += 0.1f;
            spirit.Update(_ai, 0.1f);
        }
        return seconds;
    }

    private Kuntilanak Figure(HorrorLevel level, float distance = 18) => new(200, valley.World.OnGround(Clearing.X, Clearing.Y + distance), level);
    private Genderuwo Giant(HorrorLevel level, float distance = 26) => new(230, valley.World.OnGround(Clearing.X, Clearing.Y + distance), level);

    [Fact]
    public void Lamplight_sends_the_figure_away_but_not_before_you_have_seen_her()
    {
        Stand(lamp: true);
        Assert.InRange(Run(Figure(HorrorLevel.Hardcore), 30), 2.5f, 8);
        Assert.DoesNotContain(_ai.Events, e => e.Kind == "spirit.touch");
    }

    [Fact]
    public void Ignoring_the_figure_brings_her_closer_unless_horror_is_mild()
    {
        Stand(lookYaw: MathF.PI);
        Run(Figure(HorrorLevel.Hardcore), 40);
        Assert.Contains(_ai.Events, e => e.Kind == "spirit.touch");
        _ai.Events.Clear();
        Run(Figure(HorrorLevel.Mild), 60);
        Assert.DoesNotContain(_ai.Events, e => e.Kind == "spirit.touch");
    }

    [Fact]
    public void A_fire_ends_a_visit()
    {
        Stand(lookYaw: MathF.PI);
        _ai.Fires.Add(_ai.Player.Position);
        Run(Figure(HorrorLevel.Hardcore), 60);
        var giant = Giant(HorrorLevel.Hardcore);
        Assert.True(Run(giant, 120) < 120);
        Assert.DoesNotContain(_ai.Events, e => e.Kind is "spirit.touch" or "spirit.caught");
    }

    [Fact]
    public void Holding_still_in_the_dark_loses_the_giant()
    {
        Stand();
        var giant = Giant(HorrorLevel.Adventure);
        Run(giant, 90, () => giant.Hunting);
        Assert.True(giant.Hunting);
        Stand(crouch: true);
        Run(giant, 60);
        Assert.Contains(_ai.Events, e => e.Kind == "spirit.escaped");
        Assert.DoesNotContain(_ai.Events, e => e.Kind == "spirit.caught");
    }

    [Fact]
    public void The_giant_never_chases_in_mild_and_an_offering_always_ends_it()
    {
        Stand();
        var mild = Giant(HorrorLevel.Mild);
        Run(mild, 90, () => mild.Hunting);
        Assert.False(mild.Hunting);
        var giant = Giant(HorrorLevel.Hardcore);
        Run(giant, 90, () => giant.Hunting);
        giant.Appease();
        Assert.True(Run(giant, 20) < 20);
    }
}
