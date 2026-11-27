using System.Numerics;

namespace Myria.Mono.Lib.Navigation;

/// <summary>
/// Decides where the player appears: on entering the world (restore the last saved spot) and
/// after death (nearest discovered waypoint). Pure navmesh logic, no graphics, so it's unit-testable.
/// Every candidate must land on the navmesh and in a room the character may enter; otherwise
/// the next fallback is tried, ending at the world origin, which is where new characters start.
/// </summary>
public static class SpawnLocator
{
    public static readonly Vector2 Origin = Vector2.Zero;

    /// <summary>
    /// Start position on world entry. In order: the exact saved position, any point inside a
    /// face of the character's saved <paramref name="roomId"/>, then <see cref="Origin"/>.
    /// </summary>
    /// <param name="canEnterRoom">Room access check (level/quest requirements), given a face's RoomId.</param>
    public static Vector2 ResolveStart(NavMesh mesh, Vector2? savedPosition, int? roomId, Func<int?, bool> canEnterRoom)
    {
        if (savedPosition is { } saved && IsUsable(mesh, saved, canEnterRoom))
            return saved;

        if (roomId is { } room)
        {
            for (int fi = 0; fi < mesh.Faces.Length; fi++)
            {
                if (mesh.Faces[fi].RoomId != room) continue;
                if (PointInFace(mesh, fi) is { } p && canEnterRoom(room))
                    return p;
            }
        }

        return Origin;
    }

    /// <summary>
    /// Respawn position after death: the discovered waypoint closest to where the player died
    /// (Lib's LastHealerRoomId has no Mono equivalent; waypoints are the world's safe spots),
    /// or <see cref="Origin"/> when none is known or usable.
    /// </summary>
    /// <param name="waypoints">Candidate waypoint positions (already filtered to discovered ones).</param>
    public static Vector2 ResolveRespawn(NavMesh mesh, Vector2 deathPosition, IEnumerable<Vector2> waypoints,
                                         Func<int?, bool> canEnterRoom)
    {
        foreach (var wp in waypoints.OrderBy(w => Vector2.DistanceSquared(w, deathPosition)))
        {
            // The pillar itself isn't walkable; stand next to it, as fast travel does.
            foreach (var o in WaypointOffsets)
            {
                var p = wp + o;
                if (IsUsable(mesh, p, canEnterRoom)) return p;
            }
        }
        return Origin;
    }

    /// <summary>Same ring of offsets as WorldScreen.TravelTo uses around a waypoint pillar.</summary>
    public static readonly Vector2[] WaypointOffsets =
        [new(0f, 2.2f), new(2.2f, 0f), new(-2.2f, 0f), new(0f, -2.2f), Vector2.Zero];

    private static bool IsUsable(NavMesh mesh, Vector2 p, Func<int?, bool> canEnterRoom)
    {
        if (!float.IsFinite(p.X) || !float.IsFinite(p.Y)) return false;
        int face = mesh.FindFaceIndex(p);
        return face >= 0 && canEnterRoom(mesh.Faces[face].RoomId);
    }

    /// <summary>A point inside face <paramref name="faceIndex"/>: its vertex centroid when that lies
    /// inside (always, for convex faces), else a point pulled from a vertex toward the centroid.</summary>
    public static Vector2? PointInFace(NavMesh mesh, int faceIndex)
    {
        var idx = mesh.Faces[faceIndex].VertexIndices;
        if (idx.Length == 0) return null;

        var centroid = Vector2.Zero;
        foreach (int vi in idx) centroid += mesh.Vertices[vi];
        centroid /= idx.Length;
        if (mesh.FindFaceIndex(centroid) == faceIndex) return centroid;

        foreach (int vi in idx)
        {
            var p = Vector2.Lerp(mesh.Vertices[vi], centroid, 0.1f);
            if (mesh.FindFaceIndex(p) == faceIndex) return p;
        }
        return null;
    }
}
