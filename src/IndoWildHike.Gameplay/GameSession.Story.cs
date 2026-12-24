using System.Numerics;
using System.Text.Json;
using IndoWildHike.AI;
using IndoWildHike.Core;
using IndoWildHike.World;

namespace IndoWildHike.Gameplay;

/// <summary>An open dialogue: who is speaking, the lines, and the replies available now.</summary>
public sealed record Conversation(string Speaker, string Name, Text? Role, DialogueNode Node, IReadOnlyList<Choice> Choices, Vector3 Position);

/// <summary>Where the current goal is, if the game knows a place for it.</summary>
public sealed record Objective(Quest Quest, QuestStage Stage, Vector3? Target);

public sealed partial class GameSession
{
    private string _tracked = "kabut";

    public Conversation? Talking { get; private set; }

    public string Tracked
    {
        get => _tracked;
        set { _tracked = value; Notify(); }
    }

    public Objective? Current => ObjectiveFor(_tracked) ?? ObjectiveFor("kabut");

    public Objective? ObjectiveFor(string questId)
    {
        if (!State.Quests.TryGetValue(questId, out var index)) return null;
        var quest = Content.Quests[questId];
        return index < quest.Stages.Length ? new Objective(quest, quest.Stages[index], Locate(quest.Stages[index].At)) : null;
    }

    private Vector3? Locate(JsonElement? at)
    {
        if (at is not { } value) return null;
        if (value.ValueKind == JsonValueKind.Array) return World.OnGround(value[0].GetSingle(), value[1].GetSingle());
        var id = value.GetString()!;
        if (id.StartsWith("npc:")) return _villagers[id[4..]].Position;
        var poi = World.Region.Poi(id);
        return World.OnGround(poi.X, poi.Z);
    }

    /// <summary>Whether every condition holds. "!" negates.</summary>
    public bool Holds(string[]? conditions)
    {
        foreach (var condition in conditions ?? [])
        {
            var negated = condition[0] == '!';
            var parts = (negated ? condition[1..] : condition).Split(':');
            var holds = parts[0] switch
            {
                "item" => Inventory.Has(parts[1], int.Parse(parts[2])),
                "quest" => State.Quests.TryGetValue(parts[1], out var stage) && stage < Content.Quests[parts[1]].Stages.Length,
                "done" => State.Quests.TryGetValue(parts[1], out var stage) && stage >= Content.Quests[parts[1]].Stages.Length,
                _ => State.Facts.Contains(parts[0]),
            };
            if (holds == negated) return false;
        }
        return true;
    }

    /// <summary>Record that something happened. Quests, dialogue and co-op partners all listen for facts.</summary>
    public void Learn(string fact, bool shared = false)
    {
        if (!State.Facts.Add(fact)) return;
        if (!shared) FactSet?.Invoke(fact);
        if (fact is "dimas.treated") SyncDimas();
        CheckQuests();
    }

    /// <summary>Someone else in the party found or did something.</summary>
    public void LearnFromParty(string fact, string by)
    {
        if (State.Facts.Contains(fact)) return;
        Learn(fact, shared: true);
        if (fact == "home") GoHome();
        else if (!fact.StartsWith("reach.") && !fact.StartsWith("photo")) Say(NoticeKind.Quest, ($"{by} menemukan sesuatu yang penting.", $"{by} found something important."));
        if (fact == "gong.returned") ShowGong();
    }

    /// <summary>True at the edge of a sacred place until the player asks leave to enter.</summary>
    public bool ShouldGreet => Sacred is { } place && !State.Facts.Contains($"greeted.{place.Id}");

    private void SyncDimas()
    {
        if (!State.Facts.Contains("dimas.treated")) return;
        var dimas = _villagers["dimas"];
        dimas.Following = true;
        if (MathX.DistanceXZ(dimas.Position, Position) > 60) dimas.Position = World.OnGround(Position.X - 2, Position.Z - 2);
    }

    private void Arrive()
    {
        if (Place is not { } place) return;
        if (State.Facts.Add($"reach.{place.Id}"))
        {
            FactSet?.Invoke($"reach.{place.Id}");
            Say(NoticeKind.Story, ($"{place.Name.Id}, {World.Region.AltitudeOffset + place.Y:0} mdpl", $"{place.Name.En}, {World.Region.AltitudeOffset + place.Y:0} m"));
            Train("endurance", 12);
            if (place.Id is "summit" or "suwung" or "meadow") Bark(place.Id);
            CheckQuests();
        }
        if (place.Kind is "shrine" or "ruins" && Within(place.X, place.Z, place.Radius * 0.62f) && !State.Facts.Contains($"greeted.{place.Id}") && State.Facts.Add($"trespass.{place.Id}"))
            Offend(("Kamu masuk tanpa mengucapkan punten. Tekan T untuk meminta izin.", "You entered without saying punten. Press T to ask leave."), 12);
        if (place.Id == "cikabut" && State.Facts.Contains("dimas.treated") && !State.Facts.Contains("home"))
        {
            if (Inventory.Has("gong")) Learn("gong.kept");
            Learn("gong.decided");
            GoHome();
        }
    }

    private void CheckQuests()
    {
        foreach (var id in State.Quests.Keys.ToArray())
        {
            var quest = Content.Quests[id];
            while (State.Quests[id] < quest.Stages.Length && Holds([quest.Stages[State.Quests[id]].Done]))
            {
                var next = ++State.Quests[id];
                if (next < quest.Stages.Length)
                {
                    Discover("quest", $"{id}/{quest.Stages[next].Id}");
                    var goal = quest.Stages[next].Goal;
                    Say(NoticeKind.Quest, goal);
                    Sound("page", 0.5f);
                    continue;
                }
                Say(NoticeKind.Quest, ($"Selesai: {quest.Name.Id}", $"Complete: {quest.Name.En}"));
                Sound("success", 0.7f);
                foreach (var skill in Content.Skills.Keys) Train(skill, quest.Xp / 6f);
                if (_tracked == id) _tracked = "kabut";
            }
        }
    }

    private void StartQuest(string id)
    {
        if (!State.Quests.TryAdd(id, 0)) return;
        var quest = Content.Quests[id];
        Discover("quest", $"{id}/{quest.Stages[0].Id}");
        Say(NoticeKind.Quest, ($"Tugas baru: {quest.Name.Id}", $"New task: {quest.Name.En}"));
        Sound("page", 0.6f);
        CheckQuests();
    }

    internal void Discover(string kind, string key)
    {
        if (State.Journal.Exists(j => j.Kind == kind && j.Key == key)) return;
        State.Journal.Add(new JournalEntry(kind, key, Weather.Day, Weather.Hour));
        if (kind is "species") Say(NoticeKind.Journal, ($"Jurnal: {Content.Species[key].Name.Id}", $"Journal: {Content.Species[key].Name.En}"));
        else if (kind is "lore") Say(NoticeKind.Journal, ($"Jurnal: {Content.Story.Lore[key].Title.Id}", $"Journal: {Content.Story.Lore[key].Title.En}"));
    }

    public void Talk(string id)
    {
        var nodes = Content.Dialogue[id];
        var entry = nodes.FirstOrDefault(n => n.Start && Holds(n.When));
        if (entry is null) return;
        Activity = Activity.Talking;
        if (_villagers.TryGetValue(id, out var villager)) villager.Talking = true;
        else _companion.Talking = true;
        Show(id, entry);
    }

    public void Choose(Choice choice)
    {
        if (Talking is not { } talk || !Holds(choice.When)) return;
        Apply(talk.Speaker, choice.Do);
        if (choice.To is null || Talking is null) { EndTalk(); return; }
        Show(talk.Speaker, Content.Dialogue[talk.Speaker].First(n => n.Id == choice.To));
    }

    public void EndTalk()
    {
        if (Talking is { } talk)
        {
            if (_villagers.TryGetValue(talk.Speaker, out var villager)) villager.Talking = false;
            else _companion.Talking = false;
        }
        Talking = null;
        if (Activity == Activity.Talking) Activity = Activity.Free;
        Notify();
    }

    private void Show(string id, DialogueNode node)
    {
        while (!Holds(node.When) && node.Else is { } other) node = Content.Dialogue[id].First(n => n.Id == other);
        var npc = Content.Npcs.GetValueOrDefault(id);
        var agent = _villagers.TryGetValue(id, out var villager) ? villager.Position : _companion.Position;
        Apply(id, node.Do);
        Talking = new Conversation(id, npc?.Name ?? CompanionName, npc?.Role, node, [.. (node.Choices ?? []).Where(c => Holds(c.When))], agent);
        Sound("page", 0.25f);
        Notify();
    }

    private void Apply(string speaker, string[]? effects)
    {
        foreach (var effect in effects ?? [])
        {
            var parts = effect.Split(':');
            switch (parts[0])
            {
                case "fact": Learn(parts[1]); break;
                case "give": Give(parts[1], int.Parse(parts[2])); break;
                case "take": Inventory.Remove(parts[1], int.Parse(parts[2])); break;
                case "quest": StartQuest(parts[1]); break;
                case "trust": State.Trust[speaker] = Math.Min(100, State.Trust.GetValueOrDefault(speaker) + int.Parse(parts[1])); break;
                case "xp": Train(parts[1], int.Parse(parts[2])); break;
                case "journal": Discover("lore", parts[1]); break;
                case "spirit": Vitals.Spirit = Math.Min(100, Vitals.Spirit + int.Parse(parts[1])); break;
                case "pamali": State.Disturbance = Math.Max(0, State.Disturbance - 15); break;
                case "companion": _companion.Order = parts[1] == "wait" ? CompanionOrder.Wait : CompanionOrder.Follow; break;
                default: throw new InvalidDataException($"Unknown dialogue effect '{effect}'.");
            }
        }
    }

    /// <summary>Break a taboo. The valley remembers, and the director reads this number.</summary>
    private void Offend(Text text, float amount)
    {
        State.Violations++;
        State.Disturbance = Math.Min(100, State.Disturbance + amount);
        Sound("whisper", 0.8f);
        Warn(text);
        Notify();
    }

    private void NightOfTheGamelan()
    {
        Activity = Activity.Free;
        Weather.Set(WeatherKind.Storm, 2.2f);
        (Weather.SurgeTarget, Weather.Surge) = (0.8f, 0.35f);
        _director.SurgeFor(50);
        SoundAt("gong", new Vector3(260, 140, -390), 3);
        Emit(new("shake") { Amount = 0.4f });
        Say(NoticeKind.Story, ("Kamu terbangun. Hujan, lalu di baliknya: gamelan. Dari arah air terjun, tempat tidak ada siapa-siapa.", "You wake. Rain, and behind it a gamelan. From the direction of the falls, where nobody lives."));
        if (Spot("campfire", 25) is { } fire) Stoke(fire, 1);
        else Warn(("Nyalakan api sebelum kabut sampai ke kemah.", "Get a fire going before the mist reaches the camp."));
        Bark("silence");
        Learn("night.gamelan");
        Notify();
    }

    private void Comment()
    {
        if (Vitals.Stamina < 18) Bark("tired");
        else if (Vitals.Satiety < 28) Bark("hungry");
        else if (Weather.Hour is > 18.4f and < 18.8f && !Report.Has(Physics.MoveFlags.Lamp)) Bark("night");
    }

    private void GoHome()
    {
        if (State.Ending is not null) return;
        Learn("home");
        Emit(new("sound") { Name = "success" });
        State.Ending = State.Facts.Contains("gong.struck") ? "penjaga" : State.Facts.Contains("gong.returned") ? "pulang" : "harga";
        Ended?.Invoke(State.Ending);
        Notify();
    }

    /// <summary>Carry on exploring after the credits, with the story settled.</summary>
    public void ContinueAfterEnding()
    {
        State.Ending = null;
        _villagers["dimas"].Following = false;
        _villagers["dimas"].Orders = new Routine(0, -600, 706, 30, Clip.Sit);
        Teleport(-612, 706, 0.6f);
        Notify();
    }

    /// <summary>Apply what the co-op server says about the shared world.</summary>
    public void SyncClock(int day, float hour, WeatherKind kind)
    {
        (Weather.Day, Weather.Hour) = (day, hour);
        if (Weather.Kind != kind) Weather.Set(kind, 3);
    }
}
