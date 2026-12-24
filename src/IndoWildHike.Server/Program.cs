using IndoWildHike.Networking;
using IndoWildHike.Server;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 4096;
    options.EnableDetailedErrors = false;
});
builder.Services.AddSingleton<RoomRegistry>();
builder.Services.AddHostedService<RoomTicker>();

var app = builder.Build();
app.MapGet("/", (RoomRegistry rooms) => new { game = "Indo Wild Hike", protocol = CoopProtocol.Version, rooms = rooms.Rooms.Count(r => !r.Empty) });
app.MapHub<HikeHub>(CoopProtocol.Path);
app.Run();

public partial class Program;
