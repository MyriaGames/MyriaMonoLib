using System.Numerics;
using Myria.Lib.Core.Entities.Monsters;
using Myria.Mono.Lib.Combat;
using Myria.Mono.Lib.Navigation;

namespace Myria.Mono.Lib.Monsters;

public enum MonsterAiState { Idle, Aggroed, Dead }

/// <summary>Someone a monster can notice, chase and attack: a player, identified by a stable id.</summary>
public readonly record struct AiTarget(int Id, Vector2 Position);

/// <summary>
/// A live monster in the real-time world: gameplay state and behaviour only, on the navmesh plane
/// (XZ), with no graphics. The Mono client wraps it with a model and height (WorldMonster); the Mono
/// realm will run it authoritatively. Wraps a clone of a Lib <see cref="Monster"/>, so the shared
/// template is never mutated.
///
/// Behaviour: idle until a target comes within <see cref="AggroRadius"/> or attacks it, then chase
/// (staying on its own navmesh face) and attack every <see cref="AttackInterval"/> seconds within
/// <see cref="AttackRange"/> (melee, or a ranged monster's, RT3). Several players (P3): it goes for whoever has the most <see cref="Threat"/> (Lib's aggro
/// rule, kept per monster), else stays on its current target, else the nearest. Gives up past
/// <see cref="LeashRadius"/> when nobody is left in reach, and forgets its threat then. Dead
/// monsters respawn at their spawn point after the template's RespawnSeconds.
/// </summary>
public sealed class SimMonster
{
    public const float AggroRadius    = 10f;
    public const float LeashRadius    = 20f;   // stops chasing past this distance
    public const float AttackRadius   = 2.2f;   // melee; ranged monsters have more (AttackRange)
    public const float MoveSpeed      = 2.5f;
    public const float AttackInterval = 1.8f;

    public Monster        Data          { get; }
    public MonsterAiState State         { get; set; } = MonsterAiState.Idle;
    /// <summary>The target being chased while <see cref="MonsterAiState.Aggroed"/>, else null.</summary>
    public int?           TargetId      { get; private set; }

    public Vector2 Position      { get; set; }
    public Vector2 SpawnPosition { get; }
    public float   Yaw           { get; set; }
    public int     SpawnFace     { get; }
    /// <summary>Stable id within its world, for the network (0 for monsters made outside a WorldSim).</summary>
    public int     Id            { get; }

    public bool  IsAlive             => Data.CurrentHealth > 0;
    public bool  IsRespawning         => !IsAlive && _respawnTimer >= 0f;
    public float RespawnTimeRemaining => _respawnTimer;

    // Lib effects (poison, stun, debuffs ...) live in Data.ActiveEffects; the host ticks them once per
    // combat turn. The AI pauses while stunned.
    /// <summary>Player whose skill last put an effect on it; damage over time is credited to them.</summary>
    public int?  EffectSourceId { get; set; }
    public bool  IsPoisoned => _remotePoisoned ?? CombatRules.IsPoisoned(Data);
    public bool  IsStunned  => _remoteStunned  ?? CombatRules.IsStunned(Data);
    internal float EffectTickTimer;

    // Online, the client only mirrors monsters the realm runs (see Net.WorldReplica): their status
    // comes from snapshots instead of local effects.
    private bool? _remotePoisoned, _remoteStunned;

    /// <summary>
    /// Mirrors the realm's state of this monster (online client only): HP, AI state, facing, status
    /// and the respawn countdown. The position is left to the caller, which smooths it toward
    /// <see cref="Net.MonsterState.X"/>/<see cref="Net.MonsterState.Z"/>.
    /// </summary>
    public void ApplyRemote(Net.MonsterState s)
    {
        Data.CurrentHealth = s.Hp;
        State              = (MonsterAiState)s.State;
        Yaw                = s.Yaw;
        _remotePoisoned    = s.Poisoned;
        _remoteStunned     = s.Stunned;
        _respawnTimer      = s.Hp <= 0 && s.RespawnIn > 0f ? s.RespawnIn : -1f;
        RemoteTargetName   = s.Target;
    }

    /// <summary>Online only: the name of the player the realm's copy of this monster is after.</summary>
    public string? RemoteTargetName { get; private set; }

    private float _attackTimer  = AttackInterval;
    private float _respawnTimer = -1f;          // -1 = not started

    // ── Threat (Lib's aggro, per monster) ─────────────────────────────────────

    private readonly Dictionary<int, float> _threat = new();

    /// <summary>
    /// Aggro per player id, as Lib counts it in a fight (+1 an attack, +1 + the skill's
    /// AggroModifier a skill, +0.5 a poison tick; see <see cref="Combat.CombatRules"/>). Whoever
    /// has a share fought this monster, so it also decides who a kill pays.
    /// </summary>
    public IReadOnlyDictionary<int, float> Threat => _threat;

    /// <summary>Adds aggro for <paramref name="playerId"/>; an idle monster turns on them next step.</summary>
    public void AddThreat(int playerId, float amount)
    {
        if (!IsAlive || amount <= 0f) return;
        _threat[playerId] = _threat.GetValueOrDefault(playerId) + amount;
    }

    private readonly Dictionary<int, int> _damage = new();

    /// <summary>Damage dealt per player id since it last reset (respawn, leash). The party (or
    /// player) with the most owns the loot of the kill; see <see cref="Simulation.WorldSim"/>.</summary>
    public IReadOnlyDictionary<int, int> DamageBy => _damage;

    /// <summary>Records damage <paramref name="playerId"/> dealt.</summary>
    public void AddDamage(int playerId, int amount)
    {
        if (amount > 0) _damage[playerId] = _damage.GetValueOrDefault(playerId) + amount;
    }

    /// <summary>Forgets a player (left the world, or respawned): no aggro, and no longer chased.</summary>
    public void Forget(int playerId)
    {
        _threat.Remove(playerId);
        if (TargetId != playerId) return;
        TargetId = null;
        if (State == MonsterAiState.Aggroed) State = MonsterAiState.Idle;
    }

    /// <summary>How close it must be to attack (RT3): melee <see cref="AttackRadius"/>, or a ranged
    /// monster's range from <see cref="CombatRanges"/>. A ranged one stops there and shoots.</summary>
    public float AttackRange { get; }

    /// <summary>Attacks from a distance rather than in melee.</summary>
    public bool IsRanged => AttackRange > AttackRadius + 0.01f;

    public SimMonster(Monster template, Vector2 position, int spawnFace, int id = 0)
    {
        Id            = id;
        AttackRange   = CombatRanges.Monster(template.Id) ?? AttackRadius;
        Data          = template.Clone();
        Position      = position;
        SpawnPosition = position;
        SpawnFace     = spawnFace;
    }

    /// <summary>Stops chasing and forgets all threat.</summary>
    public void Deaggro()
    {
        if (State == MonsterAiState.Aggroed) State = MonsterAiState.Idle;
        TargetId = null;
        _threat.Clear();
        _damage.Clear();
    }

    /// <summary>
    /// Advances the monster by <paramref name="dt"/> seconds.
    /// </summary>
    /// <param name="targets">Everyone who could be chased (living players nearby).</param>
    /// <param name="onAttack">Called with the target id when the monster swings; the host rolls the
    /// result with Lib's rule (it may be dodged).</param>
    /// <returns>True if the monster respawned during this step, so hosts can reset their own
    /// per-monster state (the client's hit flash, for example).</returns>
    public bool Update(float dt, IReadOnlyList<AiTarget> targets, NavMesh navMesh, Action<int> onAttack)
    {
        if (!IsAlive)
        {
            State    = MonsterAiState.Dead;
            TargetId = null;
            if (_respawnTimer < 0f) _respawnTimer = Data.RespawnSeconds;
            _respawnTimer -= dt;
            if (_respawnTimer > 0f) return false;

            Data.CurrentHealth = Data.MaxHealth;
            Position      = SpawnPosition;
            Yaw           = 0f;
            State         = MonsterAiState.Idle;
            _attackTimer  = AttackInterval;
            _respawnTimer = -1f;
            Data.ActiveEffects.Clear();
            EffectSourceId  = null;
            EffectTickTimer = 0f;
            _threat.Clear();
            _damage.Clear();
            return true;
        }

        if (IsStunned) return false; // stunned: the host ticks its effects

        switch (State)
        {
            case MonsterAiState.Idle:
            {
                if (PickTarget(targets, AggroRadius) is { } t)
                {
                    State    = MonsterAiState.Aggroed;
                    TargetId = t.Id;
                }
                break;
            }

            case MonsterAiState.Aggroed:
            {
                if (PickTarget(targets, LeashRadius) is not { } tgt)
                {
                    // Nobody left in reach: back to idle, and the fight is forgotten.
                    State    = MonsterAiState.Idle;
                    TargetId = null;
                    _threat.Clear();
                    break;
                }
                TargetId = tgt.Id;

                float dist = Vector2.Distance(Position, tgt.Position);
                if (dist > AttackRange)
                {
                    // Walk toward the target, but never leave the spawn face nor walk through a wall
                    // (once monsters roam further, town gates are their only way in too).
                    var dir = tgt.Position - Position;
                    if (dir.LengthSquared() > 0.001f) dir = Vector2.Normalize(dir);
                    var candidate = Position + dir * MoveSpeed * dt;
                    if (navMesh.FindFaceIndex(candidate) == SpawnFace && !navMesh.Walls.Blocks(Position, candidate))
                        Position = candidate;
                    Yaw = MathF.Atan2(dir.X, dir.Y);
                }
                else
                {
                    var face = tgt.Position - Position;   // turn to the target (a ranged one may stand still)
                    if (face.LengthSquared() > 0.001f) Yaw = MathF.Atan2(face.X, face.Y);
                    _attackTimer -= dt;
                    if (_attackTimer <= 0f)
                    {
                        onAttack(tgt.Id);
                        _attackTimer = AttackInterval;
                    }
                }
                break;
            }
        }
        return false;
    }

    /// <summary>
    /// Who to go for, among the targets within <see cref="LeashRadius"/>: the most threat (ties keep
    /// the current target); with no threat in reach, the current target; else the nearest within
    /// <paramref name="noticeRadius"/>. Null when nobody qualifies.
    /// </summary>
    private AiTarget? PickTarget(IReadOnlyList<AiTarget> targets, float noticeRadius)
    {
        AiTarget? top = null, current = null, nearest = null;
        float topThreat = 0f, nearestD = float.MaxValue;
        foreach (var t in targets)
        {
            float d = Vector2.Distance(Position, t.Position);
            if (d > LeashRadius) continue;
            if (t.Id == TargetId) current = t;

            float threat = _threat.GetValueOrDefault(t.Id);
            if (threat > topThreat || (threat > 0f && threat == topThreat && t.Id == TargetId))
            {
                topThreat = threat;
                top = t;
            }
            if (d <= noticeRadius && d < nearestD) { nearestD = d; nearest = t; }
        }
        return top ?? current ?? nearest;
    }
}
