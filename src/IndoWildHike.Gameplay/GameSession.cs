using System.Numerics;
using System.Text.Json;
using IndoWildHike.AI;
using IndoWildHike.Core;
using IndoWildHike.Physics;
using IndoWildHike.World;

namespace IndoWildHike.Gameplay;

public enum Activity { Free, Resting, Sleeping, Cooking, Fishing, Talking }
public enum NoticeKind { Item, Quest, Journal, Skill, Warning, Bark, Story }

/// <summary>Something worth telling the player once. Barks carry the speaker's name.</summary>
public sealed record Notice(NoticeKind Kind, Text Text, string? Speaker = null);

/// <summary>Another player in a co-op expedition.</summary>
public sealed record RemoteHiker(int Id, string Name, string Model, Vector3 Position, float Yaw, float Speed, bool Lamp);

/// <summary>
/// One expedition. It owns every rule; the renderer and the interface only show it and send intentions back.
/// Not thread-safe: call it from one dispatcher.
/// </summary>
public sealed partial class GameSession
{
    private static readonly string[] Models =
        ["arga", "kirana", "karta", "rini", "imas", "dadang", "asep", "togar", "laras", "suhro", "made", "ojo", "dimas", "kuntilanak", "genderuwo", .. Species.All.Select(s => s.Id)];

    private readonly Rng _rng;
    private readonly AgentWorld _ai;
    private readonly WildlifeSystem _wildlife;
    private readonly Dictionary<string, Villager> _villagers = [];
    private readonly Companion _companion;
    private readonly Director _director;
    private readonly List<RendererEvent> _events = [];
    private readonly List<EntityState> _entities = [];
    private int _nextId = 1000;
    private float _sinceUi, _slowTimer, _barkTimer, _tension;
    private Vector3? _teleport;
    private float _teleportTimeout;

    public GameSession(GameContent content, WorldData world, NavGrid nav, SaveData state)
    {
        (Content, World, State) = (content, world, state);
        _rng = state.Random is [var a, var b, var c, var d] ? Rng.Restore((a, b, c, d)) : new Rng(state.Rules.Seed);
        Inventory = new Inventory(content.Items, state.Items);
        _ai = new AgentWorld(world, nav, _rng);
        _wildlife = new WildlifeSystem(() => _nextId = _nextId >= 50_000 ? 1000 : _nextId + 1);
        var index = 10;
        foreach (var npc in content.Npcs.Values)
        {
            var now = Villager.At(npc.Day, state.Weather.Hour);
            _villagers[npc.Id] = new Villager(index++, npc.Id, world.OnGround(now.X, now.Z), npc.Day) { Yaw = now.Yaw * MathF.PI / 180 };
        }
        Position = new Vector3(state.X, state.Y, state.Z);
        Report = default(PlayerReport) with { Position = Position, Yaw = state.Yaw, CameraYaw = state.Yaw };
        _companion = new Companion(1, CompanionId, world.OnGround(state.X + 2, state.Z + 1.5f)) { Order = state.Companion };
        _director = new Director(this);
        _placements = [.. content.Placements, .. Foraging.Scatter(world, state.Rules.Seed)];
        _ai.Player = new Presence(Position, 0, false, false, false, state.Yaw);
        SyncDimas();
        RefreshFocus();
    }

    public static SaveData NewGame(SessionRules rules, WorldData world)
    {
        // Start on the road into Cikabut, with the village and the mountains ahead.
        const float x = -590, z = 745;
        var state = new SaveData { Rules = rules, X = x, Y = world.Ground(x, z), Z = z, Yaw = MathF.Atan2(-610 - x, 700 - z) };
        foreach (var (item, count) in new[] { ("tent", 1), ("water_clean", 2), ("noodles", 1), ("banana", 2), ("bandage", 1), ("firewood", 1) }) state.Items[item] = count;
        // Experience, not talent: either hiker can learn everything the other one knows.
        foreach (var (skill, xp) in rules.Character == "arga" ? new[] { ("endurance", 180), ("surefoot", 45) } : [("photography", 180), ("spirit", 45)]) state.Skills[skill] = xp;
        state.Quests["kabut"] = 0;
        return state;
    }

    /// <summary>Ids the renderer needs to decode snapshots.</summary>
    public static string ProtocolJson { get; } = JsonSerializer.Serialize(new
    {
        models = Models,
        clips = Enum.GetNames<Clip>().Select(JsonNamingPolicy.SnakeCaseLower.ConvertName),
    });

    public GameContent Content { get; }
    public WorldData World { get; }
    public SaveData State { get; }
    public Inventory Inventory { get; }
    public Vitals Vitals => State.Vitals;
    public Weather Weather => State.Weather;
    public Vector3 Position { get; private set; }
    public PlayerReport Report { get; private set; }
    public Activity Activity { get; private set; }
    /// <summary>Set while a menu is open. Single-player time stops.</summary>
    public bool Paused { get; set; }
    /// <summary>In co-op the server owns the clock and the weather.</summary>
    public bool SharedClock { get; set; }
    public Poi? Place { get; private set; }
    public float Tension => _tension;
    /// <summary>Comfort choices can change at any moment, most of all in the middle of a scare.</summary>
    public void SetComfort(HorrorLevel horror, Guidance guidance)
    {
        var calmer = horror < State.Rules.Horror;
        State.Rules = State.Rules with { Horror = horror, Guidance = guidance };
        if (!calmer) return;
        Spirits.Clear();
        if (horror == HorrorLevel.Off) Weather.SurgeTarget = 0;
    }

    public string CompanionId => State.Rules.Character == "arga" ? "kirana" : "arga";
    public string CompanionName => CompanionId == "arga" ? "Arga" : "Kirana";
    public IReadOnlyList<RemoteHiker> Remotes { get; set; } = [];
    public float Altitude => World.Region.AltitudeOffset + Position.Y;
    public float Load => Inventory.Weight / Inventory.Capacity;

    /// <summary>Raised a few times a second, and at once after anything the player does.</summary>
    public event Action? Changed;
    public event Action<Notice>? Noticed;
    /// <summary>A fact became true here, not received from another player.</summary>
    public event Action<string>? FactSet;
    public event Action<string>? Ended;

    internal AgentWorld Ai => _ai;
    internal WildlifeSystem Wildlife => _wildlife;
    internal Rng Rng => _rng;
    internal List<Spirit> Spirits { get; } = [];

    /// <summary>One simulation step. The renderer calls this ten times a second.</summary>
    public byte[] Tick(ReadOnlySpan<byte> bytes)
    {
        var report = PlayerReport.Read(bytes);
        // Ignore positions sent before the renderer had seen a teleport.
        if (_teleport is { } target)
        {
            if (MathX.DistanceXZ(report.Position, target) > 6 && (_teleportTimeout -= report.Elapsed) > 0) report = report with { Position = target, Speed = 0, Impact = 0 };
            else _teleport = null;
        }
        if (!Paused && State.Ending is null) Advance(report);
        else Report = report;
        return Snapshot();
    }

    public SaveData Save()
    {
        (State.X, State.Y, State.Z, State.Yaw) = (Position.X, Position.Y, Position.Z, Report.Yaw);
        State.Random = [_rng.State.A, _rng.State.B, _rng.State.C, _rng.State.D];
        State.Companion = _companion.Order;
        return State;
    }

    private void Advance(PlayerReport report)
    {
        var dt = report.Elapsed;
        var previous = Position;
        (Report, Position) = (report, report.Position);
        State.PlaySeconds += dt;
        var hours = dt * (Activity == Activity.Sleeping ? 1.5f : Weather.TimeScale / 3600);

        if (!SharedClock)
        {
            if (Weather.Advance(hours, _rng) is WeatherKind.Drizzle or WeatherKind.Storm) Bark("rain");
        }
        Weather.Breathe(dt);
        if (Weather.Kind == WeatherKind.Storm && _rng.Chance(dt / 22)) Emit(new("thunder") { Distance = _rng.Range(500, 3400) });

        Move(previous, report, dt);
        UpdateVitals(hours, dt);
        UpdateAgents(dt);
        _director.Update(dt);
        UpdateCamp(hours);
        UpdateActivity(dt);

        if ((_slowTimer -= dt) <= 0)
        {
            _slowTimer = 0.5f;
            Place = World.PlaceAt(Position.X, Position.Z);
            Arrive();
            CheckQuests();
            StreamProps();
            Comment();
        }
        RefreshFocus();
        if (Vitals.Health <= 0) Collapse(("Tubuhmu menyerah.", "Your body gives out."));
        if ((_sinceUi += dt) >= 0.25f) Notify();
    }

    private void Move(Vector3 previous, PlayerReport report, float dt)
    {
        var travelled = MathX.DistanceXZ(previous, report.Position);
        var up = travelled > 0.02f ? Math.Max(0, (report.Position.Y - previous.Y) / travelled) : 0;
        if (travelled < 12) State.Walked += travelled;
        _slopeUp = MathX.Lerp(_slopeUp, up, 0.25f);

        var rate = MovementRules.StaminaRate(report.Mode, report.Has(MoveFlags.Sprinting), report.Has(MoveFlags.Crouching), report.Speed, Load, _slopeUp);
        if (rate > 0)
        {
            rate *= 1 - 0.09f * Skill(report.Mode == MoveMode.Climb ? "surefoot" : "endurance");
            Train(report.Mode == MoveMode.Climb ? "surefoot" : "endurance", rate * dt * 0.05f);
        }
        else if (Activity == Activity.Resting) rate *= 2;
        Vitals.Exert(rate, dt);

        if (MovementRules.FallDamage(report.Impact) is > 1 and var damage)
        {
            Vitals.Hurt(damage, damage / 60);
            Emit(new("shake") { Amount = Math.Min(1, damage / 25) });
            Warn(("Pendaratan yang keras.", "A hard landing."));
        }
        if (_rng.Chance(MovementRules.SlipChance(World.Terrain.SlopeDegrees(Position.X, Position.Z), Weather.Rain, report.Has(MoveFlags.Sprinting), Skill("surefoot") / 5f) * dt * 10))
        {
            Vitals.Hurt(5, 0.12f);
            Vitals.Exert(20, 1);
            Emit(new("shake") { Amount = 0.6f });
            Warn(("Terpeleset. Tanah basah dan curam: jangan berlari.", "You slipped. Wet and steep: don't run here."));
        }
    }

    private float _slopeUp;

    private void UpdateVitals(float hours, float dt)
    {
        var dark = Weather.Night && !Report.Has(MoveFlags.Lamp);
        var byFire = NearFire(6);
        var horror = State.Rules.Horror == HorrorLevel.Off ? 0.25f : 1;
        var dread = horror * ((dark && !byFire ? 0.22f : 0) + Weather.Surge * (byFire ? 0.05f : 0.75f) + _tension * 0.25f) * (1 - 0.1f * Skill("spirit"));
        var sheltered = Activity == Activity.Sleeping || Spot("tent", 2.6f) is not null || Place?.Kind == "cave";
        Vitals.Advance(hours, State.Rules.Drain, new Exposure(
            Weather.Temperature(Position.Y), Weather.Rain, Report.WaterDepth, sheltered, byFire, Inventory.Has("raincoat"), dread,
            _companion.Order == CompanionOrder.Follow || Remotes.Count > 0), Activity == Activity.Sleeping);
        if (Weather.Surge > 0.5f && dread > 0.2f) Vitals.Frighten(dt * 0.55f * dread);
        if (Weather.Surge > 0.5f) Train("spirit", dt * 0.12f);
    }

    /// <summary>Losing consciousness costs time and strength, never the expedition.</summary>
    private void Collapse(Text reason)
    {
        var refuge = World.Region.Poi(State.Refuge);
        Weather.Hour += 5;
        if (Weather.Hour >= 24) (Weather.Hour, Weather.Day) = (Weather.Hour - 24, Weather.Day + 1);
        (Weather.SurgeTarget, Weather.Surge) = (0, 0);
        Spirits.Clear();
        (Vitals.Health, Vitals.Spirit, Vitals.Stamina, Vitals.Warmth) = (45, 45, 60, 55);
        (Vitals.Satiety, Vitals.Hydration) = (Math.Max(Vitals.Satiety, 25), Math.Max(Vitals.Hydration, 30));
        Activity = Activity.Free;
        Teleport(refuge.X + 2, refuge.Z + 2, Report.Yaw);
        Say(NoticeKind.Story, reason);
        Say(NoticeKind.Story, ($"Lima jam kemudian kamu sadar di {refuge.Name.Id}. Seseorang membawamu ke sini.", $"Five hours later you come round at {refuge.Name.En}. Someone carried you here."));
    }

    /// <summary>Move the player to safe ground, keeping where they face.</summary>
    public void Teleport(float x, float z) => Teleport(x, z, Report.Yaw);

    internal void Teleport(float x, float z, float yaw)
    {
        Position = World.OnGround(x, z);
        (_teleport, _teleportTimeout) = (Position, 1.5f);
        _companion.Position = World.OnGround(x + 1.6f, z + 1.2f);
        Emit(new("teleport") { X = x, Y = Position.Y, Z = z, Yaw = yaw });
    }

    /// <summary>0..5, from experience earned by doing the thing.</summary>
    public int Skill(string id) => Math.Min(5, (int)MathF.Sqrt(State.Skills.GetValueOrDefault(id) / 45f));

    /// <summary>Progress towards the next level, 0..1.</summary>
    public float SkillProgress(string id)
    {
        var level = Skill(id);
        if (level == 5) return 1;
        float from = level * level * 45, to = (level + 1) * (level + 1) * 45;
        return MathX.Saturate((State.Skills.GetValueOrDefault(id) - from) / (to - from));
    }

    private readonly Dictionary<string, float> _practice = [];

    internal void Train(string skill, float amount)
    {
        var total = _practice.GetValueOrDefault(skill) + amount;
        var whole = (int)total;
        _practice[skill] = total - whole;
        if (whole == 0) return;
        var before = Skill(skill);
        State.Skills[skill] = State.Skills.GetValueOrDefault(skill) + whole;
        if (Skill(skill) <= before) return;
        var name = Content.Skills[skill].Name;
        Say(NoticeKind.Skill, ($"{name.Id} naik ke tingkat {Skill(skill)}", $"{name.En} reached level {Skill(skill)}"));
        Sound("success", 0.5f);
    }

    internal void Emit(RendererEvent e) => _events.Add(e);
    internal void Sound(string name, float volume = 1) => Emit(new("sound") { Name = name, Volume = volume });
    internal void SoundAt(string name, Vector3 p, float volume = 1) => Emit(new("sound") { Name = name, X = p.X, Y = p.Y + 1, Z = p.Z, Volume = volume });
    internal void Say(NoticeKind kind, Text text, string? speaker = null) => Noticed?.Invoke(new Notice(kind, text, speaker));
    internal void Warn(Text text) => Say(NoticeKind.Warning, text);

    /// <summary>A companion remark, rate-limited so they never babble.</summary>
    internal void Bark(string topic)
    {
        if (State.PlaySeconds < _barkTimer || _companion.Order == CompanionOrder.Wait || !Content.Story.Barks.TryGetValue(topic, out var lines)) return;
        _barkTimer = State.PlaySeconds + 14;
        Say(NoticeKind.Bark, _rng.Pick(lines), CompanionName);
    }

    private void Notify()
    {
        _sinceUi = 0;
        Changed?.Invoke();
    }

    private byte[] Snapshot()
    {
        var sprint = Vitals.Stamina > (Report.Has(MoveFlags.Sprinting) ? 1 : 12) && Load < 1.25f && Vitals.Injury < 0.6f;
        var speed = MovementRules.SpeedFactor(Load, Vitals.Stamina, Vitals.Injury, World.SurfaceAt(Position.X, Position.Z), Weather.Rain, Skill("surefoot") / 5f);
        Clip? held = Activity switch
        {
            Activity.Resting => Clip.Sit, Activity.Sleeping => Clip.Sleep, Activity.Cooking => Clip.Work, Activity.Fishing => Clip.Fish, Activity.Talking => Clip.Idle, _ => null,
        };
        var bytes = SnapshotWriter.Write(Weather, Math.Max(Weather.Rain, Vitals.Wetness * 0.4f), new Frame(_tension, Vitals.Fear, speed, sprint, Vitals.Stamina > 3 && Load < 1.1f, held), _entities, _events);
        _events.Clear();
        return bytes;
    }
}
