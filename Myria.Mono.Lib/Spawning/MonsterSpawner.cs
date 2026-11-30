using System.Numerics;
using Myria.Lib.Core.Entities.Maps;
using Myria.Lib.Core.Entities.Monsters;
using Myria.Mono.Lib.Navigation;

namespace Myria.Mono.Lib.Spawning;

/// <summary>A monster to place in the world: which template, where (navmesh XZ), on which face.</summary>
public readonly record struct MonsterSpawn(Monster Template, Vector2 Position, int FaceIndex);

/// <summary>
/// Decides which monsters appear on a navmesh face whose room has monsters, and where: spread over
/// the whole face, each kind within its own area of it (<see cref="SpawnAreas"/>), as many as the
/// face's size calls for. Returns plain spawn descriptions; the host turns them into live monsters
/// (the client adds a 3D model, the server doesn't).
/// </summary>
public static class MonsterSpawner
{
    private static readonly Random SharedRng = new();

    /// <summary>Square world units of face per monster (faces are about 9,000-22,000).</summary>
    public const float AreaPerMonster = 1400f;
    public const int MinPerFace = 6;
    public const int MaxPerFace = 16;

    /// <summary>How many monsters a face of this size gets.</summary>
    public static int CountFor(float faceArea) => Math.Clamp((int)MathF.Round(faceArea / AreaPerMonster), MinPerFace, MaxPerFace);

    /// <param name="rng">Randomness source. Defaults to a shared one; pass a seeded instance for
    /// reproducible spawns (tests, or a server that wants deterministic zones).</param>
    public static List<MonsterSpawn> Spawn(NavMesh navMesh, int faceIndex, Room room, Random? rng = null)
    {
        rng ??= SharedRng;
        var result = new List<MonsterSpawn>();
        if (room.Monsters.Count == 0) return result;

        var areas = SpawnAreas.For(navMesh, faceIndex, room);
        int count = CountFor(SpawnAreas.Area(navMesh, faceIndex));
        for (int i = 0; i < count; i++)
        {
            if (PickTemplate(room, rng) is not { } template) continue;
            result.Add(new MonsterSpawn(template, PointInArea(navMesh, faceIndex, areas, template.Id, rng), faceIndex));
        }
        return result;
    }

    /// <summary>Weighted-random pick from the room's encounter table; null if the room has no
    /// monster templates.</summary>
    private static Monster? PickTemplate(Room room, Random rng)
    {
        if (room.Monsters.Count == 0) return null;

        float total = room.EncounterableMonsters.Values.Sum();
        if (total <= 0f)
            return room.Monsters[rng.Next(room.Monsters.Count)];

        float roll = (float)rng.NextDouble() * total;
        float cum  = 0f;
        foreach (var (monsterId, weight) in room.EncounterableMonsters)
        {
            cum += weight;
            if (roll <= cum)
            {
                var template = room.Monsters.FirstOrDefault(m => m.Id == monsterId);
                if (template != null) return template;
            }
        }
        return room.Monsters[rng.Next(room.Monsters.Count)];
    }

    /// <summary>A random point of the face inside <paramref name="monsterId"/>'s area; its anchor if
    /// sampling keeps missing (a small area), and anywhere on the face if the kind has no area.</summary>
    private static Vector2 PointInArea(NavMesh mesh, int faceIndex, IReadOnlyList<SpawnArea> areas, int monsterId, Random rng)
    {
        bool hasArea = areas.Any(a => a.MonsterId == monsterId);
        for (int attempt = 0; attempt < 40; attempt++)
        {
            if (SpawnAreas.RandomPointInFace(mesh, faceIndex, rng) is not { } p) break;
            if (!hasArea || SpawnAreas.AreaOf(areas, p) == monsterId) return p;
        }
        return hasArea ? areas.First(a => a.MonsterId == monsterId).Anchor : SpawnAreas.Centroid(mesh, faceIndex);
    }
}
