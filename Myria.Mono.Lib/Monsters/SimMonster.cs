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
/// Behaviour: idle until a target comes within <see cref="AggroRadius"/>, then chase the nearest
/// one (staying on its own navmesh face) and attack every <see cref="AttackInterval"/> seconds in
/// melee range. Gives up past <see cref="LeashRadius"/> or when its target is gone. Dead monsters
/// respawn at their spawn point after the template's RespawnSeconds.
/// </summary>
public sealed class SimMonster
{
    public const float AggroRadius    = 10f;
    public const float LeashRadius    = 20f;   // stops chasing past this distance
    public const float AttackRadius   = 2.2f;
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
    }

    private float _attackTimer  = AttackInterval;
    private float _respawnTimer = -1f;          // -1 = not started

    public SimMonster(Monster template, Vector2 position, int spawnFace, int id = 0)
    {
        Id            = id;
        Data          = template.Clone();
        Position      = position;
        SpawnPosition = position;
        SpawnFace     = spawnFace;
    }

    /// <summary>Stops chasing (e.g. everyone deaggros when the player respawns).</summary>
    public void Deaggro()
    {
        if (State == MonsterAiState.Aggroed) State = MonsterAiState.Idle;
        TargetId = null;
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
            return true;
        }

        if (IsStunned) return false; // stunned: the host ticks its effects

        switch (State)
        {
            case MonsterAiState.Idle:
            {
                var nearest = Nearest(targets);
                if (nearest is { } t && Vector2.Distance(Position, t.Position) <= AggroRadius)
                {
                    State    = MonsterAiState.Aggroed;
                    TargetId = t.Id;
                }
                break;
            }

            case MonsterAiState.Aggroed:
            {
                AiTarget? target = null;
                foreach (var t in targets)
                    if (t.Id == TargetId) { target = t; break; }
                // Defensive: aggroed without a remembered target (e.g. State set from outside).
                target ??= Nearest(targets);

                if (target is not { } tgt || Vector2.Distance(Position, tgt.Position) > LeashRadius)
                {
                    State    = MonsterAiState.Idle;
                    TargetId = null;
                    break;
                }
                TargetId = tgt.Id;

                float dist = Vector2.Distance(Position, tgt.Position);
                if (dist > AttackRadius)
                {
                    // Walk toward the target, but never leave the spawn face.
                    var dir = tgt.Position - Position;
                    if (dir.LengthSquared() > 0.001f) dir = Vector2.Normalize(dir);
                    var candidate = Position + dir * MoveSpeed * dt;
                    if (navMesh.FindFaceIndex(candidate) == SpawnFace)
                        Position = candidate;
                    Yaw = MathF.Atan2(dir.X, dir.Y);
                }
                else
                {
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

    private AiTarget? Nearest(IReadOnlyList<AiTarget> targets)
    {
        AiTarget? best = null;
        float bestD = float.MaxValue;
        foreach (var t in targets)
        {
            float d = Vector2.DistanceSquared(Position, t.Position);
            if (d < bestD) { bestD = d; best = t; }
        }
        return best;
    }
}
