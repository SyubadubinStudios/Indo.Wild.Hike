using System.Numerics;
using System.Text.Json;
using IndoWildHike.AI;
using IndoWildHike.Core;
using IndoWildHike.Gameplay;
using IndoWildHike.Networking;
using IndoWildHike.Persistence;
using IndoWildHike.World;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace IndoWildHike.UI;

/// <summary>What each desktop window provides.</summary>
public interface IDesktopShell
{
    /// <summary>Raised on the interface thread just before the window closes.</summary>
    event Action? Closing;
    void Quit();
    void ToggleFullscreen();
}

public enum Stage { Loading, Failed, Menu, Playing }
public enum MenuPage { Home, New, Saves, Coop, Settings, Credits }
public enum Overlay { None, Pack, Journal, Map, Camp, Skills, Pause, Settings, Photo, Cooking, Ending, Credits }

public sealed record Toast(int Id, Notice Notice, double Until);

/// <summary>
/// Connects the session, the renderer, storage and co-op, and decides which screen is open.
/// Everything here runs on the interface dispatcher. Register it as scoped: the JavaScript runtime belongs to the web view.
/// </summary>
public sealed class GameHost : IAsyncDisposable
{
    private const float AutosaveEvery = 120;
    private readonly IDesktopShell _shell;
    private readonly RendererBridge _renderer;
    private readonly List<Toast> _toasts = [];
    private DotNetObjectReference<GameHost>? _self;
    private ElementReference _canvasHost;
    private SaveStore? _store;
    private GameContent? _content;
    private WorldData? _world;
    private NavGrid? _nav;
    private CoopClient? _coop;
    private string _screen = "";
    private float _lastAutosave;
    private int _toastId;
    private bool _slept, _shooting;
    private DialogueNode? _node;

    public GameHost(IJSRuntime js, IDesktopShell shell)
    {
        (_shell, _renderer) = (shell, new RendererBridge(js));
        shell.Closing += Autosave;
    }

    public event Action? Changed;

    public GameSettings Settings { get; private set; } = GameSettings.Load();
    public Stage Stage { get; private set; } = Stage.Loading;
    public MenuPage Page { get; private set; } = MenuPage.Home;
    public Overlay Overlay { get; private set; }
    public float LoadProgress { get; private set; }
    public string? Failure { get; private set; }
    public GameSession? Session { get; private set; }
    public GameContent Content => _content!;
    public WorldData World => _world!;
    public SaveStore Store => _store!;
    public IReadOnlyList<Toast> Toasts => _toasts;
    public Language Language => Settings.Language;
    public string Quality => _renderer.Quality;
    public bool HudHidden { get; private set; }
    public string? RoomCode { get; private set; }
    public IReadOnlyList<HikerState> Party => _coop?.Hikers ?? [];
    /// <summary>Set by the root component: runs work from other threads on the dispatcher.</summary>
    public Func<Action, Task> Dispatch { get; set; } = action => { action(); return Task.CompletedTask; };

    public PhotoLook Look { get; private set; } = new();
    /// <summary>True while the cursor is free to change photo settings.</summary>
    public bool AdjustingPhoto { get; private set; }
    public (PhotoResult Result, string Image)? LastPhoto { get; private set; }
    public int TalkLine { get; private set; }

    public string T(string id, string en) => Settings.Language == Language.Indonesian ? id : en;
    public string T(Text text) => text.In(Settings.Language);
    public string Clock(float hour)
    {
        var minutes = (int)(hour * 60) % 1440;
        return $"{minutes / 60:00}{T(".", ":")}{minutes % 60:00}";
    }

    public async Task InitializeAsync(ElementReference canvasHost)
    {
        _canvasHost = canvasHost;
        _self = DotNetObjectReference.Create(this);
        try
        {
            var simulation = Task.Run(() =>
            {
                var world = WorldData.Load("lembah-kabut");
                return (world, GameContent.Load(), new NavGrid(world), new SaveStore(Path.Combine(SaveStore.DataFolder, "saves.db")));
            });
            await _renderer.CreateAsync(canvasHost, _self, Settings);
            (_world, _content, _nav, _store) = await simulation;
            await _renderer.LoadAsync(_world);
            await GoToMenuAsync();
        }
        catch (Exception e) when (e is JSException or IOException or InvalidDataException or Microsoft.Data.Sqlite.SqliteException)
        {
            (Stage, Failure) = (Stage.Failed, e.Message);
            Notify();
        }
        if (SelfTest.Report is { } report) await SelfTest.RunAsync(this, _renderer, report);
    }

    [JSInvokable]
    public void OnLoadProgress(float value)
    {
        LoadProgress = value;
        Notify();
    }

    // ---- menu -------------------------------------------------------------------------------------------------

    public void Open(MenuPage page)
    {
        Page = page;
        Click();
        Notify();
    }

    public async Task NewGameAsync(SessionRules rules) => await BeginAsync(GameSession.NewGame(rules, World));

    public async Task LoadAsync(string slot)
    {
        if (Store.Load(slot) is { } state) await BeginAsync(state);
    }

    /// <summary>Join or open a co-op room. Returns a message to show if it did not work.</summary>
    public async Task<string?> JoinAsync(string server, string room, string name, SessionRules rules)
    {
        if (!Uri.TryCreate(server, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            return T("Alamat server harus diawali http:// atau https://.", "The server address must start with http:// or https://.");
        var client = new CoopClient(server, room, name, rules.Character);
        try
        {
            using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            var welcome = await client.ConnectAsync(patience.Token);
            var state = GameSession.NewGame(rules with { Seed = welcome.Seed }, World);
            await BeginAsync(state, client, room);
            foreach (var fact in welcome.Facts) Session!.Learn(fact, shared: true);
            SyncClock(welcome.Day, welcome.Hour, welcome.Weather);
            client.Clock += (day, hour, weather) => Dispatch(() => SyncClock(day, hour, weather));
            client.FactShared += (fact, by) => Dispatch(() => Session?.LearnFromParty(fact, by));
            client.Corrected += (x, _, z) => Dispatch(() => Session?.Teleport(x, z));
            client.Closed += () => Dispatch(() => Show(new Notice(NoticeKind.Warning, ("Sambungan terputus. Kamu melanjutkan sendirian.", "Connection lost. You continue alone."))));
            return null;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or Microsoft.AspNetCore.SignalR.HubException or InvalidOperationException)
        {
            await client.DisposeAsync();
            return e is Microsoft.AspNetCore.SignalR.HubException refused
                ? refused.Message[(refused.Message.LastIndexOf("HubException: ", StringComparison.Ordinal) is var i and >= 0 ? i + 14 : 0)..]
                : T("Server tidak menjawab. Periksa alamatnya dan pastikan server sedang berjalan.", "The server did not answer. Check the address and make sure it is running.");
        }
    }

    private void SyncClock(int day, float hour, string weather)
    {
        if (Enum.TryParse<WeatherKind>(weather, out var kind)) Session?.SyncClock(day, hour, kind);
    }

    private async Task BeginAsync(SaveData state, CoopClient? coop = null, string? room = null)
    {
        await EndSessionAsync();
        (_coop, RoomCode) = (coop, room);
        var session = new GameSession(Content, World, _nav!, state) { SharedClock = coop is not null };
        session.Changed += OnSessionChanged;
        session.Noticed += Show;
        session.Ended += _ => { Overlay = Overlay.Ending; };
        session.FactSet += fact => _ = _coop?.ShareFactAsync(fact);
        Session = session;
        _lastAutosave = state.PlaySeconds;
        await _renderer.ResetAsync();
        await _renderer.StartAsync(state.Rules.Character, state.X, state.Y, state.Z, state.Yaw);
        session.ReplayScene();
        (Stage, Overlay, _screen) = (Stage.Playing, Overlay.None, "");
        await SyncScreenAsync();
        if (state.PlaySeconds == 0)
            Show(new Notice(NoticeKind.Story, ("Cikabut, pagi. Tiga hari sejak Dimas terakhir terlihat.", "Cikabut, morning. Three days since anyone saw Dimas.")));
    }

    public async Task GoToMenuAsync()
    {
        Autosave();
        await EndSessionAsync();
        (Stage, Page, Overlay) = (Stage.Menu, MenuPage.Home, Overlay.None);
        await SyncScreenAsync();
    }

    private async Task EndSessionAsync()
    {
        Session = null;
        _toasts.Clear();
        (LastPhoto, RoomCode, HudHidden) = (null, null, false);
        if (_coop is { } coop)
        {
            _coop = null;
            await coop.DisposeAsync();
        }
    }

    public void Quit()
    {
        Autosave();
        _shell.Quit();
    }

    // ---- saving -----------------------------------------------------------------------------------------------

    /// <summary>Co-op expeditions belong to the room, so only solo ones are saved.</summary>
    public bool CanSave => Session is not null && _coop is null;

    public void SaveTo(string slot)
    {
        if (!CanSave) return;
        Store.Save(slot, Session!.Save(), Session.Place?.Id ?? "");
    }

    /// <summary>Called on a timer, on leaving, and by the window when it closes.</summary>
    public void Autosave()
    {
        if (!CanSave || Session!.State.PlaySeconds < 5) return;
        Store.Save(SaveStore.AutoSlot, Session.Save(), Session.Place?.Id ?? "");
        _lastAutosave = Session.State.PlaySeconds;
    }

    public async Task ChangeSettingsAsync(GameSettings settings)
    {
        var restart = settings.Quality != Settings.Quality;
        Settings = settings;
        settings.Save();
        if (restart)
        {
            // Geometry and shaders depend on the preset, so the renderer is rebuilt around the running session.
            var stage = Stage;
            (Stage, LoadProgress) = (Stage.Loading, 0);
            Notify();
            await _renderer.CreateAsync(_canvasHost, _self!, settings);
            await _renderer.LoadAsync(World);
            if (Session is { } session)
            {
                var state = session.Save();
                await _renderer.StartAsync(state.Rules.Character, state.X, state.Y, state.Z, state.Yaw);
                session.ReplayScene();
            }
            (Stage, _screen) = (stage, "");
            await SyncScreenAsync();
        }
        else await _renderer.ApplyAsync(settings);
        Notify();
    }

    public void ToggleFullscreen() => _shell.ToggleFullscreen();

    // ---- play -------------------------------------------------------------------------------------------------

    /// <summary>The renderer calls this ten times a second with the player's state and draws what comes back.</summary>
    [JSInvokable]
    public byte[] Tick(byte[] report)
    {
        if (Session is not { } session) return [];
        session.Paused = _coop is null && Overlay is not (Overlay.None or Overlay.Cooking);
        if (_coop is { } coop)
            session.Remotes = [.. coop.Others.Select(h => new RemoteHiker(h.Id, h.Name, h.Model, new Vector3(h.X, h.Y, h.Z), h.Yaw, h.Speed, h.Lamp))];
        var snapshot = session.Tick(report);
        if (_coop is not null)
        {
            var (p, r) = (session.Position, session.Report);
            _ = _coop.MoveAsync(p.X, p.Y, p.Z, r.Yaw, r.Speed, r.Has(Physics.MoveFlags.Lamp));
        }

        var asleep = session.Activity == Activity.Sleeping;
        if (_slept && !asleep) Autosave();
        _slept = asleep;
        if (session.State.PlaySeconds - _lastAutosave > AutosaveEvery && session is { Activity: Activity.Free, Tension: < 0.2f }) Autosave();
        if (_toasts.RemoveAll(t => t.Until < Now) > 0) Notify();
        return snapshot;
    }

    [JSInvokable]
    public async Task OnCommand(string command, bool pressed)
    {
        if (Stage == Stage.Menu && pressed && command == "pause" && Page != MenuPage.Home) Open(MenuPage.Home);
        if (Stage != Stage.Playing || Session is not { } session) return;

        if (session.Fishing is not null && command is "primary" or "interact")
        {
            session.Reeling = pressed;
            return;
        }
        if (!pressed) return;

        if (session.Talking is { } talk)
        {
            if (command == "interact") AdvanceTalk();
            else if (command == "pause") session.EndTalk();
            else if (command.StartsWith("choice") && TalkLine >= talk.Node.Say.Length - 1 && command[^1] - '1' is var i && i < talk.Choices.Count) session.Choose(talk.Choices[i]);
        }
        else switch (Overlay)
        {
            case Overlay.None: await PlayCommandAsync(session, command); break;
            case Overlay.Photo: await PhotoCommandAsync(command); break;
            case Overlay.Cooking when command is "interact" or "jump" or "primary" or "pause":
                session.FinishCooking();
                Overlay = Overlay.None;
                break;
            case Overlay.Cooking or Overlay.Ending or Overlay.Credits: break;
            case Overlay.Settings when command == "pause": Overlay = Overlay.Pause; break;
            default:
                var target = PanelFor(command);
                if (command == "pause" || target == Overlay) Overlay = Overlay.None;
                else if (target != Overlay.None && Overlay is not (Overlay.Pause or Overlay.Settings)) Overlay = target;
                break;
        }
        await SyncScreenAsync();
    }

    private static Overlay PanelFor(string command) => command switch
    {
        "inventory" => Overlay.Pack, "journal" => Overlay.Journal, "map" => Overlay.Map, "build" => Overlay.Camp, "skills" => Overlay.Skills, _ => Overlay.None,
    };

    private async Task PlayCommandAsync(GameSession session, string command)
    {
        switch (command)
        {
            case "interact":
                if (session.Focus is { Kind: "fire", Id: var id } && session.State.Camp.Exists(c => c.Id == id && c.Fuel > 0)) Overlay = Overlay.Camp;
                else session.Interact();
                break;
            case "rest":
                if (session.Fishing is not null) session.StandUp();
                else session.Alternative();
                break;
            case "jump" when session.Activity == Activity.Resting: session.StandUp(); break;
            case "whistle": session.Whistle(); break;
            case "greet": session.Greet(); break;
            case "hud": HudHidden = !HudHidden; break;
            case "pause": Overlay = Overlay.Pause; break;
            case "photo" when session.Activity is Activity.Free or Activity.Resting:
                (Overlay, AdjustingPhoto, LastPhoto) = (Overlay.Photo, false, null);
                await _renderer.SetPhotoAsync(Look);
                break;
            default:
                if (PanelFor(command) is not Overlay.None and var panel) Overlay = panel;
                break;
        }
    }

    public async Task ShowAsync(Overlay overlay)
    {
        Overlay = overlay;
        Click();
        await SyncScreenAsync();
    }

    public async Task CookAsync(string recipe)
    {
        Session!.StartCooking(recipe);
        if (Session.Cooking is not null) await ShowAsync(Overlay.Cooking);
    }

    public Task FinishCookingAsync()
    {
        Session!.FinishCooking();
        return ShowAsync(Overlay.None);
    }

    public void AdvanceTalk()
    {
        if (Session?.Talking is not { } talk) return;
        if (TalkLine < talk.Node.Say.Length - 1) TalkLine++;
        else if (talk.Choices.Count == 0) Session.EndTalk();
        else if (talk.Choices.Count == 1) Session.Choose(talk.Choices[0]);
        Notify();
    }

    public async Task ContinueExploringAsync()
    {
        Session!.ContinueAfterEnding();
        await ShowAsync(Overlay.None);
    }

    // ---- photography ------------------------------------------------------------------------------------------

    private async Task PhotoCommandAsync(string command)
    {
        switch (command)
        {
            case "pause" or "photo": Overlay = Overlay.None; break;
            case "inventory" or "interact": await AdjustPhotoAsync(!AdjustingPhoto); break;
            case "primary" or "jump" when !AdjustingPhoto: await ShootAsync(); break;
        }
    }

    public async Task AdjustPhotoAsync(bool adjusting)
    {
        AdjustingPhoto = adjusting;
        await _renderer.SetInputAsync(!adjusting);
        Notify();
    }

    public async Task SetLookAsync(PhotoLook look)
    {
        Look = look;
        await _renderer.SetPhotoAsync(look);
        Notify();
    }

    public async Task ShootAsync()
    {
        if (_shooting || Session is not { } session) return;
        _shooting = true;
        try
        {
            var shot = await _renderer.ShootAsync();
            var subjects = JsonSerializer.Deserialize<FramedSubject[]>(shot.Subjects, JsonSerializerOptions.Web) ?? [];
            var result = session.TakePhoto(new Shot(subjects, shot.X, shot.Y, shot.Z, shot.Yaw, shot.Pitch, shot.Fov, Look.Aperture, Look.Focus));
            if (CanSave) Store.AddPhoto(result.Photo.Id, shot.Image);
            LastPhoto = (result, ToDataUri(shot.Image));
        }
        finally
        {
            _shooting = false;
        }
        Notify();
    }

    public string? PhotoUri(string id) => Store.Photo(id) is { } jpeg ? ToDataUri(jpeg) : null;

    private static string ToDataUri(byte[] jpeg) => "data:image/jpeg;base64," + Convert.ToBase64String(jpeg);

    public ValueTask DrawMapAsync(ElementReference canvas) => _renderer.DrawMapAsync(canvas);

    // ---- shared -----------------------------------------------------------------------------------------------

    private static double Now => Environment.TickCount64 / 1000.0;

    private void Show(Notice notice)
    {
        var text = T(notice.Text);
        if (_toasts.Exists(t => t.Notice == notice)) return;
        // Long enough to read at an unhurried pace.
        _toasts.Add(new Toast(++_toastId, notice, Now + (notice.Kind == NoticeKind.Item ? 3 : 2.6 + text.Length * 0.058)));
        if (_toasts.Count > 12) _toasts.RemoveAt(0);
        Notify();
    }

    private void OnSessionChanged()
    {
        if (Session?.Talking?.Node is var node && !ReferenceEquals(node, _node)) (_node, TalkLine) = (node, 0);
        _ = SyncScreenAsync();
    }

    /// <summary>Point the camera and input at whatever is on screen now.</summary>
    private async Task SyncScreenAsync()
    {
        var (screen, subject) = Stage != Stage.Playing || Session is not { } session ? ("menu", default(Vector3))
            : session.Talking is { } talk ? ("talk", talk.Position)
            : Overlay switch { Overlay.None => ("play", default), Overlay.Photo => ("photo", default), Overlay.Ending or Overlay.Credits => ("menu", default), _ => ("panel", default(Vector3)) };
        if (screen != _screen)
        {
            _screen = screen;
            await _renderer.SetScreenAsync(screen, subject);
        }
        Notify();
    }

    public void Click() => _ = _renderer.SoundAsync("page", 0.3f).AsTask();

    private void Notify() => Changed?.Invoke();

    public async ValueTask DisposeAsync()
    {
        _shell.Closing -= Autosave;
        await EndSessionAsync();
        await _renderer.DisposeAsync();
        _self?.Dispose();
        _store?.Dispose();
    }
}
