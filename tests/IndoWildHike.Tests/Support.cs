using System.Buffers.Binary;
using System.Numerics;
using IndoWildHike.AI;
using IndoWildHike.Gameplay;
using IndoWildHike.Physics;
using IndoWildHike.World;

namespace IndoWildHike.Tests;

/// <summary>Loaded once: parsing the world and building the navigation grid is the slow part.</summary>
public sealed class ValleyFixture
{
    public WorldData World { get; } = WorldData.Load("lembah-kabut");
    public GameContent Content { get; } = GameContent.Load();
    public NavGrid Nav { get; }

    public ValleyFixture() => Nav = new NavGrid(World);

    public Hiker NewHiker(HorrorLevel horror = HorrorLevel.Off, ulong seed = 7, string character = "arga") =>
        new(new GameSession(Content, World, Nav, GameSession.NewGame(new SessionRules(character, 1, horror, Guidance.Explorer, seed), World)));
}

/// <summary>Plays the game the way the renderer does: only through reports and the public verbs.</summary>
public sealed class Hiker(GameSession game)
{
    public GameSession Game { get; } = game;
    public List<Notice> Notices { get; } = Subscribe(game);
    public byte[] LastSnapshot { get; private set; } = [];

    private static List<Notice> Subscribe(GameSession game)
    {
        var notices = new List<Notice>();
        game.Noticed += notices.Add;
        return notices;
    }

    public void Tick(float seconds = 0.1f, float speed = 0, MoveFlags flags = MoveFlags.None, float? yaw = null, MoveMode mode = MoveMode.Ground, float impact = 0) =>
        TickAt(Game.Position, seconds, speed, flags, yaw, mode, impact);

    public void TickAt(Vector3 position, float seconds = 0.1f, float speed = 0, MoveFlags flags = MoveFlags.None, float? yaw = null, MoveMode mode = MoveMode.Ground, float impact = 0)
    {
        for (var left = seconds; left > 0.0001f; left -= 0.1f)
            LastSnapshot = Game.Tick(Report(position, Math.Min(left, 0.1f), speed, flags, yaw ?? Game.Report.CameraYaw, mode, impact));
    }

    /// <summary>Appear somewhere and let the slow checks run, looking toward a point of interest.</summary>
    public void GoTo(float x, float z, float lookX, float lookZ)
    {
        var p = Game.World.OnGround(x, z);
        TickAt(p, 1.2f, yaw: MathF.Atan2(lookX - x, lookZ - z));
    }

    /// <summary>Stand within reach of something, facing it.</summary>
    public void Approach(float x, float z) => GoTo(x + 1.1f, z + 0.9f, x, z);

    public void TalkTo(string npc, params string[] replies)
    {
        if (Game.Focus?.Id != npc) throw new InvalidOperationException($"Expected to face '{npc}' but the focus is '{Game.Focus?.Id}'.");
        Game.Interact();
        foreach (var reply in replies)
            Game.Choose(Game.Talking!.Choices.FirstOrDefault(c => c.Say.En.Contains(reply)) ?? throw new InvalidOperationException($"No reply containing '{reply}' in {npc}/{Game.Talking!.Node.Id}."));
        Game.EndTalk();
        Tick(0.6f);
    }

    public static byte[] Report(Vector3 p, float elapsed, float speed, MoveFlags flags, float yaw, MoveMode mode, float impact)
    {
        var bytes = new byte[PlayerReport.Size];
        float[] values = [p.X, p.Y, p.Z, yaw, yaw, 0, speed, 0, impact, elapsed];
        for (var i = 0; i < values.Length; i++) BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * 4), values[i]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(40), (int)mode);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(44), (int)flags);
        return bytes;
    }
}
