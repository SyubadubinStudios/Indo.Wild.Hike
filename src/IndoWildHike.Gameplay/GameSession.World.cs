using System.Numerics;
using IndoWildHike.AI;
using IndoWildHike.Core;
using IndoWildHike.Physics;
using IndoWildHike.World;

namespace IndoWildHike.Gameplay;

public sealed partial class GameSession
{
    private const float PropRange = 85;
    private readonly Placement[] _placements;
    private readonly HashSet<string> _shownProps = [];
    private string? _shownBridge;
    private string? _shownGhost;

    internal bool NearFire(float radius) => _ai.NearFire(Position, radius);

    /// <summary>Send everything the renderer needs to rebuild the scene, after a load or a renderer restart.</summary>
    public void ReplayScene()
    {
        _events.Clear();
        _shownProps.Clear();
        (_shownBridge, _shownGhost) = (null, null);
        foreach (var prop in State.Camp) ShowCampProp(prop);
        if (State.Facts.Contains("gong.returned")) ShowGong();
        Teleport(Position.X, Position.Z, State.Yaw);
        StreamProps();
    }

    private void UpdateAgents(float dt)
    {
        _ai.Time += dt;
        (_ai.Hour, _ai.Rain) = (Weather.Hour, Weather.Rain);
        _ai.Player = new Presence(Position, Report.Speed, Report.Has(MoveFlags.Sprinting), Report.Has(MoveFlags.Crouching), Report.Has(MoveFlags.Lamp), Report.CameraYaw, 0.07f * Skill("photography"));
        _ai.Fires.Clear();
        foreach (var fire in State.Camp) if (fire is { Kind: "campfire", Fuel: > 0 }) _ai.Fires.Add(World.OnGround(fire.X, fire.Z));

        _entities.Clear();
        foreach (var villager in _villagers.Values)
        {
            villager.Update(_ai, dt);
            if (MathX.DistanceXZ(villager.Position, Position) < 150) Show(villager);
        }

        var camp = Place is { Camp: true } ? State.Camp.Find(c => c.Kind == "tent" && Within(c.X, c.Z, 26)) : null;
        var pit = camp is null ? null : State.Camp.Find(c => c.Kind == "campfire" && MathF.Abs(c.X - camp.X) < 20 && MathF.Abs(c.Z - camp.Z) < 20);
        _companion.Camp = camp is null ? default : new CampState(true, pit is null ? World.OnGround(camp.X + MathF.Sin(camp.Yaw) * 4, camp.Z + MathF.Cos(camp.Yaw) * 4) : World.OnGround(pit.X, pit.Z), pit is not null, pit is { Fuel: > 0 }, Inventory.Has("firewood", 3));
        _companion.Update(_ai, dt);
        if (Remotes.Count == 0) Show(_companion);

        _wildlife.Update(_ai, dt);
        foreach (var animal in _wildlife.Animals) Show(animal);
        foreach (var spirit in Spirits) spirit.Update(_ai, dt);
        Spirits.RemoveAll(s => s.Gone);
        foreach (var spirit in Spirits) Show(spirit);
        foreach (var hiker in Remotes)
        {
            var clip = hiker.Speed > 3.1f ? Clip.Run : hiker.Speed > 0.25f ? Clip.Walk : Clip.Idle;
            _entities.Add(new EntityState(60_000 + hiker.Id, ModelIndex(hiker.Model), clip, hiker.Lamp ? AgentFlags.Lantern : 0, hiker.Position.X, hiker.Position.Y, hiker.Position.Z, hiker.Yaw, hiker.Speed));
        }

        foreach (var e in _ai.Events) React(e);
        _ai.Events.Clear();

        var threat = Spirits.Count == 0 ? 0 : Spirits.Max(s => s.Threat);
        var target = Math.Max(Math.Max(threat, Weather.Surge * (NearFire(10) ? 0.3f : 0.6f)), _director.Unease);
        _tension = MathX.Approach(_tension, target, dt * (target > _tension ? 0.35f : 0.12f));
    }

    private void Show(Agent a) => _entities.Add(new EntityState(a.Id, ModelIndex(a.Model), a.Clip, a.Flags, a.Position.X, a.Position.Y, a.Position.Z, a.Yaw, a.Speed));

    private static int ModelIndex(string model) => Math.Max(0, Array.IndexOf(Models, model));

    private void React(AgentEvent e)
    {
        switch (e.Kind)
        {
            case "call.owa": SoundAt("gibbon", e.Position); break;
            case "call.elang": SoundAt("eagle", e.Position); break;
            case "wildlife.startled" when e.Model == "kijang": SoundAt("kijang", e.Position); break;
            case "wildlife.charge":
                SoundAt("growl", e.Position);
                Bark(e.Model == "macan" ? "leopard" : "spirit");
                break;
            case "leopard.bluff":
                Vitals.Frighten(e.Amount);
                Emit(new("shake") { Amount = 0.5f });
                Warn(("Ia hanya menggertak. Berhenti berlari dan hadapi.", "It was a bluff. Stop running and face it."));
                break;
            case "boar.hit":
                Vitals.Hurt(e.Amount, 0.25f);
                Emit(new("shake") { Amount = 1 });
                Warn(("Ditanduk babi hutan. Beri jarak.", "Gored by a boar. Give it room."));
                break;
            case "spirit.laugh": SoundAt("laugh", e.Position, 0.8f); break;
            case "spirit.growl": SoundAt("growl", e.Position, 0.7f); break;
            case "spirit.roar":
                SoundAt("growl", e.Position, 1.3f);
                Emit(new("shake") { Amount = 0.7f });
                Warn(("Ia datang. Cari api, atau matikan senter, jongkok, dan diam.", "It's coming. Get to a fire, or lamp off, crouch and be still."));
                break;
            case "spirit.touch":
                Vitals.Frighten(e.Amount);
                Sound("laugh");
                Emit(new("shake") { Amount = 1 });
                Discover("species", "kuntilanak");
                break;
            case "spirit.escaped":
                Train("spirit", 20);
                Say(NoticeKind.Story, ("Langkahnya menjauh. Kamu baru sadar menahan napas.", "Its footsteps fade. Only now do you notice you were holding your breath."));
                break;
            case "spirit.caught":
                Discover("species", "genderuwo");
                Collapse(("Tangan besar, bau ubi bakar, lalu gelap.", "A huge hand, the smell of roasting yam, then nothing."));
                break;
            case "chore.gather": Give("firewood", 3); break;
            case "chore.build": BuildFire(_companion.Camp.Center.X, _companion.Camp.Center.Z, lit: false); break;
            case "chore.light":
                if (State.Camp.Find(c => c.Kind == "campfire" && MathX.DistanceXZ(e.Position, new Vector3(c.X, 0, c.Z)) < 6) is { } pit) Stoke(pit, 3);
                break;
        }
    }

    /// <summary>Only nearby finds exist as objects; the rest are just entries in a list.</summary>
    private void StreamProps()
    {
        var bridge = State.Facts.Contains("bridge.fixed") ? "bridge_fixed" : "bridge_broken";
        if (_shownBridge != bridge)
        {
            _shownBridge = bridge;
            Poi a = World.Region.Poi("bridge"), b = World.Region.Poi("far-bank");
            Emit(new("prop") { Id = "bridge", Model = bridge, X = -178, Y = a.Y - 0.7f, Z = 363.8f, Yaw = -MathF.Atan2(b.Z - a.Z, b.X - a.X) });
        }

        foreach (var p in _placements)
        {
            if (p.Model is null) continue;
            var visible = Within(p.X, p.Z, PropRange) && Available(p);
            if (visible == _shownProps.Contains(p.Id)) continue;
            if (visible)
            {
                _shownProps.Add(p.Id);
                Emit(new("prop") { Id = p.Id, Model = p.Model, X = p.X, Y = World.Ground(p.X, p.Z), Z = p.Z, Yaw = p.Yaw * MathF.PI / 180 });
            }
            else HideProp(p.Id);
        }

        var ghost = ActiveEcho is { } echo && Within(echo.X, echo.Z, 70) ? echo.Id : null;
        if (ghost == _shownGhost) return;
        _shownGhost = ghost;
        Emit(ActiveEcho is { } shown && ghost is not null
            ? new("ghostFrame") { X = shown.X, Y = World.Ground(shown.X, shown.Z), Z = shown.Z, Yaw = shown.Yaw * MathF.PI / 180, On = true }
            : new("ghostFrame") { X = 0, Y = 0, Z = 0, Yaw = 0, On = false });
    }

    private void HideProp(string id)
    {
        if (_shownProps.Remove(id)) Emit(new("removeProp") { Id = id });
    }

    private bool Available(Placement p)
    {
        if (!Holds(p.When)) return false;
        if (p.Kind == "clue") return p.Fact is null || !State.Facts.Contains(p.Fact);
        if (!State.Collected.TryGetValue(p.Id, out var day)) return true;
        // Plants regrow in two days. Litter and cut bamboo do not.
        return p.Uses == 0 && p.Item != "trash" && Weather.Day - day >= 2;
    }

    private bool Within(float x, float z, float radius) => (x - Position.X) * (x - Position.X) + (z - Position.Z) * (z - Position.Z) < radius * radius;

    private CampProp? Spot(string kind, float radius) => State.Camp.Find(c => c.Kind == kind && Within(c.X, c.Z, radius));

    private void ShowCampProp(CampProp prop)
    {
        var ground = World.Ground(prop.X, prop.Z);
        Emit(new("prop") { Id = prop.Id, Model = prop.Kind, X = prop.X, Y = ground, Z = prop.Z, Yaw = prop.Yaw });
        if (prop.Kind != "campfire") return;
        Emit(new("prop") { Id = prop.Id + "-pot", Model = "cookpot", X = prop.X, Y = ground, Z = prop.Z, Yaw = prop.Yaw });
        Emit(new("fire") { Id = prop.Id, X = prop.X, Y = ground + 0.12f, Z = prop.Z, Power = FirePower(prop) });
    }

    private void ShowGong() => Emit(new("prop") { Id = "gong", Model = "gong", X = 480, Y = World.Ground(480, -498) + 1.0f, Z = -498, Yaw = 0 });

    private static float FirePower(CampProp fire) => MathX.Saturate(fire.Fuel * 1.2f);

    private void UpdateCamp(float hours)
    {
        foreach (var fire in State.Camp)
        {
            if (fire.Kind != "campfire" || fire.Fuel <= 0) continue;
            var before = (int)(FirePower(fire) * 12);
            fire.Fuel = Math.Max(0, fire.Fuel - hours * (1 + Weather.Rain * 0.8f) * (1 - Skill("bushcraft") * 0.08f));
            if ((int)(FirePower(fire) * 12) == before && fire.Fuel > 0) continue;
            Emit(new("fire") { Id = fire.Id, X = fire.X, Y = World.Ground(fire.X, fire.Z) + 0.12f, Z = fire.Z, Power = FirePower(fire) });
            if (fire.Fuel <= 0 && Within(fire.X, fire.Z, 30)) Warn(("Api padam.", "The fire has gone out."));
        }
    }
}
