using System.Numerics;
using Myria.Lib.Core.Entities.Maps;

namespace Myria.Mono.Lib.Navigation;

/// <summary>
/// The realm's "is this NPC here?" (P4). Clients stand NPCs at spots of their own (inside the
/// houses they build, which can sit just over a face border), so the realm can't check the
/// client's 2.5-unit interaction range. It checks the next best thing it knows: the player is
/// on, or within <see cref="Reach"/> of, a navmesh face of a room the NPC lives in (for a walled
/// town, any face inside its walls). Good enough to
/// stop shopping or turning quests in from across the world.
/// </summary>
public sealed class NpcReach
{
    /// <summary>How far outside the NPC's room a player may stand (covers houses over the border).</summary>
    public const float Reach = 15f;

    private readonly NavMesh _mesh;
    private readonly Dictionary<string, List<int>> _facesByNpc = new(StringComparer.OrdinalIgnoreCase);

    public NpcReach(NavMesh mesh, Func<int, Room?> roomById)
    {
        _mesh = mesh;
        for (int f = 0; f < mesh.Faces.Length; f++)
        {
            if (mesh.Faces[f].RoomId is not int roomId || roomById(roomId) is not { } room) continue;
            // A walled town is the NPC's whole room: its NPCs stand along the town's paths, on faces
            // of their own (Royas: on both sides of the brook), not only on the room's face.
            var town = mesh.Walls.Walls.FirstOrDefault(w => w.Encloses(Centre(mesh, f)));
            int[] reach = town is null ? [f]
                : Enumerable.Range(0, mesh.Faces.Length).Where(g => town.Encloses(Centre(mesh, g))).ToArray();
            foreach (var npc in room.NpcRefs)
            {
                if (!_facesByNpc.TryGetValue(npc.Id, out var faces)) _facesByNpc[npc.Id] = faces = new();
                foreach (int g in reach) if (!faces.Contains(g)) faces.Add(g);
            }
        }
    }

    private static Vector2 Centre(NavMesh mesh, int face)
    {
        var idx = mesh.Faces[face].VertexIndices;
        var c = Vector2.Zero;
        foreach (int v in idx) c += mesh.Vertices[v];
        return c / idx.Length;
    }

    public bool IsNear(string npcId, Vector2 position)
    {
        if (!_facesByNpc.TryGetValue(npcId, out var faces)) return false;
        int here = _mesh.FindFaceIndex(position);
        foreach (int f in faces)
            if (f == here || DistanceToFace(f, position) <= Reach) return true;
        return false;
    }

    private float DistanceToFace(int face, Vector2 p)
    {
        var idx = _mesh.Faces[face].VertexIndices;
        float best = float.MaxValue;
        for (int i = 0; i < idx.Length; i++)
        {
            var a = _mesh.Vertices[idx[i]];
            var b = _mesh.Vertices[idx[(i + 1) % idx.Length]];
            var ab = b - a;
            float t = ab.LengthSquared() > 0f ? Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0f, 1f) : 0f;
            best = MathF.Min(best, Vector2.Distance(p, a + ab * t));
        }
        return best;
    }
}
