using System.Numerics;
using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Entities.Maps;
using Myria.Mono.Lib.Navigation;

namespace Myria.Mono.Lib.Simulation;

/// <summary>Result of one movement step.</summary>
/// <param name="Moved">False if the step was refused (off the navmesh, or into a room the
/// character may not enter: then <see cref="Denied"/>).</param>
public readonly record struct MoveStep(bool Moved, Vector2 Position, int Face, float Yaw, Room? Denied);

/// <summary>
/// The player movement rule: speed, staying on the navmesh, not through town walls (gates only),
/// and room access when crossing onto another face. <see cref="WorldSim"/> moves players with it, and the online client predicts its
/// own player with the very same step, so prediction and the realm agree.
/// </summary>
public static class Movement
{
    /// <param name="canEnterFace">A face-level gate besides the rooms' rules (guild interiors' locked
    /// rooms); null: every face is open.</param>
    public static MoveStep Step(NavMesh mesh, Func<int, Room?> roomById, Func<Character, Room, bool> canEnter,
                                Character character, Vector2 position, int face, Vector2 direction, float dt,
                                Func<int, bool>? canEnterFace = null)
    {
        var candidate = position + direction * SimPlayer.MoveSpeed * dt;
        int next = mesh.FindFaceIndex(candidate);
        if (next < 0) return new MoveStep(false, position, face, 0f, null);
        if (mesh.Walls.Blocks(position, candidate)) return new MoveStep(false, position, face, 0f, null);   // gates only

        if (next != face)
        {
            if (canEnterFace != null && !canEnterFace(next)) return new MoveStep(false, position, face, 0f, null);
            var room = mesh.Faces[next].RoomId is int roomId ? roomById(roomId) : null;
            if (room != null && !canEnter(character, room))
                return new MoveStep(false, position, face, 0f, room);
        }
        return new MoveStep(true, candidate, next, MathF.Atan2(direction.X, direction.Y), null);
    }
}
