using Myria.Lib.Core.Entities;
using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Entities.Effects;
using Myria.Lib.Core.Entities.Skills;
using Myria.Lib.Core.Services;
using Myria.Lib.Core.Services.Builder;
using Myria.Lib.Core.Systems;
using Myria.Lib.Core.Systems.Interfaces;

namespace Myria.Mono.Lib.Combat;

/// <summary>
/// The real-time variant of Myria.Lib's fight rules. The numbers (hit and dodge, damage, block,
/// crits, skill damage and heals, effects) are Lib's own <see cref="CombatSystem"/> and
/// <see cref="EffectProcessor"/>; this class only adds what turn-based fights don't have: reach and
/// time. One Lib combat turn lasts <see cref="CombatTurn"/> seconds, so a skill's cooldown and an
/// effect's duration (both in turns in Lib) become seconds here.
///
/// Every roll takes an injectable <see cref="Random"/>, so the Mono client (offline) and the Mono
/// realm (authoritative) compute fights identically and runs can be reproduced.
/// </summary>
public static class CombatRules
{
    // ── Time ──────────────────────────────────────────────────────────────────
    /// <summary>Length of one Lib combat turn in seconds: the auto-attack cadence, the effect tick
    /// and the unit of skill cooldowns.</summary>
    public const float CombatTurn         = 1.5f;
    public const float AutoAttackInterval = CombatTurn;
    /// <summary>Shortest wait before the same skill again; longer if the skill's Lib cooldown is.</summary>
    public const float GlobalCooldown     = CombatTurn;

    // ── Reach ─────────────────────────────────────────────────────────────────
    public const float AoeRadius          = 8f;    // AllEnemies skills hit monsters within this distance
    public const float DefaultMeleeRange  = 2.4f;  // fallback if a class is missing from the registry

    // ── Threat (Lib's aggro rule, kept per monster) ───────────────────────────
    /// <summary>Aggro a basic attack earns, hit or miss (Lib: +1 per attack).</summary>
    public const float AttackThreat     = 1f;
    /// <summary>Aggro a poison tick earns its source (Lib: +0.5 per tick).</summary>
    public const float PoisonTickThreat = 0.5f;
    /// <summary>Aggro a skill earns (Lib: +1 plus the skill's AggroModifier, so taunts draw more).</summary>
    public static float SkillThreat(Skill skill) => 1f + skill.AggroModifier;

    // ── Vitals ────────────────────────────────────────────────────────────────
    public const float ManaRegenInterval = 3f;     // out of combat
    public const float ManaRegenPct      = 0.02f;  // of max mana, at least 1
    public const float DeathRespawnDelay = 5f;     // automatic respawn after death

    /// <summary>The character's basic reach: its class's attack range from classes.json.</summary>
    public static float AttackRange(Character c)
        => ClassProfile.All.TryGetValue(c.Class, out var profile) ? profile.AttackRange : DefaultMeleeRange;

    /// <summary>A skill's reach: its own Range from Lib's data when set (&gt; 0), else Mono's
    /// per-skill range (<see cref="CombatRanges"/>, RT2), else the class reach.</summary>
    public static float SkillRange(Skill skill, Character c)
        => skill.Range > 0f ? skill.Range : CombatRanges.Skill(skill.Id) ?? AttackRange(c);

    /// <summary>Seconds before <paramref name="skill"/> can be used again: its Lib cooldown in turns,
    /// at least <see cref="GlobalCooldown"/>.</summary>
    public static float SkillCooldown(Skill skill)
        => MathF.Max(GlobalCooldown, skill.Cooldown * CombatTurn);

    /// <summary>A basic attack, Lib's rule: hit roll (aim vs evasion, the defender's Instinct),
    /// damage, block and crit. Damage 0 means it missed (was dodged).</summary>
    public static (int Damage, bool Crit) AutoAttack(Character attacker, ICombatant defender, Random rng)
        => CombatSystem.CalculateDamageWithCrit(attacker, defender, rng);

    /// <summary>A monster's attack, Lib's rule: hit roll (the character's evasion and Instinct),
    /// damage, block and the monster's DamageScale. 0 means the character dodged it.</summary>
    public static int MonsterAttack(ICombatant monster, Character defender, Random rng)
        => CombatSystem.CalculateDamage(monster, defender, rng);

    /// <summary>Skill damage, Lib's rule (skills always hit, as in Lib).</summary>
    public static int SkillDamage(Character caster, Skill skill, ICombatant target)
        => CombatSystem.SkillDamage(caster, skill, target);

    /// <summary>HP a healing skill restores, Lib's rule.</summary>
    public static int HealAmount(Character caster, Skill skill)
        => CombatSystem.SkillHeal(caster, skill);

    /// <summary>The skill's Lib effects as fresh instances, scaled like Lib does (null entries,
    /// unknown effect ids, are skipped). Who gets each one is up to the caller (see
    /// <see cref="SkillEffectEntry.ApplyTo"/>).</summary>
    public static IEnumerable<(SkillEffectEntry Entry, ActiveEffect Effect)> CreateEffects(Character caster, Skill skill)
    {
        int effectStat = CombatSystem.SkillEffectStat(caster, skill);
        foreach (var entry in skill.Effects)
        {
            var effect = EffectFactory.CreateEffect(entry.EffectId, skill.Id, skill.ScalingFactor, effectStat);
            if (effect == null) continue;
            effect.SourceCharacterName = caster.Name;
            yield return (entry, effect);
        }
    }

    /// <summary>True for effects that act on the caster right away instead of being applied
    /// (Lib's LifeSteal and ManaSiphon, a share of the damage dealt).</summary>
    public static bool IsInstant(ActiveEffect effect)
        => effect.Type is EffectType.LifeSteal or EffectType.ManaSiphon;

    /// <summary>What an instant effect gives back for <paramref name="damageDealt"/>, at least 1.</summary>
    public static int InstantAmount(ActiveEffect effect, int damageDealt)
        => Math.Max(1, (int)(damageDealt * effect.Magnitude));

    public static bool IsStunned(CombatEntity e)  => EffectProcessor.IsStunned(e);
    public static bool IsSilenced(CombatEntity e) => EffectProcessor.IsSilenced(e);
    public static bool IsPoisoned(CombatEntity e) => e.ActiveEffects.Any(x => x.Type == EffectType.Poison);

    /// <summary>Mana restored per regen tick.</summary>
    public static int ManaRegenAmount(Character c)
        => Math.Max(1, (int)(c.MaxMana * ManaRegenPct));
}
