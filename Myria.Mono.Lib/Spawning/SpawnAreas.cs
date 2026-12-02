using System.Numerics;
using Myria.Lib.Core.Entities.Maps;
using Myria.Mono.Lib.Navigation;

namespace Myria.Mono.Lib.Spawning;

/// <summary>Where one kind of monster lives on a face: the part of the face closer to
/// <see cref="Anchor"/> than to any other kind's anchor.</summary>
public readonly record struct SpawnArea(int MonsterId, Vector2 Anchor);

/// <summary>
/// Splits a monster face into one large area per kind of monster in its room: each kind gets an
/// anchor point, spread as far apart as the face allows, and owns the part of the face nearest to
/// it, so together the areas cover the whole face. Nothing marks them on the ground. Deterministic
/// (seeded by the face index, kinds in id order), so the client and the realm get the same areas.
/// </summary>
public static class SpawnAreas
{
    /// <summary>The areas of a face, one per monster kind of <paramref name="room"/> (empty without
    /// monsters).</summary>
    public static IReadOnlyList<SpawnArea> For(NavMesh mesh, int faceIndex, Room room)
    {
        var kinds = room.Monsters.Select(m => m.Id).Distinct().Order().ToList();
        if (kinds.Count == 0 || faceIndex < 0 || faceIndex >= mesh.Faces.Length) return [];

        var rng = new Random(faceIndex * 92821 + 5);
        var candidates = new List<Vector2>();
        for (int i = 0; i < 400 && candidates.Count < 160; i++)
            if (RandomPointInFace(mesh, faceIndex, rng) is { } p) candidates.Add(p);
        if (candidates.Count == 0) candidates.Add(Centroid(mesh, faceIndex));

        // Farthest-point sampling: a random first anchor, then always the candidate farthest from
        // every anchor so far, so the areas come out large and even.
        var anchors = new List<Vector2> { candidates[rng.Next(candidates.Count)] };
        while (anchors.Count < kinds.Count)
            anchors.Add(candidates.MaxBy(c => anchors.Min(a => Vector2.DistanceSquared(a, c))));
        return kinds.Select((id, i) => new SpawnArea(id, anchors[i])).ToList();
    }

    /// <summary>The kind whose area <paramref name="p"/> lies in.</summary>
    public static int AreaOf(IReadOnlyList<SpawnArea> areas, Vector2 p)
        => areas.MinBy(a => Vector2.DistanceSquared(a.Anchor, p)).MonsterId;

    /// <summary>How far inside its face a monster spawns at least, so it never stands on the border
    /// with the next room (where it couldn't be fought from its own side).</summary>
    public const float EdgeMargin = 3f;

    /// <summary>A random point of the face at least <see cref="EdgeMargin"/> from its edges (rejection
    /// sampling in its bounding box), or null after a run of misses.</summary>
    internal static Vector2? RandomPointInFace(NavMesh mesh, int faceIndex, Random rng, float margin = EdgeMargin)
    {
        var (minX, maxX, minZ, maxZ) = Bounds(mesh, faceIndex);
        for (int attempt = 0; attempt < 30; attempt++)
        {
            var p = new Vector2(minX + (float)rng.NextDouble() * (maxX - minX),
                                minZ + (float)rng.NextDouble() * (maxZ - minZ));
            if (IsStandable(mesh, faceIndex, p, margin)) return p;
        }
        return null;
    }

    /// <summary>Whether a monster can stand at <paramref name="p"/>: on the face, not in a wall, at
    /// least <paramref name="margin"/> from the face's edges.</summary>
    internal static bool IsStandable(NavMesh mesh, int faceIndex, Vector2 p, float margin = EdgeMargin)
        => mesh.FindFaceIndex(p) == faceIndex && !mesh.Walls.IsInside(p) && DistanceToEdge(mesh, faceIndex, p) >= margin;

    private static float DistanceToEdge(NavMesh mesh, int faceIndex, Vector2 p)
    {
        var vi = mesh.Faces[faceIndex].VertexIndices;
        float best = float.PositiveInfinity;
        for (int i = 0; i < vi.Length; i++)
            best = MathF.Min(best, WallSet.DistanceToSegment(p, mesh.Vertices[vi[i]], mesh.Vertices[vi[(i + 1) % vi.Length]]));
        return best;
    }

    internal static Vector2 Centroid(NavMesh mesh, int faceIndex)
    {
        var vi = mesh.Faces[faceIndex].VertexIndices;
        return vi.Aggregate(Vector2.Zero, (s, v) => s + mesh.Vertices[v]) / vi.Length;
    }

    /// <summary>The face's area in square world units (shoelace formula).</summary>
    public static float Area(NavMesh mesh, int faceIndex)
    {
        var vi = mesh.Faces[faceIndex].VertexIndices;
        float a = 0f;
        for (int i = 0; i < vi.Length; i++)
        {
            var p = mesh.Vertices[vi[i]];
            var q = mesh.Vertices[vi[(i + 1) % vi.Length]];
            a += p.X * q.Y - q.X * p.Y;
        }
        return MathF.Abs(a) / 2f;
    }

    private static (float, float, float, float) Bounds(NavMesh mesh, int faceIndex)
    {
        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (int v in mesh.Faces[faceIndex].VertexIndices)
        {
            var p = mesh.Vertices[v];
            minX = MathF.Min(minX, p.X); maxX = MathF.Max(maxX, p.X);
            minZ = MathF.Min(minZ, p.Y); maxZ = MathF.Max(maxZ, p.Y);
        }
        return (minX, maxX, minZ, maxZ);
    }
}
