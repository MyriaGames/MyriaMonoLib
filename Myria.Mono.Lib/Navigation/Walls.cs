using System.Numerics;

namespace Myria.Mono.Lib.Navigation;

/// <summary>One solid stretch of wall on the ground plane (XZ), along its centre line.</summary>
public readonly record struct WallSegment(Vector2 A, Vector2 B);

/// <summary>A gate in a wall: its centre, the direction along the wall and its width (from Center -
/// Along × Width/2 to Center + Along × Width/2). An open gate is a gap that can be walked through; a
/// closed one is drawn as a gate but stays as solid as the wall.</summary>
public readonly record struct WallGate(string Name, Vector2 Center, Vector2 Along, float Width, bool Closed = false);

/// <summary>
/// A wall (world.json "walls"): corners joined by straight stretches, solid along every stretch except
/// at its open gates, with a tower on every corner and on both sides of every gate. A town wall is a
/// closed ring round its town; an open wall (one end to the other, "open": true) closes a way, like a
/// city gate's wall across a pass. Built once at load; collision and the client's models both come
/// from these numbers.
/// </summary>
public sealed class Wall
{
    /// <summary>A town's wall (drawn with the town wall models).</summary>
    public const string TownKind = "town";
    /// <summary>A terrace's retaining wall in a town (drawn by the client's terraces), with stairs
    /// (open gates) up to the terrace above.</summary>
    public const string TerraceKind = "terrace";

    public string Name { get; }
    public string Kind { get; }
    /// <summary>A ring round a town (true) or a line from its first corner to its last.</summary>
    public bool IsClosed { get; }
    public IReadOnlyList<Vector2> Ring { get; }
    /// <summary>Width of the wall body (world units).</summary>
    public float Thickness { get; }
    /// <summary>Width of a tower's square footprint.</summary>
    public float TowerSize { get; }
    public IReadOnlyList<WallSegment> Segments { get; }
    public IReadOnlyList<WallGate> Gates { get; }
    /// <summary>Tower centres: every corner, and beside every gate (standing on the wall, outside
    /// the opening).</summary>
    public IReadOnlyList<Vector2> Towers { get; }

    /// <param name="gates">Per gate: the edge it sits on (edge i runs from corner i to i+1), where
    /// along that edge its centre is (0..1, 0.5 = the middle), its width and its name.</param>
    public Wall(string name, IReadOnlyList<Vector2> ring, IEnumerable<(int Edge, float At, float Width, string Name)> gates,
                float thickness = 1.6f, float towerSize = 4.2f)
        : this(name, ring, closed: true, gates.Select(g => (g.Edge, g.At, g.Width, g.Name, false)), thickness, towerSize) { }

    /// <param name="closed">A ring (the last corner joins the first) or an open line.</param>
    /// <param name="gates">As above, and whether the gate is closed (solid).</param>
    public Wall(string name, IReadOnlyList<Vector2> ring, bool closed, IEnumerable<(int Edge, float At, float Width, string Name, bool Closed)> gates,
                float thickness = 1.6f, float towerSize = 4.2f, string kind = TownKind)
    {
        if (closed && ring.Count < 3) throw new ArgumentException("A closed wall needs at least three corners.", nameof(ring));
        if (ring.Count < 2) throw new ArgumentException("A wall needs at least two corners.", nameof(ring));
        Name = name;
        Kind = kind;
        IsClosed = closed;
        Ring = ring;
        Thickness = thickness;
        TowerSize = towerSize;
        var byEdge = gates.ToLookup(g => g.Edge);
        var segments = new List<WallSegment>();
        var openings = new List<WallGate>();
        var towers = new List<Vector2>(ring);
        int edges = closed ? ring.Count : ring.Count - 1;
        for (int i = 0; i < edges; i++)
        {
            Vector2 a = ring[i], b = ring[(i + 1) % ring.Count];
            float len = Vector2.Distance(a, b);
            if (len < 0.01f) continue;
            var along = (b - a) / len;
            // Gates on this edge in order along it; the solid pieces fill what's between them (and a
            // closed gate's opening too).
            float at = 0f, solidFrom = 0f;
            foreach (var g in byEdge[i].OrderBy(g => g.At))
            {
                float half = Math.Clamp(g.Width, 0.5f, len) / 2f;
                if (at + half > len - half) continue;                          // no room left on this edge
                float mid = Math.Clamp(g.At * len, at + half, len - half);     // inside the edge, after the last gate
                var center = a + along * mid;
                openings.Add(new WallGate(g.Name, center, along, half * 2f, g.Closed));
                towers.Add(center - along * (half + towerSize / 2f));
                towers.Add(center + along * (half + towerSize / 2f));
                if (!g.Closed)
                {
                    if (mid - half > solidFrom) segments.Add(new WallSegment(a + along * solidFrom, a + along * (mid - half)));
                    solidFrom = mid + half;
                }
                at = mid + half;
            }
            if (len > solidFrom) segments.Add(new WallSegment(a + along * solidFrom, b));
        }
        Segments = segments;
        Gates = openings;
        Towers = towers;
    }

    /// <summary>True if <paramref name="p"/> lies within the ring (the town the wall encloses); never
    /// for an open wall.</summary>
    public bool Encloses(Vector2 p) => IsClosed && InRing(Ring, p);

    /// <summary>True if <paramref name="p"/> lies within the polygon <paramref name="ring"/>.</summary>
    public static bool InRing(IReadOnlyList<Vector2> ring, Vector2 p)
    {
        bool inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            Vector2 a = ring[i], b = ring[j];
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }
}
/// <summary>Every wall in the world, and the one movement rule for them: nobody walks through a wall,
/// into its body or into a tower; gates are the only way through.</summary>
public sealed class WallSet
{
    /// <summary>How close a body's centre (player or monster) may come to the outside of a wall.</summary>
    public const float BodyRadius = 0.5f;

    public static readonly WallSet None = new([]);

    public IReadOnlyList<Wall> Walls { get; }
    private readonly (WallSegment Seg, float Reach)[] _segments;
    private readonly (Vector2 Center, float Reach)[] _towers;

    public WallSet(IReadOnlyList<Wall> walls)
    {
        Walls = walls;
        _segments = walls.SelectMany(w => w.Segments.Select(s => (s, w.Thickness / 2f + BodyRadius))).ToArray();
        _towers   = walls.SelectMany(w => w.Towers.Select(t => (t, w.TowerSize / 2f + BodyRadius))).ToArray();
    }

    /// <summary>True if a step from <paramref name="from"/> to <paramref name="to"/> would pass
    /// through a wall or end inside one (its body or a tower, plus the body radius). A body already
    /// that close (placed there by a teleport or an old save) may still step away.</summary>
    public bool Blocks(Vector2 from, Vector2 to)
    {
        foreach (var (s, reach) in _segments)
        {
            if (SegmentsCross(from, to, s.A, s.B)) return true;
            float dTo = DistanceToSegment(to, s.A, s.B);
            if (dTo < reach && dTo < DistanceToSegment(from, s.A, s.B)) return true;
        }
        foreach (var (c, reach) in _towers)
        {
            float dTo = Vector2.Distance(to, c);
            if (dTo < reach && dTo < Vector2.Distance(from, c)) return true;
        }
        return false;
    }

    /// <summary>True if a body standing at <paramref name="p"/> would be inside a wall or tower.</summary>
    public bool IsInside(Vector2 p) =>
        _segments.Any(x => DistanceToSegment(p, x.Seg.A, x.Seg.B) < x.Reach) ||
        _towers.Any(x => Vector2.Distance(p, x.Center) < x.Reach);

    /// <summary>How far <paramref name="p"/> is from the nearest wall's centre line or tower centre
    /// (∞ without walls), for keeping scenery clear of them.</summary>
    public float DistanceTo(Vector2 p)
    {
        float best = float.PositiveInfinity;
        foreach (var (s, _) in _segments) best = MathF.Min(best, DistanceToSegment(p, s.A, s.B));
        foreach (var (c, _) in _towers)   best = MathF.Min(best, Vector2.Distance(p, c));
        return best;
    }

    public static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        float lenSq = ab.LengthSquared();
        float t = lenSq < 1e-6f ? 0f : Math.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
        return Vector2.Distance(p, a + ab * t);
    }

    private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    /// <summary>Proper or touching intersection of segments pq and ab.</summary>
    private static bool SegmentsCross(Vector2 p, Vector2 q, Vector2 a, Vector2 b)
    {
        var r = q - p;
        var s = b - a;
        float denom = Cross(r, s);
        if (MathF.Abs(denom) < 1e-9f) return false;   // parallel: the reach check covers grazing
        float t = Cross(a - p, s) / denom;
        float u = Cross(a - p, r) / denom;
        return t >= 0f && t <= 1f && u >= 0f && u <= 1f;
    }
}
