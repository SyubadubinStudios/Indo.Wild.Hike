using System.Text.Json;
using System.Text.Json.Serialization;
using IndoWildHike.AI;
using IndoWildHike.Core;
using IndoWildHike.Gameplay;

namespace IndoWildHike.Persistence;

public enum QualityPreset { Auto, Low, Medium, High, Ultra }

public sealed record GameSettings
{
    public Language Language { get; init; } = Language.Indonesian;
    public QualityPreset Quality { get; init; } = QualityPreset.Auto;
    public float FieldOfView { get; init; } = 58;
    public float Sensitivity { get; init; } = 1;
    public bool InvertY { get; init; }
    public float MasterVolume { get; init; } = 0.8f;
    public float MusicVolume { get; init; } = 0.7f;
    public float EffectsVolume { get; init; } = 0.9f;
    public float Brightness { get; init; } = 1;
    public bool CameraShake { get; init; } = true;
    public float TextScale { get; init; } = 1;
    public HorrorLevel Horror { get; init; } = HorrorLevel.Adventure;
    public Guidance Guidance { get; init; } = Guidance.Explorer;
    public string PlayerName { get; init; } = "";
    public string ServerUrl { get; init; } = "http://localhost:5179";

    private static string FilePath => Path.Combine(SaveStore.DataFolder, "settings.json");

    /// <summary>Settings are a convenience: an unreadable file falls back to defaults rather than blocking the game.</summary>
    public static GameSettings Load()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize(File.ReadAllText(FilePath), SettingsJson.Default.GameSettings) ?? new() : new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(SaveStore.DataFolder);
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, SettingsJson.Default.GameSettings));
        File.Move(temporary, FilePath, overwrite: true);
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(GameSettings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
