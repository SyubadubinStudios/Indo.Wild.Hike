using System.Numerics;
using IndoWildHike.AI;
using IndoWildHike.Core;

namespace IndoWildHike.Gameplay;

/// <summary>
/// Paces the expedition. Every minute or two it scores the beats that fit the hour, the place and the player's behaviour,
/// then runs one of the best. Quiet stretches are part of the pacing: the longer it has been calm, the stronger the next beat.
/// </summary>
internal sealed class Director
{
    private sealed record Beat(string Id, float Cooldown, Func<float> Score, Action Run);

    private readonly GameSession _game;
    private readonly Beat[] _beats;
    private readonly Dictionary<string, float> _readyAt = [];
    private float _clock, _next = 50, _surgeLeft, _silenceLeft;
    private int _story;

    public Director(GameSession game)
    {
        _game = game;
        _beats =
        [
            new("surge", 170, () => Uncanny(HorrorLevel.Mild) * (Night ? 1.1f : 0.35f) * (0.6f + Restless) * (game.Weather.Lifted ? 0 : 1), Surge),
            new("steps", 120, () => Uncanny(HorrorLevel.Mild) * (Night ? 0.8f : 0.15f) * (game.NearFire(10) ? 0.3f : 1), Footsteps),
            new("kuntilanak", 220, () => Uncanny(HorrorLevel.Mild) * (Night ? 0.9f : 0) * Wild * (0.5f + Restless), () => Summon(kuntilanak: true)),
            new("genderuwo", 300, () => Uncanny(HorrorLevel.Mild) * (Night ? 0.75f : 0) * Wild * (0.35f + Restless * 1.3f) * (game.NearFire(10) ? 0.2f : 1), () => Summon(kuntilanak: false)),
            new("leopard", 420, () => Species.All[1].Active(game.Weather.Hour) ? 0.5f * Wild : 0, () => Bring("macan", 35, 60, "silence")),
            new("herd", 100, () => Night ? 0.1f : 0.7f * Wild, () => Bring(game.Rng.Chance(0.5f) ? "kijang" : "merak", 45, 80, null)),
            new("rare", 260, () => Night ? 0.45f * Wild : 0.2f, () => Bring(Night ? "trenggiling" : "elang", 24, 50, null)),
            new("campfire", 200, () => Night && game.NearFire(7) ? 1.3f : 0, CampfireStory),
        ];
    }

    /// <summary>Background tension from the current beat, 0..1.</summary>
    public float Unease => _silenceLeft > 0 ? 0.32f : 0;

    private bool Night => _game.Weather.Night;
    private float Restless => _game.State.Disturbance / 60;
    private float Wild => _game.Place is { Kind: "village" or "post" } ? 0 : _game.Place is { Camp: true } ? 0.45f : 1;
    private float Uncanny(HorrorLevel least) => _game.State.Rules.Horror < least || _game.Weather.Lifted && _game.State.Violations == 0 ? 0 : _game.Place is { Kind: "village" or "post" } ? 0 : 1;

    public void Update(float dt)
    {
        _clock += dt;
        _silenceLeft -= dt;
        _game.State.Disturbance = Math.Max(0, _game.State.Disturbance - dt * 0.012f);
        if (_surgeLeft > 0 && (_surgeLeft -= dt) <= 0) _game.Weather.SurgeTarget = 0;
        if (_clock < _next || _game.Activity is Activity.Talking or Activity.Sleeping || _game.Spirits.Count > 0) return;

        var beat = Utility.Choose(_beats, b => _readyAt.GetValueOrDefault(b.Id) > _clock ? 0 : b.Score(), _game.Rng, 0.45f);
        _next = _clock + _game.Rng.Range(55, 115) / (1 + Restless * 0.6f) * (_game.State.Rules.Horror == HorrorLevel.Hardcore ? 0.7f : 1);
        if (beat is null) return;
        _readyAt[beat.Id] = _clock + beat.Cooldown;
        beat.Run();
    }

    /// <summary>Bring the next beat closer, for instance after whistling at night.</summary>
    public void Hasten() => _next = Math.Min(_next, _clock + 6);

    public void SurgeFor(float seconds) => _surgeLeft = seconds;

    private void Surge()
    {
        _game.Weather.SurgeTarget = _game.Rng.Range(0.7f, 1);
        SurgeFor(_game.Rng.Range(40, 70));
        _game.Sound("whisper", 0.6f);
        _game.Warn(("Napas Kabut. Dekati api, atau nyalakan senter dan tetap di jalur.", "The Mist breathes. Get to a fire, or keep your lamp on and stay on the trail."));
        _game.Bark("surge");
    }

    private void Footsteps()
    {
        _silenceLeft = 18;
        var behind = _game.Report.CameraYaw + MathF.PI + _game.Rng.Range(-0.5f, 0.5f);
        for (var i = 0; i < 3; i++)
        {
            var d = 9 - i * 2f;
            _game.SoundAt("step2", _game.Position + new Vector3(MathF.Sin(behind) * d, 0, MathF.Cos(behind) * d), 1.4f);
        }
        _game.Bark("silence");
    }

    private void Summon(bool kuntilanak)
    {
        for (var i = 0; i < 12; i++)
        {
            float angle = _game.Report.CameraYaw + _game.Rng.Range(-1.3f, 1.3f), distance = kuntilanak ? _game.Rng.Range(13, 22) : _game.Rng.Range(26, 38);
            var p = _game.World.OnGround(_game.Position.X + MathF.Sin(angle) * distance, _game.Position.Z + MathF.Cos(angle) * distance);
            if (!_game.Ai.Nav.Walkable(p.X, p.Z) || _game.Ai.NearFire(p, 14) || _game.World.WaterDepth(p.X, p.Z) > 0.3f || !InSight(p)) continue;
            var level = _game.State.Rules.Horror;
            _game.Spirits.Add(kuntilanak ? new Kuntilanak(200 + i, p, level) : new Genderuwo(230 + i, p, level));
            _silenceLeft = 14;
            _game.Bark("spirit");
            return;
        }
    }

    /// <summary>A scare nobody sees is wasted, so the ground may not hide the spot.</summary>
    private bool InSight(Vector3 spot)
    {
        var eye = _game.Position + Vector3.UnitY * 1.6f;
        for (var t = 0.15f; t < 1; t += 0.15f)
        {
            var p = Vector3.Lerp(eye, spot + Vector3.UnitY * 1.5f, t);
            if (_game.World.Ground(p.X, p.Z) > p.Y) return false;
        }
        return true;
    }

    private void Bring(string species, float near, float far, string? bark)
    {
        if (_game.Wildlife.Spawn(Species.All.First(s => s.Id == species), _game.Ai, near, far) is null || bark is null) return;
        _silenceLeft = 16;
        _game.Bark(bark);
    }

    private void CampfireStory()
    {
        var stories = _game.Content.Story.Stories;
        _game.Say(NoticeKind.Bark, stories[_story++ % stories.Length], _game.CompanionName);
        _game.Vitals.Spirit = Math.Min(100, _game.Vitals.Spirit + 12);
    }
}
