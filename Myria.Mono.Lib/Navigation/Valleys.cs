using System.Numerics;

namespace Myria.Mono.Lib.Navigation;

/// <summary>A lake (world.json "lakes"): water with no faces, its outline and its surface height.</summary>
public sealed record Lake(string Name, IReadOnlyList<Vector2> Ring, float Level)
{
    /// <summary>Whether <paramref name="p"/> is on the water.</summary>
    public bool Contains(Vector2 p) => Wall.InRing(Ring, p);
}

/// <summary>A named trail drawn through a valley (centre line).</summary>
public sealed record Trail(string Name, IReadOnlyList<Vector2> Points)
{
    public float DistanceTo(Vector2 p)
    {
        float best = float.PositiveInfinity;
        for (int i = 0; i + 1 < Points.Count; i++)
            best = MathF.Min(best, WallSet.DistanceToSegment(p, Points[i], Points[i + 1]));
        return best;
    }
}

/// <summary>
/// A valley (world.json "valleys"): the rooms (and named areas of no room) whose ground the client
/// shapes as one landscape, with mountains round it, and the trails through it. Visual: the realm
/// only walks the faces.
/// </summary>
public sealed record Valley(string Name, IReadOnlySet<int> Rooms, IReadOnlySet<string> Areas, IReadOnlyList<Trail> Trails)
{
    /// <summary>Whether <paramref name="face"/> is part of this valley.</summary>
    public bool Contains(NavFace face) => face.RoomId is int id ? Rooms.Contains(id) : Areas.Contains(face.RoomName.Trim());
}

/// <summary>The ground's heights (visual only; the navmesh is flat): <paramref name="Heights"/> per
/// vertex (NaN where the client shapes the ground itself, a valley's), and the
/// <paramref name="Peaks"/> (x, z, height) the mountains between the faces rise toward.</summary>
public sealed record Landscape(IReadOnlyList<float> Heights, IReadOnlyList<Vector3> Peaks);
