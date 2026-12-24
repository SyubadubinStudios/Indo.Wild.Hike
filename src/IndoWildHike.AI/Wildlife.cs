using System.Numerics;
using IndoWildHike.Core;
using IndoWildHike.World;

namespace IndoWildHike.AI;

public enum Temper { Shy, Arboreal, Soaring, Predator, Defensive }
public enum Habitat { Forest, Meadow, Canopy, Sky }

/// <summary>How one species lives: where, when, how fast and how it reacts to people.</summary>
public sealed record Species(string Id, Temper Temper, Habitat Habitat, float From, float To, float Weight, float Walk, float Run, float Notice, int Group)
{
    public static readonly Species[] All =
    [
        new("owa", Temper.Arboreal, Habitat.Canopy, 5.2f, 17, 1.2f, 2.2f, 5, 24, 3),
        new("macan", Temper.Predator, Habitat.Forest, 16.5f, 7.5f, 0.22f, 1.2f, 7.5f, 45, 1),
        new("kijang", Temper.Shy, Habitat.Forest, 5, 19.5f, 1.3f, 1.1f, 6.8f, 30, 2),
        new("babi", Temper.Defensive, Habitat.Forest, 15.5f, 9, 0.9f, 1, 5, 16, 3),
        new("elang", Temper.Soaring, Habitat.Sky, 7.5f, 16.5f, 0.5f, 8, 11, 0, 1),
        new("trenggiling", Temper.Shy, Habitat.Forest, 18.3f, 5, 0.45f, 0.4f, 1, 9, 1),
        new("merak", Temper.Shy, Habitat.Meadow, 5.5f, 17.8f, 1.5f, 0.7f, 2.6f, 20, 2),
        new("luwak", Temper.Shy, Habitat.Forest, 17.8f, 5.5f, 0.9f, 0.55f, 2.8f, 13, 1),
    ];

    /// <summary>Active hours may wrap past midnight.</summary>
    public bool Active(float hour) => From < To ? hour >= From && hour <= To : hour >= From || hour <= To;
}

public sealed class Animal : Agent
{
    private enum Mood { Calm, Wary, Fleeing, Stalking, Charging }

    private readonly Species _species;
    private readonly Vector3 _home;
    private readonly float _altitude;
    private Mood _mood;
    private Vector3 _goal;
    private float _until, _fear, _nextCharge;
    private bool _eating;

    public Animal(int id, Species species, Vector3 position, AgentWorld ai) : base(id, species.Id, position)
    {
        (_species, _home, _goal) = (species, position, position);
        Yaw = ai.Rng.Range(0, MathF.Tau);
        _altitude = species.Temper == Temper.Soaring ? ai.Rng.Range(32, 55) : species.Temper == Temper.Arboreal ? ai.Rng.Range(8.5f, 12.5f) : 0;
        if (_altitude > 0) Position += Vector3.UnitY * _altitude;
    }

    public bool Calm => _mood == Mood.Calm;

    public override void Update(AgentWorld ai, float dt)
    {
        var distance = DistanceToPlayer(ai);
        if (distance > 190 || !_species.Active(ai.Hour) && distance > 90) { Gone = true; return; }
        switch (_species.Temper)
        {
            case Temper.Soaring: Soar(ai, dt); return;
            case Temper.Arboreal: Swing(ai, dt, distance); return;
        }

        // Hearing and sight add up over time; a still, crouched photographer can get close.
        var alarm = MathX.Saturate(1 - distance / Math.Max(ai.Player.Noise, 4)) * 2.2f + (distance < _species.Notice && !ai.Player.Crouching ? 0.5f * (1 - distance / _species.Notice) : 0) + (distance < 4 ? 2 : 0);
        _fear = Math.Clamp(_fear + (alarm - 0.18f) * dt, 0, 1.5f);

        switch (_mood)
        {
            case Mood.Calm:
                Wander(ai, dt);
                if (_species.Temper == Temper.Predator && distance < 60) _mood = Mood.Stalking;
                else if (_fear > 0.45f) _mood = Mood.Wary;
                break;
            case Mood.Wary:
                Face(ai.Player.Position, dt);
                Hold(Clip.Alert);
                if (_fear > 1) Startle(ai, distance);
                else if (_fear < 0.15f) _mood = Mood.Calm;
                break;
            case Mood.Fleeing:
                Step(ai, Away(ai), _species.Run, dt, Clip.Run);
                if (ai.Time > _until) (_mood, _fear) = (Mood.Calm, 0.2f);
                if (distance > 120) Gone = true;
                break;
            case Mood.Stalking:
                Stalk(ai, dt, distance);
                break;
            case Mood.Charging:
                Step(ai, MathX.Heading(Position, ai.Player.Position), _species.Run * 0.8f, dt, Clip.Run);
                if (distance < (_species.Temper == Temper.Predator ? 3.6f : 1.3f))
                {
                    // Leopards bluff. Wild boar do not.
                    ai.Emit(_species.Temper == Temper.Predator ? "leopard.bluff" : "boar.hit", this, 14);
                    Flee(ai, 7);
                }
                else if (ai.Time > _until) Flee(ai, 5);
                break;
        }
    }

    private void Startle(AgentWorld ai, float distance)
    {
        ai.Emit("wildlife.startled", this);
        if (_species.Temper == Temper.Defensive && distance < 8 && ai.Time > _nextCharge) Charge(ai, 3.5f);
        else Flee(ai, 6);
    }

    private void Stalk(AgentWorld ai, float dt, float distance)
    {
        if (ai.NearFire(ai.Player.Position, 12)) { Flee(ai, 4); return; }
        // Running triggers the chase instinct; facing it and backing away does not.
        if (ai.Player.Sprinting && distance < 20 && ai.Time > _nextCharge) { Charge(ai, 5); return; }
        if (ai.Player.Facing(Position, 0.35f) && distance < 16)
        {
            Face(ai.Player.Position, dt);
            Hold(Clip.Alert);
            if ((_fear += dt * (ai.Player.Lamp ? 0.5f : 0.22f)) > 1) Flee(ai, 8);
            return;
        }
        if (distance > 24) Travel(ai, ai.Player.Position, 1.6f, dt, 20);
        else if (distance < 13) Step(ai, Away(ai), 1.4f, dt, Clip.Walk);
        else { Face(ai.Player.Position, dt); Hold(Clip.Alert); }
        if (distance > 75) _mood = Mood.Calm;
    }

    private void Charge(AgentWorld ai, float seconds)
    {
        (_mood, _until, _nextCharge) = (Mood.Charging, ai.Time + seconds, ai.Time + 60);
        ai.Emit("wildlife.charge", this);
    }

    private void Flee(AgentWorld ai, float seconds) => (_mood, _until) = (Mood.Fleeing, ai.Time + seconds);

    private float Away(AgentWorld ai) => MathX.Heading(ai.Player.Position, Position) + MathF.Sin(ai.Time * 0.9f + Id) * 0.5f;

    private void Wander(AgentWorld ai, float dt)
    {
        if (_eating)
        {
            Hold(ai.Time % 9 < 6.5f ? Clip.Eat : Clip.Idle);
            if (ai.Time > _until) PickGoal(ai);
            return;
        }
        if (Travel(ai, _goal, _species.Walk, dt, 1) || ai.Time > _until) (_eating, _until) = (true, ai.Time + ai.Rng.Range(5, 16));
    }

    private void PickGoal(AgentWorld ai)
    {
        _eating = false;
        _until = ai.Time + 18;
        for (var i = 0; i < 6; i++)
        {
            float a = ai.Rng.Range(0, MathF.Tau), r = ai.Rng.Range(4, 22);
            _goal = ai.World.OnGround(_home.X + MathF.Sin(a) * r, _home.Z + MathF.Cos(a) * r);
            if (ai.Nav.Walkable(_goal.X, _goal.Z)) return;
        }
        _goal = Position;
    }

    private void Swing(AgentWorld ai, float dt, float distance)
    {
        if (ai.Time > _until)
        {
            var spooked = distance < 14 && ai.Player.Noise > 10;
            _eating = !spooked && ai.Rng.Chance(0.6f);
            _until = ai.Time + ai.Rng.Range(4, 10);
            var a = spooked ? MathX.Heading(ai.Player.Position, Position) : ai.Rng.Range(0, MathF.Tau);
            _goal = ai.World.OnGround(Position.X + MathF.Sin(a) * 14, Position.Z + MathF.Cos(a) * 14);
            if (_eating && ai.Hour < 9 && ai.Rng.Chance(0.4f)) ai.Emit("call.owa", this);
        }
        if (_eating)
        {
            Hold(ai.Hour < 9 && ai.Time % 14 < 5 ? Clip.Call : Clip.Sit);
            if (distance < 25) Face(ai.Player.Position, dt, 1.5f);
            return;
        }
        var away = MathX.DistanceXZ(Position, _goal);
        if (away < 0.8f) { Hold(Clip.Sit); return; }
        Yaw += MathX.DeltaAngle(Yaw, MathX.Heading(Position, _goal)) * (1 - MathF.Exp(-5 * dt));
        float x = Position.X + MathF.Sin(Yaw) * 2.6f * dt, z = Position.Z + MathF.Cos(Yaw) * 2.6f * dt;
        Position = new Vector3(x, MathX.Lerp(Position.Y, ai.World.Ground(x, z) + _altitude, 1 - MathF.Exp(-2 * dt)), z);
        (Clip, Speed) = (Clip.Swing, 2.6f);
    }

    private void Soar(AgentWorld ai, float dt)
    {
        var angle = ai.Time * 0.16f + Id;
        const float radius = 48;
        var target = new Vector3(_home.X + MathF.Cos(angle) * radius, 0, _home.Z + MathF.Sin(angle) * radius);
        Yaw = MathX.Heading(Position, target);
        Position = Vector3.Lerp(Position, target with { Y = ai.World.Ground(_home.X, _home.Z) + _altitude + MathF.Sin(ai.Time * 0.21f) * 7 }, 1 - MathF.Exp(-1.2f * dt));
        (Clip, Speed) = (ai.Time % 17 < 4 ? Clip.Fly : Clip.Glide, 8);
        if (ai.Rng.Chance(dt / 45)) ai.Emit("call.elang", this);
    }
}

/// <summary>Keeps a small living population around the player and lets the rest of the valley exist on paper.</summary>
public sealed class WildlifeSystem(Func<int> nextId)
{
    private const int Population = 11;
    private float _nextSpawn;

    public List<Animal> Animals { get; } = [];

    public void Update(AgentWorld ai, float dt)
    {
        foreach (var animal in Animals) animal.Update(ai, dt);
        Animals.RemoveAll(a => a.Gone);
        if (Animals.Count >= Population || ai.Time < _nextSpawn) return;
        _nextSpawn = ai.Time + 1.5f;
        var species = Utility.Choose(Species.All.Where(s => s.Active(ai.Hour) && Animals.Count(a => a.Model == s.Id) < s.Group), s => s.Weight * (ai.Rain > 0.5f && s.Habitat == Habitat.Sky ? 0 : ai.Rng.Range(0.2f, 1)), ai.Rng, 0.1f);
        if (species is not null) Spawn(species, ai, 50, 115);
    }

    /// <summary>Bring one animal in at a distance. Returns null if the habitat near the player does not suit it.</summary>
    public Animal? Spawn(Species species, AgentWorld ai, float near, float far)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            float a = ai.Rng.Range(0, MathF.Tau), r = ai.Rng.Range(near, far);
            var p = ai.World.OnGround(ai.Player.Position.X + MathF.Sin(a) * r, ai.Player.Position.Z + MathF.Cos(a) * r);
            if (!Suits(species.Habitat, ai.World, p) || ai.World.PlaceAt(p.X, p.Z) is { Kind: "village" or "camp" or "post" } || !ai.Nav.Walkable(p.X, p.Z)) continue;
            if (r < 70 && ai.Player.Facing(p, 0.7f)) continue;
            var animal = new Animal(nextId(), species, p, ai);
            Animals.Add(animal);
            return animal;
        }
        return null;
    }

    private static bool Suits(Habitat habitat, WorldData world, Vector3 p) => habitat switch
    {
        Habitat.Sky => true,
        Habitat.Meadow => world.SurfaceAt(p.X, p.Z) == Surface.Grass,
        Habitat.Canopy => world.SurfaceAt(p.X, p.Z) == Surface.Forest && p.Y < 300,
        _ => world.SurfaceAt(p.X, p.Z) is Surface.Forest or Surface.Grass,
    };
}
