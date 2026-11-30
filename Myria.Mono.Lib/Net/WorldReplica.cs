using System.Numerics;
using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Entities.Effects;
using Myria.Lib.Core.Entities.Maps;
using Myria.Lib.Core.Entities.Monsters;
using Myria.Lib.Core.Entities.Skills;
using Myria.Mono.Lib.Characters;
using Myria.Mono.Lib.Monsters;
using Myria.Mono.Lib.Navigation;
using Myria.Mono.Lib.Simulation;

namespace Myria.Mono.Lib.Net;

/// <summary>
/// The online client's mirror of the realm's world (P2, option A). The realm decides everything;
/// this keeps the client responsive and smooth in between:
/// <list type="bullet">
/// <item>the player's own movement is <b>predicted</b> with the realm's own rule (<see cref="Movement"/>)
/// and corrected softly toward the realm's position (snapped when far off: teleports, respawns,
/// refused moves);</item>
/// <item>monsters are <b>interpolated</b> toward their latest snapshot positions;</item>
/// <item>the realm's events become the same <see cref="SimEvent"/>s the offline sim produces, so the
/// screen presents both the same way.</item>
/// </list>
/// No networking here: the transport feeds <see cref="ApplySnapshot"/>, <see cref="ApplyEvents"/> and
/// <see cref="ApplyCharacter"/>, and sends what <see cref="SetMoveDirection"/> returns. That keeps it
/// testable.
/// </summary>
public sealed class WorldReplica
{
    /// <summary>Farther than this from the realm's position, the player jumps there.</summary>
    public const float SnapDistance    = 4f;
    /// <summary>When not moving by hand, how fast (per second) the player blends to the realm's position.</summary>
    public const float CorrectionRate  = 8f;
    /// <summary>How fast (per second) monsters close the gap to their latest snapshot position.</summary>
    public const float MonsterSmoothing = 12f;

    private readonly NavMesh _mesh;
    private readonly Func<int, Room?> _roomById;
    private readonly Func<Character, Room, bool> _canEnter;
    private readonly Func<int, Monster?> _monsterTemplate;
    private readonly IReadOnlyList<Waypoint> _waypoints;

    private readonly Dictionary<int, SimMonster> _monsters = new();
    private readonly Dictionary<int, Vector2> _monsterTargets = new();
    private List<SimMonster> _visibleMonsters = new();   // the player's face and its neighbours'
    private readonly Dictionary<int, RemotePlayer> _others = new();
    private List<RemotePlayer> _otherList = new();

    private readonly List<SimEvent> _events = new();
    private Vector2 _dir;
    private int _seq;
    private Vector2? _realmPosition;
    private float _realmYaw;

    public SimPlayer Player { get; }
    public WorldClock Clock { get; }
    public IReadOnlyList<Waypoint> Waypoints => _waypoints;
    /// <summary>The last movement input the realm has confirmed.</summary>
    public int LastAckedInput { get; private set; }

    /// <param name="monsterTemplate">Lib's monster template by id (for names, models, max HP).</param>
    public WorldReplica(NavMesh mesh, Func<int, Room?> roomById, Func<Character, Room, bool> canEnter,
                        Func<int, Monster?> monsterTemplate, IReadOnlyList<Waypoint> waypoints,
                        int playerId, Character character, Vector2 start, float timeOfDay)
    {
        _mesh            = mesh;
        _roomById        = roomById;
        _canEnter        = canEnter;
        _monsterTemplate = monsterTemplate;
        _waypoints       = waypoints;
        Player = new SimPlayer(playerId, character, start, mesh.FindFaceIndex(start));
        Clock  = new WorldClock(timeOfDay);
    }

    // ── Intents ───────────────────────────────────────────────────────────────

    /// <summary>
    /// The direction the player holds now (zero to stop). Returns the input to send when it changed
    /// (numbered, so snapshots can say they include it), else null. Moving by hand cancels
    /// auto-attack, as on the realm.
    /// </summary>
    public InputMessage? SetMoveDirection(Vector2 direction)
    {
        var dir = direction.LengthSquared() > 0.0001f ? Vector2.Normalize(direction) : Vector2.Zero;
        if (Player.IsDead) dir = Vector2.Zero;
        if (Vector2.DistanceSquared(dir, _dir) < 0.0001f) return null;

        _dir = dir;
        Player.MoveDirection = dir;
        if (dir != Vector2.Zero) Player.AutoAttacking = false;
        return new InputMessage(++_seq, dir.X, dir.Y);
    }

    /// <summary>The local view of a target pick (the realm is told separately).</summary>
    public void SetTarget(SimMonster? target) { if (!Player.IsDead) Player.Target = target; }

    public SimMonster? FindMonster(int id) => _monsters.GetValueOrDefault(id);

    // ── Time ──────────────────────────────────────────────────────────────────

    /// <summary>Advances the client side: prediction, correction, monster smoothing, cooldowns.</summary>
    public void Tick(float dt)
    {
        Clock.Advance(dt);
        bool predicting = !Player.IsDead && _dir != Vector2.Zero;

        if (predicting)
        {
            var step = Movement.Step(_mesh, _roomById, _canEnter, Player.Character, Player.Position, Player.Face, _dir, dt,
                                     _lockedFaces.Count > 0 ? f => !_lockedFaces.Contains(f) : null);
            if (step.Moved) { MoveTo(step.Position); Player.Yaw = step.Yaw; }
            else if (step.Denied != null) _events.Add(new MoveDeniedEvent(Player.Id, step.Denied));
        }

        if (_realmPosition is { } realm)
        {
            var gap = realm - Player.Position;
            float dist = gap.Length();
            if (dist > SnapDistance) MoveTo(realm);
            else if (!predicting && dist > 0.001f)
            {
                MoveTo(Player.Position + gap * MathF.Min(1f, CorrectionRate * dt));
                Player.Yaw = _realmYaw;
            }
        }

        foreach (var m in _visibleMonsters)
            if (_monsterTargets.TryGetValue(m.Id, out var target))
                m.Position += (target - m.Position) * MathF.Min(1f, MonsterSmoothing * dt);
        foreach (var o in _otherList)
            o.Position += (o.RealmPosition - o.Position) * MathF.Min(1f, MonsterSmoothing * dt);

        foreach (var key in Player.CooldownsMutable.Keys.ToList())
            if ((Player.CooldownsMutable[key] -= dt) <= 0f) Player.CooldownsMutable.Remove(key);

        // Drop a target the realm has let go of and that is gone, as the offline sim does.
        if (Player.Target is { IsAlive: false, IsRespawning: false }) { Player.Target = null; Player.AutoAttacking = false; }
    }

    private void MoveTo(Vector2 position)
    {
        int face = _mesh.FindFaceIndex(position);
        if (face < 0) return;
        if (face != Player.Face)
        {
            _events.Add(new FaceChangedEvent(Player.Id, Player.Face, face));
            Player.Face = face;
        }
        Player.Position = position;
    }

    // ── From the realm ────────────────────────────────────────────────────────

    /// <summary>The player's party as of the last snapshot (P4), or null.</summary>
    public PartyState? Party { get; private set; }

    /// <summary>The loot on the ground the player may pick up, as of the last snapshot.</summary>
    public IReadOnlyList<GroundDropState> Drops { get; private set; } = [];

    /// <summary>Faces the realm won't let this player onto (locked guild rooms), so prediction
    /// stops at their doors too.</summary>
    private readonly HashSet<int> _lockedFaces = new();

    /// <summary>Guild doors in sight as of the last snapshot (MP7 slice 3).</summary>
    public IReadOnlyList<GuildDoorState> GuildDoors { get; private set; } = [];

    /// <summary>Shop stalls in sight as of the last snapshot (MP6).</summary>
    public IReadOnlyList<ShopSpotState> Shops { get; private set; } = [];

    public void ApplySnapshot(WorldSnapshot s)
    {
        Clock.Set(s.TimeOfDay);
        LastAckedInput = s.LastInputSeq;
        Party = s.Party;
        Drops = s.Drops ?? [];
        Shops = s.Shops ?? [];
        GuildDoors = s.GuildDoors ?? [];
        _lockedFaces.Clear();
        if (s.LockedFaces is { } locked) _lockedFaces.UnionWith(locked);

        var self = s.Self;
        var c = Player.Character;
        c.CurrentHealth = self.Hp;
        c.CurrentMana   = self.Mp;

        bool revived = Player.IsDead && !self.Dead;
        Player.IsDead        = self.Dead;
        Player.AutoAttacking = self.AutoAttacking;
        if (self.Dead) _dir = Player.MoveDirection = Vector2.Zero;

        Player.CooldownsMutable.Clear();
        foreach (var (id, left) in self.Cooldowns) Player.CooldownsMutable[id] = left;
        foreach (int room in self.Waypoints) Player.DiscoveredMutable.Add(room);

        _realmPosition = new Vector2(self.X, self.Z);
        _realmYaw = self.Yaw;
        if (revived) MoveTo(_realmPosition.Value);

        // Monsters on the player's face and the faces next to it.
        var seen = new List<SimMonster>(s.Monsters.Count);
        foreach (var ms in s.Monsters)
        {
            if (!_monsters.TryGetValue(ms.Id, out var m))
            {
                if (_monsterTemplate(ms.TemplateId) is not { } template) continue;
                m = new SimMonster(template, new Vector2(ms.X, ms.Z), ms.Face >= 0 ? ms.Face : self.Face, ms.Id);
                _monsters[ms.Id] = m;
            }
            m.ApplyRemote(ms);
            var target = new Vector2(ms.X, ms.Z);
            // A respawn (or anything far off) jumps; ordinary movement is smoothed in Tick.
            if (Vector2.Distance(m.Position, target) > SnapDistance) m.Position = target;
            _monsterTargets[ms.Id] = target;
            seen.Add(m);
        }
        foreach (var gone in _visibleMonsters.Except(seen))
        {
            _monsters.Remove(gone.Id);
            _monsterTargets.Remove(gone.Id);
        }
        _visibleMonsters = seen;

        // Other players in range (P3): new ones appear where they are, known ones glide.
        var nearby = new List<RemotePlayer>(s.Players?.Count ?? 0);
        foreach (var ps in s.Players ?? [])
        {
            if (ps.Id == Player.Id) continue;
            if (_others.TryGetValue(ps.Id, out var o))
            {
                o.Apply(ps);
                if (Vector2.Distance(o.Position, o.RealmPosition) > SnapDistance) o.Position = o.RealmPosition;
            }
            else _others[ps.Id] = o = new RemotePlayer(ps);
            nearby.Add(o);
        }
        foreach (var gone in _otherList.Except(nearby)) _others.Remove(gone.Id);
        _otherList = nearby;

        Player.Target = self.TargetId is int tid ? _monsters.GetValueOrDefault(tid) : null;
    }

    /// <summary>The realm's character, copied into the one the client already holds.</summary>
    public void ApplyCharacter(string json)
    {
        if (CharacterJson.Deserialize(json) is { } fresh) CharacterSync.CopyInto(Player.Character, fresh);
    }

    /// <summary>The realm's events as sim events (face changes and refused moves are predicted
    /// locally instead, so the realm's copies are skipped).</summary>
    public void ApplyEvents(IEnumerable<NetEvent> events)
    {
        foreach (var e in events)
            if (ToSimEvent(e) is { } sim) _events.Add(sim);
    }

    private SimEvent? ToSimEvent(NetEvent e)
    {
        int pid = Player.Id;
        var monster = e.MonsterId is int id ? _monsters.GetValueOrDefault(id) : null;
        switch (e.Kind)
        {
            case NetEventKind.MonsterDamaged when monster != null:
                var source = Enum.TryParse<DamageSource>(e.Code, out var src) ? src : DamageSource.AutoAttack;
                return new MonsterDamagedEvent(pid, monster, (int)e.Amount, source, e.Crit);
            case NetEventKind.Missed when monster != null: return new MissedEvent(pid, monster);
            case NetEventKind.Dodged when monster != null: return new DodgedEvent(pid, monster);
            case NetEventKind.EffectApplied:
                var type = Enum.TryParse<EffectType>(e.Code, out var t) ? t : EffectType.StatBuff;
                return new EffectAppliedEvent(pid, monster, new ActiveEffect { Type = type, Name = e.Text ?? "" });
            case NetEventKind.ManaRestored: return new ManaRestoredEvent(pid, (int)e.Amount);
            case NetEventKind.AreaHit:      return new AreaHitEvent(pid, (int)e.Amount, e.Count);
            case NetEventKind.Healed:       return new HealedEvent(pid, (int)e.Amount);
            case NetEventKind.SkillCast:
                var skill = Player.Character.Skills.FirstOrDefault(s => s.Id == e.Code) ?? new Skill { Id = e.Code ?? "" };
                return new SkillCastEvent(pid, skill);
            case NetEventKind.MonsterKilled when monster != null:
                return new RemoteKillEvent(pid, monster,
                    new KillSummary(e.Amount, e.Items ?? [], e.Quests ?? [], e.Text));
            case NetEventKind.PlayerHit when monster != null: return new PlayerHitEvent(pid, monster, (int)e.Amount);
            case NetEventKind.PlayerDied:
                Player.IsDead = true;
                _dir = Player.MoveDirection = Vector2.Zero;
                Player.Target = null;
                Player.AutoAttacking = false;
                return new PlayerDiedEvent(pid);
            case NetEventKind.WaypointDiscovered when Navigation.Waypoints.InRoom(_waypoints, e.Count) is { } wp:
                Player.DiscoveredMutable.Add(wp.RoomId);
                return new WaypointDiscoveredEvent(pid, wp);
            case NetEventKind.Travelled when Navigation.Waypoints.InRoom(_waypoints, e.Count) is { } dest:
                return new TravelledEvent(pid, dest);
            default:
                return null;   // FaceChanged, MoveDenied: predicted locally; unknown monsters: not shown
        }
    }

    /// <summary>A client-side event (a refusal answered later, a disconnect).</summary>
    public void AddLocalEvent(SimEvent e) => _events.Add(e);

    public IReadOnlyList<SimMonster> MonstersOnFace(int face) => _visibleMonsters.Where(m => m.SpawnFace == face).ToList();

    /// <summary>The other players the realm says are near (P3).</summary>
    public IReadOnlyList<RemotePlayer> OtherPlayers => _otherList;

    public IReadOnlyList<SimEvent> DrainEvents()
    {
        var copy = _events.ToArray();
        _events.Clear();
        return copy;
    }
}
