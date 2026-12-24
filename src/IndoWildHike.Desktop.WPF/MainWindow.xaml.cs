using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using IndoWildHike.Persistence;
using IndoWildHike.UI;
using Microsoft.AspNetCore.Components.WebView;
using Microsoft.Extensions.DependencyInjection;

namespace IndoWildHike.Desktop.Wpf;

/// <summary>The Windows shell: one window, one WebView2. Everything visible is in IndoWildHike.UI.</summary>
public partial class MainWindow : Window, IDesktopShell
{
    private WindowState _before;

    public MainWindow()
    {
        InitializeComponent();
        var services = new ServiceCollection();
        services.AddWpfBlazorWebView();
#if DEBUG
        services.AddBlazorWebViewDeveloperTools();
#endif
        services.AddSingleton<IDesktopShell>(this);
        services.AddScoped<GameHost>();
        View.Services = services.BuildServiceProvider();
        View.BlazorWebViewInitializing += (_, e) =>
        {
            e.UserDataFolder = Path.Combine(SaveStore.DataFolder, "WebView2");
            // Music should start on the title screen, and laptops with two GPUs should use the fast one.
            e.EnvironmentOptions = new() { AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required --force_high_performance_gpu" };
        };
        View.BlazorWebViewInitialized += (_, e) =>
        {
            e.WebView.DefaultBackgroundColor = System.Drawing.Color.FromArgb(12, 22, 49);
            var settings = e.WebView.CoreWebView2.Settings;
            (settings.IsStatusBarEnabled, settings.IsZoomControlEnabled, settings.AreDefaultContextMenusEnabled) = (false, false, false);
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.F11) ToggleFullscreen(); };
    }

    public new event Action? Closing;

    public void Quit() => Close();

    public void ToggleFullscreen()
    {
        if (WindowStyle != WindowStyle.None)
        {
            _before = WindowState;
            // Leave the maximised state first, or the taskbar stays on top.
            (WindowState, WindowStyle, ResizeMode) = (WindowState.Normal, WindowStyle.None, ResizeMode.NoResize);
            WindowState = WindowState.Maximized;
        }
        else (WindowStyle, ResizeMode, WindowState) = (WindowStyle.SingleBorderWindow, ResizeMode.CanResize, _before);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        Closing?.Invoke();
        base.OnClosing(e);
    }
}
