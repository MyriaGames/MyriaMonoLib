using System.Numerics;

namespace Myria.Mono.Lib.Simulation;

/// <summary>
/// Players bucketed by position on a square grid (NA4), so "who is within this distance" looks at
/// the few cells around a point instead of every player in the world: each snapshot asks it once
/// per player, so a plain scan grows with the square of the player count. The answer is exactly
/// the plain scan's (same distance test); only the candidates are fewer.
/// </summary>
public sealed class PlayerGrid(float cellSize)
{
    private readonly Dictionary<(int, int), List<SimPlayer>> _cells = new();
    public float CellSize { get; } = cellSize;

    private (int, int) CellOf(Vector2 p) => ((int)MathF.Floor(p.X / CellSize), (int)MathF.Floor(p.Y / CellSize));

    public void Rebuild(IEnumerable<SimPlayer> players)
    {
        foreach (var list in _cells.Values) list.Clear();
        foreach (var p in players)
        {
            var cell = CellOf(p.Position);
            if (!_cells.TryGetValue(cell, out var list)) _cells[cell] = list = new List<SimPlayer>();
            list.Add(p);
        }
    }

    /// <summary>The players within <paramref name="radius"/> of <paramref name="at"/> (inclusive).</summary>
    public IEnumerable<SimPlayer> Within(Vector2 at, float radius)
    {
        var (x0, z0) = CellOf(at - new Vector2(radius));
        var (x1, z1) = CellOf(at + new Vector2(radius));
        for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
                if (_cells.TryGetValue((x, z), out var list))
                    foreach (var p in list)
                        if (Vector2.Distance(p.Position, at) <= radius) yield return p;
    }
}
