using Myria.Lib.Core.Entities.Maps;
using Myria.Lib.Core.Entities.Skills;
using Myria.Lib.Core.Entities.Effects;
using Myria.Mono.Lib.Combat;
using Myria.Mono.Lib.Monsters;
using Myria.Mono.Lib.Navigation;

namespace Myria.Mono.Lib.Simulation;

/// <summary>What caused damage to a monster.</summary>
public enum DamageSource { AutoAttack, Skill, AreaSkill, Poison }  // Poison: a Lib poison effect ticking

/// <summary>
/// Something that happened during a <see cref="WorldSim"/> tick or intent, for the host's frontend:
/// the client turns these into floating text, sound and effects; the Mono realm will send them to
/// the players concerned. <see cref="PlayerId"/> is the player it concerns.
/// </summary>
public abstract record SimEvent(int PlayerId);

/// <summary>A monster took damage from <see cref="SimEvent.PlayerId"/>'s attack, skill or poison.</summary>
public sealed record MonsterDamagedEvent(int PlayerId, SimMonster Monster, int Damage, DamageSource Source, bool Crit = false) : SimEvent(PlayerId);

/// <summary>The player's attack missed (the monster dodged it).</summary>
public sealed record MissedEvent(int PlayerId, SimMonster Monster) : SimEvent(PlayerId);

/// <summary>The player dodged a monster's attack.</summary>
public sealed record DodgedEvent(int PlayerId, SimMonster Monster) : SimEvent(PlayerId);

/// <summary>The player's skill put a Lib effect on <see cref="Monster"/>, or on the player when
/// <see cref="Monster"/> is null (buffs, regen).</summary>
public sealed record EffectAppliedEvent(int PlayerId, SimMonster? Monster, ActiveEffect Effect) : SimEvent(PlayerId);

/// <summary>The player got mana back from a skill effect (Lib's ManaSiphon).</summary>
public sealed record ManaRestoredEvent(int PlayerId, int Amount) : SimEvent(PlayerId);

/// <summary>An area skill hit <see cref="Hits"/> monsters for <see cref="TotalDamage"/> in total.</summary>
public sealed record AreaHitEvent(int PlayerId, int TotalDamage, int Hits) : SimEvent(PlayerId);

public sealed record HealedEvent(int PlayerId, int Amount) : SimEvent(PlayerId);

public sealed record SkillCastEvent(int PlayerId, Skill Skill) : SimEvent(PlayerId);

/// <summary>The player killed a monster and was paid <see cref="Reward"/> (items that didn't fit
/// are in <see cref="KillReward.Dropped"/>, at the monster's position).</summary>
public sealed record MonsterKilledEvent(int PlayerId, SimMonster Monster, KillReward Reward) : SimEvent(PlayerId);

/// <summary>The player is its party's loot master and received <see cref="From"/>'s loot roll of a
/// kill (<see cref="Dropped"/>: items that didn't fit and lie on the ground, the master's).</summary>
public sealed record PartyLootEvent(int PlayerId, string From, IReadOnlyList<Net.LootLine> Loot, int Dropped) : SimEvent(PlayerId);

/// <summary>A monster hit the player for <see cref="Damage"/> (after defence).</summary>
public sealed record PlayerHitEvent(int PlayerId, SimMonster Monster, int Damage) : SimEvent(PlayerId);

/// <summary>The player died (the death XP penalty is already applied).</summary>
public sealed record PlayerDiedEvent(int PlayerId) : SimEvent(PlayerId);

/// <summary>Movement into <see cref="Room"/> was refused (level/quest requirement).</summary>
public sealed record MoveDeniedEvent(int PlayerId, Room Room) : SimEvent(PlayerId);

/// <summary>The player walked from one navmesh face onto another.</summary>
public sealed record FaceChangedEvent(int PlayerId, int FromFace, int ToFace) : SimEvent(PlayerId);

/// <summary>The player found a waypoint shrine (walked into its city, or used it).</summary>
public sealed record WaypointDiscoveredEvent(int PlayerId, Waypoint Waypoint) : SimEvent(PlayerId);

/// <summary>The player fast-travelled to <see cref="Waypoint"/>.</summary>
public sealed record TravelledEvent(int PlayerId, Waypoint Waypoint) : SimEvent(PlayerId);

/// <summary>What a kill paid, for presenting it: the same shape offline (from a
/// <see cref="KillReward"/>) and online (from the realm's event).</summary>
/// <see cref="LootRecipient"/>: who got the loot instead (the party's loot master), or null.
public sealed record KillSummary(long Xp, IReadOnlyList<Net.LootLine> Loot, IReadOnlyList<string> QuestNames, int DroppedCount,
                                 string? LootRecipient = null)
{
    public static KillSummary From(KillReward r) => new(r.Xp, Lines(r.Looted),
        r.QuestsCompleted.Select(q => q.Name).ToList(),
        r.Dropped.Count, r.LootRecipient);

    /// <summary>Items as loot lines: one per name, counts added up.</summary>
    public static List<Net.LootLine> Lines(IEnumerable<Myria.Lib.Core.Entities.Items.Item> items)
        => items.GroupBy(i => i.Name).Select(g => new Net.LootLine(g.Key, g.Sum(i => Math.Max(1, i.StackSize)))).ToList();
}

/// <summary>Online only: the player killed a monster on the realm (the realm already paid it; the
/// updated character follows).</summary>
public sealed record RemoteKillEvent(int PlayerId, SimMonster Monster, KillSummary Summary) : SimEvent(PlayerId);

/// <summary>Online only: the realm refused a skill the client asked for (the answer arrives later).</summary>
public sealed record SkillRefusedEvent(int PlayerId, SkillUse Result) : SimEvent(PlayerId);

/// <summary>Online only: the realm refused a fast-travel request.</summary>
public sealed record TravelRefusedEvent(int PlayerId, TravelResult Result) : SimEvent(PlayerId);

/// <summary>Online only: the game connection ended (kicked, or the realm went away).</summary>
public sealed record DisconnectedEvent(int PlayerId, string? Reason) : SimEvent(PlayerId);
