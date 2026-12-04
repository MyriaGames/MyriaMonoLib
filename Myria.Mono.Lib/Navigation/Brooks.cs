using System.Numerics;

namespace Myria.Mono.Lib.Navigation;

/// <summary>A bridge over a brook: its centre, the way it is crossed (unit vector) and its width.</summary>
public sealed record Bridge(string Name, Vector2 At, Vector2 Along, float Width);

/// <summary>
/// A brook (world.json "streams"): a centre line and a width. Where the navmesh leaves a gap for
/// its water (in a village) it is crossed only where a bridge face spans it; elsewhere it is shallow
/// enough to wade. This record is what the client needs to draw the water, the bridges and the
/// valley around it.
/// </summary>
public sealed record Brook(string Name, IReadOnlyList<Vector2> Points, float Width, IReadOnlyList<Bridge> Bridges)
{
    /// <summary>Distance from <paramref name="p"/> to the centre line.</summary>
    public float DistanceTo(Vector2 p)
    {
        float best = float.PositiveInfinity;
        for (int i = 0; i + 1 < Points.Count; i++)
            best = MathF.Min(best, WallSet.DistanceToSegment(p, Points[i], Points[i + 1]));
        return best;
    }
}
