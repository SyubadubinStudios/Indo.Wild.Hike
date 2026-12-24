using System.Numerics;
using IndoWildHike.Core;
using IndoWildHike.World;

namespace IndoWildHike.AI;

/// <summary>A* over a coarse cost grid. Trails are cheap, slopes expensive, deep water and buildings closed.</summary>
public sealed class NavGrid
{
    public const float Cell = 4;
    private const byte Blocked = 255;
    private readonly WorldData _world;
    private readonly int _size;
    private readonly byte[] _cost;
    private readonly float[] _best;
    private readonly int[] _parent;
    private readonly int[] _visited;
    private readonly PriorityQueue<int, float> _open = new();
    private int _search;

    public NavGrid(WorldData world)
    {
        _world = world;
        _size = (int)(world.Region.Size / Cell);
        _cost = new byte[_size * _size];
        _best = new float[_cost.Length];
        _parent = new int[_cost.Length];
        _visited = new int[_cost.Length];
        Parallel.For(0, _size, z =>
        {
            for (var x = 0; x < _size; x++)
            {
                var (wx, wz) = (Center(x), Center(z));
                var slope = world.Terrain.SlopeDegrees(wx, wz);
                var depth = world.WaterDepth(wx, wz);
                _cost[z * _size + x] = slope > 47 || depth > 1.1f ? Blocked : (byte)Math.Min(250,
                    (world.SurfaceAt(wx, wz) == Surface.Trail ? 10 : 17) + slope * slope * 0.045f + depth * 60);
            }
        });
        foreach (var s in world.Region.Structures)
            if (s.Model is "house_a" or "house_b" or "ruin_a" or "ruin_b" or "leuit" or "leuit_ruin" or "warung" or "banyan" or "tent" or "shrine")
                _cost[Index(s.X, s.Z)] = Blocked;
        OpenTrails();
        OpenBridge();
    }

    public bool Walkable(float x, float z) => _cost[Index(x, z)] != Blocked;

    /// <summary>Waypoints from start to goal, or null if there is no way within the search budget.</summary>
    public List<Vector3>? Find(Vector3 from, Vector3 to, int budget = 60_000)
    {
        int start = Index(from.X, from.Z), goal = NearestOpen(Index(to.X, to.Z));
        if (goal < 0) return null;
        _search++;
        _open.Clear();
        Visit(start, -1, 0);
        _open.Enqueue(start, 0);
        while (_open.TryDequeue(out var current, out _))
        {
            if (current == goal) return Trace(goal, to);
            if (--budget < 0) return null;
            int cx = current % _size, cz = current / _size;
            for (var dz = -1; dz <= 1; dz++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    int nx = cx + dx, nz = cz + dz;
                    if ((dx | dz) == 0 || nx < 0 || nz < 0 || nx >= _size || nz >= _size) continue;
                    var next = nz * _size + nx;
                    if (_cost[next] == Blocked) continue;
                    // No squeezing diagonally between two closed cells.
                    if (dx != 0 && dz != 0 && (_cost[cz * _size + nx] == Blocked || _cost[nz * _size + cx] == Blocked)) continue;
                    var total = _best[current] + _cost[next] * (dx != 0 && dz != 0 ? 1.414f : 1);
                    if (_visited[next] == _search && total >= _best[next]) continue;
                    Visit(next, current, total);
                    _open.Enqueue(next, total + Heuristic(next, goal));
                }
        }
        return null;
    }

    private void Visit(int cell, int parent, float cost) => (_visited[cell], _parent[cell], _best[cell]) = (_search, parent, cost);

    private float Heuristic(int a, int b)
    {
        int dx = Math.Abs(a % _size - b % _size), dz = Math.Abs(a / _size - b / _size);
        return 10 * (Math.Max(dx, dz) + 0.414f * Math.Min(dx, dz));
    }

    private List<Vector3> Trace(int goal, Vector3 end)
    {
        var path = new List<Vector3>();
        for (var c = goal; c >= 0; c = _parent[c]) path.Add(_world.OnGround(Center(c % _size), Center(c / _size)));
        path.Reverse();
        path[^1] = _world.OnGround(end.X, end.Z);
        // Drop waypoints that lie on a straight, open line.
        for (var i = path.Count - 2; i > 0; i--)
            if (Clear(path[i - 1], path[i + 1])) path.RemoveAt(i);
        return path;
    }

    private bool Clear(Vector3 a, Vector3 b)
    {
        var steps = (int)(Vector3.Distance(a, b) / 2) + 1;
        if (steps > 14) return false;
        for (var i = 0; i <= steps; i++)
        {
            var p = Vector3.Lerp(a, b, i / (float)steps);
            if (_cost[Index(p.X, p.Z)] > 60) return false;
        }
        return true;
    }

    private int NearestOpen(int cell)
    {
        if (_cost[cell] != Blocked) return cell;
        int cx = cell % _size, cz = cell / _size;
        for (var r = 1; r < 6; r++)
            for (var dz = -r; dz <= r; dz++)
                for (var dx = -r; dx <= r; dx++)
                {
                    int x = cx + dx, z = cz + dz;
                    if (x >= 0 && z >= 0 && x < _size && z < _size && _cost[z * _size + x] != Blocked) return z * _size + x;
                }
        return -1;
    }

    /// <summary>A trail cut into a cliff is narrower than a cell, so the cell's own slope would close it.</summary>
    private void OpenTrails()
    {
        foreach (var trail in _world.Region.Trails)
        {
            var path = TerrainBaker.DensifyTrail(trail);
            var lastX = path[0].X;
            for (var i = 1; i < path.Count; i++)
                for (var t = 0f; t < 1; t += 0.1f)
                {
                    float x = MathX.Lerp(path[i - 1].X, path[i].X, t), z = MathX.Lerp(path[i - 1].Z, path[i].Z, t);
                    Open(x, z);
                    // Crossing a cell corner: open the side cell too, or the diagonal rule would cut the trail here.
                    Open(lastX, z);
                    lastX = x;
                }
        }
    }

    private void Open(float x, float z)
    {
        if (_world.WaterDepth(x, z) < 1.1f) _cost[Index(x, z)] = Math.Min(_cost[Index(x, z)], (byte)14);
    }

    private void OpenBridge()
    {
        if (_world.Region.Pois.FirstOrDefault(p => p.Id == "bridge") is not { } near || _world.Region.Pois.FirstOrDefault(p => p.Id == "far-bank") is not { } far) return;
        for (var t = 0f; t <= 1; t += 0.04f) _cost[Index(near.X + (far.X - near.X) * t, near.Z + (far.Z - near.Z) * t)] = 14;
    }

    private float Center(int cell) => (cell + 0.5f) * Cell - _world.Region.Size / 2;
    private int Index(float x, float z) => Clamp(z) * _size + Clamp(x);
    private int Clamp(float v) => Math.Clamp((int)((v + _world.Region.Size / 2) / Cell), 0, _size - 1);
}
