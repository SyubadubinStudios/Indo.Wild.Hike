using System.Collections.Concurrent;
using System.Numerics;
using IndoWildHike.Core;
using IndoWildHike.Gameplay;
using IndoWildHike.Networking;
using IndoWildHike.Physics;
using IndoWildHike.World;

namespace IndoWildHike.Server;

/// <summary>Shared state of one expedition. The server's copy wins.</summary>
public sealed class Room(string code, WorldData world, IReadOnlySet<string> knownFacts)
{
    private sealed class Member(HikerState state)
    {
        public HikerState State { get; set; } = state;
        public long LastMove { get; set; } = Environment.TickCount64;
        public bool Placed { get; set; }
    }

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Member> _members = [];
    private readonly HashSet<string> _facts = [];
    private readonly Weather _weather = new();
    private readonly Rng _rng = new((ulong)code.GetHashCode() ^ (ulong)Environment.TickCount64);
    private int _nextId = 1;
    private bool _moved;

    public string Code { get; } = code;
    public ulong Seed { get; } = (ulong)Random.Shared.NextInt64();
    public long EmptySince { get; private set; } = Environment.TickCount64;
    public bool Empty { get { lock (_gate) return _members.Count == 0; } }

    /// <summary>Returns null when the room is full.</summary>
    public Welcome? Join(string connection, string name, string model)
    {
        lock (_gate)
        {
            if (!_members.TryGetValue(connection, out var member))
            {
                if (_members.Count >= CoopProtocol.MaxHikers) return null;
                member = new Member(new HikerState(_nextId++, name, model, 0, 0, 0, 0, 0, false));
                _members[connection] = member;
            }
            return new Welcome(member.State.Id, Seed, _weather.Day, _weather.Hour, _weather.Kind.ToString(), [.. _facts], Hikers());
        }
    }

    public HikerState[] Leave(string connection)
    {
        lock (_gate)
        {
            _members.Remove(connection);
            if (_members.Count == 0) EmptySince = Environment.TickCount64;
            return Hikers();
        }
    }

    /// <summary>Accept a move as far as physics allows. Returns the corrected position when the client overreached.</summary>
    public Vector3? Move(string connection, Vector3 position, float yaw, float speed, bool lamp)
    {
        if (!float.IsFinite(position.X + position.Y + position.Z + yaw + speed)) return null;
        lock (_gate)
        {
            if (!_members.TryGetValue(connection, out var member)) return null;
            var now = Environment.TickCount64;
            var elapsed = Math.Min((now - member.LastMove) / 1000f, 2);
            var corrected = false;
            var previous = new Vector3(member.State.X, member.State.Y, member.State.Z);
            // The first report places the hiker; after that every step is checked.
            var accepted = member.Placed ? MovementRules.Validate(previous, position, elapsed, world, out corrected) : MovementRules.Validate(position, position, 1, world, out _);
            member.Placed = true;
            member.LastMove = now;
            member.State = member.State with { X = accepted.X, Y = accepted.Y, Z = accepted.Z, Yaw = yaw, Speed = Math.Clamp(speed, 0, MovementRules.MaxSpeed), Lamp = lamp };
            _moved = true;
            return corrected ? accepted : null;
        }
    }

    /// <summary>True when the fact is legitimate and new to the room. Also returns who found it.</summary>
    public bool AddFact(string connection, string fact, out string by)
    {
        lock (_gate)
        {
            by = _members.TryGetValue(connection, out var member) ? member.State.Name : "";
            return member is not null && knownFacts.Contains(fact) && _facts.Add(fact);
        }
    }

    public (int Day, float Hour, string Weather) Advance(float seconds)
    {
        lock (_gate)
        {
            _weather.Advance(seconds * Weather.TimeScale / 3600, _rng);
            return (_weather.Day, _weather.Hour, _weather.Kind.ToString());
        }
    }

    /// <summary>Positions to broadcast, or null if nobody has moved since the last call.</summary>
    public HikerState[]? TakeMoves()
    {
        lock (_gate)
        {
            if (!_moved) return null;
            _moved = false;
            return Hikers();
        }
    }

    private HikerState[] Hikers() => [.. _members.Values.Select(m => m.State)];
}

public sealed class RoomRegistry
{
    private const int MaxRooms = 500;
    private readonly ConcurrentDictionary<string, Room> _rooms = [];
    private readonly WorldData _world = WorldData.Load("lembah-kabut");
    private readonly IReadOnlySet<string> _facts;

    public RoomRegistry() => _facts = GameContent.Load().KnownFacts(_world.Region);

    public ICollection<Room> Rooms => _rooms.Values;

    public Room? GetOrCreate(string code) =>
        _rooms.TryGetValue(code, out var room) ? room : _rooms.Count >= MaxRooms ? null : _rooms.GetOrAdd(code, c => new Room(c, _world, _facts));

    /// <summary>Forget rooms that have been empty for ten minutes, long enough to survive a dropped connection.</summary>
    public void Sweep()
    {
        foreach (var room in _rooms.Values)
            if (room.Empty && Environment.TickCount64 - room.EmptySince > 600_000) _rooms.TryRemove(room.Code, out _);
    }
}
