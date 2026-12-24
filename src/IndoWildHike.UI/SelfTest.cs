using System.Runtime.InteropServices;
using System.Text.Json;
using IndoWildHike.Gameplay;

namespace IndoWildHike.UI;

/// <summary>
/// Set IWH_SELFTEST to a file name and the game starts an expedition by itself, writes what happened to that file, saves
/// what it saw next to it, and closes. This is how an installed package is checked on a machine nobody is sitting at.
/// </summary>
internal static class SelfTest
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static string? Report { get; } = Environment.GetEnvironmentVariable("IWH_SELFTEST");

    public static async Task RunAsync(GameHost host, RendererBridge renderer, string report)
    {
        RenderStats? stats = null;
        var played = 0f;
        var failure = host.Failure;
        if (failure is null)
        {
            await host.NewGameAsync(new SessionRules("arga"));
            await Task.Delay(TimeSpan.FromSeconds(20));
            played = host.Session?.State.PlaySeconds ?? 0;
            stats = await renderer.StatsAsync();
            await File.WriteAllBytesAsync(Path.ChangeExtension(report, ".jpg"), (await renderer.ShootAsync()).Image);
            // The simulation and the picture have to be alive: time passed (slowly, without a graphics card), and something was drawn.
            if (played < 2 || stats.Triangles < 1000) failure = "The expedition did not come to life.";
        }
        await File.WriteAllTextAsync(report, JsonSerializer.Serialize(
            new { ok = failure is null, failure, system = RuntimeInformation.RuntimeIdentifier, quality = host.Quality, played, stats }, Indented));
        host.Quit();
    }
}
