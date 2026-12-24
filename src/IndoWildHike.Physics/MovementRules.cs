using System.Numerics;
using IndoWildHike.Core;
using IndoWildHike.World;

namespace IndoWildHike.Physics;

/// <summary>How the body and the ground change movement. Pure functions, so balance can be tested without a renderer.</summary>
public static class MovementRules
{
    /// <summary>The fastest anything the player does can legitimately move them, with room for slopes and frame jitter.</summary>
    public const float MaxSpeed = 8.5f;
    public const float SafeLandingSpeed = 9.5f;

    /// <param name="load">Carried weight divided by capacity.</param>
    public static float SpeedFactor(float load, float stamina, float injury, Surface surface, float wetness, float surefooted)
    {
        var factor = 1 - 0.32f * MathX.SmoothStep(0.55f, 1.0f, load) - 0.4f * MathX.SmoothStep(1.0f, 1.4f, load);
        if (stamina < 15) factor *= 0.82f;
        factor *= 1 - injury * 0.35f;
        factor *= surface switch
        {
            Surface.Trail => 1 - wetness * 0.10f,
            Surface.Grass => 0.96f - wetness * 0.04f,
            Surface.Rock or Surface.Riverbed => 0.88f - wetness * 0.12f,
            Surface.Water => 0.9f,
            _ => 0.92f - wetness * 0.07f,
        } + surefooted * 0.05f;
        return Math.Clamp(factor, 0.35f, 1.1f);
    }

    /// <summary>Stamina spent per second. Negative means recovering.</summary>
    public static float StaminaRate(MoveMode mode, bool sprinting, bool crouching, float speed, float load, float slopeUp)
    {
        var burden = 1 + 0.7f * MathX.SmoothStep(0.5f, 1.2f, load);
        return mode switch
        {
            MoveMode.Climb => (speed > 0.1f ? 6.5f : 2.2f) * burden,
            MoveMode.Swim => 3.4f * burden,
            _ when sprinting => 8.5f * burden * (1 + slopeUp),
            _ when speed < 0.25f => crouching ? -9f : -11f,
            _ => MathX.Lerp(-3.2f, 3.0f, MathX.Saturate(slopeUp * 1.7f)) * (slopeUp > 0.5f ? burden : 1),
        };
    }

    public static float FallDamage(float impactSpeed) =>
        impactSpeed <= SafeLandingSpeed ? 0 : MathF.Pow(impactSpeed - SafeLandingSpeed, 1.5f) * 4.5f;

    /// <summary>Chance per second of slipping when running where it is steep and wet.</summary>
    public static float SlipChance(float slopeDegrees, float wetness, bool sprinting, float surefooted) =>
        !sprinting || slopeDegrees < 16 ? 0 : 0.05f * wetness * MathX.Saturate((slopeDegrees - 16) / 20) * (1 - surefooted * 0.6f);

    /// <summary>
    /// Clamp a reported move to what physics allows. The co-op server uses this so a modified client cannot teleport.
    /// </summary>
    public static Vector3 Validate(Vector3 previous, Vector3 reported, float elapsed, WorldData world, out bool corrected)
    {
        var limit = MaxSpeed * Math.Max(elapsed, 0.05f) + 0.6f;
        var half = world.Region.Size / 2 - 10;
        var horizontal = new Vector2(reported.X - previous.X, reported.Z - previous.Z);
        var distance = horizontal.Length();
        corrected = false;
        if (distance > limit)
        {
            horizontal *= limit / distance;
            corrected = true;
        }
        var x = Math.Clamp(previous.X + horizontal.X, -half, half);
        var z = Math.Clamp(previous.Z + horizontal.Y, -half, half);
        var ground = world.Ground(x, z);
        var y = Math.Clamp(reported.Y, ground - 1.5f, ground + 40);
        corrected |= MathF.Abs(y - reported.Y) > 0.01f;
        return new Vector3(x, y, z);
    }
}
