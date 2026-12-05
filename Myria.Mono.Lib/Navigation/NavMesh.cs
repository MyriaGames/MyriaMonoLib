using System.Numerics;

namespace Myria.Mono.Lib.Navigation;

/// <summary>
/// The world navigation mesh.  Vertices are XZ positions (Y=0 plane).
/// A spatial grid accelerates point-in-face queries to O(1) average case.
/// </summary>
public class NavMesh
{
    public Vector2[] Vertices { get; }
    public NavFace[] Faces    { get; }
    /// <summary>Town walls (world.json "walls"): solid except at their gates.</summary>
    public WallSet   Walls    { get; }
    /// <summary>Brooks (world.json "streams"): no faces over their water, crossed at bridges.</summary>
    public IReadOnlyList<Brook> Brooks { get; }
    /// <summary>Lakes (world.json "lakes"): water with no faces.</summary>
    public IReadOnlyList<Lake> Lakes { get; }
    /// <summary>Valleys (world.json "valleys"): rooms the client shapes as one landscape.</summary>
    public IReadOnlyList<Valley> Valleys { get; }
    /// <summary>The landscape (world.json corner heights and "landscape"): the ground's heights, for
    /// the client. Null: none.</summary>
    public Landscape? Landscape { get; }

    private readonly Dictionary<(int, int), List<int>> _grid = new();
    private readonly float _cellSize;

    public NavMesh(Vector2[] vertices, NavFace[] faces, float cellSize = 60f, WallSet? walls = null, IReadOnlyList<Brook>? brooks = null,
                   IReadOnlyList<Lake>? lakes = null, IReadOnlyList<Valley>? valleys = null,
                   Landscape? landscape = null)
    {
        Vertices  = vertices;
        Faces     = faces;
        Walls     = walls ?? WallSet.None;
        Brooks    = brooks ?? [];
        Lakes     = lakes ?? [];
        Valleys   = valleys ?? [];
        Landscape = landscape;
        _cellSize = cellSize;
        BuildGrid();
    }

    // -----------------------------------------------------------------------
    // Public queries
    // -----------------------------------------------------------------------

    /// <summary>Returns the index of the face that contains <paramref name="xz"/>,
    /// or -1 if no face covers that position.</summary>
    /// <summary>The faces sharing an edge with <paramref name="face"/> (its neighbouring rooms), not
    /// itself. Kept loaded together with the player's own face.</summary>
    public IReadOnlyList<int> Neighbours(int face)
    {
        if (face < 0 || face >= Faces.Length) return [];
        _neighbours ??= BuildNeighbours();
        return _neighbours[face];
    }
    private int[][]? _neighbours;

    /// <summary>Faces that share an edge (two consecutive vertex indices), from the vertex lists alone,
    /// so it works for any mesh, loaded or built in code.</summary>
    private int[][] BuildNeighbours()
    {
        var byEdge = new Dictionary<(int, int), List<int>>();
        for (int fi = 0; fi < Faces.Length; fi++)
        {
            var v = Faces[fi].VertexIndices;
            for (int i = 0; i < v.Length; i++)
            {
                int a = v[i], b = v[(i + 1) % v.Length];
                var key = (Math.Min(a, b), Math.Max(a, b));
                if (!byEdge.TryGetValue(key, out var list)) byEdge[key] = list = new();
                list.Add(fi);
            }
        }
        var result = new HashSet<int>[Faces.Length];
        for (int i = 0; i < result.Length; i++) result[i] = new();
        foreach (var list in byEdge.Values)
            foreach (int a in list) foreach (int b in list) if (a != b) result[a].Add(b);
        return result.Select(r => r.Order().ToArray()).ToArray();
    }

    /// <summary><paramref name="face"/> and its <see cref="Neighbours"/>.</summary>
    public IEnumerable<int> WithNeighbours(int face) => face < 0 ? [] : Neighbours(face).Prepend(face);

    public int FindFaceIndex(Vector2 xz)
    {
        int cx = GridCell(xz.X), cz = GridCell(xz.Y);
        if (!_grid.TryGetValue((cx, cz), out var bucket)) return -1;
        foreach (int fi in bucket)
            if (PointInFace(xz, fi)) return fi;
        return -1;
    }

    public NavFace? FaceAt(Vector2 xz)
    {
        int fi = FindFaceIndex(xz);
        return fi >= 0 ? Faces[fi] : null;
    }

    // -----------------------------------------------------------------------
    // Private helpers
    // -----------------------------------------------------------------------

    private int GridCell(float v) => (int)MathF.Floor(v / _cellSize);

    private void BuildGrid()
    {
        for (int fi = 0; fi < Faces.Length; fi++)
        {
            var (minX, maxX, minZ, maxZ) = FaceBounds(fi);
            int x0 = GridCell(minX), x1 = GridCell(maxX);
            int z0 = GridCell(minZ), z1 = GridCell(maxZ);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    var key = (x, z);
                    if (!_grid.TryGetValue(key, out var list))
                        _grid[key] = list = new();
                    list.Add(fi);
                }
        }
    }

    private (float minX, float maxX, float minZ, float maxZ) FaceBounds(int fi)
    {
        float minX = float.MaxValue, maxX = float.MinValue;
        float minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (int vi in Faces[fi].VertexIndices)
        {
            var v = Vertices[vi];
            if (v.X < minX) minX = v.X;  if (v.X > maxX) maxX = v.X;
            if (v.Y < minZ) minZ = v.Y;  if (v.Y > maxZ) maxZ = v.Y;
        }
        return (minX, maxX, minZ, maxZ);
    }

    /// <summary>Ray-casting point-in-polygon (works for any simple polygon).</summary>
    private bool PointInFace(Vector2 p, int fi)
    {
        var idx = Faces[fi].VertexIndices;
        bool inside = false;
        for (int i = 0, j = idx.Length - 1; i < idx.Length; j = i++)
        {
            var vi = Vertices[idx[i]];
            var vj = Vertices[idx[j]];
            if (((vi.Y > p.Y) != (vj.Y > p.Y)) &&
                p.X < (vj.X - vi.X) * (p.Y - vi.Y) / (vj.Y - vi.Y) + vi.X)
                inside = !inside;
        }
        return inside;
    }
}
