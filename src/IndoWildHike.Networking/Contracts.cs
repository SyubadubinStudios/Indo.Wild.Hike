namespace IndoWildHike.Networking;

/// <summary>One hiker as everyone else sees them.</summary>
public sealed record HikerState(int Id, string Name, string Model, float X, float Y, float Z, float Yaw, float Speed, bool Lamp);

/// <summary>Everything a new arrival needs to match the room.</summary>
public sealed record Welcome(int You, ulong Seed, int Day, float Hour, string Weather, string[] Facts, HikerState[] Hikers);

/// <summary>Calls the server makes on clients.</summary>
public interface IHikerClient
{
    Task Roster(HikerState[] hikers);
    Task Moved(HikerState[] hikers);
    Task Clock(int day, float hour, string weather);
    Task Fact(string fact, string by);
    Task Corrected(float x, float y, float z);
}

public static class CoopProtocol
{
    public const int Version = 1;
    public const string Path = "/hike";
    public const int MaxHikers = 4;
    public const int MaxNameLength = 20;

    /// <summary>Room codes are short enough to read aloud and skip characters that look alike.</summary>
    public static bool IsRoomCode(string? code) => code is { Length: 6 } && code.All(c => c is >= 'A' and <= 'Z' or >= '2' and <= '9');
}
