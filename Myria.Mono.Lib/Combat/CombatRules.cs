using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Entities.Monsters;
using Myria.Lib.Core.Entities.Skills;
using Myria.Lib.Core.Services;
using Myria.Lib.Core.Systems.Enums;
using Myria.Mono.Lib.Monsters;

namespace Myria.Mono.Lib.Combat;

/// <summary>What a skill's status roll did to its target.</summary>
public enum StatusEffect { None, Poisoned, Stunned }

/// <summary>
/// The real-time combat rules: reach, cadence, damage, misses, status effects and HP/MP upkeep.
/// Pure functions with an injectable <see cref="Random"/>, so the Mono client (offline) and the Mono
/// realm (authoritative) compute fights identically and tests can pin them. Moved out of WorldScreen
/// (P0); the numbers are unchanged from the original tuning.
/// </summary>
public static class CombatRules
{
    // ── Cadence and reach ─────────────────────────────────────────────────────
    public const float AutoAttackInterval = 1.5f;  // seconds between auto-attacks
    public const float GlobalCooldown     = 1.5f;  // every skill, after use
    public const float AoeRadius          = 8f;    // AllEnemies skills hit monsters within this distance
    public const float DefaultMeleeRange  = 2.4f;  // fallback if a class is missing from the registry

    // ── Auto-attack ───────────────────────────────────────────────────────────
    public const float CritChance     = 0.20f;
    public const float CritMultiplier = 1.8f;

    // ── Status effects ────────────────────────────────────────────────────────
    public const float PoisonChance   = 0.22f;  // magical skills
    public const float PoisonDuration = 5f;
    public const float PoisonTickTime = 1f;
    public const float StunChance     = 0.12f;  // physical skills
    public const float StunDuration   = 1.8f;

    // ── Vitals ────────────────────────────────────────────────────────────────
    public const float ManaRegenInterval = 3f;     // out of combat
    public const float ManaRegenPct      = 0.02f;  // of max mana, at least 1
    public const float DeathRespawnDelay = 5f;     // automatic respawn after death

    /// <summary>The character's basic reach: its class's attack range from classes.json.</summary>
    public static float AttackRange(Character c)
        => ClassProfile.All.TryGetValue(c.Class, out var profile) ? profile.AttackRange : DefaultMeleeRange;

    /// <summary>A skill's own Range overrides the class reach when set (&gt; 0).</summary>
    public static float SkillRange(Skill skill, Character c)
        => skill.Range > 0f ? skill.Range : AttackRange(c);

    /// <summary>True if an attack on <paramref name="target"/> misses: 5% base, +3% per level the
    /// target is above the attacker, +0.2% per point of DEX it has more, capped at 40%.</summary>
    public static bool RollMiss(Character attacker, Monster target, Random rng)
    {
        int levelDiff = Math.Max(0, target.Level - attacker.Level);
        int dexDiff   = Math.Max(0, target.TotalDEX - attacker.TotalDEX);
        float chance  = 0.05f + levelDiff * 0.03f + dexDiff * 0.002f;
        return rng.NextSingle() < Math.Min(chance, 0.40f);
    }

    /// <summary>Auto-attack damage before it's applied: max(atk/5, atk - def) + 5 per level,
    /// times <see cref="CritMultiplier"/> on a crit.</summary>
    public static (int Damage, bool Crit) AutoAttackDamage(Character attacker, Monster target, Random rng)
    {
        int atk = attacker.TotalPhysicalAttack;
        int raw = Math.Max(atk / 5, atk - target.DefandPhysical()) + attacker.Level * 5;
        bool crit = rng.NextSingle() < CritChance;
        return (crit ? (int)(raw * CritMultiplier) : raw, crit);
    }

    /// <summary>Skill damage: attack (physical or magical) times the skill's scaling, minus the
    /// matching defence, at least 1.</summary>
    public static int SkillDamage(Character attacker, Skill skill, Monster target)
    {
        int attack  = skill.Type == SkillType.Physical ? attacker.TotalPhysicalAttack : attacker.TotalMagicAttack;
        int defense = skill.Type == SkillType.Physical ? target.DefandPhysical()      : target.TotalMagicDefense;
        return Math.Max(1, (int)(attack * skill.ScalingFactor) - defense);
    }

    /// <summary>HP restored by a healing skill.</summary>
    public static int HealAmount(Character caster, Skill skill)
        => Math.Max(1, (int)(caster.TotalMagicAttack * skill.ScalingFactor));

    /// <summary>Damage a monster's raw hit does to the character after physical defence, at least 1.</summary>
    public static int MonsterHitDamage(int rawDamage, Character target)
        => Math.Max(1, rawDamage - target.DefandPhysical());

    /// <summary>Mana restored per regen tick.</summary>
    public static int ManaRegenAmount(Character c)
        => Math.Max(1, (int)(c.MaxMana * ManaRegenPct));

    /// <summary>
    /// Rolls a skill's status effect and applies it to a living target: magical skills may poison
    /// (damage over time scaled by magic attack), physical ones may stun (AI paused). A target
    /// already under that effect isn't affected again.
    /// </summary>
    public static StatusEffect TryApplyStatus(Character caster, Skill skill, SimMonster target, Random rng)
    {
        if (!target.IsAlive) return StatusEffect.None;

        if (skill.Type == SkillType.Magical && rng.NextSingle() < PoisonChance && !target.IsPoisoned)
        {
            target.PoisonTimer  = PoisonDuration;
            target.PoisonTick   = PoisonTickTime;
            target.PoisonDamage = Math.Max(1, caster.TotalMagicAttack / 8);
            return StatusEffect.Poisoned;
        }
        if (skill.Type == SkillType.Physical && rng.NextSingle() < StunChance && !target.IsStunned)
        {
            target.StunTimer = StunDuration;
            return StatusEffect.Stunned;
        }
        return StatusEffect.None;
    }
}
