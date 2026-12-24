using System.Numerics;
using IndoWildHike.AI;
using IndoWildHike.Core;
using IndoWildHike.Physics;
using IndoWildHike.World;

namespace IndoWildHike.Gameplay;

/// <summary>What the E and R keys would do right now.</summary>
public sealed record Focus(string Kind, string Id, Vector3 Position, Text Prompt, Text? Alternative = null);

public sealed record PhotoResult(PhotoRecord Photo, PhotoScore Score, EchoPhoto? Echo);

public sealed partial class GameSession
{
    private const float Reach = 2.7f;
    private float _wakeAt;

    public Focus? Focus { get; private set; }
    public CookingGame? Cooking { get; private set; }
    public FishingGame? Fishing { get; private set; }
    /// <summary>Held by the primary button while fishing.</summary>
    public bool Reeling { get; set; }
    public bool AtCamp => Place is { Camp: true };

    private void RefreshFocus()
    {
        var focus = Activity is Activity.Free or Activity.Resting ? FindFocus() : null;
        if (focus?.Id == Focus?.Id && focus?.Kind == Focus?.Kind && focus?.Prompt == Focus?.Prompt)
        {
            Focus = focus;
            return;
        }
        Focus = focus;
        var p = focus?.Position ?? default;
        Emit(new("focus") { X = p.X, Y = p.Y, Z = p.Z, On = focus is { Kind: not ("npc" or "companion") } });
        Notify();
    }

    private Focus? FindFocus()
    {
        Focus? best = null;
        var bestScore = float.MaxValue;
        void Consider(float x, float z, float height, float reach, Func<Vector3, Focus?> make)
        {
            var distance = MathF.Sqrt((x - Position.X) * (x - Position.X) + (z - Position.Z) * (z - Position.Z));
            if (distance > reach) return;
            var p = new Vector3(x, World.Ground(x, z) + height, z);
            // Prefer what the camera points at, so two nearby things can both be chosen.
            var score = distance + MathF.Abs(MathX.DeltaAngle(Report.CameraYaw, MathX.Heading(Position, p))) * 1.4f;
            if (score >= bestScore || make(p) is not { } focus) return;
            (best, bestScore) = (focus, score);
        }

        foreach (var (id, npc) in _villagers)
            Consider(npc.Position.X, npc.Position.Z, 1.5f, 3.1f, p => new Focus("npc", id, p, ($"Bicara dengan {Content.Npcs[id].Name}", $"Talk to {Content.Npcs[id].Name}")));
        // The companion is always close by, so offer the talk only when the player turns to them.
        if (Remotes.Count == 0 && MathF.Abs(MathX.DeltaAngle(Report.CameraYaw, MathX.Heading(Position, _companion.Position))) < 0.45f)
            Consider(_companion.Position.X, _companion.Position.Z, 1.5f, 3.2f, p => new Focus("companion", CompanionId, p, ($"Bicara dengan {CompanionName}", $"Talk to {CompanionName}")));
        foreach (var camp in State.Camp)
            Consider(camp.X, camp.Z, 0.7f, 3, p => camp.Kind == "tent"
                ? new Focus("tent", camp.Id, p, ("Tidur sampai pagi", "Sleep until morning"), ("Kemas tenda", "Pack the tent"))
                : new Focus("fire", camp.Id, p, camp.Fuel > 0 ? ("Memasak", "Cook") : ("Nyalakan api", "Light the fire"), ("Tambah kayu", "Add firewood")));
        foreach (var placement in _placements)
        {
            if (!Within(placement.X, placement.Z, Reach + 1.5f) || !Available(placement)) continue;
            Consider(placement.X, placement.Z, placement.Height > 0 ? placement.Height : 0.25f, placement.Kind is "altar" or "shrine" or "bridge" ? 3.6f : Reach, p => PromptFor(placement, p));
        }
        if (best is not null) return best;

        var ahead = Position + new Vector3(MathF.Sin(Report.CameraYaw), 0, MathF.Cos(Report.CameraYaw)) * 1.8f;
        if (World.WaterLevel(ahead.X, ahead.Z) is not { } level || Report.WaterDepth > 0.9f) return null;
        var fish = Inventory.Has("rod") && MathX.DistanceXZ(Position, new Vector3(World.Region.Lake.X, 0, World.Region.Lake.Z)) < World.Region.Lake.Radius * 1.4f;
        return new Focus("water", "water", ahead with { Y = level }, ("Isi botol", "Fill a bottle"), fish ? ("Memancing", "Fish") : null);
    }

    private Focus? PromptFor(Placement p, Vector3 at) => p.Kind switch
    {
        "gather" => new(p.Kind, p.Id, at, p.Item == "trash" ? ("Pungut sampah", "Pick up litter") : ($"Ambil {Content.NameOf(p.Item!).Id.ToLowerInvariant()}", $"Take {Content.NameOf(p.Item!).En.ToLowerInvariant()}")),
        "clue" => new(p.Kind, p.Id, at, ("Periksa", "Examine")),
        "bench" => new(p.Kind, p.Id, at, ("Duduk", "Sit")),
        "shrine" => new(p.Kind, p.Id, at, Inventory.Has("offering") && !State.Facts.Contains("shrine.offering") ? ("Letakkan sesajen", "Leave an offering") : ("Beri hormat", "Pay your respects")),
        "bridge" => State.Facts.Contains("bridge.fixed") ? null : new(p.Kind, p.Id, at, ("Perbaiki jembatan", "Repair the bridge")),
        "altar" when Inventory.Has("gong") => new(p.Kind, p.Id, at, ("Kembalikan gong ke altar", "Return the gong to the altar"), State.Facts.Contains("gong.kept") ? null : ("Bawa gong turun", "Carry the gong down")),
        "altar" when CanStrikeGong => new(p.Kind, p.Id, at, ("Pukul gong satu kali", "Strike the gong once")),
        "altar" => new(p.Kind, p.Id, at, ("Lihat altar", "Look at the altar")),
        _ => null,
    };

    /// <summary>The E key.</summary>
    public void Interact()
    {
        if (Activity == Activity.Resting) { StandUp(); return; }
        if (Focus is not { } focus || Activity != Activity.Free) return;
        switch (focus.Kind)
        {
            case "npc": Talk(focus.Id); break;
            case "companion": Talk("companion"); break;
            case "tent": Sleep(); break;
            case "fire":
                var fire = State.Camp.Find(c => c.Id == focus.Id)!;
                if (fire.Fuel <= 0) Feed(fire);
                // A lit fire opens the cooking panel, which belongs to the interface.
                break;
            case "water":
                Give("water_raw", 2);
                Sound("splash1", 0.5f);
                break;
            default: UsePlacement(_placements.First(p => p.Id == focus.Id)); break;
        }
        RefreshFocus();
        Notify();
    }

    /// <summary>The R key: the second option, or sit down where you are.</summary>
    public void Alternative()
    {
        if (Activity == Activity.Resting) { StandUp(); return; }
        if (Activity != Activity.Free) return;
        switch (Focus)
        {
            case { Kind: "tent", Id: var id }:
                State.Camp.RemoveAll(c => c.Id == id);
                Emit(new("removeProp") { Id = id });
                Give("tent");
                break;
            case { Kind: "fire", Id: var id }: Feed(State.Camp.Find(c => c.Id == id)!); break;
            case { Kind: "water", Alternative: not null }: Cast(); break;
            case { Kind: "altar", Alternative: not null }:
                Learn("gong.kept");
                Learn("gong.decided");
                State.Disturbance = Math.Min(100, State.Disturbance + 30);
                Say(NoticeKind.Story, ("Gong itu dingin di punggungmu. Di belakang, kabut menutup jalan.", "The gong is cold against your back. Behind you the mist closes over the path."));
                break;
            default:
                if (Report.Mode == MoveMode.Ground) Activity = Activity.Resting;
                break;
        }
        Notify();
    }

    public void StandUp()
    {
        if (Activity is Activity.Resting or Activity.Cooking or Activity.Fishing) Activity = Activity.Free;
        (Cooking, Fishing) = (null, null);
        Notify();
    }

    private void UsePlacement(Placement p)
    {
        switch (p.Kind)
        {
            case "gather":
                var bonus = p.Item != "trash" && _rng.Chance(Skill("bushcraft") * 0.12f) ? 1 : 0;
                Give(p.Item!, Math.Max(1, p.Count) + bonus);
                State.Collected[p.Id] = Weather.Day;
                HideProp(p.Id);
                Train("bushcraft", 5);
                if (p.Item == "trash") State.Disturbance = Math.Max(0, State.Disturbance - 2);
                break;
            case "clue":
                if (p.Item is not null) Give(p.Item);
                var clue = Content.Story.Clues[p.Id];
                Discover("clue", p.Id);
                Say(NoticeKind.Story, clue.Text);
                if (p.Fact is not null) Learn(p.Fact);
                HideProp(p.Id);
                break;
            case "bench": Activity = Activity.Resting; break;
            case "shrine":
                if (Inventory.Has("offering") && !State.Facts.Contains("shrine.offering"))
                {
                    Inventory.Remove("offering");
                    Learn("shrine.offering");
                    State.Disturbance = Math.Max(0, State.Disturbance - 40);
                    Vitals.Spirit = Math.Min(100, Vitals.Spirit + 20);
                    Say(NoticeKind.Story, ("Angin berhenti sebentar, seperti orang yang mengangguk.", "The wind stops for a moment, like someone nodding."));
                }
                else
                {
                    Greet();
                }
                break;
            case "bridge": RepairBridge(); break;
            case "altar": UseAltar(); break;
        }
    }

    private void RepairBridge()
    {
        if (!State.Quests.ContainsKey("jembatan")) { Warn(("Kamu tidak tahu cara mengikatnya. Tanya Kang Suhro di Cikabut.", "You don't know how to lash it. Ask Kang Suhro in Cikabut.")); return; }
        if (!Inventory.Has("bamboo", 4) || !Inventory.Has("twine", 2)) { Warn(("Perlu 4 batang bambu dan 2 tali ijuk.", "You need 4 bamboo poles and 2 palm-fibre ropes.")); return; }
        Inventory.Remove("bamboo", 4);
        Inventory.Remove("twine", 2);
        Learn("bridge.fixed");
        Sound("build");
        Train("bushcraft", 60);
        StreamProps();
        Say(NoticeKind.Story, ("Anyaman terakhir terkunci. Jembatan kakek Suhro berdiri lagi.", "The last lashing locks tight. Suhro's grandfather's bridge stands again."));
    }

    private bool CanStrikeGong => State.Facts.Contains("gong.returned") && !State.Facts.Contains("gong.struck") && State.Violations == 0 && State.Facts.Contains("shrine.offering");

    private void UseAltar()
    {
        if (Inventory.Remove("gong"))
        {
            State.Facts.Remove("gong.kept");
            Learn("gong.returned");
            Learn("gong.decided");
            ShowGong();
            Sound("gong");
            State.Disturbance = 0;
            Spirits.ForEach(s => s.Appease());
            (Weather.SurgeTarget, Weather.Lifted) = (0, true);
            Weather.Set(WeatherKind.Clear, 6);
            Vitals.Spirit = 100;
            Say(NoticeKind.Story, ("Gong itu berdengung saat menyentuh batu, lalu diam. Untuk pertama kali kamu melihat seluruh lembah.", "The gong hums as it meets the stone, then falls silent. For the first time you can see the whole valley."));
        }
        else if (CanStrikeGong)
        {
            Learn("gong.struck");
            Sound("gong", 1.4f);
            Say(NoticeKind.Story, ("Satu pukulan. Lembah menjawab.", "One stroke. The valley answers."));
        }
        else Say(NoticeKind.Story, State.Facts.Contains("gong.returned")
            ? ("Si Jimat kembali di tempatnya.", "Si Jimat is back where it belongs.")
            : ("Altar kosong. Ada lingkaran bersih di debu, seukuran gong.", "An empty altar. There is a clean circle in the dust, the size of a gong."));
    }

    internal void Give(string item, int count = 1)
    {
        Inventory.Add(item, count);
        var name = Content.NameOf(item);
        Say(NoticeKind.Item, ($"+{count} {name.Id}", $"+{count} {name.En}"));
        Sound("pickup", 0.5f);
        if (Load > 1) Warn(("Ransel melebihi kapasitas. Langkahmu melambat.", "Your pack is over capacity. You'll move slower."));
    }

    public bool CanUse(string item) => Content.Items[item] is { Effects: not null } or { Id: "tent" or "flare" or "offering" };

    public void Use(string item)
    {
        if (!Inventory.Has(item)) return;
        var definition = Content.Items[item];
        switch (item)
        {
            case "tent": PitchTent(); return;
            case "flare": LightFlare(); return;
            case "offering": Offer(); return;
        }
        if (definition.Effects is not { } effects) return;
        Inventory.Remove(item);
        Vitals.Apply(effects, 1 + Skill("cooking") * (definition.Kind == ItemKind.Food ? 0.06f : 0));
        Sound("confirm", 0.4f);
        if (item == "water_raw" && _rng.Chance(0.35f))
        {
            Vitals.Hurt(9);
            Vitals.Stamina *= 0.5f;
            Warn(("Perutmu melilit. Rebus dulu airnya lain kali.", "Your stomach cramps. Boil the water next time."));
        }
        Notify();
    }

    public void Drop(string item)
    {
        if (Content.Items[item].Kind == ItemKind.Quest) { Warn(("Kamu masih membutuhkannya.", "You still need that.")); return; }
        if (!Inventory.Remove(item)) return;
        if (item == "trash") Offend(("Kamu membuang sampah di hutan. Itu pamali.", "You dropped litter in the forest. That is taboo."), 14);
        Notify();
    }

    public bool CanMake(Recipe recipe) => Inventory.Has(recipe.Needs) && (recipe.Kind == "craft" || LitFireNearby);
    public bool LitFireNearby => Spot("campfire", 3.5f) is { Fuel: > 0 };

    public void Craft(string id)
    {
        var recipe = Content.Recipes[id];
        if (recipe.Kind != "craft" || !Inventory.Remove(recipe.Needs)) return;
        Give(recipe.Makes, recipe.Count);
        Sound("build", 0.6f);
        Train("bushcraft", 12);
        Notify();
    }

    public void StartCooking(string id)
    {
        var recipe = Content.Recipes[id];
        if (!LitFireNearby || !Inventory.Remove(recipe.Needs)) return;
        (Activity, Cooking) = (Activity.Cooking, new CookingGame(recipe, Skill("cooking")));
        Sound("sizzle", 0.7f);
        Notify();
    }

    /// <summary>Take the pot off the fire. Returns the quality, 0.4 to 1.25.</summary>
    public float FinishCooking()
    {
        if (Cooking is not { } game) return 0;
        var quality = game.Finish();
        // A perfect pot feeds one more; a ruined one still feeds you, just not well.
        var count = game.Recipe.Count + (quality > 1.2f && game.Recipe.Id != "boil" ? 1 : 0);
        Give(game.Recipe.Makes, count);
        if (game.Recipe.Leaves is { } leaves) Give(leaves);
        if (quality < 0.6f) Vitals.Frighten(3);
        Train("cooking", quality > 1.2f ? 30 : 14);
        Say(NoticeKind.Story, quality > 1.2f ? ("Matang sempurna. Cukup untuk berbagi.", "Cooked to perfection. Enough to share.") : quality > 0.75f ? ("Matang.", "Done.") : ("Agak gosong. Masih bisa dimakan.", "A little burnt. Still edible."));
        (Activity, Cooking) = (Activity.Free, null);
        Notify();
        return quality;
    }

    private void Cast()
    {
        (Activity, Fishing, Reeling) = (Activity.Fishing, new FishingGame(_rng, Weather.Rain, Weather.Hour), false);
        Sound("cast", 0.7f);
    }

    private void UpdateActivity(float dt)
    {
        if (Activity == Activity.Resting && Report.Speed > 1) Activity = Activity.Free;
        Cooking?.Advance(dt);
        if (Fishing is { } fishing)
        {
            var before = fishing.Phase;
            fishing.Advance(dt, Reeling);
            if (before == FishingPhase.Waiting && fishing.Phase == FishingPhase.Bite) Sound("bite");
            if (before == FishingPhase.Bite && fishing.Phase == FishingPhase.Reeling) Sound("reel", 0.7f);
            if (fishing.Phase == FishingPhase.Landed)
            {
                Give("fish");
                Train("bushcraft", 18);
                (Activity, Fishing) = (Activity.Free, null);
            }
            else if (fishing.Phase == FishingPhase.Lost)
            {
                Say(NoticeKind.Story, before == FishingPhase.Bite ? ("Terlambat. Umpannya habis.", "Too slow. The bait is gone.") : ("Talinya lepas.", "The line went slack."));
                (Activity, Fishing) = (Activity.Free, null);
            }
            _sinceUi = 1; // the gauges need every tick
        }
        if (Cooking is not null) _sinceUi = 1;
        if (Activity == Activity.Sleeping) ContinueSleep();
    }

    public void PitchTent()
    {
        if (!AtCamp) { Warn(("Berkemah hanya di tempat bertanda tenda di peta.", "Camp only where the map shows a tent.")); return; }
        if (InFront(3.4f) is not { } spot) return;
        Inventory.Remove("tent");
        var tent = new CampProp { Id = $"tent-{(int)State.PlaySeconds}", Kind = "tent", X = spot.X, Z = spot.Z, Yaw = Report.CameraYaw + MathF.PI };
        State.Camp.Add(tent);
        ShowCampProp(tent);
        State.Refuge = Place!.Id;
        Sound("build", 0.8f);
        Train("bushcraft", 15);
        if (Place.Id == "lake-camp") Learn("camp.lake");
        Bark("camp");
        Notify();
    }

    /// <summary>Build and light a campfire, three pieces of firewood.</summary>
    public void BuildCampfire()
    {
        if (!AtCamp) { Warn(("Api hanya boleh dinyalakan di area kemah.", "Fires are only allowed at camps.")); return; }
        if (!Inventory.Has("firewood", 3)) { Warn(("Perlu 3 kayu bakar.", "You need 3 pieces of firewood.")); return; }
        if (InFront(2.2f) is not { } spot) return;
        BuildFire(spot.X, spot.Z, lit: true);
        Notify();
    }

    private void BuildFire(float x, float z, bool lit)
    {
        if (!Inventory.Remove("firewood", 3)) return;
        var fire = new CampProp { Id = $"fire-{(int)State.PlaySeconds}", Kind = "campfire", X = x, Z = z, Yaw = 0, Fuel = lit ? 3.5f : 0 };
        State.Camp.Add(fire);
        ShowCampProp(fire);
        Sound("build", 0.7f);
        Train("bushcraft", 12);
    }

    private void Feed(CampProp fire)
    {
        if (!Inventory.Remove("firewood")) { Warn(("Kayu bakarmu habis.", "You're out of firewood.")); return; }
        Stoke(fire, 1.8f);
    }

    private void Stoke(CampProp fire, float hours)
    {
        fire.Fuel = Math.Min(9, fire.Fuel + hours);
        Emit(new("fire") { Id = fire.Id, X = fire.X, Y = World.Ground(fire.X, fire.Z) + 0.12f, Z = fire.Z, Power = FirePower(fire) });
        Sound("sizzle", 0.4f);
    }

    private Vector3? InFront(float distance)
    {
        var p = World.OnGround(Position.X + MathF.Sin(Report.CameraYaw) * distance, Position.Z + MathF.Cos(Report.CameraYaw) * distance);
        if (World.WaterDepth(p.X, p.Z) > 0 || World.Terrain.SlopeDegrees(p.X, p.Z) > 14 || State.Camp.Exists(c => MathX.DistanceXZ(new(c.X, 0, c.Z), p) < 2.2f))
        {
            Warn(("Cari tanah yang datar dan kosong.", "Find flat, clear ground."));
            return null;
        }
        return p;
    }

    public void Sleep()
    {
        if (Spirits.Exists(s => s.Threat > 0.4f) || Weather.Surge > 0.4f) { Warn(("Tidak sekarang. Ada sesuatu di luar.", "Not now. Something is out there.")); return; }
        if (Weather.Hour is > 8 and < 16 && Vitals.Rest > 55) { Warn(("Kamu belum mengantuk.", "You aren't tired yet.")); return; }
        Activity = Activity.Sleeping;
        _wakeAt = Weather.TotalHours + (Weather.Hour < 5.4f ? 5.4f - Weather.Hour : Weather.Hour > 16 ? 29.4f - Weather.Hour : 4);
        Notify();
    }

    private void ContinueSleep()
    {
        var gamelan = !State.Facts.Contains("night.gamelan") && State.Facts.Contains("camp.lake") && Weather.Night && (SharedClock || Weather.Hour is > 1.5f and < 5.3f);
        if (gamelan) { NightOfTheGamelan(); return; }
        // In co-op the night cannot be skipped for everyone, so sleep simply restores this player.
        if (SharedClock ? Vitals.Rest < 97 : Weather.TotalHours < _wakeAt) return;
        Activity = Activity.Free;
        State.Refuge = Place?.Id ?? State.Refuge;
        Say(NoticeKind.Story, Vitals.Warmth < 30 ? ("Kamu terbangun menggigil.", "You wake up shivering.") : ("Pagi. Embun di atas tenda.", "Morning. Dew on the tent."));
        Notify();
    }

    /// <summary>Whistling calls the companion by day. After dark it calls something else.</summary>
    public void Whistle()
    {
        Sound("whistle", 0.7f);
        if (Weather.Night)
        {
            Offend(("Kamu bersiul setelah gelap. Itu pamali.", "You whistled after dark. That is taboo."), 16);
            Bark("whistle");
            _director.Hasten();
            return;
        }
        _companion.Order = CompanionOrder.Follow;
        Say(NoticeKind.Bark, ("Ya, aku datang!", "Coming!"), CompanionName);
    }

    /// <summary>Say punten. Expected at sacred places, polite everywhere else.</summary>
    public void Greet()
    {
        Say(NoticeKind.Bark, ("Punten.", "Punten. Excuse me."), State.Rules.Character == "arga" ? "Arga" : "Kirana");
        Sound("confirm", 0.3f);
        if (Sacred is { } place && State.Facts.Add($"greeted.{place.Id}"))
        {
            State.Disturbance = Math.Max(0, State.Disturbance - 10);
            Train("spirit", 10);
            Say(NoticeKind.Story, ("Daun-daun bergerak tanpa angin. Kamu dipersilakan masuk.", "Leaves stir without wind. You may enter."));
        }
        Notify();
    }

    private Poi? Sacred => World.Region.Pois.FirstOrDefault(p => p.Kind is "shrine" or "ruins" && Within(p.X, p.Z, p.Radius * 1.45f));

    private void Offer()
    {
        if (Spirits.Find(s => MathX.DistanceXZ(s.Position, Position) < 30) is not { } spirit)
        {
            Warn(("Letakkan sesajen di altar Caringin Kolot, atau saat ada yang mengikutimu.", "Leave an offering at the Old Banyan's shrine, or when something is following you."));
            return;
        }
        Inventory.Remove("offering");
        spirit.Appease();
        State.Disturbance = Math.Max(0, State.Disturbance - 25);
        Train("spirit", 30);
        Say(NoticeKind.Story, ("Kamu letakkan sesajen di tanah dan mundur tiga langkah. Yang datang mengambilnya tidak menoleh lagi.", "You set the offering down and step back three paces. What comes to take it does not look at you again."));
        Notify();
    }

    private void LightFlare()
    {
        if (!State.Facts.Contains("dimas.treated")) { Warn(("Simpan suarnya sampai Dimas bersamamu.", "Save the flare until Dimas is with you.")); return; }
        if (Place?.Id is not ("suwung" or "meadow" or "ridge-camp" or "summit")) { Warn(("Kanopinya terlalu rapat. Cari tempat terbuka: Suwung, padang, atau punggungan.", "The canopy is too thick. Find open ground: Suwung, the meadow or the ridge.")); return; }
        if (Weather.Surge > 0.25f || Weather.Rain > 0.6f) { Warn(("Kabut dan hujan terlalu tebal. Suar tidak akan terlihat.", "Mist and rain are too thick. Nobody would see the flare.")); return; }
        Inventory.Remove("flare");
        if (Inventory.Has("gong")) Learn("gong.kept");
        Learn("gong.decided");
        GoHome();
    }

    public PhotoResult TakePhoto(Shot shot)
    {
        var score = Photography.Judge(shot, Weather.Hour, Weather.Fog + Weather.Surge, Skill("photography"), id => _wildlife.Animals.Find(a => a.Id == id)?.Calm ?? true);
        var photo = new PhotoRecord { Id = Guid.NewGuid().ToString("N"), Subject = score.Subject, Score = score.Total, Day = Weather.Day, Hour = Weather.Hour, Place = Place?.Id ?? "" };
        State.Photos.Add(photo);
        if (score.Subject is { } subject && Content.Species.ContainsKey(subject))
        {
            Discover("species", subject);
            if (score.Total >= 60) Learn($"photo60.{subject}");
            Train("photography", 8 + score.Total * 0.25f);
            if (score.Total >= 75) Bark("photo");
        }
        if (Place?.Id == "summit" && Weather.Hour is >= 5.25f and <= 7) Learn("photo.sunrise");

        EchoPhoto? matched = null;
        if (ActiveEcho is { } echo && Photography.MatchEcho(echo, shot) >= 0.8f)
        {
            matched = echo;
            Learn($"echo.{echo.Id}");
            if (echo.Reveals is { } trail) Learn($"trail.{trail}");
            Sound("gong", 0.5f);
            Train("photography", 40);
            Say(NoticeKind.Story, echo.Seen);
        }
        Notify();
        return new PhotoResult(photo, score, matched);
    }

    /// <summary>The old photograph currently being followed, if any.</summary>
    public EchoPhoto? ActiveEcho => !State.Facts.Contains("found.camera") ? null : Content.Story.Echoes.FirstOrDefault(e => !State.Facts.Contains($"echo.{e.Id}"));

    /// <summary>0..1, live while framing a shot.</summary>
    public float EchoMatch => ActiveEcho is { } echo ? Photography.MatchEcho(echo, new Shot([], Position.X, Position.Y, Position.Z, Report.CameraYaw, Report.CameraPitch, 45, 0, 0)) : 0;
}
