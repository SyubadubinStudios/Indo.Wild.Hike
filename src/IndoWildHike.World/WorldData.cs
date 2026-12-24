using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using IndoWildHike.Core;

namespace IndoWildHike.World;

public enum Surface : byte { Forest, Grass, Rock, Trail, Riverbed, Water }

public enum PlantKind : byte
{
    Rasamala, Puspa, Bamboo, TreeFern, Banana, DeadTree,
    FernBush = 16, Shrub, AlangAlang, Boulder, Stone, Log,
}

/// <summary>One placed plant or rock, packed to 8 bytes so tens of thousands cross to the renderer in a single buffer.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly record struct PlantInstance(short PackedX, short PackedZ, PlantKind Kind, byte PackedYaw, byte PackedScale, byte Variant)
{
    public const float Unit = 1f / 32f;
    public float X => PackedX * Unit;
    public float Z => PackedZ * Unit;
    public float Scale => 0.5f + PackedScale / 128f;
    public bool IsTree => (byte)Kind < 16;
}

public readonly record struct RiverSample(float X, float Z, float Y, float Width);

/// <summary>A baked region: what the simulation, the navigation grid and the renderer all read.</summary>
public sealed class WorldData
{
    private const uint Magic = 0x31485749; // "IWH1"
    public const int SplatResolution = 1024;
    public const float MaxHeight = 640f;

    public required RegionDefinition Region { get; init; }
    public required Heightfield Terrain { get; init; }
    /// <summary>RGBA weights for grass, rock, trail, riverbed. Forest floor is whatever remains.</summary>
    public required byte[] Splat { get; init; }
    public required PlantInstance[] Plants { get; init; }
    public required RiverSample[] River { get; init; }

    public static WorldData Load(string regionId)
    {
        var assembly = typeof(WorldData).Assembly;
        using var definition = assembly.GetManifestResourceStream($"worlds/{regionId}/region.json")
            ?? throw new FileNotFoundException($"Region '{regionId}' is not embedded in the World assembly.");
        using var baked = assembly.GetManifestResourceStream($"worlds/{regionId}/terrain.iwh")
            ?? throw new FileNotFoundException($"Region '{regionId}' is not baked. Run: dotnet run --project src/IndoWildHike.Tools -- bake {regionId}");
        return Read(RegionDefinition.Parse(definition), baked);
    }

    /// <summary>Ground height including the pads and trails, without water.</summary>
    public float Ground(float x, float z) => Terrain.Sample(x, z);

    public Vector3 OnGround(float x, float z) => new(x, Ground(x, z), z);

    /// <summary>Water surface height at a position, or null on dry land.</summary>
    public float? WaterLevel(float x, float z)
    {
        var ground = Ground(x, z);
        var lake = Region.Lake;
        float dx = x - lake.X, dz = z - lake.Z;
        if (dx * dx + dz * dz < lake.Radius * lake.Radius * 1.9f && ground < lake.Level) return lake.Level;

        for (var i = 1; i < River.Length; i++)
        {
            var a = River[i - 1];
            var b = River[i];
            if (MathF.Abs(x - a.X) > 24 || MathF.Abs(z - a.Z) > 24) continue;
            var (distance, t) = MathX.DistanceToSegment(x, z, a.X, a.Z, b.X, b.Z);
            if (distance > MathX.Lerp(a.Width, b.Width, t) * 0.75f) continue;
            var level = MathX.Lerp(a.Y, b.Y, t);
            if (ground < level) return level;
        }
        return null;
    }

    public float WaterDepth(float x, float z) => WaterLevel(x, z) is { } level ? Math.Max(0, level - Ground(x, z)) : 0;

    public Surface SurfaceAt(float x, float z)
    {
        if (WaterDepth(x, z) > 0.15f) return Surface.Water;
        var u = Math.Clamp((int)((x / Region.Size + 0.5f) * SplatResolution), 0, SplatResolution - 1);
        var v = Math.Clamp((int)((z / Region.Size + 0.5f) * SplatResolution), 0, SplatResolution - 1);
        var texel = Splat.AsSpan((v * SplatResolution + u) * 4, 4);
        int best = -1, weight = 255 - Math.Min(255, texel[0] + texel[1] + texel[2] + texel[3]);
        for (var i = 0; i < 4; i++)
            if (texel[i] > weight) (best, weight) = (i, texel[i]);
        return (Surface)(best + 1);
    }

    /// <summary>The nearest named place whose area contains the position.</summary>
    public Poi? PlaceAt(float x, float z, float margin = 1.3f)
    {
        Poi? best = null;
        var bestDistance = float.MaxValue;
        foreach (var poi in Region.Pois)
        {
            var distance = MathF.Sqrt((poi.X - x) * (poi.X - x) + (poi.Z - z) * (poi.Z - z));
            if (distance < poi.Radius * margin && distance < bestDistance) (best, bestDistance) = (poi, distance);
        }
        return best;
    }

    public byte[] PackHeights()
    {
        var bytes = new byte[Terrain.Heights.Length * 2];
        for (var i = 0; i < Terrain.Heights.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * 2), Quantize(Terrain.Heights[i]));
        return bytes;
    }

    public byte[] PackPlants() => MemoryMarshal.AsBytes(Plants.AsSpan()).ToArray();
    public byte[] PackRiver() => MemoryMarshal.AsBytes(River.AsSpan()).ToArray();

    public void Write(Stream output)
    {
        using var brotli = new BrotliStream(output, CompressionLevel.Optimal, leaveOpen: true);
        using var writer = new BinaryWriter(brotli);
        writer.Write(Magic);
        writer.Write(Terrain.Resolution);
        // Delta-encoding rows makes smooth terrain compress to roughly half the size.
        ushort previous = 0;
        foreach (var height in Terrain.Heights)
        {
            var value = Quantize(height);
            writer.Write((ushort)(value - previous));
            previous = value;
        }
        writer.Write(Splat);
        writer.Write(Plants.Length);
        writer.Write(MemoryMarshal.AsBytes(Plants.AsSpan()));
        writer.Write(River.Length);
        writer.Write(MemoryMarshal.AsBytes(River.AsSpan()));
    }

    public static WorldData Read(RegionDefinition region, Stream input)
    {
        using var brotli = new BrotliStream(input, CompressionMode.Decompress, leaveOpen: true);
        using var reader = new BinaryReader(brotli);
        if (reader.ReadUInt32() != Magic) throw new InvalidDataException("Not an Indo Wild Hike terrain file.");
        var resolution = reader.ReadInt32();
        var raw = new byte[resolution * resolution * 2];
        brotli.ReadExactly(raw);
        var heights = new float[resolution * resolution];
        ushort value = 0;
        for (var i = 0; i < heights.Length; i++)
        {
            value += BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(i * 2));
            heights[i] = value * (MaxHeight / ushort.MaxValue);
        }
        var splat = new byte[SplatResolution * SplatResolution * 4];
        brotli.ReadExactly(splat);
        var plants = new PlantInstance[reader.ReadInt32()];
        brotli.ReadExactly(MemoryMarshal.AsBytes(plants.AsSpan()));
        var river = new RiverSample[reader.ReadInt32()];
        brotli.ReadExactly(MemoryMarshal.AsBytes(river.AsSpan()));
        return new WorldData
        {
            Region = region, Terrain = new Heightfield(resolution, region.Size, heights),
            Splat = splat, Plants = plants, River = river,
        };
    }

    private static ushort Quantize(float height) =>
        (ushort)Math.Clamp(MathF.Round(height * (ushort.MaxValue / MaxHeight)), 0, ushort.MaxValue);
}
