using IndoWildHike.Gameplay;
using Microsoft.Data.Sqlite;

namespace IndoWildHike.Persistence;

/// <summary>What the load menu shows without reading the whole save.</summary>
public sealed record SaveSummary(string Slot, string Character, int Day, float Hour, string Place, float PlaySeconds, string? Ending, DateTimeOffset SavedAt);

/// <summary>Saves and photographs in one SQLite file. Each write is a transaction, so a crash cannot leave half a save.</summary>
public sealed class SaveStore : IDisposable
{
    public const string AutoSlot = "auto";
    private readonly SqliteConnection _db;

    public SaveStore(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        _db.Open();
        Run("""
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS saves (
                slot TEXT PRIMARY KEY, character TEXT NOT NULL, day INTEGER NOT NULL, hour REAL NOT NULL, place TEXT NOT NULL,
                seconds REAL NOT NULL, ending TEXT, saved_at INTEGER NOT NULL, data TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS photos (id TEXT PRIMARY KEY, jpeg BLOB NOT NULL, taken_at INTEGER NOT NULL);
            """);
    }

    /// <summary>The per-user data folder. IWH_DATA overrides it, for tests and portable installs.</summary>
    public static string DataFolder { get; } = Environment.GetEnvironmentVariable("IWH_DATA")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Syubadubin Studios", "Indo Wild Hike");

    public void Save(string slot, SaveData state, string place) => Run("""
        INSERT INTO saves VALUES ($slot, $character, $day, $hour, $place, $seconds, $ending, $now, $data)
        ON CONFLICT (slot) DO UPDATE SET character = excluded.character, day = excluded.day, hour = excluded.hour, place = excluded.place,
            seconds = excluded.seconds, ending = excluded.ending, saved_at = excluded.saved_at, data = excluded.data
        """,
        ("$slot", slot), ("$character", state.Rules.Character), ("$day", state.Weather.Day), ("$hour", state.Weather.Hour), ("$place", place),
        ("$seconds", state.PlaySeconds), ("$ending", (object?)state.Ending ?? DBNull.Value), ("$now", DateTimeOffset.UtcNow.ToUnixTimeSeconds()), ("$data", state.Serialize()));

    public SaveData? Load(string slot)
    {
        using var command = Command("SELECT data FROM saves WHERE slot = $slot", ("$slot", slot));
        return command.ExecuteScalar() is string json ? SaveData.Deserialize(json) : null;
    }

    public IReadOnlyList<SaveSummary> List()
    {
        using var command = Command("SELECT slot, character, day, hour, place, seconds, ending, saved_at FROM saves ORDER BY saved_at DESC, slot");
        using var row = command.ExecuteReader();
        var saves = new List<SaveSummary>();
        while (row.Read())
            saves.Add(new SaveSummary(row.GetString(0), row.GetString(1), row.GetInt32(2), row.GetFloat(3), row.GetString(4), row.GetFloat(5),
                row.IsDBNull(6) ? null : row.GetString(6), DateTimeOffset.FromUnixTimeSeconds(row.GetInt64(7))));
        return saves;
    }

    public void Delete(string slot) => Run("DELETE FROM saves WHERE slot = $slot", ("$slot", slot));

    public void AddPhoto(string id, byte[] jpeg) =>
        Run("INSERT OR REPLACE INTO photos VALUES ($id, $jpeg, $now)", ("$id", id), ("$jpeg", jpeg), ("$now", DateTimeOffset.UtcNow.ToUnixTimeSeconds()));

    public byte[]? Photo(string id)
    {
        using var command = Command("SELECT jpeg FROM photos WHERE id = $id", ("$id", id));
        return command.ExecuteScalar() as byte[];
    }

    public void Dispose() => _db.Dispose();

    private void Run(string sql, params (string Name, object Value)[] values)
    {
        using var command = Command(sql, values);
        command.ExecuteNonQuery();
    }

    private SqliteCommand Command(string sql, params (string Name, object Value)[] values)
    {
        var command = _db.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value);
        return command;
    }
}
