using System.Numerics;
using IndoWildHike.Core;

namespace IndoWildHike.AI;

/// <summary>Where a person is from a given hour until the next entry.</summary>
public sealed record Routine(float Hour, float X, float Z, float Yaw, Clip Clip);

/// <summary>A person with a daily routine. They walk between places when someone could see them.</summary>
public sealed class Villager(int id, string model, Vector3 position, IReadOnlyList<Routine> day) : Agent(id, model, position)
{
    private float _greeted = -100;

    /// <summary>True while a conversation is open.</summary>
    public bool Talking { get; set; }
    /// <summary>Overrides the routine, for scripted moments such as Dimas being escorted.</summary>
    public Routine? Orders { get; set; }
    /// <summary>Follow the player instead of any routine.</summary>
    public bool Following { get; set; }

    public override void Update(AgentWorld ai, float dt)
    {
        if (Talking)
        {
            Face(ai.Player.Position, dt);
            Hold(Clip is Clip.Slump or Clip.Sit ? Clip : Clip.Talk);
            return;
        }
        if (Following)
        {
            var gap = DistanceToPlayer(ai);
            if (gap > 70) Position = ai.World.OnGround(ai.Player.Position.X - MathF.Sin(ai.Player.LookYaw) * 6, ai.Player.Position.Z - MathF.Cos(ai.Player.LookYaw) * 6);
            if (gap < 3) Hold(Clip.Idle);
            else Travel(ai, ai.Player.Position, gap > 9 ? 3.0f : 2.1f, dt, 2.4f);
            return;
        }

        var now = Orders ?? At(day, ai.Hour);
        var place = ai.World.OnGround(now.X, now.Z);
        Flags = ai.Night && now.Clip is not (Clip.Sleep or Clip.Slump) ? Flags | AgentFlags.Lantern : Flags & ~AgentFlags.Lantern;
        Flags = now.Clip == Clip.Fish ? Flags | AgentFlags.Rod : Flags & ~AgentFlags.Rod;
        if (DistanceToPlayer(ai) > 130) Position = place;
        if (!Travel(ai, place, 1.35f, dt, 0.6f)) return;

        var near = DistanceToPlayer(ai);
        if (near < 7 && ai.Time - _greeted > 90 && now.Clip is not (Clip.Sleep or Clip.Slump or Clip.Fish)) _greeted = ai.Time;
        if (ai.Time - _greeted < 2.4f)
        {
            Face(ai.Player.Position, dt);
            Hold(Clip.Wave);
            return;
        }
        Yaw += MathX.DeltaAngle(Yaw, now.Yaw * MathF.PI / 180) * (1 - MathF.Exp(-4 * dt));
        Hold(now.Clip);
    }

    /// <summary>Where a routine puts someone at this hour.</summary>
    public static Routine At(IReadOnlyList<Routine> day, float hour)
    {
        var found = day[^1];
        foreach (var entry in day)
            if (entry.Hour <= hour) found = entry;
        return found;
    }
}

public enum CompanionOrder { Follow, Wait }

/// <summary>What the companion needs from the camp, filled in by the game each tick.</summary>
public readonly record struct CampState(bool AtCamp, Vector3 Center, bool HasFire, bool FireLit, bool HasWood);

/// <summary>
/// The other hiker. A behaviour tree picks between staying close, waiting and helping; camp help is planned from what is missing.
/// </summary>
public sealed class Companion : Agent
{
    private const int Wood = 1, Pit = 2, Lit = 4;
    private static readonly PlanAction[] Chores =
    [
        new("gather", 0, Wood, 4), new("build", Wood, Pit, 2), new("light", Pit | Wood, Lit, 1),
    ];
    private static readonly Behavior<Companion> Tree = Behave.Select(
        Behave.Sequence(Behave.When<Companion>(c => c.Talking), Behave.Do<Companion>((c, dt) => { c.Face(c._ai.Player.Position, dt); c.Hold(Clip.Talk); })),
        Behave.Sequence(Behave.When<Companion>(c => c.DistanceToPlayer(c._ai) > (c.Order == CompanionOrder.Wait ? 260 : 75)), Behave.Do<Companion>((c, _) => c.CatchUp())),
        Behave.Sequence(Behave.When<Companion>(c => c.Order == CompanionOrder.Wait), Behave.Do<Companion>((c, _) => c.Hold(Clip.Sit))),
        Behave.Sequence(Behave.When<Companion>(c => c.Camp is { AtCamp: true, FireLit: false } && c.DistanceToPlayer(c._ai) < 28), (c, dt) => c.DoChores(dt)),
        Behave.Sequence(Behave.When<Companion>(c => c.Camp.FireLit && c.DistanceToPlayer(c._ai) < 20 && !c._ai.Player.Sprinting), Behave.Do<Companion>((c, dt) => c.SitByFire(dt))),
        Behave.Do<Companion>((c, dt) => c.Follow(dt)));

    private AgentWorld _ai = null!;
    private List<PlanAction>? _plan;
    private float _work;
    private Vector3 _workplace;

    public Companion(int id, string model, Vector3 position) : base(id, model, position) => Flags = AgentFlags.Companion;

    public CompanionOrder Order { get; set; }
    public bool Talking { get; set; }
    public CampState Camp { get; set; }

    public override void Update(AgentWorld ai, float dt)
    {
        _ai = ai;
        Flags = ai.Night ? Flags | AgentFlags.Lantern : Flags & ~AgentFlags.Lantern;
        Tree(this, dt);
    }

    private void CatchUp()
    {
        var behind = _ai.Player.LookYaw + MathF.PI + _ai.Rng.Range(-0.5f, 0.5f);
        var p = _ai.Player.Position;
        Position = _ai.World.OnGround(p.X + MathF.Sin(behind) * 12, p.Z + MathF.Cos(behind) * 12);
        Hold(Clip.Idle);
    }

    private void Follow(float dt)
    {
        var player = _ai.Player;
        // The place beside the player turns with the camera. Someone standing still who looks around wants the companion to stay put.
        if (player.Speed < 0.2f && DistanceToPlayer(_ai) is > 1.1f and < 2.9f)
        {
            Face(player.Position, dt, 2);
            Hold(player.Crouching ? Clip.CrouchIdle : Clip.Idle);
            return;
        }
        // Beside the player rather than behind, where the camera is.
        var side = player.LookYaw + MathF.PI * 0.52f;
        var slot = _ai.World.OnGround(player.Position.X + MathF.Sin(side) * 2.4f, player.Position.Z + MathF.Cos(side) * 2.4f);
        var gap = MathX.DistanceXZ(Position, slot);
        // Start late and stop early, so the companion does not shuffle at every small step.
        if (gap < (Speed > 0 ? 0.9f : 2.6f))
        {
            if (player.Speed < 0.2f) Face(player.Position, dt, 2);
            Hold(player.Crouching ? Clip.CrouchIdle : Clip.Idle);
            return;
        }
        var speed = player.Crouching ? 1.4f : gap > 6 || player.Sprinting ? Math.Min(5.4f, 2.6f + gap * 0.25f) : Math.Max(1.3f, Math.Min(2.7f, gap * 0.9f));
        Travel(_ai, slot, speed, dt, 0.5f, player.Crouching ? Clip.CrouchWalk : speed > 3.1f ? Clip.Run : Clip.Walk);
    }

    private void SitByFire(float dt)
    {
        var fire = Camp.Center;
        var seat = _ai.World.OnGround(fire.X + 1.7f, fire.Z + 0.6f);
        if (!Travel(_ai, seat, 1.5f, dt, 0.4f)) return;
        Face(fire, dt);
        Hold(Clip.Sit);
    }

    private Status DoChores(float dt)
    {
        var state = (Camp.HasWood ? Wood : 0) | (Camp.HasFire ? Pit | Wood : 0) | (Camp.FireLit ? Lit : 0);
        if (_plan is not { Count: > 0 })
        {
            _plan = Planner.Plan(state, Lit, Chores);
            if (_plan is not { Count: > 0 }) return Status.Failure;
            Begin();
        }
        if (!Travel(_ai, _workplace, 1.8f, dt, 1.3f)) return Status.Running;
        Hold(Clip.Work);
        if ((_work -= dt) > 0) return Status.Running;
        _ai.Emit($"chore.{_plan[0].Name}", this);
        _plan.RemoveAt(0);
        if (_plan.Count > 0) Begin();
        return Status.Running;
    }

    private void Begin()
    {
        var angle = _ai.Rng.Range(0, MathF.Tau);
        var distance = _plan![0].Name == "gather" ? 13 : 0.6f;
        _workplace = _ai.World.OnGround(Camp.Center.X + MathF.Sin(angle) * distance, Camp.Center.Z + MathF.Cos(angle) * distance);
        _work = 5;
    }
}
