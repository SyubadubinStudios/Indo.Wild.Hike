using System.Buffers.Binary;
using System.Numerics;

namespace IndoWildHike.Physics;

public enum MoveMode { Ground, Air, Swim, Climb }

[Flags]
public enum MoveFlags { None = 0, Sprinting = 1, Crouching = 2, Lamp = 4, FirstPerson = 8 }

/// <summary>
/// What the renderer tells the simulation once per tick. Rapier in the webview moves the body;
/// this project turns the result into gameplay consequences and checks that it was possible.
/// </summary>
public readonly record struct PlayerReport(
    Vector3 Position, float Yaw, float CameraYaw, float CameraPitch, float Speed, float WaterDepth, float Impact, float Elapsed, MoveMode Mode, MoveFlags Flags)
{
    public const int Size = 48;

    public bool Has(MoveFlags flag) => (Flags & flag) != 0;
    public bool Moving => Speed > 0.25f;

    public static PlayerReport Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Size) throw new ArgumentException($"A player report is {Size} bytes, got {bytes.Length}.");
        return new PlayerReport(
            new Vector3(Float(bytes, 0), Float(bytes, 1), Float(bytes, 2)), Float(bytes, 3), Float(bytes, 4), Float(bytes, 5),
            Float(bytes, 6), Float(bytes, 7), Float(bytes, 8), Math.Clamp(Float(bytes, 9), 0, 0.5f),
            (MoveMode)Math.Clamp(BinaryPrimitives.ReadInt32LittleEndian(bytes[40..]), 0, 3), (MoveFlags)BinaryPrimitives.ReadInt32LittleEndian(bytes[44..]));
    }

    private static float Float(ReadOnlySpan<byte> bytes, int index)
    {
        var value = BinaryPrimitives.ReadSingleLittleEndian(bytes[(index * 4)..]);
        return float.IsFinite(value) ? value : 0;
    }
}
