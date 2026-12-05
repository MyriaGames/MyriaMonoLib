using System.Text.Json;
using System.Numerics;

namespace Myria.Mono.Lib.Navigation;

public static class NavMeshLoader
{
    // JSON DTOs
    private sealed record MeshDto(float[][] Vertices, FaceDto[] Faces, WallDto[]? Walls, StreamDto[]? Streams,
                                  LakeDto[]? Lakes, ValleyDto[]? Valleys, LandscapeDto? Landscape);
    private sealed record LandscapeDto(float[][]? Peaks);
    private sealed record LakeDto(string? Name, float[][] Ring, float Level);
    private sealed record ValleyDto(string? Name, int[]? Rooms, string[]? Areas, TrailDto[]? Paths);
    private sealed record TrailDto(string? Name, float[][] Points);
    private sealed record StreamDto(string? Name, float[][] Points, float Width, BridgeDto[]? Bridges);
    private sealed record BridgeDto(string? Name, float[] At, float[] Along, float Width);
    private sealed record WallDto(string? Name, float[][] Ring, GateDto[]? Gates, float? Thickness, float? TowerSize, bool? Open, string? Kind);
    private sealed record GateDto(string? Name, int Edge, float? At, float Width, bool? Closed);
    private sealed record FaceDto(int[] V, int? RoomId, string? RoomName, string? Terrain, float? Level,
                                  NpcPlacementDto[]? Npcs, GatherNodeDto[]? GatherNodes);
    private sealed record NpcPlacementDto(string Id, float X, float Z);
    private sealed record GatherNodeDto(string Type, string Label, float X, float Z);

    private static readonly JsonSerializerOptions _opts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static string NormalizeGatheringType(string type) =>
        Myria.Lib.Core.Systems.Enums.GatheringType.AllBuiltIn
            .FirstOrDefault(t => t.Equals(type, StringComparison.OrdinalIgnoreCase)) ?? type;

    public static NavMesh Load(string path)
    {
        var dto = JsonSerializer.Deserialize<MeshDto>(File.ReadAllText(path), _opts)
            ?? throw new InvalidDataException($"Failed to parse navmesh: {path}");

        var vertices = dto.Vertices
            .Select(v => new Vector2(v[0], v[1]))
            .ToArray();
        // An optional third number: the corner's ground height (the client's landscape).
        var heights = dto.Vertices.Select(v => v.Length > 2 ? v[2] : float.NaN).ToArray();

        var faces = dto.Faces.Select(f => new NavFace
        {
            VertexIndices = f.V,
            RoomId        = f.RoomId,
            RoomName      = f.RoomName ?? "",
            Terrain       = f.Terrain  ?? "grass",
            Level         = f.Level,
            NpcPlacements = f.Npcs?.Select(n => new NpcPlacement(n.Id, n.X, n.Z)).ToArray()
                            ?? [],
            GatherNodes   = f.GatherNodes?.Select(g => new GatherNodePlacement(
                                NormalizeGatheringType(g.Type), g.Label, g.X, g.Z)).ToArray()
                            ?? [],
        }).ToArray();

        ComputePortals(faces);

        var walls = new WallSet((dto.Walls ?? []).Select(w => new Wall(w.Name ?? "",
            w.Ring.Select(c => new Vector2(c[0], c[1])).ToArray(), !(w.Open ?? false),
            (w.Gates ?? []).Select(g => (g.Edge, g.At ?? 0.5f, g.Width, g.Name ?? "", g.Closed ?? false)),
            w.Thickness ?? 1.6f, w.TowerSize ?? 4.2f, kind: w.Kind ?? Wall.TownKind)).ToArray());

        var brooks = (dto.Streams ?? []).Select(s => new Brook(s.Name ?? "",
            s.Points.Select(p => new Vector2(p[0], p[1])).ToArray(), s.Width,
            (s.Bridges ?? []).Select(b => new Bridge(b.Name ?? "", new Vector2(b.At[0], b.At[1]),
                Vector2.Normalize(new Vector2(b.Along[0], b.Along[1])), b.Width)).ToArray())).ToArray();

        var lakes = (dto.Lakes ?? []).Select(l => new Lake(l.Name ?? "",
            l.Ring.Select(p => new Vector2(p[0], p[1])).ToArray(), l.Level)).ToArray();

        var valleys = (dto.Valleys ?? []).Select(v => new Valley(v.Name ?? "",
            (v.Rooms ?? []).ToHashSet(), (v.Areas ?? []).ToHashSet(StringComparer.Ordinal),
            (v.Paths ?? []).Select(t => new Trail(t.Name ?? "", t.Points.Select(p => new Vector2(p[0], p[1])).ToArray())).ToArray())).ToArray();

        var landscape = dto.Landscape is { } l
            ? new Landscape(heights, (l.Peaks ?? []).Select(p => new Vector3(p[0], p[1], p[2])).ToArray())
            : null;

        return new NavMesh(vertices, faces, walls: walls, brooks: brooks, lakes: lakes, valleys: valleys, landscape: landscape);
    }

    // -----------------------------------------------------------------------

    /// <summary>
    /// For every pair of faces that share an edge (two adjacent vertex indices),
    /// register a bidirectional portal entry.
    /// </summary>
    private static void ComputePortals(NavFace[] faces)
    {
        for (int i = 0; i < faces.Length; i++)
        {
            for (int j = i + 1; j < faces.Length; j++)
            {
                if (TrySharedEdge(faces[i].VertexIndices, faces[j].VertexIndices,
                                  out int va, out int vb))
                {
                    faces[i].Portals.Add((j, va, vb));
                    faces[j].Portals.Add((i, va, vb));
                }
            }
        }
    }

    private static bool TrySharedEdge(int[] a, int[] b, out int va, out int vb)
    {
        var setB = new HashSet<int>(b);
        va = vb = -1;
        for (int i = 0; i < a.Length; i++)
        {
            int v0 = a[i], v1 = a[(i + 1) % a.Length];
            if (setB.Contains(v0) && setB.Contains(v1))
            {
                va = v0; vb = v1;
                return true;
            }
        }
        return false;
    }
}
