using System.Text.Json;
using System.Text.Json.Serialization;
using IndoWildHike.AI;

namespace IndoWildHike.Gameplay;

/// <summary>How much help the map and compass give.</summary>
public enum Guidance { Casual, Explorer, Hardcore }

/// <summary>The choices made when an expedition starts.</summary>
/// <param name="Drain">Multiplier on hunger, thirst and fatigue: 0.5 relaxed, 1 normal, 1.5 survivor.</param>
public sealed record SessionRules(string Character, float Drain = 1, HorrorLevel Horror = HorrorLevel.Adventure, Guidance Guidance = Guidance.Explorer, ulong Seed = 1);

public sealed record JournalEntry(string Kind, string Key, int Day, float Hour);

/// <summary>A tent or campfire the player has set up. Fuel is in game hours.</summary>
public sealed class CampProp
{
    public required string Id { get; init; }
    public required string Kind { get; init; }
    public required float X { get; init; }
    public required float Z { get; init; }
    public required float Yaw { get; init; }
    public float Fuel { get; set; }
}

/// <summary>
/// The live state of an expedition. The session mutates it in place, so saving is just serialising it
/// and nothing can be forgotten.
/// </summary>
public sealed class SaveData
{
    public int Version { get; init; } = 1;
    public required SessionRules Rules { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    public float Yaw { get; set; }
    public uint[] Random { get; set; } = [];
    public Vitals Vitals { get; init; } = new();
    public Weather Weather { get; init; } = new();
    public Dictionary<string, int> Items { get; init; } = [];
    public HashSet<string> Facts { get; init; } = [];
    /// <summary>Quest id to current stage; equal to the stage count when finished.</summary>
    public Dictionary<string, int> Quests { get; init; } = [];
    public List<JournalEntry> Journal { get; init; } = [];
    public Dictionary<string, int> Skills { get; init; } = [];
    public Dictionary<string, int> Trust { get; init; } = [];
    public List<PhotoRecord> Photos { get; init; } = [];
    /// <summary>Foraged spot to the day it was picked, so nature can grow back.</summary>
    public Dictionary<string, int> Collected { get; init; } = [];
    public List<CampProp> Camp { get; init; } = [];
    public string Refuge { get; set; } = "ranger-post";
    public float Disturbance { get; set; }
    public int Violations { get; set; }
    public CompanionOrder Companion { get; set; }
    public float Walked { get; set; }
    public float PlaySeconds { get; set; }
    public string? Ending { get; set; }

    public string Serialize() => JsonSerializer.Serialize(this, SaveJson.Default.SaveData);

    public static SaveData Deserialize(string json) =>
        JsonSerializer.Deserialize(json, SaveJson.Default.SaveData) ?? throw new InvalidDataException("The save is empty.");
}

[JsonSourceGenerationOptions(UseStringEnumConverter = true, IgnoreReadOnlyProperties = true)]
[JsonSerializable(typeof(SaveData))]
public sealed partial class SaveJson : JsonSerializerContext;
