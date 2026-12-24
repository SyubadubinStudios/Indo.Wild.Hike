using IndoWildHike.Core;

namespace IndoWildHike.Gameplay;

public enum WeatherKind { Clear, Cloudy, Mist, Drizzle, Storm }

/// <summary>Clock and weather. Changes are blended over minutes, so the sky never jumps.</summary>
public sealed class Weather
{
    /// <summary>Game seconds per real second: a full day lasts 40 minutes.</summary>
    public const float TimeScale = 36;

    public int Day { get; set; } = 1;
    public float Hour { get; set; } = 5.9f;
    public WeatherKind Kind { get; set; } = WeatherKind.Mist;
    public float NextChange { get; set; } = 3;
    public float Cloud { get; set; } = 0.3f;
    public float Rain { get; set; }
    public float Fog { get; set; } = 0.36f;
    public float Wind { get; set; } = 0.25f;
    /// <summary>The valley's breath: 0 is calm, 1 is a wall of white.</summary>
    public float Surge { get; set; }
    public float SurgeTarget { get; set; }
    /// <summary>After the good endings the mist finally lifts.</summary>
    public bool Lifted { get; set; }

    public bool Night => Hour is < 5.3f or > 18.4f;
    public float TotalHours => (Day - 1) * 24 + Hour;

    /// <summary>Advance by real seconds. Returns the kind that just started, if the weather turned.</summary>
    public WeatherKind? Advance(float hours, Rng rng)
    {
        Hour += hours;
        if (Hour >= 24) (Hour, Day) = (Hour - 24, Day + 1);
        WeatherKind? turned = null;
        if ((NextChange -= hours) <= 0)
        {
            var next = Next(rng);
            if (next != Kind) turned = next;
            Set(next, rng.Range(1.6f, 4.2f));
        }

        var (cloud, rain, fog, wind) = Kind switch
        {
            WeatherKind.Clear => (0.18f, 0f, 0.0f, 0.22f),
            WeatherKind.Cloudy => (0.62f, 0f, 0.08f, 0.32f),
            WeatherKind.Mist => (0.4f, 0f, 0.38f, 0.12f),
            WeatherKind.Drizzle => (0.8f, 0.4f, 0.24f, 0.36f),
            _ => (1f, 1f, 0.3f, 0.85f),
        };
        // Cold air pools in the valley around dawn whatever the weather is doing.
        var dawn = 0.42f * MathX.SmoothStep(4, 6, Hour) * (1 - MathX.SmoothStep(7.5f, 10, Hour));
        var k = 1 - MathF.Exp(-hours * 5);
        Cloud = MathX.Lerp(Cloud, cloud, k);
        Rain = MathX.Lerp(Rain, rain, k);
        if (Rain < 0.01f) Rain = 0;
        Wind = MathX.Lerp(Wind, wind, k);
        Fog = MathX.Lerp(Fog, Lifted ? 0.02f : MathX.Saturate(0.08f + fog + dawn), k);
        return turned;
    }

    /// <summary>The surge moves in real time, not game time, because players have to react to it.</summary>
    public void Breathe(float seconds) => Surge = MathX.Approach(Surge, SurgeTarget, seconds * (SurgeTarget > Surge ? 0.07f : 0.05f));

    public void Set(WeatherKind kind, float hours) => (Kind, NextChange) = (kind, hours);

    /// <param name="elevation">Metres above the valley datum; real altitude adds the region offset.</param>
    public float Temperature(float elevation)
    {
        var sun = MathF.Cos((Hour - 13.5f) / 24 * MathF.Tau);
        return 18.5f + sun * 5 - (elevation - 80) * 0.0125f - Rain * 3 - Wind * 2 - Surge * 5;
    }

    /// <summary>Mountain weather in West Java: clear mornings, building cloud, rain from mid-afternoon.</summary>
    private WeatherKind Next(Rng rng)
    {
        var afternoon = MathX.SmoothStep(12, 15, Hour) * (1 - MathX.SmoothStep(20, 23, Hour));
        float clear = 1.2f - afternoon * 0.8f, cloudy = 0.8f, mist = Hour is < 9 or > 21 ? 1 : 0.25f, drizzle = 0.2f + afternoon, storm = 0.05f + afternoon * 0.55f;
        var roll = rng.Next() * (clear + cloudy + mist + drizzle + storm);
        return (roll -= clear) < 0 ? WeatherKind.Clear : (roll -= cloudy) < 0 ? WeatherKind.Cloudy : (roll -= mist) < 0 ? WeatherKind.Mist : roll - drizzle < 0 ? WeatherKind.Drizzle : WeatherKind.Storm;
    }
}
