using System.Numerics;
using Myria.Mono.Lib.Navigation;

namespace Myria.Mono.Lib.Spawning;

/// <summary>A monster-spawn clearing on the navmesh (XZ centre and radius).</summary>
public readonly record struct SpawnZone(Vector2 Center, float Radius);

/// <summary>
/// The 1-2 monster-spawn clearings of every monster-bearing navmesh face. Deterministic per face
/// (seeded by face index, no hand-placed data), so the client and the server compute exactly the
/// same clearings from the same navmesh. That matters with option A: the server spawns monsters
/// in them, while the client draws them as ground decals.
/// </summary>
public sealed class SpawnZoneLayout
{
    public const float MinRadius = 4.0f;
    public const float MaxRadius = 6.5f;

    private readonly Dictionary<int, List<SpawnZone>> _byFace;

    private SpawnZoneLayout(Dictionary<int, List<SpawnZone>> byFace) => _byFace = byFace;

    /// <param name="roomHasMonsters">Whether the room with this id spawns monsters; faces without a
    /// room, or whose room doesn't, get no clearings.</param>
    public static SpawnZoneLayout Build(NavMesh mesh, Func<int, bool> roomHasMonsters)
    {
        var byFace = new Dictionary<int, List<SpawnZone>>();
        for (int fi = 0; fi < mesh.Faces.Length; fi++)
        {
            var roomId = mesh.Faces[fi].RoomId;
            if (!roomId.HasValue || !roomHasMonsters(roomId.Value)) continue;

            var zones = GenerateZones(mesh, fi);
            if (zones.Count > 0) byFace[fi] = zones;
        }
        return new SpawnZoneLayout(byFace);
    }

    /// <summary>Clearings of a face, or empty if it has none (the spawner then samples the whole face).</summary>
    public IReadOnlyList<SpawnZone> GetZones(int faceIndex) =>
        _byFace.TryGetValue(faceIndex, out var z) ? z : [];

    /// <summary>Every face with clearings, for drawing them.</summary>
    public IEnumerable<(int FaceIndex, IReadOnlyList<SpawnZone> Zones)> All =>
        _byFace.Select(kv => (kv.Key, (IReadOnlyList<SpawnZone>)kv.Value));

    /// <summary>The clearings of one face; same result for the same mesh and face every time.</summary>
    public static List<SpawnZone> GenerateZones(NavMesh mesh, int fi)
    {
        var face = mesh.Faces[fi];
        var rng  = new Random(fi * 92821 + 5); // deterministic per face

        float minX = float.MaxValue, maxX = float.MinValue;
        float minZ = float.MaxValue, maxZ = float.MinValue;
        foreach (int vi in face.VertexIndices)
        {
            var v = mesh.Vertices[vi];
            if (v.X < minX) minX = v.X;  if (v.X > maxX) maxX = v.X;
            if (v.Y < minZ) minZ = v.Y;  if (v.Y > maxZ) maxZ = v.Y;
        }

        int target = 1 + rng.Next(2); // 1-2 clearings
        var zones  = new List<SpawnZone>();
        int tries  = 0;

        while (zones.Count < target && tries < target * 30)
        {
            tries++;
            float x = minX + (float)rng.NextDouble() * (maxX - minX);
            float z = minZ + (float)rng.NextDouble() * (maxZ - minZ);
            float radius = MinRadius + (float)rng.NextDouble() * (MaxRadius - MinRadius);
            var   center = new Vector2(x, z);

            if (mesh.FindFaceIndex(center) != fi) continue;
            if (zones.Any(existing =>
                    Vector2.DistanceSquared(existing.Center, center)
                    < MathF.Pow(existing.Radius + radius, 2) * 0.85f))
                continue;

            zones.Add(new SpawnZone(center, radius));
        }

        if (zones.Count == 0)
        {
            // Fallback for tiny/oddly-shaped faces where rejection sampling never landed inside the
            // polygon: the bounding-box centre with a conservative radius.
            var center = new Vector2((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f);
            float radius = MathF.Min(MaxRadius, MathF.Min(maxX - minX, maxZ - minZ) * 0.3f);
            if (radius > 1f) zones.Add(new SpawnZone(center, radius));
        }

        return zones;
    }
}
