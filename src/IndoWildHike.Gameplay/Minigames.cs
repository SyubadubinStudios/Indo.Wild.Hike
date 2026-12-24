using IndoWildHike.Core;

namespace IndoWildHike.Gameplay;

/// <summary>Keep the marker in the band and take the pot off at the right moment.</summary>
public sealed class CookingGame(Recipe recipe, float skill)
{
    private float _time;

    public Recipe Recipe { get; } = recipe;
    /// <summary>Where the doneness needle is, 0 raw to 1 burnt. It sweeps up and falls back as the fire breathes.</summary>
    public float Needle => 0.5f - 0.5f * MathF.Cos(_time * Recipe.Speed * 2.6f);
    public float ZoneStart => 0.66f - skill * 0.05f;
    public float ZoneEnd => 0.84f + skill * 0.05f;

    public void Advance(float seconds) => _time += seconds;

    /// <summary>1 is perfect, below 0.5 is a poor meal but still a meal.</summary>
    public float Finish()
    {
        var needle = Needle;
        if (needle >= ZoneStart && needle <= ZoneEnd) return 1.25f;
        var miss = needle < ZoneStart ? ZoneStart - needle : needle - ZoneEnd;
        return Math.Clamp(1 - miss * 1.6f, 0.4f, 1);
    }
}

public enum FishingPhase { Waiting, Bite, Reeling, Landed, Lost }

/// <summary>Wait for the float, strike, then reel without snapping the line.</summary>
public sealed class FishingGame(Rng rng, float rain, float hour)
{
    private float _timer = rng.Range(4, 11) * (1 - rain * 0.35f) * (hour is < 8 or > 16 ? 0.7f : 1.2f);
    private float _pull = 0.4f, _nextPull;

    public FishingPhase Phase { get; private set; } = FishingPhase.Waiting;
    /// <summary>0..1; the line snaps at 1.</summary>
    public float Tension { get; private set; }
    /// <summary>0..1; the fish is landed at 1.</summary>
    public float Progress { get; private set; }

    public void Advance(float seconds, bool reeling)
    {
        _timer -= seconds;
        switch (Phase)
        {
            case FishingPhase.Waiting when _timer <= 0:
                (Phase, _timer) = (FishingPhase.Bite, 1.5f);
                break;
            case FishingPhase.Bite when reeling:
                (Phase, Tension, Progress) = (FishingPhase.Reeling, 0.35f, 0.15f);
                break;
            case FishingPhase.Bite when _timer <= 0:
                Phase = FishingPhase.Lost;
                break;
            case FishingPhase.Reeling:
                if ((_nextPull -= seconds) <= 0) (_pull, _nextPull) = (rng.Range(0.1f, 1), rng.Range(0.6f, 1.7f));
                Tension = Math.Clamp(Tension + (reeling ? 0.34f + _pull * 0.5f : -0.62f) * seconds, 0, 1);
                Progress = Math.Clamp(Progress + (reeling ? 0.17f : -0.07f - _pull * 0.05f) * seconds, 0, 1);
                if (Tension >= 1 || Progress <= 0) Phase = FishingPhase.Lost;
                else if (Progress >= 1) Phase = FishingPhase.Landed;
                break;
        }
    }
}
