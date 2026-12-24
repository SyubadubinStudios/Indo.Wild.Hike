using IndoWildHike.Core;
using IndoWildHike.Gameplay;
using Microsoft.AspNetCore.Components;

namespace IndoWildHike.UI;

/// <summary>Base for every screen: redraws when the host says something changed, and speaks the chosen language.</summary>
public abstract class GameComponent : ComponentBase, IDisposable
{
    [Inject] public required GameHost Host { get; set; }

    protected GameSession Game => Host.Session!;
    protected string T(string id, string en) => Host.T(id, en);
    protected string T(Text text) => Host.T(text);

    protected override void OnInitialized() => Host.Changed += Refresh;

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    public virtual void Dispose()
    {
        Host.Changed -= Refresh;
        GC.SuppressFinalize(this);
    }
}
