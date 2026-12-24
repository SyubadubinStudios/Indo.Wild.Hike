using System.Text.Json;
using System.Text.Json.Serialization;
using IndoWildHike.Core;

namespace IndoWildHike.World;

public sealed record LakeDefinition(float X, float Z, float Radius, float Level, float Depth);
public sealed record RiverPoint(float X, float Z, float Y, float Width);
public sealed record HeightAnchor(float X, float Z, float Y);
public sealed record Poi(string Id, string Kind, float X, float Z, float Y, float Radius, bool Camp, Text Name);
public sealed record Trail(string Id, float Width, bool Hidden, float[][] Points);
/// <summary>A static model. Yaw is in degrees; the renderer places it and the navigation grid avoids it.</summary>
public sealed record Structure(string Model, float X, float Z, float Yaw);
public sealed record Biome(string Kind, float X, float Z, float Radius);

/// <summary>The hand-authored part of a region. Everything else is derived from it by <see cref="TerrainBaker"/>.</summary>
public sealed record RegionDefinition(
    string Id, Text Name, ulong Seed, float Size, float AltitudeOffset, LakeDefinition Lake,
    RiverPoint[] River, HeightAnchor[] Anchors, Poi[] Pois, Trail[] Trails, Biome[] Biomes, Structure[] Structures)
{
    public Poi Poi(string id) => Pois.FirstOrDefault(p => p.Id == id)
        ?? throw new KeyNotFoundException($"Region '{Id}' has no point of interest '{id}'.");

    public string ToJson() => JsonSerializer.Serialize(this, WorldJson.Default.RegionDefinition);

    public static RegionDefinition Parse(Stream json) =>
        JsonSerializer.Deserialize(json, WorldJson.Default.RegionDefinition)
        ?? throw new InvalidDataException("Region definition is empty.");
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(RegionDefinition))]
public sealed partial class WorldJson : JsonSerializerContext;
