using System.Numerics;
using Myria.Mono.Lib.Net;

namespace Myria.Mono.Lib.Navigation;

/// <summary>
/// The guild interiors (MP7 slice 3): a fixed pool of identical plots baked into the end of
/// world.json, far outside the overworld (terrain <see cref="Terrain"/>, no room id). Each plot has
/// <see cref="RoomsPerPlot"/> faces in <see cref="GuildRoomType"/> order: the guild hall (entrance),
/// the deposit (west), the treasury (east), the officers' hall (north) and the leader's office
/// (beyond the officers' hall). A guild that owns a house or base is given a plot; its door in the
/// world leads in, the hall's door leads out. Interiors aren't connected to the overworld, so the
/// only way in is that door (the realm teleports the player).
/// </summary>
public sealed class GuildPlots
{
    public const string Terrain = "interior";
    public const int RoomsPerPlot = 5;

    private readonly NavMesh _mesh;

    /// <summary>The first plot's guild hall face; plots follow one another.</summary>
    public int FirstFace { get; }
    public int Count { get; }

    private GuildPlots(NavMesh mesh, int first, int count)
    {
        _mesh = mesh;
        FirstFace = first;
        Count = count;
    }

    /// <summary>The plots of a navmesh (none if it has no interior faces).</summary>
    public static GuildPlots From(NavMesh mesh)
    {
        int first = Array.FindIndex(mesh.Faces, f => f.Terrain == Terrain);
        if (first < 0) return new GuildPlots(mesh, mesh.Faces.Length, 0);
        int count = (mesh.Faces.Length - first) / RoomsPerPlot;
        return new GuildPlots(mesh, first, count);
    }

    /// <summary>Whether a face is a guild interior (kept off maps, decorations and spawns).</summary>
    public static bool IsInterior(NavFace face) => face.Terrain == Terrain;

    public bool IsInterior(int face) => face >= FirstFace && face < FirstFace + Count * RoomsPerPlot;

    /// <summary>The plot and room a face belongs to, or null outside the interiors.</summary>
    public (int Plot, GuildRoomType Room)? RoomAt(int face)
        => IsInterior(face) ? ((face - FirstFace) / RoomsPerPlot, (GuildRoomType)((face - FirstFace) % RoomsPerPlot)) : null;

    public int FaceOf(int plot, GuildRoomType room) => FirstFace + plot * RoomsPerPlot + (int)room;

    /// <summary>Where someone coming in stands: inside the hall, out of the exit door's reach.</summary>
    public Vector2 EntrySpot(int plot)
    {
        var (a, b, _, d) = HallCorners(plot);
        return (a + b) / 2f + Vector2.Normalize(d - a) * 7f;
    }

    /// <summary>The hall's way out: the middle of its south wall, just inside.</summary>
    public Vector2 ExitDoor(int plot)
    {
        var (a, b, _, d) = HallCorners(plot);
        return (a + b) / 2f + Vector2.Normalize(d - a) * 0.5f;
    }

    private (Vector2 A, Vector2 B, Vector2 C, Vector2 D) HallCorners(int plot)
    {
        var v = _mesh.Faces[FaceOf(plot, GuildRoomType.GatheringPlace)].VertexIndices;
        return (_mesh.Vertices[v[0]], _mesh.Vertices[v[1]], _mesh.Vertices[v[2]], _mesh.Vertices[v[3]]);
    }
}
