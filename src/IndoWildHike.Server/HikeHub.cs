using System.Numerics;
using IndoWildHike.Networking;
using Microsoft.AspNetCore.SignalR;

namespace IndoWildHike.Server;

public sealed class HikeHub(RoomRegistry rooms) : Hub<IHikerClient>
{
    private const string RoomKey = "room";
    private const string LastMoveKey = "move";

    public async Task<Welcome> Join(int version, string roomCode, string name, string model)
    {
        if (version != CoopProtocol.Version) throw new HubException("Update the game: this server speaks a different version.");
        if (!CoopProtocol.IsRoomCode(roomCode)) throw new HubException("A room code is six letters or digits.");
        name = new string([.. (name ?? "").Where(c => !char.IsControl(c)).Take(CoopProtocol.MaxNameLength)]).Trim();
        if (name.Length == 0) name = "Pendaki";
        if (model is not ("arga" or "kirana")) model = "arga";

        var room = rooms.GetOrCreate(roomCode) ?? throw new HubException("The server is full. Try again later.");
        var welcome = room.Join(Context.ConnectionId, name, model) ?? throw new HubException("This expedition already has four hikers.");
        Context.Items[RoomKey] = room;
        await Groups.AddToGroupAsync(Context.ConnectionId, roomCode);
        await Clients.OthersInGroup(roomCode).Roster(welcome.Hikers);
        return welcome;
    }

    public async Task Move(float x, float y, float z, float yaw, float speed, bool lamp)
    {
        if (Context.Items[RoomKey] is not Room room) return;
        // Clients send ten a second. Drop anything faster than twice that.
        var now = Environment.TickCount64;
        if (Context.Items.TryGetValue(LastMoveKey, out var last) && now - (long)last! < 45) return;
        Context.Items[LastMoveKey] = now;
        if (room.Move(Context.ConnectionId, new Vector3(x, y, z), yaw, speed, lamp) is { } corrected)
            await Clients.Caller.Corrected(corrected.X, corrected.Y, corrected.Z);
    }

    public async Task ShareFact(string fact)
    {
        if (Context.Items[RoomKey] is Room room && room.AddFact(Context.ConnectionId, fact, out var by))
            await Clients.OthersInGroup(room.Code).Fact(fact, by);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.Items.TryGetValue(RoomKey, out var value) && value is Room room)
            await Clients.Group(room.Code).Roster(room.Leave(Context.ConnectionId));
        await base.OnDisconnectedAsync(exception);
    }
}

/// <summary>Advances every room's clock and sends movement in batches, so traffic grows with rooms and not with messages.</summary>
public sealed class RoomTicker(RoomRegistry rooms, IHubContext<HikeHub, IHikerClient> hub) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        for (var tick = 1; await timer.WaitForNextTickAsync(stopping); tick++)
        {
            foreach (var room in rooms.Rooms)
            {
                if (room.Empty) continue;
                var group = hub.Clients.Group(room.Code);
                if (room.TakeMoves() is { } moves) await group.Moved(moves);
                if (tick % 10 != 0) continue;
                var (day, hour, weather) = room.Advance(1);
                await group.Clock(day, hour, weather);
            }
            if (tick % 600 == 0) rooms.Sweep();
        }
    }
}
