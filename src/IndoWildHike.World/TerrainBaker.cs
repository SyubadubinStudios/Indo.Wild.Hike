using IndoWildHike.Core;

namespace IndoWildHike.World;

/// <summary>
/// Turns an authored region into terrain. The order matters: erosion runs on the raw mountains,
/// then water, pads and trails are cut last so authored places keep their exact height.
/// </summary>
public static class TerrainBaker
{
    public const int Resolution = 1025;

    public static WorldData Bake(RegionDefinition region, int resolution = Resolution)
    {
        var field = new Heightfield(resolution, region.Size, new float[resolution * resolution]);
        Shape(region, field);
        Erode(field, region.Seed, droplets: resolution * resolution / 5);
        var river = SampleRiver(region);
        CarveWater(region, field, river);
        CutPads(region, field, reach: 2.2f);
        CutTrails(region, field);
        CutPads(region, field, reach: 1.15f);
        CarveRiverbed(region, field, river);

        var splat = PaintSurfaces(region, field, river);
        return new WorldData
        {
            Region = region, Terrain = field, Splat = splat, River = river,
            Plants = Vegetation.Scatter(region, field, splat, river),
        };
    }

    private static void Shape(RegionDefinition region, Heightfield field)
    {
        var warp = new Noise(region.Seed ^ 0xA11);
        var ridge = new Noise(region.Seed ^ 0xB22);
        var detail = new Noise(region.Seed ^ 0xC33);
        var anchors = region.Anchors
            .Concat(region.Pois.Select(p => new HeightAnchor(p.X, p.Z, p.Y)))
            .Concat(region.River.Select(r => new HeightAnchor(r.X, r.Z, r.Y + 4)))
            .ToArray();
        var summits = region.Pois.Where(p => p.Kind == "summit").ToArray();
        var half = region.Size * 0.5f;

        Parallel.For(0, field.Resolution, zi =>
        {
            var z = field.WorldX(zi);
            for (var xi = 0; xi < field.Resolution; xi++)
            {
                var x = field.WorldX(xi);
                var wx = x + warp.Fractal(x * 0.0022f, z * 0.0022f, 3) * 90;
                var wz = z + warp.Fractal(x * 0.0022f + 50, z * 0.0022f - 50, 3) * 90;

                double sum = 0, weights = 0;
                foreach (var anchor in anchors)
                {
                    var dx = (double)wx - anchor.X;
                    var dz = (double)wz - anchor.Z;
                    var d2 = dx * dx + dz * dz + 1600;
                    var weight = 1.0 / (d2 * Math.Sqrt(d2));
                    sum += anchor.Y * weight;
                    weights += weight;
                }
                var macro = (float)(sum / weights);

                // The rim keeps players inside with mountains rather than an invisible wall.
                float ex = wx / half, ez = wz / half;
                var edge = MathF.Pow(ex * ex * ex * ex + ez * ez * ez * ez, 0.25f);
                var gorge = z > 0 ? 1 - MathX.SmoothStep(60, 260, MathF.Abs(x + 200)) : 0;
                var rim = MathX.SmoothStep(0.76f, 1.02f, edge) * (1 - gorge * 0.8f);
                var roughness = MathX.SmoothStep(70, 330, macro);
                var ridges = ridge.Ridged(wx * 0.0042f, wz * 0.0042f, 6) - 0.42f;
                field[xi, zi] = Math.Max(4, macro
                    + ridges * MathX.Lerp(22, 150, roughness)
                    + detail.Fractal(x * 0.018f, z * 0.018f, 4) * MathX.Lerp(2.5f, 9f, roughness)
                    + rim * (95 + ridges * 120));

                // Nothing near a summit stands above it: the climb has to end with the valley at your feet.
                foreach (var summit in summits)
                {
                    var d = MathF.Sqrt((x - summit.X) * (x - summit.X) + (z - summit.Z) * (z - summit.Z));
                    var ceiling = summit.Y - Math.Max(0, d - summit.Radius) * 0.34f + Math.Max(0, d - 130) * 2.5f
                        + detail.Fractal(x * 0.03f, z * 0.03f, 4) * 9 * MathX.SmoothStep(summit.Radius, 60, d);
                    field[xi, zi] = Math.Min(field[xi, zi], ceiling);
                }
            }
        });
    }

    /// <summary>Droplet hydraulic erosion: carves gullies on slopes and fills valley floors.</summary>
    private static void Erode(Heightfield field, ulong seed, int droplets)
    {
        var rng = new Rng(seed ^ 0xE0E);
        var n = field.Resolution;
        var h = field.Heights;
        for (var d = 0; d < droplets; d++)
        {
            float x = rng.Range(2, n - 3), z = rng.Range(2, n - 3);
            float dirX = 0, dirZ = 0, speed = 1, water = 1, sediment = 0;
            for (var step = 0; step < 48; step++)
            {
                int xi = (int)x, zi = (int)z;
                float u = x - xi, v = z - zi;
                var i = zi * n + xi;
                float a = h[i], b = h[i + 1], c = h[i + n], e = h[i + n + 1];
                var gx = (b - a) * (1 - v) + (e - c) * v;
                var gz = (c - a) * (1 - u) + (e - b) * u;
                var height = a * (1 - u) * (1 - v) + b * u * (1 - v) + c * (1 - u) * v + e * u * v;
                dirX = dirX * 0.08f - gx * 0.92f;
                dirZ = dirZ * 0.08f - gz * 0.92f;
                var length = MathF.Sqrt(dirX * dirX + dirZ * dirZ);
                if (length < 1e-5f) break;
                dirX /= length;
                dirZ /= length;
                x += dirX;
                z += dirZ;
                if (x < 2 || z < 2 || x > n - 3 || z > n - 3) break;

                var delta = SampleGrid(h, n, x, z) - height;
                var capacity = Math.Max(-delta, 0.02f) * speed * water * 5f;
                float change;
                if (sediment > capacity || delta > 0)
                {
                    change = delta > 0 ? Math.Min(delta, sediment) : (sediment - capacity) * 0.28f;
                    sediment -= change;
                }
                else
                {
                    change = -Math.Min((capacity - sediment) * 0.26f, -delta);
                    sediment -= change;
                }
                h[i] += change * (1 - u) * (1 - v);
                h[i + 1] += change * u * (1 - v);
                h[i + n] += change * (1 - u) * v;
                h[i + n + 1] += change * u * v;
                speed = MathF.Sqrt(Math.Max(0, speed * speed - delta * 1.6f));
                water *= 0.97f;
            }
        }
    }

    private static float SampleGrid(float[] h, int n, float x, float z)
    {
        int xi = (int)x, zi = (int)z;
        float u = x - xi, v = z - zi;
        var i = zi * n + xi;
        return (h[i] * (1 - u) + h[i + 1] * u) * (1 - v) + (h[i + n] * (1 - u) + h[i + n + 1] * u) * v;
    }

    private static RiverSample[] SampleRiver(RegionDefinition region)
    {
        var points = region.River;
        var samples = new List<RiverSample>();
        for (var i = 0; i < points.Length - 1; i++)
        {
            var p0 = points[Math.Max(i - 1, 0)];
            var p1 = points[i];
            var p2 = points[i + 1];
            var p3 = points[Math.Min(i + 2, points.Length - 1)];
            var length = MathF.Sqrt((p2.X - p1.X) * (p2.X - p1.X) + (p2.Z - p1.Z) * (p2.Z - p1.Z));
            var steps = Math.Max(2, (int)(length / 5));
            for (var s = 0; s < steps; s++)
            {
                var t = s / (float)steps;
                // Height is linear, never spline-interpolated, so water cannot run uphill between points.
                var sway = MathF.Sin(t * MathF.PI) * MathF.Sin((i + t) * 7.3f) * MathF.Min(length * 0.09f, 13f);
                samples.Add(new RiverSample(
                    CatmullRom(p0.X, p1.X, p2.X, p3.X, t) - (p2.Z - p1.Z) / length * sway,
                    CatmullRom(p0.Z, p1.Z, p2.Z, p3.Z, t) + (p2.X - p1.X) / length * sway,
                    MathX.Lerp(p1.Y, p2.Y, t), MathX.Lerp(p1.Width, p2.Width, t)));
            }
        }
        var last = points[^1];
        samples.Add(new RiverSample(last.X, last.Z, last.Y, last.Width));
        return [.. samples];
    }

    private static float CatmullRom(float a, float b, float c, float d, float t) =>
        0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t);

    private static (float Distance, float Level, float Width) NearestRiver(RiverSample[] river, float x, float z)
    {
        (float Distance, float Level, float Width) best = (float.MaxValue, 0, 0);
        for (var i = 1; i < river.Length; i++)
        {
            var a = river[i - 1];
            if (MathF.Abs(x - a.X) > 110 || MathF.Abs(z - a.Z) > 110) continue;
            var b = river[i];
            var (distance, t) = MathX.DistanceToSegment(x, z, a.X, a.Z, b.X, b.Z);
            if (distance < best.Distance) best = (distance, MathX.Lerp(a.Y, b.Y, t), MathX.Lerp(a.Width, b.Width, t));
        }
        return best;
    }

    private static float LakeRadius(LakeDefinition lake, float x, float z)
    {
        var angle = MathF.Atan2(z - lake.Z, x - lake.X);
        return lake.Radius * (1 + 0.13f * MathF.Sin(angle * 2 + 0.6f) + 0.08f * MathF.Sin(angle * 3 - 1.1f) + 0.05f * MathF.Sin(angle * 5));
    }

    private static void CarveWater(RegionDefinition region, Heightfield field, RiverSample[] river)
    {
        var lake = region.Lake;
        Parallel.For(0, field.Resolution, zi =>
        {
            var z = field.WorldX(zi);
            for (var xi = 0; xi < field.Resolution; xi++)
            {
                var x = field.WorldX(xi);
                var height = field[xi, zi];

                var (distance, level, width) = NearestRiver(river, x, z);
                if (distance < 90)
                {
                    // Banks rise with distance so the river sits in a readable V-shaped valley.
                    var bank = level + 0.9f + Math.Max(0, distance - width * 0.5f) * 0.32f;
                    height = MathX.Lerp(bank, height, MathX.SmoothStep(width * 0.5f + 5, 90, distance));
                }

                var shore = MathF.Sqrt((x - lake.X) * (x - lake.X) + (z - lake.Z) * (z - lake.Z)) / LakeRadius(lake, x, z);
                if (shore < 1f)
                    height = lake.Level - lake.Depth * MathX.SmoothStep(1f, 0.45f, shore) - 0.05f;
                else if (shore < 1.55f)
                    height = MathX.Lerp(lake.Level + (shore - 1) * 9, Math.Max(height, lake.Level + 1), MathX.SmoothStep(1.05f, 1.55f, shore));
                field[xi, zi] = height;
            }
        });
    }

    private static void CarveRiverbed(RegionDefinition region, Heightfield field, RiverSample[] river)
    {
        Parallel.For(0, field.Resolution, zi =>
        {
            var z = field.WorldX(zi);
            for (var xi = 0; xi < field.Resolution; xi++)
            {
                var x = field.WorldX(xi);
                var (distance, level, width) = NearestRiver(river, x, z);
                if (distance > width * 0.5f + 5) continue;
                var lake = region.Lake;
                if (MathF.Sqrt((x - lake.X) * (x - lake.X) + (z - lake.Z) * (z - lake.Z)) < LakeRadius(lake, x, z) * 0.97f) continue;
                var bed = level - 1.25f * (1 - MathX.SmoothStep(0.15f, 0.62f, distance / width));
                field[xi, zi] = MathX.Lerp(bed, field[xi, zi], MathX.SmoothStep(width * 0.42f, width * 0.5f + 4, distance));
            }
        });
    }

    private static void CutPads(RegionDefinition region, Heightfield field, float reach)
    {
        foreach (var poi in region.Pois)
        {
            ForEachCell(field, poi.X, poi.Z, poi.Radius * reach, (index, distance, _, _) =>
            {
                var blend = 1 - MathX.SmoothStep(poi.Radius * 0.8f, poi.Radius * reach, distance);
                var lumps = poi.Kind is "ruins" or "village" or "meadow" ? 0.12f : 0.04f;
                field.Heights[index] = MathX.Lerp(field.Heights[index], poi.Y + (field.Heights[index] - poi.Y) * lumps, blend);
            });
        }
    }

    private static void CutTrails(RegionDefinition region, Heightfield field)
    {
        foreach (var trail in region.Trails)
        {
            var path = DensifyTrail(trail);
            var profile = path.Select(p => field.Sample(p.X, p.Z)).ToArray();
            var pinned = new bool[path.Count];
            for (var i = 0; i < path.Count; i++)
                foreach (var poi in region.Pois)
                    if (MathF.Sqrt((path[i].X - poi.X) * (path[i].X - poi.X) + (path[i].Z - poi.Z) * (path[i].Z - poi.Z)) < poi.Radius * 1.2f)
                        (pinned[i], profile[i]) = (true, poi.Y);
            Grade(path, profile, pinned);

            var best = new Dictionary<int, (float Distance, float Height)>();
            for (var i = 0; i < path.Count; i++)
            {
                var height = profile[i];
                ForEachCell(field, path[i].X, path[i].Z, trail.Width + 13, (index, distance, _, _) =>
                {
                    if (!best.TryGetValue(index, out var current) || distance < current.Distance) best[index] = (distance, height);
                });
            }
            foreach (var (index, (distance, height)) in best)
            {
                var blend = 1 - MathX.SmoothStep(trail.Width * 0.7f, trail.Width + 13, distance);
                field.Heights[index] = MathX.Lerp(field.Heights[index], height, blend);
            }
        }
    }

    /// <summary>
    /// Smooths a trail's height profile and caps its gradient, holding pinned points so it meets the pads level.
    /// Cutting switchbacks into 45-degree slopes would look worse than a shallow bench.
    /// </summary>
    private static void Grade(List<(float X, float Z)> path, float[] profile, bool[] pinned)
    {
        const float maxGradient = 0.5f;
        for (var pass = 0; pass < 400; pass++)
        {
            for (var i = 1; i < profile.Length - 1; i++)
            {
                if (pinned[i]) continue;
                if (pass < 40) profile[i] = (profile[i - 1] + profile[i] * 2 + profile[i + 1]) * 0.25f;
                float dx = path[i].X - path[i - 1].X, dz = path[i].Z - path[i - 1].Z;
                var rise = maxGradient * MathF.Sqrt(dx * dx + dz * dz);
                profile[i] = Math.Clamp(profile[i], profile[i - 1] - rise, profile[i - 1] + rise);
            }
            for (var i = profile.Length - 2; i > 0; i--)
            {
                if (pinned[i]) continue;
                float dx = path[i].X - path[i + 1].X, dz = path[i].Z - path[i + 1].Z;
                var rise = maxGradient * MathF.Sqrt(dx * dx + dz * dz);
                profile[i] = Math.Clamp(profile[i], profile[i + 1] - rise, profile[i + 1] + rise);
            }
        }
    }

    /// <summary>Trail polyline resampled to about 3 m with a slight natural meander.</summary>
    public static List<(float X, float Z)> DensifyTrail(Trail trail)
    {
        var result = new List<(float, float)>();
        var p = trail.Points;
        for (var i = 0; i < p.Length - 1; i++)
        {
            float[] a = p[Math.Max(i - 1, 0)], b = p[i], c = p[i + 1], d = p[Math.Min(i + 2, p.Length - 1)];
            var length = MathF.Sqrt((c[0] - b[0]) * (c[0] - b[0]) + (c[1] - b[1]) * (c[1] - b[1]));
            var steps = Math.Max(2, (int)(length / 3));
            for (var s = 0; s < steps; s++)
            {
                var t = s / (float)steps;
                var sway = MathF.Sin(t * MathF.PI) * MathF.Sin((i + t) * 5.1f) * 3.5f;
                float nx = -(c[1] - b[1]) / length, nz = (c[0] - b[0]) / length;
                result.Add((CatmullRom(a[0], b[0], c[0], d[0], t) + nx * sway, CatmullRom(a[1], b[1], c[1], d[1], t) + nz * sway));
            }
        }
        result.Add((p[^1][0], p[^1][1]));
        return result;
    }

    private static void ForEachCell(Heightfield field, float x, float z, float radius, Action<int, float, float, float> visit)
    {
        var half = field.Size * 0.5f;
        int x0 = Math.Max(0, (int)((x - radius + half) / field.Cell)), x1 = Math.Min(field.Resolution - 1, (int)((x + radius + half) / field.Cell) + 1);
        int z0 = Math.Max(0, (int)((z - radius + half) / field.Cell)), z1 = Math.Min(field.Resolution - 1, (int)((z + radius + half) / field.Cell) + 1);
        for (var zi = z0; zi <= z1; zi++)
            for (var xi = x0; xi <= x1; xi++)
            {
                float wx = field.WorldX(xi), wz = field.WorldX(zi);
                var distance = MathF.Sqrt((wx - x) * (wx - x) + (wz - z) * (wz - z));
                if (distance <= radius) visit(zi * field.Resolution + xi, distance, wx, wz);
            }
    }

    private static byte[] PaintSurfaces(RegionDefinition region, Heightfield field, RiverSample[] river)
    {
        const int n = WorldData.SplatResolution;
        var splat = new byte[n * n * 4];
        var patch = new Noise(region.Seed ^ 0xD44);
        var texel = region.Size / n;
        var trailDistance = new float[n * n];
        Array.Fill(trailDistance, 100f);
        foreach (var trail in region.Trails)
            foreach (var (tx, tz) in DensifyTrail(trail))
            {
                int cx = (int)((tx / region.Size + 0.5f) * n), cz = (int)((tz / region.Size + 0.5f) * n);
                for (var dz = -3; dz <= 3; dz++)
                    for (var dx = -3; dx <= 3; dx++)
                    {
                        int ix = cx + dx, iz = cz + dz;
                        if (ix < 0 || iz < 0 || ix >= n || iz >= n) continue;
                        float wx = (ix + 0.5f) * texel - region.Size / 2, wz = (iz + 0.5f) * texel - region.Size / 2;
                        // Hidden trails are painted thinner: visible once you know where to look.
                        var distance = MathF.Sqrt((wx - tx) * (wx - tx) + (wz - tz) * (wz - tz)) / trail.Width + (trail.Hidden ? 0.45f : 0);
                        trailDistance[iz * n + ix] = Math.Min(trailDistance[iz * n + ix], distance);
                    }
            }

        Parallel.For(0, n, zi =>
        {
            var z = (zi + 0.5f) * texel - region.Size / 2;
            for (var xi = 0; xi < n; xi++)
            {
                var x = (xi + 0.5f) * texel - region.Size / 2;
                var slope = field.SlopeDegrees(x, z);
                var noise = patch.Fractal(x * 0.02f, z * 0.02f, 4);
                var height = field.Sample(x, z);

                var meadow = 0f;
                foreach (var biome in region.Biomes)
                {
                    if (biome.Kind != "meadow") continue;
                    var d = MathF.Sqrt((x - biome.X) * (x - biome.X) + (z - biome.Z) * (z - biome.Z)) / biome.Radius;
                    meadow = Math.Max(meadow, 1 - MathX.SmoothStep(0.65f, 1.1f, d + noise * 0.25f));
                }
                var alpine = MathX.SmoothStep(300, 380, height + noise * 30);
                var grass = Math.Max(Math.Max(meadow, alpine), MathX.SmoothStep(0.18f, 0.5f, noise) * 0.75f);
                var rock = MathX.SmoothStep(35, 48, slope + noise * 7);
                var trail = 1 - MathX.SmoothStep(0.45f, 1.15f, trailDistance[zi * n + xi] + noise * 0.25f);
                foreach (var poi in region.Pois)
                {
                    if (poi.Kind is "meadow" or "forest" or "summit" or "climb") continue;
                    var d = MathF.Sqrt((x - poi.X) * (x - poi.X) + (z - poi.Z) * (z - poi.Z)) / poi.Radius;
                    if (d > 1.4f) continue;
                    if (poi.Kind is "village" or "ruins")
                    {
                        // Lived-in ground: worn earth around the centre and between houses, grass elsewhere. Ruins are mostly overgrown.
                        var worn = MathX.SmoothStep(-0.05f, 0.3f, patch.Fractal(x * 0.07f + 40, z * 0.07f, 3) + 0.45f - d * (poi.Kind == "ruins" ? 1.3f : 0.75f));
                        var inside = 1 - MathX.SmoothStep(0.85f, 1.1f, d + noise * 0.3f);
                        trail = Math.Max(trail, worn * inside * 0.85f);
                        grass = Math.Max(grass, inside * 0.8f);
                    }
                    else trail = Math.Max(trail, (1 - MathX.SmoothStep(0.3f, 0.95f, d + noise * 0.4f)) * 0.8f);
                }

                var (distance, level, width) = NearestRiver(river, x, z);
                var bed = distance < 60 && height < level + 2.2f ? 1 - MathX.SmoothStep(width * 0.5f + 1, width * 0.5f + 6, distance + noise * 3) : 0;
                var lake = region.Lake;
                var shore = MathF.Sqrt((x - lake.X) * (x - lake.X) + (z - lake.Z) * (z - lake.Z)) / LakeRadius(lake, x, z);
                bed = Math.Max(bed, 1 - MathX.SmoothStep(1.0f, 1.07f, shore + noise * 0.05f));

                rock *= 1 - bed;
                trail *= (1 - rock) * (1 - bed);
                grass *= (1 - rock) * (1 - trail) * (1 - bed);
                var i = (zi * n + xi) * 4;
                splat[i] = (byte)(grass * 255);
                splat[i + 1] = (byte)(rock * 255);
                splat[i + 2] = (byte)(trail * 255);
                splat[i + 3] = (byte)(bed * 255);
            }
        });
        return splat;
    }
}
