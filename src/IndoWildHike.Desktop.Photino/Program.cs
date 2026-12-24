using IndoWildHike.Persistence;
using IndoWildHike.UI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Photino.Blazor;
using Photino.NET;

namespace IndoWildHike.Desktop.Photino;

/// <summary>The cross-platform shell: WebView2 on Windows, WKWebView on macOS, WebKitGTK on Linux.</summary>
public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var shell = new Shell();
        // A Mac application keeps its data in Resources, beside the folder with the program.
        var resources = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../Resources/wwwroot"));
        var builder = PhotinoBlazorAppBuilder.CreateDefault(Directory.Exists(resources) ? new PhysicalFileProvider(resources) : null, args);
        builder.Services.AddSingleton<IDesktopShell>(shell);
        builder.Services.AddScoped<GameHost>();
        builder.RootComponents.Add<App>("#app");
        var app = builder.Build();
        shell.Attach(app.MainWindow);
        app.Run();
    }

    private sealed class Shell : IDesktopShell
    {
        private PhotinoWindow? _window;

        public event Action? Closing;

        public void Attach(PhotinoWindow window)
        {
            _window = window
                .SetTitle("Indo Wild Hike")
                .SetSize(1360, 800)
                .SetMinSize(960, 600)
                .Center()
                .SetContextMenuEnabled(false)
                .SetDevToolsEnabled(false)
                .SetNotificationsEnabled(false) // on Windows they come with a shortcut in the start menu
                .SetTemporaryFilesPath(Path.Combine(SaveStore.DataFolder, "Photino"));
            if (OperatingSystem.IsWindows())
                _window
                    .SetIconFile(Path.Combine(AppContext.BaseDirectory, "app.ico"))
                    .SetBrowserControlInitParameters("--autoplay-policy=no-user-gesture-required --force_high_performance_gpu " + Environment.GetEnvironmentVariable("IWH_BROWSER_ARGS"));
            _window.RegisterWindowClosingHandler((_, _) =>
            {
                Closing?.Invoke();
                return false; // false lets the window close
            });
        }

        public void Quit() => _window?.Close();

        public void ToggleFullscreen() => _window?.SetFullScreen(!_window.FullScreen);
    }
}
