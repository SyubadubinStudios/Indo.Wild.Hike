using System.Numerics;
using IndoWildHike.Core;

namespace IndoWildHike.AI;

/// <summary>How much of the supernatural the player asked for.</summary>
public enum HorrorLevel { Off, Mild, Adventure, Hardcore }

public abstract class Spirit(int id, string model, Vector3 position, HorrorLevel level) : Agent(id, model, position)
{
    protected HorrorLevel Level { get; } = level;
    /// <summary>0..1, how strongly this presence should drive music and the edge of the screen.</summary>
    public abstract float Threat { get; }
    public virtual void Appease() => Gone = true;
}

/// <summary>
/// A figure between the trees. Light sends her away; ignoring her does not.
/// </summary>
public sealed class Kuntilanak : Spirit
{
    private enum State { Watching, Approaching, Leaving }

    private State _state;
    private float _seen, _age;

    public Kuntilanak(int id, Vector3 position, HorrorLevel level) : base(id, "kuntilanak", position + Vector3.UnitY * 0.35f, level) =>
        Flags = AgentFlags.Spirit | AgentFlags.Faded;

    public override float Threat => _state switch { State.Approaching => 0.75f, State.Watching => 0.35f, _ => 0.1f };

    public override void Update(AgentWorld ai, float dt)
    {
        _age += dt;
        var distance = DistanceToPlayer(ai);
        Face(ai.Player.Position, dt, 3);
        Hold(_state == State.Approaching && distance < 5 ? Clip.Reach : Clip.Hover);
        var watched = ai.Player.Facing(Position, 0.22f) && distance < 40;
        // The first moment does not count: she must be seen before light can send her away.
        if (watched && _age > 1.6f) _seen += dt * (ai.Player.Lamp ? 1.4f : 1);

        if (_state == State.Leaving || ai.NearFire(Position, 9) || !ai.Night)
        {
            Gone = true;
            return;
        }
        if (_state == State.Watching)
        {
            // Mild horror stops at being watched.
            if (_seen > 3.4f || distance < 9 || _age > 40) Leave(ai);
            else if (Level >= HorrorLevel.Adventure && _age > (Level == HorrorLevel.Hardcore ? 6 : 11) && !watched) (_state, Flags) = (State.Approaching, AgentFlags.Spirit);
            return;
        }
        if (watched && ai.Player.Lamp && _seen > 4.4f) { Leave(ai); return; }
        var speed = watched ? 0.5f : Level == HorrorLevel.Hardcore ? 4.2f : 2.6f;
        var heading = MathX.Heading(Position, ai.Player.Position);
        float x = Position.X + MathF.Sin(heading) * speed * dt, z = Position.Z + MathF.Cos(heading) * speed * dt;
        Position = new Vector3(x, ai.World.Ground(x, z) + 0.35f, z);
        if (distance < 1.5f)
        {
            ai.Emit("spirit.touch", this, Level == HorrorLevel.Hardcore ? 32 : 20);
            _state = State.Leaving;
        }
        else if (_age > 45 || ai.NearFire(ai.Player.Position, 8)) Leave(ai);
    }

    private void Leave(AgentWorld ai)
    {
        ai.Emit("spirit.laugh", this);
        _state = State.Leaving;
    }
}

/// <summary>
/// The hairy giant of the deep forest. It follows, warns, then chases. Fire holds it off, stillness loses it, an offering ends it.
/// </summary>
public sealed class Genderuwo : Spirit
{
    private enum State { Lurking, Stalking, Warning, Chasing, Searching, Leaving }

    private State _state;
    private float _since, _patience, _hidden;

    public Genderuwo(int id, Vector3 position, HorrorLevel level) : base(id, "genderuwo", position, level) => Flags = AgentFlags.Spirit;

    public override float Threat => _state switch
    {
        State.Chasing => 1, State.Warning => 0.8f, State.Searching => 0.7f, State.Stalking => 0.5f, State.Lurking => 0.28f, _ => 0,
    };

    public bool Hunting => _state is State.Chasing or State.Searching;

    public override void Update(AgentWorld ai, float dt)
    {
        _since += dt;
        var distance = DistanceToPlayer(ai);
        var player = ai.Player;
        var sheltered = ai.NearFire(player.Position, 12);
        if (!ai.Night && _state != State.Leaving) Enter(State.Leaving);
        switch (_state)
        {
            case State.Lurking:
                Face(player.Position, dt);
                Hold(Clip.BruteIdle);
                if (_since > 7) { ai.Emit("spirit.growl", this); Enter(Level == HorrorLevel.Mild ? State.Leaving : State.Stalking); }
                break;
            case State.Stalking:
                if (sheltered) { Circle(ai, dt, 20); if ((_patience += dt) > 25) Enter(State.Leaving); break; }
                if (distance > 24) Travel(ai, player.Position, 2.7f, dt, 18, Clip.BruteWalk);
                else { Face(player.Position, dt); Hold(Clip.BruteIdle); }
                _patience += dt * (player.Sprinting ? 1.6f : player.Lamp ? 0.7f : 1);
                if (_patience > (Level == HorrorLevel.Hardcore ? 14 : 24)) { ai.Emit("spirit.roar", this); Enter(State.Warning); }
                break;
            case State.Warning:
                Face(player.Position, dt, 8);
                Hold(Clip.Roar);
                if (_since > 2.6f) Enter(State.Chasing);
                break;
            case State.Chasing:
                if (sheltered) { Enter(State.Stalking); break; }
                if (distance < 1.8f) { ai.Emit("spirit.caught", this); Enter(State.Leaving); break; }
                Travel(ai, player.Position, Level == HorrorLevel.Hardcore ? 4.9f : 4.3f, dt, 1, Clip.BruteWalk);
                _hidden = Hidden(ai, distance) ? _hidden + dt : 0;
                if (_hidden > 1.2f || distance > 48) Enter(State.Searching);
                if (_since > 45) Enter(State.Leaving);
                break;
            case State.Searching:
                Circle(ai, dt, 9);
                if (!Hidden(ai, distance) && distance < 22) Enter(State.Chasing);
                else if (_since > 11) { ai.Emit("spirit.escaped", this); Enter(State.Leaving); }
                break;
            case State.Leaving:
                Step(ai, MathX.Heading(player.Position, Position), 3, dt, Clip.BruteWalk);
                if (_since > 6 || distance > 40) Gone = true;
                break;
        }
    }

    public override void Appease() => Enter(State.Leaving);

    /// <summary>Crouched, still, lamp off, and not right in front of it.</summary>
    private static bool Hidden(AgentWorld ai, float distance) => ai.Player is { Crouching: true, Speed: < 0.35f, Lamp: false } && distance > 5;

    private void Circle(AgentWorld ai, float dt, float radius)
    {
        var angle = MathX.Heading(ai.Player.Position, Position) + 0.35f;
        var p = ai.Player.Position;
        Step(ai, MathX.Heading(Position, new Vector3(p.X + MathF.Sin(angle) * radius, 0, p.Z + MathF.Cos(angle) * radius)), 1.7f, dt, Clip.BruteWalk);
    }

    private void Enter(State state) => (_state, _since, _hidden) = (state, 0, 0);
}
