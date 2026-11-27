using Myria.Lib.Core.Entities.Maps;
using Myria.Lib.Core.Entities.Skills;
using Myria.Mono.Lib.Combat;
using Myria.Mono.Lib.Monsters;

namespace Myria.Mono.Lib.Simulation;

/// <summary>What caused damage to a monster.</summary>
public enum DamageSource { AutoAttack, Skill, AreaSkill, Poison }

/// <summary>
/// Something that happened during a <see cref="WorldSim"/> tick or intent, for the host's frontend:
/// the client turns these into floating text, sound and effects; the Mono realm will send them to
/// the players concerned. <see cref="PlayerId"/> is the player it concerns.
/// </summary>
public abstract record SimEvent(int PlayerId);

/// <summary>A monster took damage from <see cref="SimEvent.PlayerId"/>'s attack, skill or poison.</summary>
public sealed record MonsterDamagedEvent(int PlayerId, SimMonster Monster, int Damage, DamageSource Source) : SimEvent(PlayerId);

public sealed record MissedEvent(int PlayerId, SimMonster Monster) : SimEvent(PlayerId);

public sealed record StatusAppliedEvent(int PlayerId, SimMonster Monster, StatusEffect Effect) : SimEvent(PlayerId);

/// <summary>An area skill hit <see cref="Hits"/> monsters for <see cref="TotalDamage"/> in total.</summary>
public sealed record AreaHitEvent(int PlayerId, int TotalDamage, int Hits) : SimEvent(PlayerId);

public sealed record HealedEvent(int PlayerId, int Amount) : SimEvent(PlayerId);

public sealed record SkillCastEvent(int PlayerId, Skill Skill) : SimEvent(PlayerId);

/// <summary>The player killed a monster and was paid <see cref="Reward"/> (items that didn't fit
/// are in <see cref="KillReward.Dropped"/>, at the monster's position).</summary>
public sealed record MonsterKilledEvent(int PlayerId, SimMonster Monster, KillReward Reward) : SimEvent(PlayerId);

/// <summary>A monster hit the player for <see cref="Damage"/> (after defence).</summary>
public sealed record PlayerHitEvent(int PlayerId, SimMonster Monster, int Damage) : SimEvent(PlayerId);

/// <summary>The player died (the death XP penalty is already applied).</summary>
public sealed record PlayerDiedEvent(int PlayerId) : SimEvent(PlayerId);

/// <summary>Movement into <see cref="Room"/> was refused (level/quest requirement).</summary>
public sealed record MoveDeniedEvent(int PlayerId, Room Room) : SimEvent(PlayerId);

/// <summary>The player walked from one navmesh face onto another.</summary>
public sealed record FaceChangedEvent(int PlayerId, int FromFace, int ToFace) : SimEvent(PlayerId);
