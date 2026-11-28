using System.Numerics;

namespace Myria.Mono.Lib.Navigation;

/// <summary>A waypoint shrine: fast travel between discovered ones, and where a dead player
/// respawns (the nearest discovered one).</summary>
public sealed record Waypoint(string Name, int RoomId, Vector2 Position);

/// <summary>
/// The world's waypoints and their rules, shared by the client (drawing, offline play) and the
/// Mono realm (which owns discovery, travel and respawn online, so they can be trusted). One shrine
/// per city, at the centre of the city's navmesh face.
/// </summary>
public static class Waypoints
{
    /// <summary>How close a player must stand to use a shrine.</summary>
    public const float InteractRange = 5f;

    private static readonly (int RoomId, string Name)[] Definitions =
    [
        ( 1, "Royas"),
        ( 9, "Hydea"),
        (27, "Gerlyas"),
        (61, "Xarra"),
    ];

    /// <summary>The waypoints on <paramref name="mesh"/>: for each city, the centre of its first face.</summary>
    public static IReadOnlyList<Waypoint> Build(NavMesh mesh)
    {
        var list = new List<Waypoint>();
        foreach (var (roomId, name) in Definitions)
        {
            for (int fi = 0; fi < mesh.Faces.Length; fi++)
            {
                var face = mesh.Faces[fi];
                if (face.RoomId != roomId) continue;
                var c = Vector2.Zero;
                foreach (int vi in face.VertexIndices) c += mesh.Vertices[vi];
                list.Add(new Waypoint(name, roomId, c / face.VertexIndices.Length));
                break;
            }
        }
        return list;
    }

    /// <summary>The waypoint in <paramref name="roomId"/>, if that room has one.</summary>
    public static Waypoint? InRoom(IEnumerable<Waypoint> waypoints, int? roomId)
        => roomId is int id ? waypoints.FirstOrDefault(w => w.RoomId == id) : null;

    /// <summary>The shrine within <see cref="InteractRange"/> of <paramref name="position"/>, if any.</summary>
    public static Waypoint? Near(IEnumerable<Waypoint> waypoints, Vector2 position)
        => waypoints.FirstOrDefault(w => Vector2.Distance(w.Position, position) <= InteractRange);

    /// <summary>Where travelling to <paramref name="waypoint"/> puts a player: next to the pillar
    /// (which isn't walkable), the first offset that lands on the navmesh. Null if none does.</summary>
    public static Vector2? TravelSpot(NavMesh mesh, Waypoint waypoint)
    {
        foreach (var o in SpawnLocator.WaypointOffsets)
        {
            var p = waypoint.Position + o;
            if (mesh.FindFaceIndex(p) >= 0) return p;
        }
        return null;
    }
}
