using IndoWildHike.Core;

namespace IndoWildHike.Gameplay;

/// <summary>One living thing in the frame, as measured by the renderer. Coordinates are -1..1 across the frame.</summary>
public sealed record FramedSubject(int Id, string Model, float X, float Y, float Size, float Distance, float Facing);

/// <param name="Aperture">0 keeps everything sharp, 1 is a very shallow focus.</param>
public sealed record Shot(IReadOnlyList<FramedSubject> Subjects, float X, float Y, float Z, float Yaw, float Pitch, float Fov, float Aperture, float Focus);

public sealed record PhotoScore(string? Subject, int Total, int Composition, int Size, int Sharpness, int Light, int Moment);

public sealed class PhotoRecord
{
    public required string Id { get; init; }
    public required string? Subject { get; init; }
    public required int Score { get; init; }
    public required int Day { get; init; }
    public required float Hour { get; init; }
    public required string Place { get; init; }
}

/// <summary>Judges a photograph the way a picture editor would: subject, composition, focus, light, moment.</summary>
public static class Photography
{
    public static PhotoScore Judge(Shot shot, float hour, float fog, float skill, Func<int, bool> calm)
    {
        PhotoScore? best = null;
        foreach (var s in shot.Subjects)
        {
            // Rule of thirds: strongest on the four crossing points, good dead centre for a tight portrait.
            var thirds = MathF.Min(Away(s.X, 0.33f), Away(s.X, -0.33f)) + MathF.Min(Away(s.Y, 0.33f), Away(s.Y, -0.33f)) * 0.6f;
            var centred = MathF.Abs(s.X) + MathF.Abs(s.Y);
            var composition = Points(25, 1 - Math.Min(thirds, centred * (s.Size > 0.45f ? 0.8f : 1.4f)) * 1.5f);
            var size = Points(25, s.Size < 0.42f ? s.Size / 0.42f : 1 - (s.Size - 0.75f) * 1.4f);
            var blur = MathF.Abs(shot.Focus - s.Distance) / Math.Max(1, s.Distance) * (0.25f + shot.Aperture * 1.6f);
            var sharpness = Points(20, 1 - blur - fog * s.Distance / 160);
            // Golden hours, then open daylight, then night.
            var golden = MathF.Max(1 - MathF.Abs(hour - 6.3f) / 1.3f, 1 - MathF.Abs(hour - 17.2f) / 1.2f);
            var light = Points(15, hour is < 5.2f or > 18.6f ? 0.35f : Math.Max(0.62f, golden));
            var moment = Points(15, (calm(s.Id) ? 0.55f : 0.2f) + 0.45f * MathX.Saturate(s.Facing));
            var total = Math.Min(100, (int)((composition + size + sharpness + light + moment) * (1 + skill * 0.05f)));
            if (best is null || total > best.Total) best = new PhotoScore(s.Model, total, composition, size, sharpness, light, moment);
        }
        return best ?? new PhotoScore(null, 0, 0, 0, 0, 0, 0);

        static float Away(float v, float line) => MathF.Abs(v - line);
        static int Points(int max, float quality) => (int)MathF.Round(max * MathX.Saturate(quality));
    }

    /// <summary>How closely a shot repeats an old photograph's viewpoint, 0..1. Above 0.8 counts as a match.</summary>
    public static float MatchEcho(EchoPhoto echo, Shot shot)
    {
        var offset = MathF.Sqrt((shot.X - echo.X) * (shot.X - echo.X) + (shot.Z - echo.Z) * (shot.Z - echo.Z));
        var turn = MathF.Abs(MathX.DeltaAngle(shot.Yaw, echo.Yaw * MathF.PI / 180)) * 180 / MathF.PI;
        return MathX.Saturate(1.15f - offset / 14) * MathX.Saturate(1.2f - turn / 45);
    }
}
