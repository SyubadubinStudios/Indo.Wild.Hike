using IndoWildHike.Core;

namespace IndoWildHike.Gameplay;

/// <summary>What the surroundings do to the body this tick.</summary>
public readonly record struct Exposure(float Temperature, float Rain, float Water, bool Sheltered, bool ByFire, bool Raincoat, float Dread, bool Accompanied);

/// <summary>The hiker's condition. Everything is 0..100 and recovers; the pressure comes from needs interacting.</summary>
public sealed class Vitals
{
    public float Health { get; set; } = 100;
    public float Stamina { get; set; } = 100;
    public float Satiety { get; set; } = 82;
    public float Hydration { get; set; } = 85;
    public float Rest { get; set; } = 90;
    public float Warmth { get; set; } = 80;
    public float Spirit { get; set; } = 85;
    /// <summary>0..1. Slows movement until treated.</summary>
    public float Injury { get; set; }
    /// <summary>0..1.</summary>
    public float Wetness { get; set; }

    /// <summary>How frightened the player is, for the camera and heartbeat.</summary>
    public float Fear => MathX.Saturate((45 - Spirit) / 45);

    /// <param name="hours">Game hours elapsed.</param>
    /// <param name="drain">Difficulty multiplier for needs.</param>
    public void Advance(float hours, float drain, Exposure e, bool asleep)
    {
        var needs = hours * drain * (asleep ? 0.45f : 1);
        Satiety = Clamp(Satiety - 4.2f * needs);
        Hydration = Clamp(Hydration - (6 + 0.22f * Math.Max(0, e.Temperature - 20)) * needs);
        Rest = Clamp(Rest + (asleep ? 13f * hours : -3.9f * needs));

        var soak = e.Water > 0.35f ? 40f : e.Sheltered ? 0 : e.Rain * (e.Raincoat ? 0.45f : 2.6f);
        Wetness = MathX.Saturate(Wetness + (soak > 0.1f ? soak : -(e.ByFire ? 2.4f : 0.55f)) * hours);

        var comfort = Math.Clamp(50 + (e.Temperature - 15) * 5 - Wetness * 45 + (e.ByFire ? 55 : 0) + (e.Sheltered ? 15 : 0), 0, 100);
        Warmth = MathX.Lerp(Warmth, comfort, 1 - MathF.Exp(-hours * (e.ByFire ? 3.5f : 0.75f)));

        var calm = (e.ByFire ? 9 : 0) + (e.Accompanied ? 2.2f : 0) + (asleep ? 4 : 0) + 1.2f - (Warmth < 25 ? 6 : 0) - (Satiety < 15 ? 4 : 0);
        Spirit = Clamp(Spirit + (calm - e.Dread * 60) * hours);

        var harm = (Satiety <= 0 ? 9 : 0) + (Hydration <= 0 ? 16 : 0) + (Warmth < 12 ? 14 : 0);
        var heal = Satiety > 45 && Hydration > 40 && Warmth > 35 ? (asleep ? 9 : 2.5f) : 0;
        // At zero the session takes over; healing here would hide the collapse.
        if (Health > 0) Health = Clamp(Health + (heal - harm * drain) * hours);
        if (asleep) Injury = Math.Max(0, Injury - 0.06f * hours);
    }

    /// <param name="rate">Points per real second; negative recovers.</param>
    public void Exert(float rate, float seconds)
    {
        // Hunger, thirst and tiredness lower the ceiling rather than the rate, so the player feels why.
        var ceiling = StaminaCeiling;
        Stamina = Math.Clamp(Stamina - rate * seconds, 0, Math.Max(ceiling, Math.Min(Stamina, ceiling + 1)));
    }

    public float StaminaCeiling => 100 - 0.35f * Math.Max(0, 50 - Satiety) - 0.4f * Math.Max(0, 50 - Hydration) - 0.7f * Math.Max(0, 45 - Rest);

    public void Hurt(float amount, float injury = 0)
    {
        Health = Clamp(Health - amount);
        Injury = MathX.Saturate(Injury + injury);
    }

    public void Frighten(float amount) => Spirit = Clamp(Spirit - amount);

    public void Apply(IReadOnlyDictionary<string, float> effects, float quality = 1)
    {
        foreach (var (key, amount) in effects)
        {
            switch (key)
            {
                case "satiety": Satiety = Clamp(Satiety + amount * quality); break;
                case "hydration": Hydration = Clamp(Hydration + amount); break;
                case "warmth": Warmth = Clamp(Warmth + amount * quality); break;
                case "spirit": Spirit = Clamp(Spirit + amount * quality); break;
                case "health": Health = Clamp(Health + amount * quality); break;
                case "stamina": Stamina = Clamp(Stamina + amount); break;
                case "rest": Rest = Clamp(Rest + amount); break;
                case "injury": Injury = MathX.Saturate(Injury + amount); break;
                default: throw new InvalidDataException($"Unknown item effect '{key}'.");
            }
        }
    }

    private static float Clamp(float v) => Math.Clamp(v, 0, 100);
}
