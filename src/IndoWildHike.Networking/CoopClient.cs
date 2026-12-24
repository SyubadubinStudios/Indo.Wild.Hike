using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace IndoWildHike.Networking;

/// <summary>
/// The game's side of a co-op room. It rejoins by itself after a dropped connection.
/// Events arrive on a background thread; the interface marshals them to its dispatcher.
/// </summary>
public sealed class CoopClient : IAsyncDisposable
{
    private readonly HubConnection _hub;
    private readonly string _room, _name, _model;

    public CoopClient(string server, string room, string name, string model, HttpMessageHandler? handler = null)
    {
        (_room, _name, _model) = (room, name, model);
        _hub = new HubConnectionBuilder()
            .WithUrl(new Uri(new Uri(server), CoopProtocol.Path), options =>
            {
                if (handler is null) return;
                // An in-memory server has no socket to connect to, so skip straight to plain HTTP.
                options.HttpMessageHandlerFactory = _ => handler;
                options.Transports = HttpTransportType.LongPolling;
            })
            .WithAutomaticReconnect([TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15)])
            .Build();
        _hub.On<HikerState[]>(nameof(IHikerClient.Roster), hikers => Hikers = hikers);
        _hub.On<HikerState[]>(nameof(IHikerClient.Moved), hikers => Hikers = hikers);
        _hub.On<int, float, string>(nameof(IHikerClient.Clock), (day, hour, weather) => Clock?.Invoke(day, hour, weather));
        _hub.On<string, string>(nameof(IHikerClient.Fact), (fact, by) => FactShared?.Invoke(fact, by));
        _hub.On<float, float, float>(nameof(IHikerClient.Corrected), (x, y, z) => Corrected?.Invoke(x, y, z));
        _hub.Reconnected += _ => JoinAsync();
        _hub.Closed += _ => { Closed?.Invoke(); return Task.CompletedTask; };
    }

    public int Id { get; private set; }
    /// <summary>Everyone in the room, including this player.</summary>
    public IReadOnlyList<HikerState> Hikers { get; private set; } = [];
    public IEnumerable<HikerState> Others => Hikers.Where(h => h.Id != Id);

    public event Action<int, float, string>? Clock;
    public event Action<string, string>? FactShared;
    public event Action<float, float, float>? Corrected;
    public event Action? Closed;

    public async Task<Welcome> ConnectAsync(CancellationToken cancel = default)
    {
        await _hub.StartAsync(cancel);
        return await JoinAsync();
    }

    public Task MoveAsync(float x, float y, float z, float yaw, float speed, bool lamp) =>
        _hub.State == HubConnectionState.Connected ? _hub.SendAsync("Move", x, y, z, yaw, speed, lamp) : Task.CompletedTask;

    public Task ShareFactAsync(string fact) =>
        _hub.State == HubConnectionState.Connected ? _hub.SendAsync("ShareFact", fact) : Task.CompletedTask;

    public ValueTask DisposeAsync() => _hub.DisposeAsync();

    private async Task<Welcome> JoinAsync()
    {
        var welcome = await _hub.InvokeAsync<Welcome>("Join", CoopProtocol.Version, _room, _name, _model);
        (Id, Hikers) = (welcome.You, welcome.Hikers);
        return welcome;
    }
}
