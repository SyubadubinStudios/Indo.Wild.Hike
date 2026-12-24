using System.Numerics;
using IndoWildHike.Core;
using IndoWildHike.World;

namespace IndoWildHike.AI;

/// <summary>Animation clips, in the order the renderer receives them.</summary>
public enum Clip : byte
{
    Idle, Walk, Run, CrouchIdle, CrouchWalk, Air, Swim, Climb, Sit, Sleep, Slump, Talk, Wave, Photo, Fish, Lantern, Work,
    Hover, Reach, BruteIdle, BruteWalk, Roar, Eat, Alert, Fly, Glide, Swing, Call,
}

/// <summary>Bits match FLAG in protocol.ts.</summary>
[Flags]
public enum AgentFlags { None = 0, Lantern = 1, Spirit = 2, Faded = 4, Rod = 8, Companion = 16 }

/// <summary>Something an agent did that the rest of the game may react to.</summary>
public readonly record struct AgentEvent(string Kind, string Model, Vector3 Position, float Amount = 0);

/// <summary>What the player gives away to anything watching or listening.</summary>
public readonly record struct Presence(Vector3 Position, float Speed, bool Sprinting, bool Crouching, bool Lamp, float LookYaw, float Care = 0)
{
    /// <summary>Radius in metres at which the player can be heard. Care, 0 to 1, is how much of it practice takes away.</summary>
    public float Noise => (Speed < 0.2f ? 2 : Crouching ? 5 : Sprinting ? 32 : 15) * (1 - Care);

    public bool Facing(Vector3 target, float halfAngle) =>
        MathF.Abs(MathX.DeltaAngle(LookYaw, MathX.Heading(Position, target))) < halfAngle;
}

/// <summary>Everything agents may read, and the one place they write: <see cref="Events"/>.</summary>
public sealed class AgentWorld(WorldData world, NavGrid nav, Rng rng)
{
    public WorldData World { get; } = world;
    public NavGrid Nav { get; } = nav;
    public Rng Rng { get; } = rng;
    public float Time { get; set; }
    public float Hour { get; set; }
    public float Rain { get; set; }
    public Presence Player { get; set; }
    public List<Vector3> Fires { get; } = [];
    public List<AgentEvent> Events { get; } = [];
    public bool Night => Hour is < 5.3f or > 18.4f;

    public bool NearFire(Vector3 position, float radius) => Fires.Exists(f => MathX.DistanceXZ(f, position) < radius);
    public void Emit(string kind, Agent source, float amount = 0) => Events.Add(new AgentEvent(kind, source.Model, source.Position, amount));
}

public abstract class Agent(int id, string model, Vector3 position)
{
    private List<Vector3>? _path;
    private int _waypoint;
    private Vector3 _pathGoal;
    private float _nextPlan;

    public int Id { get; } = id;
    public string Model { get; } = model;
    public Vector3 Position { get; set; } = position;
    public float Yaw { get; set; }
    public float Speed { get; protected set; }
    public Clip Clip { get; protected set; }
    public AgentFlags Flags { get; set; }
    /// <summary>Set when the agent should be removed. The renderer fades it out.</summary>
    public bool Gone { get; protected set; }

    public abstract void Update(AgentWorld ai, float dt);

    protected float DistanceToPlayer(AgentWorld ai) => MathX.DistanceXZ(Position, ai.Player.Position);

    protected void Hold(Clip clip) => (Clip, Speed) = (clip, 0);

    protected void Face(Vector3 target, float dt, float rate = 5) =>
        Yaw += MathX.DeltaAngle(Yaw, MathX.Heading(Position, target)) * (1 - MathF.Exp(-rate * dt));

    /// <summary>Walk toward a target around obstacles. Returns true on arrival.</summary>
    protected bool Travel(AgentWorld ai, Vector3 target, float speed, float dt, float arrive = 1.2f, Clip clip = Clip.Walk)
    {
        if (MathX.DistanceXZ(Position, target) <= arrive)
        {
            _path = null;
            return true;
        }
        var next = target;
        if (MathX.DistanceXZ(Position, target) > 7)
        {
            if (_path is null || MathX.DistanceXZ(_pathGoal, target) > 5)
            {
                if (ai.Time >= _nextPlan)
                {
                    _path = ai.Nav.Find(Position, target, 14_000);
                    (_pathGoal, _waypoint, _nextPlan) = (target, 1, ai.Time + 1.5f);
                }
            }
            if (_path is not null)
            {
                while (_waypoint < _path.Count - 1 && MathX.DistanceXZ(Position, _path[_waypoint]) < 2) _waypoint++;
                next = _path[Math.Min(_waypoint, _path.Count - 1)];
            }
        }
        Step(ai, MathX.Heading(Position, next), speed, dt, clip);
        return false;
    }

    /// <summary>Move along a heading, turning smoothly and staying on the ground.</summary>
    protected void Step(AgentWorld ai, float heading, float speed, float dt, Clip clip)
    {
        Yaw += MathX.DeltaAngle(Yaw, heading) * (1 - MathF.Exp(-6 * dt));
        var x = Position.X + MathF.Sin(Yaw) * speed * dt;
        var z = Position.Z + MathF.Cos(Yaw) * speed * dt;
        if (ai.World.WaterDepth(x, z) > 0.9f && ai.World.WaterDepth(Position.X, Position.Z) <= 0.9f && !OnBridge(ai, x, z))
        {
            Yaw += 1.2f * dt;
            Hold(Clip.Idle);
            return;
        }
        Position = new Vector3(x, OnBridge(ai, x, z) ? Math.Max(ai.World.Ground(x, z), BridgeDeck(ai)) : ai.World.Ground(x, z), z);
        (Speed, Clip) = (speed, clip);
    }

    private static float BridgeDeck(AgentWorld ai) => ai.World.Region.Poi("bridge").Y + 0.1f;

    private static bool OnBridge(AgentWorld ai, float x, float z)
    {
        Poi a = ai.World.Region.Poi("bridge"), b = ai.World.Region.Poi("far-bank");
        var (distance, t) = MathX.DistanceToSegment(x, z, a.X, a.Z, b.X, b.Z);
        return distance < 1.6f && t is > 0 and < 1;
    }
}
