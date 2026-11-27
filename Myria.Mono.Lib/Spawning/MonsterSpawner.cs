using System.Numerics;
using Myria.Lib.Core.Entities.Maps;
using Myria.Lib.Core.Entities.Monsters;
using Myria.Mono.Lib.Navigation;

namespace Myria.Mono.Lib.Spawning;

/// <summary>A monster to place in the world: which template, where (navmesh XZ), on which face.</summary>
public readonly record struct MonsterSpawn(Monster Template, Vector2 Position, int FaceIndex);

/// <summary>
/// Decides which monsters appear on a navmesh face whose room has monsters, and where. Each of
/// the face's spawn clearings (<see cref="SpawnZoneLayout"/>) gets its own batch, so a room feels
/// populated rather than sharing one small room-wide headcount. Returns plain spawn descriptions;
/// the host turns them into live monsters (the client adds a 3D model, the server doesn't).
/// </summary>
public static class MonsterSpawner
{
    private static readonly Random SharedRng = new();

    // How many monsters to spawn per clearing (inclusive).
    public const int MinPerZone = 3;
    public const int MaxPerZone = 5;

    /// <param name="rng">Randomness source. Defaults to a shared one; pass a seeded instance for
    /// reproducible spawns (tests, or a server that wants deterministic zones).</param>
    public static List<MonsterSpawn> Spawn(NavMesh navMesh, int faceIndex, Room room,
        IReadOnlyList<SpawnZone> zones, Random? rng = null)
    {
        rng ??= SharedRng;
        var result = new List<MonsterSpawn>();
        if (room.Monsters.Count == 0) return result;

        // No clearing data for this face (e.g. a tiny/oddly-shaped room): fall back to one
        // room-wide batch sampled across the whole face instead of spawning nothing.
        if (zones.Count == 0)
        {
            int count = rng.Next(MinPerZone, MaxPerZone + 1);
            for (int i = 0; i < count; i++)
                SpawnOne(room, faceIndex, result, rng, () => RandomPointInFace(navMesh, faceIndex, rng));
            return result;
        }

        foreach (var zone in zones)
        {
            int count = rng.Next(MinPerZone, MaxPerZone + 1);
            for (int i = 0; i < count; i++)
                SpawnOne(room, faceIndex, result, rng, () => RandomPointInZone(navMesh, faceIndex, zone, rng));
        }
        return result;
    }

    private static void SpawnOne(Room room, int faceIndex, List<MonsterSpawn> result, Random rng,
        Func<Vector2> pickPosition)
    {
        var template = PickTemplate(room, rng);
        if (template == null) return;
        result.Add(new MonsterSpawn(template, pickPosition(), faceIndex));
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

    /// <summary>A random point inside the clearing (rejection sampling in its circle), falling back
    /// to the centre after 20 misses (e.g. a clearing clipping a concave edge of the face).</summary>
    private static Vector2 RandomPointInZone(NavMesh navMesh, int faceIndex, SpawnZone zone, Random rng)
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            float ang = (float)(rng.NextDouble() * MathF.Tau);
            float r   = zone.Radius * MathF.Sqrt((float)rng.NextDouble());
            var   p   = zone.Center + new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * r;
            if (navMesh.FindFaceIndex(p) == faceIndex) return p;
        }
        return zone.Center;
    }

    /// <summary>A random point inside the face (rejection sampling in its bounding box), falling
    /// back to the vertex centroid after 20 misses.</summary>
    private static Vector2 RandomPointInFace(NavMesh navMesh, int faceIndex, Random rng)
    {
        var face = navMesh.Faces[faceIndex];

        float minX = float.MaxValue, maxX = float.MinValue;
        float minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (int vi in face.VertexIndices)
        {
            var v = navMesh.Vertices[vi];
            if (v.X < minX) minX = v.X;  if (v.X > maxX) maxX = v.X;
            if (v.Y < minZ) minZ = v.Y;  if (v.Y > maxZ) maxZ = v.Y;
        }

        for (int attempt = 0; attempt < 20; attempt++)
        {
            float x = minX + (float)rng.NextDouble() * (maxX - minX);
            float z = minZ + (float)rng.NextDouble() * (maxZ - minZ);
            var   p = new Vector2(x, z);
            if (navMesh.FindFaceIndex(p) == faceIndex) return p;
        }

        float cx = face.VertexIndices.Average(vi => navMesh.Vertices[vi].X);
        float cz = face.VertexIndices.Average(vi => navMesh.Vertices[vi].Y);
        return new Vector2(cx, cz);
    }
}
