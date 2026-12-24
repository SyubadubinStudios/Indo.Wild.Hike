using System.Buffers;
using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;
using IndoWildHike.AI;

namespace IndoWildHike.Gameplay;

/// <summary>A one-off instruction to the renderer. Shapes match GameEvent in protocol.ts.</summary>
public sealed record RendererEvent(string Type)
{
    public string? Id { get; init; }
    public string? Model { get; init; }
    public string? Name { get; init; }
    public float? X { get; init; }
    public float? Y { get; init; }
    public float? Z { get; init; }
    public float? Yaw { get; init; }
    public float? Power { get; init; }
    public float? Volume { get; init; }
    public float? Distance { get; init; }
    public float? Amount { get; init; }
    public bool? On { get; init; }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(List<RendererEvent>))]
internal sealed partial class RendererJson : JsonSerializerContext;

/// <summary>Per-tick values that shape how the renderer moves the player and lights the scene.</summary>
public readonly record struct Frame(float Tension, float Fear, float SpeedFactor, bool CanSprint, bool CanClimb, Clip? PlayerClip);

public readonly record struct EntityState(int Id, int Model, Clip Clip, AgentFlags Flags, float X, float Y, float Z, float Yaw, float Speed);

/// <summary>Packs a tick into one little-endian buffer: about 2 KB at 10 Hz instead of hundreds of interop calls.</summary>
public static class SnapshotWriter
{
    private const int HeaderSize = 44;
    private const int EntitySize = 28;

    public static byte[] Write(Weather weather, float wetness, Frame frame, IReadOnlyList<EntityState> entities, List<RendererEvent> events)
    {
        var json = events.Count == 0 ? [] : JsonSerializer.SerializeToUtf8Bytes(events, RendererJson.Default.ListRendererEvent);
        var buffer = new byte[HeaderSize + entities.Count * EntitySize + 4 + json.Length];
        var o = 0;
        void F(float v) { BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(o), v); o += 4; }
        F(weather.Hour); F(weather.Cloud); F(weather.Rain); F(weather.Fog); F(weather.Surge); F(weather.Wind);
        F(wetness); F(frame.Tension); F(frame.Fear); F(frame.SpeedFactor);
        buffer[o++] = (byte)((frame.CanSprint ? 1 : 0) | (frame.CanClimb ? 2 : 0));
        buffer[o++] = frame.PlayerClip is { } clip ? (byte)clip : (byte)255;
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(o), (ushort)entities.Count);
        o += 2;
        foreach (var e in entities)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(o), (ushort)e.Id);
            buffer[o + 2] = (byte)e.Model;
            buffer[o + 3] = (byte)e.Clip;
            BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(o + 4), (uint)e.Flags);
            o += 8;
            F(e.X); F(e.Y); F(e.Z); F(e.Yaw); F(e.Speed);
        }
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(o), json.Length);
        json.CopyTo(buffer, o + 4);
        return buffer;
    }
}
