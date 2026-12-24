using System.Text.Json;
using System.Text.Json.Serialization;
using IndoWildHike.AI;
using IndoWildHike.Core;
using IndoWildHike.World;

namespace IndoWildHike.Gameplay;

public enum ItemKind { Food, Drink, Medical, Ingredient, Material, Gear, Junk, Quest }

public sealed record ItemDefinition(string Id, ItemKind Kind, float Kg, Text Name, Text Text, Dictionary<string, float>? Effects);
public sealed record Recipe(string Id, string Kind, Dictionary<string, int> Needs, string Makes, int Count, float Speed, string? Leaves);
public sealed record SkillDefinition(string Id, Text Name, Text Text);
public sealed record SpeciesInfo(string Id, bool Protected, int Points, bool Spirit, Text Name, string Latin, Text Text, Text Tip);

/// <param name="At">A point of interest id, "npc:id", or [x, z].</param>
/// <param name="Done">A fact, or "item:id:count".</param>
public sealed record QuestStage(string Id, Text Goal, JsonElement? At, string Done, Text Note);
public sealed record Quest(string Id, bool Main, Text Name, Text Summary, QuestStage[] Stages, int Xp);

public sealed record NpcDefinition(string Id, string Name, Text Role, Routine[] Day);
public sealed record Choice(Text Say, string? To, string[]? When, string[]? Do);
public sealed record DialogueNode(string Id, bool Start, string[]? When, Text[] Say, Choice[]? Choices, string[]? Do, string? Else);

public sealed record EchoPhoto(string Id, float X, float Z, float Yaw, string? Reveals, Text Title, Text Back, Text Seen);
public sealed record Note(Text Title, Text Text);
public sealed record EndingText(Text Title, Text[] Text);
public sealed record Story(EchoPhoto[] Echoes, Dictionary<string, Note> Clues, Dictionary<string, Note> Lore, Text[] Stories, Dictionary<string, Text[]> Barks, Dictionary<string, EndingText> Endings);
public sealed record Placement(string Id, string Kind, string? Model, float X, float Z, float Yaw, float Height, string? Item, int Count, string? Fact, string[]? When, int Uses);

/// <summary>All authored content, loaded once. <see cref="Validate"/> catches dangling references before players do.</summary>
public sealed class GameContent
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new TextConverter(), new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public required IReadOnlyDictionary<string, ItemDefinition> Items { get; init; }
    public required IReadOnlyDictionary<string, Recipe> Recipes { get; init; }
    public required IReadOnlyDictionary<string, SkillDefinition> Skills { get; init; }
    public required IReadOnlyDictionary<string, SpeciesInfo> Species { get; init; }
    public required IReadOnlyDictionary<string, Quest> Quests { get; init; }
    public required IReadOnlyDictionary<string, NpcDefinition> Npcs { get; init; }
    public required IReadOnlyDictionary<string, DialogueNode[]> Dialogue { get; init; }
    public required Placement[] Placements { get; init; }
    public required Story Story { get; init; }

    public static GameContent Load() => new()
    {
        Items = Read<ItemDefinition[]>("items").ToDictionary(i => i.Id),
        Recipes = Read<Recipe[]>("recipes").ToDictionary(r => r.Id),
        Skills = Read<SkillDefinition[]>("skills").ToDictionary(s => s.Id),
        Species = Read<SpeciesInfo[]>("species").ToDictionary(s => s.Id),
        Quests = Read<Quest[]>("quests").ToDictionary(q => q.Id),
        Npcs = Read<NpcDefinition[]>("npcs").ToDictionary(n => n.Id),
        Dialogue = Read<Dictionary<string, DialogueNode[]>>("dialogue"),
        Placements = Read<Placement[]>("placements"),
        Story = Read<Story>("story"),
    };

    public Text NameOf(string itemId) => Items[itemId].Name;

    /// <summary>Every broken reference in the content, as readable messages.</summary>
    public IReadOnlyList<string> Validate(RegionDefinition region)
    {
        var errors = new List<string>();
        void Need(bool ok, string message) { if (!ok) errors.Add(message); }
        void NeedItem(string id, string where) => Need(Items.ContainsKey(id), $"{where}: unknown item '{id}'");
        void NeedText(Text text, string where) => Need(!string.IsNullOrWhiteSpace(text.Id) && !string.IsNullOrWhiteSpace(text.En), $"{where}: text missing in one language");

        foreach (var recipe in Recipes.Values)
        {
            NeedItem(recipe.Makes, $"recipe {recipe.Id}");
            if (recipe.Leaves is not null) NeedItem(recipe.Leaves, $"recipe {recipe.Id}");
            foreach (var need in recipe.Needs.Keys) NeedItem(need, $"recipe {recipe.Id}");
        }

        var facts = KnownFacts(region);

        void NeedCondition(string condition, string where)
        {
            var c = condition.TrimStart('!');
            var parts = c.Split(':');
            if (parts[0] == "item") NeedItem(parts[1], where);
            else if (parts[0] is "quest" or "done") Need(Quests.ContainsKey(parts[1]), $"{where}: unknown quest '{parts[1]}'");
            else Need(facts.Contains(c), $"{where}: nothing ever sets fact '{c}'");
        }
        void NeedEffects(string[]? effects, string where)
        {
            foreach (var effect in effects ?? [])
            {
                var parts = effect.Split(':');
                switch (parts[0])
                {
                    case "give" or "take": NeedItem(parts[1], where); break;
                    case "quest": Need(Quests.ContainsKey(parts[1]), $"{where}: unknown quest '{parts[1]}'"); break;
                    case "xp": Need(Skills.ContainsKey(parts[1]), $"{where}: unknown skill '{parts[1]}'"); break;
                    case "journal": Need(Story.Lore.ContainsKey(parts[1]), $"{where}: unknown lore '{parts[1]}'"); break;
                    case "fact" or "trust" or "spirit" or "pamali" or "companion": break;
                    default: errors.Add($"{where}: unknown effect '{effect}'"); break;
                }
            }
        }

        foreach (var (npc, nodes) in Dialogue)
        {
            Need(npc == "companion" || Npcs.ContainsKey(npc), $"dialogue: unknown npc '{npc}'");
            var ids = nodes.Select(n => n.Id).ToHashSet();
            Need(ids.Count == nodes.Length, $"dialogue {npc}: duplicate node id");
            foreach (var node in nodes)
            {
                var where = $"dialogue {npc}/{node.Id}";
                foreach (var text in node.Say) NeedText(text, where);
                foreach (var condition in node.When ?? []) NeedCondition(condition, where);
                NeedEffects(node.Do, where);
                Need(node.Else is null || ids.Contains(node.Else), $"{where}: unknown node '{node.Else}'");
                foreach (var choice in node.Choices ?? [])
                {
                    NeedText(choice.Say, where);
                    Need(choice.To is null || ids.Contains(choice.To), $"{where}: unknown node '{choice.To}'");
                    foreach (var condition in choice.When ?? []) NeedCondition(condition, where);
                    NeedEffects(choice.Do, where);
                }
            }
        }
        foreach (var npc in Npcs.Keys) Need(Dialogue.ContainsKey(npc), $"npc {npc}: has no dialogue");
        foreach (var quest in Quests.Values)
            foreach (var stage in quest.Stages)
            {
                var where = $"quest {quest.Id}/{stage.Id}";
                NeedCondition(stage.Done, where);
                NeedText(stage.Goal, where);
                if (stage.At is not { ValueKind: JsonValueKind.String } at) continue;
                var target = at.GetString()!;
                Need(target.StartsWith("npc:") ? Npcs.ContainsKey(target[4..]) : region.Pois.Any(p => p.Id == target), $"{where}: unknown place '{target}'");
            }
        foreach (var p in Placements)
        {
            if (p.Item is not null) NeedItem(p.Item, $"placement {p.Id}");
            foreach (var condition in p.When ?? []) NeedCondition(condition, $"placement {p.Id}");
            if (p.Kind == "clue") Need(Story.Clues.ContainsKey(p.Id), $"placement {p.Id}: has no clue text");
        }
        foreach (var species in AI.Species.All) Need(Species.ContainsKey(species.Id), $"species {species.Id}: has no journal entry");
        return errors;
    }

    /// <summary>Every fact that can become true. The co-op server refuses anything else.</summary>
    public HashSet<string> KnownFacts(RegionDefinition region)
    {
        var effects = Dialogue.Values.SelectMany(n => n).SelectMany(n => (n.Do ?? []).Concat((n.Choices ?? []).SelectMany(c => c.Do ?? [])));
        return [.. EngineFacts(region), .. effects.Where(e => e.StartsWith("fact:")).Select(e => e[5..]), .. Placements.Where(p => p.Fact is not null).Select(p => p.Fact!)];
    }

    /// <summary>Facts set by code rather than by content.</summary>
    private static IEnumerable<string> EngineFacts(RegionDefinition region) =>
        region.Pois.Select(p => $"reach.{p.Id}")
            .Concat(["camp.lake", "night.gamelan", "echo.1", "echo.2", "echo.3", "bridge.fixed", "gong.returned", "gong.kept", "gong.decided", "gong.struck", "shrine.offering", "home", "photo.sunrise"])
            .Concat(AI.Species.All.Select(s => $"photo60.{s.Id}"))
            .Concat(region.Trails.Where(t => t.Hidden).Select(t => $"trail.{t.Id}"));

    private static T Read<T>(string name)
    {
        using var stream = typeof(GameContent).Assembly.GetManifestResourceStream($"content/{name}.json")
            ?? throw new FileNotFoundException($"Content '{name}.json' is not embedded.");
        return JsonSerializer.Deserialize<T>(stream, Options) ?? throw new InvalidDataException($"Content '{name}.json' is empty.");
    }

    /// <summary>Reads both {"id": "...", "en": "..."} and the compact ["...", "..."].</summary>
    private sealed class TextConverter : JsonConverter<Text>
    {
        public override Text Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            using var json = JsonDocument.ParseValue(ref reader);
            var root = json.RootElement;
            return root.ValueKind == JsonValueKind.Array
                ? new Text(root[0].GetString()!, root[1].GetString()!)
                : new Text(root.GetProperty("id").GetString()!, root.GetProperty("en").GetString()!);
        }

        public override void Write(Utf8JsonWriter writer, Text value, JsonSerializerOptions options) => throw new NotSupportedException();
    }
}
