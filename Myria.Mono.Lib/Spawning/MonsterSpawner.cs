using System.Numerics;
using Myria.Lib.Core.Entities.Maps;
using Myria.Lib.Core.Entities.Monsters;
using Myria.Mono.Lib.Navigation;

namespace Myria.Mono.Lib.Spawning;

/// <summary>A monster to place in the world: which template, where (navmesh XZ), on which face.</summary>
public readonly record struct MonsterSpawn(Monster Template, Vector2 Position, int FaceIndex);

/// <summary>
/// Decides which monsters appear on a navmesh face whose room has monsters, and where: in groups of
/// one kind (<see cref="MinGroupSize"/>-<see cref="MaxGroupSize"/> close together), the groups
/// spread over the face with open ground between them (<see cref="GroupSpacing"/>, more than twice
/// a monster's aggro radius, so pulling one group doesn't pull the next), each kind's groups within
/// its own area (<see cref="SpawnAreas"/>), as many groups as the face's size fits. Returns plain
/// spawn descriptions; the host turns them into live monsters (the client adds a 3D model, the
/// server doesn't).
/// </summary>
public static class MonsterSpawner
{
    private static readonly Random SharedRng = new();

    /// <summary>Square world units of face per group (faces are about 9,000-22,000).</summary>
    public const float AreaPerGroup = 1100f;
    public const int MinGroups = 5;
    public const int MaxGroups = 14;
    public const int MinGroupSize = 3;
    public const int MaxGroupSize = 5;

    /// <summary>How far a group's members stand from its centre at most.</summary>
    public const float GroupRadius = 3.5f;
    /// <summary>Least distance between two members of a group.</summary>
    public const float MemberSpacing = 1.4f;
    /// <summary>Least distance between two group centres: a player at aggro range of one group's
    /// edge stays out of the next one's (2 x <see cref="Monsters.SimMonster.AggroRadius"/> + 2 x the group radius, rounded up).</summary>
    public const float GroupSpacing = 28f;
    /// <summary>How far inside its face a group's centre stays, so groups of neighbouring rooms keep
    /// apart too (members stay <see cref="SpawnAreas.EdgeMargin"/> or more inside).</summary>
    public const float GroupEdgeMargin = 10f;


    /// <summary>How many groups a face of this size gets (fewer if they don't fit apart).</summary>
    public static int GroupsFor(float faceArea) => Math.Clamp((int)MathF.Round(faceArea / AreaPerGroup), MinGroups, MaxGroups);

    /// <param name="rng">Randomness source. Defaults to a shared one; pass a seeded instance for
    /// reproducible spawns (tests, or a server that wants deterministic zones).</param>
    public static List<MonsterSpawn> Spawn(NavMesh navMesh, int faceIndex, Room room, Random? rng = null)
    {
        rng ??= SharedRng;
        var result = new List<MonsterSpawn>();
        if (room.Monsters.Count == 0) return result;

        var areas = SpawnAreas.For(navMesh, faceIndex, room);
        var centres = new List<Vector2>();
        int groups = GroupsFor(SpawnAreas.Area(navMesh, faceIndex));
        // A kind whose area is full gives way to another pick, a few times over.
        for (int tries = 0; centres.Count < groups && tries < groups * 3; tries++)
        {
            if (PickTemplate(room, rng) is not { } template) continue;
            if (GroupCentre(navMesh, faceIndex, areas, template.Id, centres, rng) is not { } centre) continue;
            centres.Add(centre);
            int size = rng.Next(MinGroupSize, MaxGroupSize + 1);
            foreach (var p in Members(navMesh, faceIndex, centre, size, rng))
                result.Add(new MonsterSpawn(template, p, faceIndex));
        }

        // Sampling kept missing (a small or odd-shaped face): one group at its kind's anchor.
        if (result.Count == 0 && PickTemplate(room, rng) is { } only)
        {
            var at = areas.Where(a => a.MonsterId == only.Id).Select(a => (Vector2?)a.Anchor).FirstOrDefault()
                     ?? SpawnAreas.Centroid(navMesh, faceIndex);
            foreach (var p in Members(navMesh, faceIndex, at, MinGroupSize, rng))
                result.Add(new MonsterSpawn(only, p, faceIndex));
        }
        return result;
    }

    /// <summary>A free spot for a group of <paramref name="monsterId"/>: in its kind's area, deep
    /// enough in the face, <see cref="GroupSpacing"/> from every group so far. Null if none fits.</summary>
    private static Vector2? GroupCentre(NavMesh mesh, int faceIndex, IReadOnlyList<SpawnArea> areas, int monsterId,
                                        List<Vector2> taken, Random rng)
    {
        bool hasArea = areas.Any(a => a.MonsterId == monsterId);
        for (int attempt = 0; attempt < 80; attempt++)
        {
            if (SpawnAreas.RandomPointInFace(mesh, faceIndex, rng, GroupEdgeMargin) is not { } p) break;
            if (hasArea && SpawnAreas.AreaOf(areas, p) != monsterId) continue;
            if (taken.All(t => Vector2.Distance(t, p) >= GroupSpacing)) return p;
        }
        return null;
    }

    /// <summary>Up to <paramref name="size"/> spots around <paramref name="centre"/>, a little apart;
    /// the centre itself always.</summary>
    private static List<Vector2> Members(NavMesh mesh, int faceIndex, Vector2 centre, int size, Random rng)
    {
        var spots = new List<Vector2> { centre };
        for (int attempt = 0; attempt < 40 && spots.Count < size; attempt++)
        {
            float angle = (float)(rng.NextDouble() * Math.Tau);
            float dist  = 1.5f + (float)rng.NextDouble() * (GroupRadius - 1.5f);
            var p = centre + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * dist;
            if (SpawnAreas.IsStandable(mesh, faceIndex, p) && spots.All(o => Vector2.Distance(o, p) >= MemberSpacing))
                spots.Add(p);
        }
        return spots;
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
}
