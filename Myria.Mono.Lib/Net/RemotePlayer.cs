using System.Numerics;

namespace Myria.Mono.Lib.Net;

/// <summary>
/// Another player as the online client shows it (P3), mirrored from <see cref="OtherPlayerState"/>.
/// <see cref="Position"/> is smoothed toward the latest snapshot by <see cref="WorldReplica"/>.
/// </summary>
public sealed class RemotePlayer
{
    public int    Id    { get; }
    public string Name  { get; private set; } = "";
    public string Class { get; private set; } = "";
    public int    Level { get; private set; }
    /// <summary>Their guild's tag (MP7), or null.</summary>
    public string? GuildTag { get; private set; }

    public Vector2 Position { get; internal set; }
    public float   Yaw      { get; private set; }
    public int     Face     { get; private set; }
    public int     Hp       { get; private set; }
    public int     MaxHp    { get; private set; }
    public bool    IsDead   { get; private set; }
    public int?    TargetId { get; private set; }
    /// <summary>Swinging at a living target right now.</summary>
    public bool    Attacking { get; private set; }

    /// <summary>Where the realm last had them; <see cref="Position"/> closes the gap.</summary>
    internal Vector2 RealmPosition { get; private set; }

    internal RemotePlayer(OtherPlayerState s)
    {
        Id = s.Id;
        Position = new Vector2(s.X, s.Z);
        Apply(s);
    }

    internal void Apply(OtherPlayerState s)
    {
        Name      = s.Name;
        Class     = s.Class;
        Level     = s.Level;
        GuildTag  = s.GuildTag;
        Yaw       = s.Yaw;
        Face      = s.Face;
        Hp        = s.Hp;
        MaxHp     = s.MaxHp;
        IsDead    = s.Dead;
        TargetId  = s.TargetId;
        Attacking = s.Attacking;
        RealmPosition = new Vector2(s.X, s.Z);
    }
}
