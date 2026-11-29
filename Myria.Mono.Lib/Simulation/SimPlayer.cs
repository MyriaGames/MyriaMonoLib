using System.Numerics;
using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Entities.Skills;
using Myria.Mono.Lib.Monsters;

namespace Myria.Mono.Lib.Simulation;

/// <summary>
/// A player inside a <see cref="WorldSim"/>: the character plus everything about it that lives in
/// the real-time world (position, target, auto-attack, queued skill, cooldowns, death). Changed only
/// by the sim, through intents and ticks; frontends read it.
/// </summary>
public sealed class SimPlayer
{
    /// <summary>Movement speed in world units per second.</summary>
    public const float MoveSpeed = 8f;

    public int       Id        { get; }
    public Character Character { get; }

    public Vector2 Position { get; internal set; }
    /// <summary>Navmesh face the player stands on (-1 if off the mesh, e.g. before placement).</summary>
    public int     Face     { get; internal set; }
    public float   Yaw      { get; internal set; }

    public SimMonster? Target        { get; internal set; }
    public bool        AutoAttacking { get; internal set; }
    /// <summary>A skill waiting for the player to walk into range of the target.</summary>
    public Skill?      PendingSkill  { get; internal set; }
    public bool        AutoMoving    { get; internal set; }
    public bool        IsDead        { get; internal set; }
    /// <summary>The party the player is in (P4; the host decides membership), else null.</summary>
    public int?        PartyId       { get; internal set; }
    /// <summary>The party's loot master (a player id; the host decides), else null: everyone
    /// rolls their own loot.</summary>
    public int?        LootMasterId  { get; internal set; }
    /// <summary>Extra kill XP as a share of the monster's (the host sets it: a guild rookie's bonus).</summary>
    public double      XpBonus       { get; set; }

    /// <summary>Remaining cooldown per skill id, in seconds.</summary>
    public IReadOnlyDictionary<string, float> Cooldowns => CooldownsMutable;

    internal Dictionary<string, float> CooldownsMutable { get; } = new();
    internal Vector2 MoveDirection;
    internal float   AutoAttackTimer;
    internal float   ManaRegenTimer;
    internal float   EffectTickTimer;

    /// <summary>Room ids of the waypoint shrines this player has discovered.</summary>
    public IReadOnlyCollection<int> DiscoveredWaypoints => DiscoveredMutable;
    internal HashSet<int> DiscoveredMutable { get; } = new();

    /// <summary>Navmesh faces this player has walked on (the world map reveals their labels).</summary>
    public IReadOnlyCollection<int> VisitedFaces => VisitedMutable;
    internal HashSet<int> VisitedMutable { get; } = new();

    internal SimPlayer(int id, Character character, Vector2 position, int face)
    {
        Id        = id;
        Character = character;
        Position  = position;
        Face      = face;
    }

    internal void ClearCombat()
    {
        Target        = null;
        AutoAttacking = false;
        AutoMoving    = false;
        PendingSkill  = null;
    }
}
