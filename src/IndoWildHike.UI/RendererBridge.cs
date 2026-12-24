using IndoWildHike.Core;
using IndoWildHike.Gameplay;
using IndoWildHike.Persistence;
using IndoWildHike.World;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace IndoWildHike.UI;

public sealed record PhotoLook(float Aperture = 0, float Focus = 6, float Exposure = 1, string Filter = "natural", float? Hour = null);

/// <summary>What the renderer returns when the shutter is pressed. Subjects is a JSON array of FramedSubject.</summary>
public sealed record ShotResult(byte[] Image, string Subjects, float X, float Y, float Z, float Yaw, float Pitch, float Fov);

public sealed record RenderStats(double Fps, int Calls, int Triangles, double Scale);

/// <summary>Every call from C# into the Three.js bundle. Per-frame data never goes through here; see GameSession.Tick.</summary>
public sealed class RendererBridge(IJSRuntime js) : IAsyncDisposable
{
    private sealed record Settings(string Quality, float Fov, float Sensitivity, bool InvertY, float Master, float Music, float Effects, float Brightness, bool Shake);

    private IJSObjectReference? _module;

    public string Quality { get; private set; } = "medium";

    public async Task CreateAsync(ElementReference host, DotNetObjectReference<GameHost> callbacks, GameSettings settings)
    {
        _module ??= await js.InvokeAsync<IJSObjectReference>("import", "./_content/IndoWildHike.Renderer/dist/renderer.js");
        Quality = settings.Quality == QualityPreset.Auto ? await _module.InvokeAsync<string>("recommendQuality") : settings.Quality.ToString().ToLowerInvariant();
        await _module.InvokeVoidAsync("create", host, callbacks, Map(settings));
    }

    public ValueTask LoadAsync(WorldData world) => Module.InvokeVoidAsync("load", TimeSpan.FromMinutes(3),
        world.Region.ToJson(), GameSession.ProtocolJson, world.PackHeights(), world.Splat, world.PackPlants(), world.PackRiver());

    public ValueTask StartAsync(string character, float x, float y, float z, float yaw) => Module.InvokeVoidAsync("start", character, x, y, z, yaw);
    public ValueTask ResetAsync() => Module.InvokeVoidAsync("reset");
    public ValueTask SetScreenAsync(string screen, System.Numerics.Vector3 subject) => Module.InvokeVoidAsync("setScreen", screen, subject.X, subject.Y, subject.Z);
    public ValueTask SetInputAsync(bool enabled) => Module.InvokeVoidAsync("setInput", enabled);
    public ValueTask SetPhotoAsync(PhotoLook look) => Module.InvokeVoidAsync("setPhoto", look);
    public ValueTask ApplyAsync(GameSettings settings) => Module.InvokeVoidAsync("applySettings", Map(settings));
    public ValueTask SoundAsync(string name, float volume = 1) => Module.InvokeVoidAsync("sound", name, volume);
    public ValueTask<ShotResult> ShootAsync() => Module.InvokeAsync<ShotResult>("shoot");
    public ValueTask<RenderStats> StatsAsync() => Module.InvokeAsync<RenderStats>("stats");
    public ValueTask DrawMapAsync(ElementReference canvas) => Module.InvokeVoidAsync("map", canvas);

    public async ValueTask DisposeAsync()
    {
        if (_module is null) return;
        try
        {
            await _module.InvokeVoidAsync("dispose");
            await _module.DisposeAsync();
        }
        catch (JSDisconnectedException)
        {
            // The window closed first; the browser has already released everything.
        }
    }

    private IJSObjectReference Module => _module ?? throw new InvalidOperationException("The renderer has not been created yet.");

    private Settings Map(GameSettings s) =>
        new(Quality, s.FieldOfView, s.Sensitivity, s.InvertY, s.MasterVolume, s.MusicVolume, s.EffectsVolume, s.Brightness, s.CameraShake);
}
