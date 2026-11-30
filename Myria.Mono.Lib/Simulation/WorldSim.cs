using System.Numerics;
using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Entities.Maps;
using Myria.Lib.Core.Entities;
using Myria.Lib.Core.Entities.Effects;
using Myria.Lib.Core.Entities.Items;
using Myria.Lib.Core.Entities.Skills;
using Myria.Lib.Core.Services;
using Myria.Lib.Core.Systems;
using Myria.Lib.Core.Systems.Enums;
using Myria.Mono.Lib.Combat;
using Myria.Mono.Lib.Monsters;
using Myria.Mono.Lib.Navigation;
using Myria.Mono.Lib.Spawning;

namespace Myria.Mono.Lib.Simulation;

/// <summary>Outcome of asking to use a skill. Stunned and Silenced are Lib effects on the player.</summary>
public enum SkillUse { Cast, Queued, NotReady, NotEnoughMana, NoTarget, Unavailable, Stunned, Silenced }

/// <summary>Outcome of asking to fast-travel.</summary>
public enum TravelResult { Travelled, NotAtWaypoint, NotDiscovered, Unavailable }

/// <summary>
/// The real-time world simulation host (P0, option A): players, the monsters around them, movement,
/// combat, death and mana regen, advanced by <see cref="Tick"/>. Frontends only send intents
/// (move, target, attack, skill, teleport, respawn) and read state plus <see cref="DrainEvents"/>.
/// The Mono client runs one in-process for offline play; the Mono realm will run the same class
/// authoritatively with many players.
///
/// Monsters are spawned per navmesh face the first time someone needs them and advance on the faces
/// where a player stands and their neighbours (<see cref="NavMesh.Neighbours"/>), so the next room
/// is already alive when a player walks in. A monster only fights players on its own face, and a
/// player only hits monsters on theirs: one in the next room is walked to first.
/// </summary>
public sealed class WorldSim
{
    private readonly NavMesh _mesh;
    private readonly Func<int, Room?> _roomById;
    private readonly Func<Character, Room, bool> _canEnter;
    private readonly Random _rng;

    private readonly Dictionary<int, SimPlayer> _players = new();
    private readonly Dictionary<int, List<SimMonster>> _faceMonsters = new();
    private readonly Dictionary<int, SimMonster> _monstersById = new();
    private int _nextMonsterId;
    private readonly List<SimEvent> _events = new();
    private readonly List<GroundDrop> _drops = new();
    private int _nextDropId;

    /// <param name="roomById">Room for a room id, or null.</param>
    /// <param name="canEnter">Whether a character meets a room's access requirements.</param>
    /// <param name="rng">Randomness for spawns and combat rolls; seed it for reproducible runs.</param>
    /// <param name="waypoints">The world's shrines (<see cref="Waypoints.Build"/>); none if omitted.</param>
    public WorldSim(NavMesh mesh, Func<int, Room?> roomById,
                    Func<Character, Room, bool> canEnter, Random? rng = null,
                    IReadOnlyList<Waypoint>? waypoints = null)
    {
        _mesh      = mesh;
        _roomById  = roomById;
        _canEnter  = canEnter;
        _rng       = rng ?? Random.Shared;
        _waypoints = waypoints ?? [];
    }

    private readonly IReadOnlyList<Waypoint> _waypoints;

    public NavMesh Mesh => _mesh;

    /// <summary>A face-level gate the host sets (guild interiors: unbuilt and rank-locked rooms):
    /// (player id, face) → may walk onto it. Null: no such gate.</summary>
    public Func<int, int, bool>? CanEnterFace { get; set; }
    public IReadOnlyList<Waypoint> WorldWaypoints => _waypoints;

    // ── Players ───────────────────────────────────────────────────────────────

    /// <param name="discoveredWaypoints">Room ids of the shrines the character already found (saved
    /// by the host). Standing in a city discovers its shrine right away.</param>
    /// <param name="visitedFaces">Navmesh faces the character has walked on before (saved by the
    /// host; the world map reveals their labels). Faces the mesh doesn't have are dropped.</param>
    public SimPlayer AddPlayer(int id, Character character, Vector2 position, IEnumerable<int>? discoveredWaypoints = null,
                               IEnumerable<int>? visitedFaces = null)
    {
        var p = new SimPlayer(id, character, position, _mesh.FindFaceIndex(position));
        if (discoveredWaypoints != null)
            foreach (int room in discoveredWaypoints)
                if (Waypoints.InRoom(_waypoints, room) != null) p.DiscoveredMutable.Add(room);
        if (visitedFaces != null)
            foreach (int face in visitedFaces)
                if (face >= 0 && face < _mesh.Faces.Length) p.VisitedMutable.Add(face);
        _players[id] = p;
        _gridDirty = true;
        Visit(p);
        return p;
    }

    /// <summary>Takes a player out of the world; monsters forget them, and loot nobody left in
    /// the world may pick up is gone.</summary>
    public void RemovePlayer(int id)
    {
        if (!_players.Remove(id)) return;
        _gridDirty = true;
        ForgetPlayer(id);
        _drops.RemoveAll(d => !_players.Values.Any(p => CanLoot(p, d)));
    }

    private void ForgetPlayer(int id)
    {
        foreach (var list in _faceMonsters.Values)
            foreach (var m in list) m.Forget(id);
    }

    public SimPlayer? GetPlayer(int id) => _players.GetValueOrDefault(id);

    public IEnumerable<SimPlayer> Players => _players.Values;

    // NA4: players by grid cell, rebuilt on demand after anyone moved, joined or left.
    private readonly PlayerGrid _grid = new(Net.WorldMessages.PlayerInterestRadius);
    private bool _gridDirty = true;

    /// <summary>The players within <paramref name="radius"/> of <paramref name="at"/> (inclusive),
    /// found through a grid instead of a scan of everyone (NA4).</summary>
    public IEnumerable<SimPlayer> PlayersWithin(Vector2 at, float radius)
    {
        if (_gridDirty) { _grid.Rebuild(_players.Values); _gridDirty = false; }
        return _grid.Within(at, radius);
    }

    // ── Monsters ──────────────────────────────────────────────────────────────

    /// <summary>
    /// The monsters living on a face, spawning them on first request, at any time of day.
    /// </summary>
    public IReadOnlyList<SimMonster> MonstersOnFace(int face)
    {
        if (face < 0) return [];
        if (_faceMonsters.TryGetValue(face, out var existing)) return existing;

        var navFace = _mesh.Faces[face];

        var list = new List<SimMonster>();
        if (navFace.RoomId is int roomId && _roomById(roomId) is { HasMonsters: true } room)
            foreach (var s in MonsterSpawner.Spawn(_mesh, face, room, _rng))
            {
                var monster = new SimMonster(s.Template, s.Position, s.FaceIndex, ++_nextMonsterId);
                _monstersById[monster.Id] = monster;
                list.Add(monster);
            }

        _faceMonsters[face] = list;
        return list;
    }

    // ── Intents ───────────────────────────────────────────────────────────────

    /// <summary>Manual movement direction for the next ticks (zero to stop). Moving by hand cancels
    /// auto-attack, as before; a skill the player is walking toward still takes priority.</summary>
    public void SetMoveDirection(int id, Vector2 direction)
    {
        if (!_players.TryGetValue(id, out var p)) return;
        p.MoveDirection = direction.LengthSquared() > 0.0001f ? Vector2.Normalize(direction) : Vector2.Zero;
        if (p.MoveDirection != Vector2.Zero) p.AutoAttacking = false;
    }

    /// <summary>Sets <paramref name="id"/>'s loot master (MP5; the host decides; null: every member
    /// may pick up the party's loot). The loot master alone picks up the party's drops.</summary>
    public void SetLootMaster(int id, int? lootMaster)
    {
        if (_players.TryGetValue(id, out var p)) p.LootMasterId = lootMaster;
    }

    /// <summary>Puts the player in a party (or none). The host keeps the parties; the sim uses them
    /// for kill credit, loot and group skills (P4).</summary>
    public void SetParty(int id, int? partyId)
    {
        if (!_players.TryGetValue(id, out var p)) return;
        p.PartyId = partyId;
        if (partyId is null) p.LootMasterId = null;
    }

    /// <summary>The other members of <paramref name="p"/>'s party on its face (none without a party).</summary>
    private IEnumerable<SimPlayer> PartyOnFace(SimPlayer p, int face)
        => p.PartyId is not int party ? []
         : _players.Values.Where(o => o != p && o.PartyId == party && o.Face == face);

    /// <summary>Whether a living monster is after the player (healers refuse mid-fight).</summary>
    public bool IsInCombat(int id)
        => _players.TryGetValue(id, out var p) && !p.IsDead
           && MonstersOnFace(p.Face).Any(m => m.IsAlive && m.State == MonsterAiState.Aggroed && m.TargetId == id);

    /// <summary>The room the player stands in, if any.</summary>
    public int? RoomOf(int id)
        => _players.TryGetValue(id, out var p) && p.Face >= 0 ? _mesh.Faces[p.Face].RoomId : null;

    /// <summary>A monster by its <see cref="SimMonster.Id"/>, if it has been spawned.</summary>
    public SimMonster? FindMonster(int monsterId) => _monstersById.GetValueOrDefault(monsterId);

    /// <summary>Targets a monster by id (null or unknown: no target), for network intents.</summary>
    public void SetTarget(int id, int? monsterId)
        => SetTarget(id, monsterId is int mid ? FindMonster(mid) : null);

    public void SetTarget(int id, SimMonster? target)
    {
        if (_players.TryGetValue(id, out var p) && !p.IsDead) p.Target = target;
    }

    /// <summary>Starts auto-attacking the current target, first swing right away.</summary>
    public void StartAutoAttack(int id)
    {
        if (!_players.TryGetValue(id, out var p) || p.IsDead) return;
        p.AutoAttacking   = true;
        p.AutoAttackTimer = 0f;
    }

    public void StopAutoAttack(int id)
    {
        if (_players.TryGetValue(id, out var p)) p.AutoAttacking = false;
    }

    /// <summary>
    /// Uses a skill: casts it now if possible, or (single-target, out of range) queues it and walks
    /// toward the target, casting on arrival.
    /// </summary>
    public SkillUse UseSkill(int id, Skill skill)
    {
        if (!_players.TryGetValue(id, out var p) || p.IsDead) return SkillUse.Unavailable;
        if (CombatRules.IsStunned(p.Character))  return SkillUse.Stunned;
        if (CombatRules.IsSilenced(p.Character)) return SkillUse.Silenced;
        if (p.CooldownsMutable.ContainsKey(skill.Id)) return SkillUse.NotReady;
        if (p.Character.CurrentMana < skill.ManaCost) return SkillUse.NotEnoughMana;

        if (skill.Target == SkillTarget.SingleEnemy)
        {
            if (p.Target is not { IsAlive: true } target) return SkillUse.NoTarget;
            if (!CanReach(p, target, CombatRules.SkillRange(skill, p.Character)))
            {
                p.PendingSkill = skill;
                p.AutoMoving   = true;
                return SkillUse.Queued;
            }
            ExecuteSkill(p, skill, target);
            return SkillUse.Cast;
        }

        ExecuteSkill(p, skill, null);
        return SkillUse.Cast;
    }

    /// <summary>Moves the player instantly (fast travel), dropping target and auto-attack. The
    /// frontend handles what entering the new face means for it.</summary>
    public void Teleport(int id, Vector2 position)
    {
        if (!_players.TryGetValue(id, out var p)) return;
        p.Position      = position;
        _gridDirty      = true;
        p.Face          = _mesh.FindFaceIndex(position);
        p.MoveDirection = Vector2.Zero;
        p.ClearCombat();
        Visit(p);
    }

    /// <summary>
    /// Fast travel: a living player standing at a shrine (which discovers it) goes to the shrine in
    /// <paramref name="roomId"/>, if it has discovered that one. The realm runs this, so travel can't
    /// be faked.
    /// </summary>
    public TravelResult TravelTo(int id, int roomId)
    {
        if (!_players.TryGetValue(id, out var p) || p.IsDead) return TravelResult.Unavailable;
        if (Waypoints.Near(_waypoints, p.Position) is not { } here) return TravelResult.NotAtWaypoint;
        Discover(p, here);
        if (Waypoints.InRoom(_waypoints, roomId) is not { } dest || !p.DiscoveredMutable.Contains(roomId))
            return TravelResult.NotDiscovered;
        if (Waypoints.TravelSpot(_mesh, dest) is not { } spot) return TravelResult.Unavailable;

        Teleport(id, spot);
        _events.Add(new TravelledEvent(p.Id, dest));
        return TravelResult.Travelled;
    }

    /// <summary>Brings a dead player back at the nearest shrine it has discovered (or the world
    /// origin), the respawn rule offline and online share.</summary>
    public void RespawnAtNearestWaypoint(int id)
    {
        if (!_players.TryGetValue(id, out var p) || !p.IsDead) return;
        var known = _waypoints.Where(w => p.DiscoveredMutable.Contains(w.RoomId)).Select(w => w.Position);
        var spot = SpawnLocator.ResolveRespawn(_mesh, p.Position, known,
            roomId => roomId is not int r || _roomById(r) is not { } room || _canEnter(p.Character, room));
        Respawn(id, spot);
    }

    /// <summary>The player stands on a face: it's visited, and a city there discovers its shrine.</summary>
    private void Visit(SimPlayer p)
    {
        if (p.Face >= 0) p.VisitedMutable.Add(p.Face);
        DiscoverWaypointOnFace(p);
    }

    private void DiscoverWaypointOnFace(SimPlayer p)
    {
        if (p.Face >= 0 && Waypoints.InRoom(_waypoints, _mesh.Faces[p.Face].RoomId) is { } wp) Discover(p, wp);
    }

    private void Discover(SimPlayer p, Waypoint wp)
    {
        if (p.DiscoveredMutable.Add(wp.RoomId)) _events.Add(new WaypointDiscoveredEvent(p.Id, wp));
    }

    /// <summary>Brings a dead player back at <paramref name="position"/> with full HP and MP.
    /// Monsters forget them (others' fights go on), so nobody re-engages instantly.</summary>
    public void Respawn(int id, Vector2 position)
    {
        if (!_players.TryGetValue(id, out var p)) return;
        p.IsDead = false;
        p.Character.ActiveEffects.Clear();
        p.EffectTickTimer = 0f;
        p.Character.CurrentHealth = p.Character.MaxHealth;
        p.Character.CurrentMana   = p.Character.MaxMana;
        Teleport(id, position);
        p.Yaw = 0f;
        ForgetPlayer(id);
    }

    // ── Ground loot ───────────────────────────────────────────────────────────

    /// <summary>How close (world units) a player must stand to pick up loot.</summary>
    public const float PickupRange = 3f;
    /// <summary>Drops a player may pick up at most; past that the oldest goes first.</summary>
    public const int MaxDropsPerPlayer = 30;
    /// <summary>Seconds a drop lies on the ground before it vanishes.</summary>
    public const float DropLifetime = 300f;

    /// <summary>The loot on the ground <paramref name="id"/> may pick up (and so sees).</summary>
    public IReadOnlyList<GroundDrop> DropsOf(int id)
        => _players.TryGetValue(id, out var p) ? _drops.Where(d => CanLoot(p, d)).ToList() : [];

    /// <summary>
    /// Whether <paramref name="p"/> may pick up <paramref name="d"/>. A player's drop: only them. A
    /// party's: while the party exists, its members from the kill, or only its loot master when it
    /// has one; once it's gone, any of the members from the kill. Nobody outside ever.
    /// </summary>
    private bool CanLoot(SimPlayer p, GroundDrop d)
    {
        if (d.PartyId is not int party || !_players.Values.Any(o => o.PartyId == party))
            return d.Owners.Contains(p.Id);
        if (p.PartyId != party) return false;
        return p.LootMasterId is int master ? master == p.Id : d.Owners.Contains(p.Id);
    }

    /// <summary>Whether loot the player may pick up lies within <see cref="PickupRange"/>.</summary>
    public bool IsNearLoot(int id)
        => _players.TryGetValue(id, out var p) && !p.IsDead && _drops.Any(d => InReach(p, d));

    /// <summary>
    /// Picks up the loot within reach the player may take, as much as fits (all-or-nothing per
    /// item). What doesn't fit stays on the ground. A dead player picks up nothing.
    /// </summary>
    public PickupResult PickUpLoot(int id)
    {
        if (!_players.TryGetValue(id, out var p) || p.IsDead) return PickupResult.Nothing;
        var near = _drops.Where(d => InReach(p, d)).ToList();
        if (near.Count == 0) return PickupResult.Nothing;

        var picked = new List<Item>();
        bool full = false;
        foreach (var drop in near)
        {
            foreach (var item in drop.Items.ToList())
            {
                int count = item.StackSize;   // AddItem drains StackSize while merging into stacks
                if (p.Character.Inventory.AddItem(item, p.Character))
                {
                    var copy = item.CloneOne();
                    copy.StackSize = count;
                    picked.Add(copy);
                    drop.Items.Remove(item);
                }
                else full = true;
            }
            if (drop.Items.Count == 0) _drops.Remove(drop);
        }
        var lines = picked.GroupBy(i => i.Name)
                          .Select(g => new Net.LootLine(g.Key, g.Sum(i => Math.Max(1, i.StackSize)))).ToList();
        return new PickupResult(true, lines, full);
    }

    private bool InReach(SimPlayer p, GroundDrop d)
        => Vector2.Distance(p.Position, d.Position) <= PickupRange && CanLoot(p, d);

    private GroundDrop Drop(Vector2 at, List<Item> items, int? partyId, IReadOnlyCollection<int> owners)
    {
        var drop = new GroundDrop(++_nextDropId, at, items, partyId, owners, DropLifetime);
        _drops.Add(drop);
        foreach (int owner in owners)
        {
            var theirs = _drops.Where(d => d.Owners.Contains(owner)).ToList();
            if (theirs.Count > MaxDropsPerPlayer) _drops.Remove(theirs[0]);
        }
        return drop;
    }

    private void AgeDrops(float dt)
    {
        foreach (var d in _drops) d.ExpiresIn -= dt;
        _drops.RemoveAll(d => d.ExpiresIn <= 0f);
    }

    // ── Tick ──────────────────────────────────────────────────────────────────

    /// <summary>Advances the world by <paramref name="dt"/> seconds.</summary>
    public void Tick(float dt)
    {
        foreach (var p in _players.Values)
            if (!p.IsDead) StepPlayer(p, dt);

        // Monsters advance where a living player stands and in the rooms next to it (already spawned
        // and alive when someone walks in); the players on a monster's own face are its targets.
        foreach (var face in ActiveFaces().ToList())
            StepMonsters(face, dt);

        foreach (var p in _players.Values)
        {
            // Drop a target only once it's fully gone (not just respawning).
            if (p.Target is { IsAlive: false, IsRespawning: false }) { p.Target = null; p.AutoAttacking = false; }

            foreach (var key in p.CooldownsMutable.Keys.ToList())
                if ((p.CooldownsMutable[key] -= dt) <= 0f) p.CooldownsMutable.Remove(key);

            TickPlayerEffects(p, dt);
            RegenMana(p, dt);
        }
        AgeDrops(dt);
    }

    /// <summary>The faces whose monsters are loaded and advancing: every living player's face and
    /// its neighbours.</summary>
    public IEnumerable<int> ActiveFaces()
        => _players.Values.Where(p => !p.IsDead && p.Face >= 0).SelectMany(p => _mesh.WithNeighbours(p.Face)).Distinct();

    /// <summary>Whether <paramref name="p"/> can hit <paramref name="m"/> from where it stands at
    /// <paramref name="range"/>: in range and on the monster's own face (a monster can't follow a
    /// player out of its room, so nobody fights it from across the border).</summary>
    private static bool CanReach(SimPlayer p, SimMonster m, float range)
        => p.Face == m.SpawnFace && Vector2.Distance(p.Position, m.Position) <= range;

    /// <summary>Returns and clears everything that happened since the last call.</summary>
    public IReadOnlyList<SimEvent> DrainEvents()
    {
        var copy = _events.ToArray();
        _events.Clear();
        return copy;
    }

    // ── Player step ───────────────────────────────────────────────────────────

    private void StepPlayer(SimPlayer p, float dt)
    {
        // Stunned (a Lib effect): the player loses their turns, so no moving, attacking or casting.
        if (CombatRules.IsStunned(p.Character)) return;

        // Priority: walking toward a queued skill > manual movement > auto-attack approach.
        if (p.AutoMoving && p.Target is { IsAlive: true } target && p.PendingSkill is { } pending)
        {
            if (CanReach(p, target, CombatRules.SkillRange(pending, p.Character)))
            {
                // Silenced on the way (a Lib effect): the queued skill fizzles, the attack goes on.
                if (!CombatRules.IsSilenced(p.Character)) ExecuteSkill(p, pending, target);
                p.AutoMoving      = false;
                p.PendingSkill    = null;
                p.AutoAttacking   = true;
                p.AutoAttackTimer = CombatRules.AutoAttackInterval; // brief pause after the skill
            }
            else Move(p, Vector2.Normalize(target.Position - p.Position), dt);
            return;
        }

        p.AutoMoving   = false;
        p.PendingSkill = null;

        if (p.MoveDirection != Vector2.Zero)
        {
            Move(p, p.MoveDirection, dt);
        }
        else if (p.AutoAttacking && p.Target is { IsAlive: true } t)
        {
            if (!CanReach(p, t, CombatRules.AttackRange(p.Character)))
                Move(p, Vector2.Normalize(t.Position - p.Position), dt);
            else if ((p.AutoAttackTimer -= dt) <= 0f)
            {
                AutoAttack(p, t);
                p.AutoAttackTimer = CombatRules.AutoAttackInterval;
            }
        }
    }

    private void Move(SimPlayer p, Vector2 dir, float dt)
    {
        var step = Movement.Step(_mesh, _roomById, _canEnter, p.Character, p.Position, p.Face, dir, dt,
                                 CanEnterFace is { } gate ? f => gate(p.Id, f) : null);
        if (!step.Moved)
        {
            if (step.Denied != null) _events.Add(new MoveDeniedEvent(p.Id, step.Denied));
            return;
        }
        if (step.Face != p.Face)
        {
            _events.Add(new FaceChangedEvent(p.Id, p.Face, step.Face));
            p.Face = step.Face;
            Visit(p);
        }
        p.Position = step.Position;
        _gridDirty = true;
        p.Yaw      = step.Yaw;
    }

    // ── Combat ────────────────────────────────────────────────────────────────
    // Lib's fight rules in real time (see CombatRules): basic attacks roll hit/dodge, damage, block
    // and crit; skills always hit and carry Lib's data-driven effects; effects tick once per combat
    // turn; monsters roll their attacks against the player's evasion and Instinct.

    private void AutoAttack(SimPlayer p, SimMonster target)
    {
        target.AddThreat(p.Id, CombatRules.AttackThreat);   // before the damage: a dead monster takes none
        var (dmg, crit) = CombatRules.AutoAttack(p.Character, target.Data, _rng);
        if (dmg <= 0) { _events.Add(new MissedEvent(p.Id, target)); return; }

        target.Data.TakeDamage(dmg);
        target.AddDamage(p.Id, dmg);
        _events.Add(new MonsterDamagedEvent(p.Id, target, dmg, DamageSource.AutoAttack, crit));
        if (!target.IsAlive)
        {
            Kill(p, target);
            p.Target        = null;
            p.AutoAttacking = false;
        }
    }

    private void ExecuteSkill(SimPlayer p, Skill skill, SimMonster? singleTarget)
    {
        p.Character.CurrentMana = Math.Max(0, p.Character.CurrentMana - skill.ManaCost);
        p.CooldownsMutable[skill.Id] = CombatRules.SkillCooldown(skill);
        SkillLevelingService.GrantUsage(p.Character, skill.Id);
        _events.Add(new SkillCastEvent(p.Id, skill));

        // Who the skill's "Target" effects land on: the monsters it hit, or for self/ally skills the
        // allies: the caster, plus (P4) for AllAllies skills the living party members within
        // AoeRadius. SingleAlly stays on the caster until allies can be targeted.
        var hit = new List<SimMonster>();
        int damageDealt = 0;
        var allies = new List<SimPlayer> { p };
        if (skill.Target == SkillTarget.AllAllies)
            allies.AddRange(PartyOnFace(p, p.Face).Where(o => !o.IsDead
                && Vector2.Distance(o.Position, p.Position) <= CombatRules.AoeRadius));

        switch (skill.Target)
        {
            case SkillTarget.SingleEnemy:
                if (singleTarget is { IsAlive: true } && !skill.IsHealing)
                {
                    damageDealt += SkillHit(p, skill, singleTarget, DamageSource.Skill);
                    hit.Add(singleTarget);
                }
                break;

            case SkillTarget.AllEnemies:
                if (skill.IsHealing) break;
                foreach (var m in MonstersOnFace(p.Face).Where(m => m.IsAlive).ToList())
                {
                    if (Vector2.Distance(p.Position, m.Position) > CombatRules.AoeRadius) continue;
                    damageDealt += SkillHit(p, skill, m, DamageSource.AreaSkill);
                    hit.Add(m);
                }
                if (hit.Count > 0) _events.Add(new AreaHitEvent(p.Id, damageDealt, hit.Count));
                break;

            default: // Self, SingleAlly, AllAllies
                // Lib: every skill draws aggro. Here: from the monsters already fighting the caster.
                foreach (var m in MonstersOnFace(p.Face))
                    if (m.IsAlive && (m.TargetId == p.Id || m.Threat.ContainsKey(p.Id)))
                        m.AddThreat(p.Id, CombatRules.SkillThreat(skill));
                foreach (var ally in allies)
                {
                    if (LastingBuff.From(skill, p.Character.Name) is { } lasting)
                        ally.Character.ApplyLastingBuff(lasting);
                    if (skill.IsHealing)
                    {
                        // The caster's healing power, on each ally.
                        int heal = Math.Min(CombatRules.HealAmount(p.Character, skill),
                                            ally.Character.MaxHealth - ally.Character.CurrentHealth);
                        ally.Character.Heal(heal);
                        _events.Add(new HealedEvent(ally.Id, heal));
                    }
                }
                break;
        }

        bool onEnemies = skill.Target is SkillTarget.SingleEnemy or SkillTarget.AllEnemies;
        foreach (var (entry, effect) in CombatRules.CreateEffects(p.Character, skill))
        {
            if (CombatRules.IsInstant(effect))
            {
                // Once per cast, from all the damage it dealt.
                if (damageDealt <= 0) continue;
                int amount = CombatRules.InstantAmount(effect, damageDealt);
                if (effect.Type == EffectType.LifeSteal)
                    _events.Add(new HealedEvent(p.Id, p.Character.Heal(amount)));
                else
                    _events.Add(new ManaRestoredEvent(p.Id, p.Character.RestoreMana(amount)));
                continue;
            }

            if (entry.ApplyTo != EffectTarget.Target)
            {
                ApplyEffect(p, p.Character, null, effect);
                continue;
            }
            if (!onEnemies)
            {
                for (int i = 0; i < allies.Count; i++)
                    ApplyEffect(p, allies[i].Character, null, i == 0 ? effect : CloneEffect(effect));
                continue;
            }
            for (int i = 0; i < hit.Count; i++)
            {
                if (!hit[i].IsAlive) continue;
                // Each monster needs its own instance: durations tick per host.
                var instance = i == 0 ? effect : CloneEffect(effect);
                ApplyEffect(p, hit[i].Data, hit[i], instance);
            }
        }

        foreach (var m in hit)
            if (!m.IsAlive)
            {
                Kill(p, m);
                if (p.Target == m) { p.Target = null; p.AutoAttacking = false; }
            }
    }

    /// <summary>One skill hit on a monster (Lib: skills always hit). The kill is handled by the
    /// caller once the skill's effects are resolved.</summary>
    private int SkillHit(SimPlayer p, Skill skill, SimMonster m, DamageSource source)
    {
        m.AddThreat(p.Id, CombatRules.SkillThreat(skill));
        int dmg = CombatRules.SkillDamage(p.Character, skill, m.Data);
        m.Data.TakeDamage(dmg);
        m.AddDamage(p.Id, dmg);
        _events.Add(new MonsterDamagedEvent(p.Id, m, dmg, source));
        return dmg;
    }

    private void ApplyEffect(SimPlayer source, CombatEntity host, SimMonster? monster, ActiveEffect effect)
    {
        EffectProcessor.Apply(host, effect);
        if (monster != null) monster.EffectSourceId = source.Id;
        _events.Add(new EffectAppliedEvent(source.Id, monster, effect));
    }

    private static ActiveEffect CloneEffect(ActiveEffect e) => new()
    {
        DefinitionId        = e.DefinitionId,
        Name                = e.Name,
        Type                = e.Type,
        TurnsRemaining      = e.TurnsRemaining,
        Magnitude           = e.Magnitude,
        StatName            = e.StatName,
        SourceSkillId       = e.SourceSkillId,
        SourceCharacterName = e.SourceCharacterName,
    };

    /// <summary>
    /// Pays everyone who fought the monster (P3), Lib's group rule: each living one gets the full
    /// XP and quest credit; dead ones the quest credit only, as in Lib. "Fought" means holding
    /// threat on it, standing on its face, or being in a party with such a player on that face.
    /// The loot is rolled once and dropped where it died, owned by whoever dealt the most damage
    /// (<see cref="LootOwners"/>); everyone credited learns what dropped for them.
    /// </summary>
    private void Kill(SimPlayer killer, SimMonster m)
    {
        int? roomId = m.SpawnFace >= 0 ? _mesh.Faces[m.SpawnFace].RoomId : null;
        var loot = KillRewards.RollLoot(m.Data);
        GroundDrop? drop = null;
        if (loot.Count > 0)
        {
            var (party, owners) = LootOwners(killer, m);
            drop = Drop(m.Position, loot, party, owners);
        }
        var lines = KillSummary.Lines(loot);

        foreach (var p in KillCredit(killer, m))
        {
            var reward = p.IsDead ? KillRewards.GrantQuestCredit(p.Character, m.Data, roomId)
                                  : KillRewards.Grant(p.Character, m.Data, roomId, p.XpBonus);
            IReadOnlyList<Net.LootLine> yours = [];
            string? master = null;
            if (drop != null && CanLoot(p, drop)) yours = lines;
            else if (drop != null && drop.PartyId is int dp && p.PartyId == dp && p.LootMasterId is int lm
                     && _players.TryGetValue(lm, out var lootMaster))
                master = lootMaster.Character.Name;                       // the loot master's to pick up
            _events.Add(new MonsterKilledEvent(p.Id, m, reward, yours, master));
        }

        // Everyone else fighting it loses it as a target too; otherwise they'd keep swinging at a
        // corpse until it respawns. (The killer's own state is handled by the caller, per attack type.)
        foreach (var other in _players.Values)
            if (other != killer && other.Target == m) { other.Target = null; other.AutoAttacking = false; }
    }

    /// <summary>
    /// Who owns a kill's loot: the party (members' damage added up) or player without one that
    /// dealt the most damage; a tie goes to the killer's side. A party's owners are its members in
    /// the world now; damage by players who left the world doesn't count.
    /// </summary>
    private (int? Party, List<int> Owners) LootOwners(SimPlayer killer, SimMonster m)
    {
        static (bool, int) Side(SimPlayer p) => p.PartyId is int party ? (true, party) : (false, p.Id);
        var totals = new Dictionary<(bool, int), long>();
        foreach (var (id, dmg) in m.DamageBy)
            if (_players.TryGetValue(id, out var p))
                totals[Side(p)] = totals.GetValueOrDefault(Side(p)) + dmg;

        var best = Side(killer);
        long top = totals.GetValueOrDefault(best);
        foreach (var (side, sum) in totals)
            if (sum > top) (best, top) = (side, sum);

        return best is (true, int partyId)
            ? (partyId, _players.Values.Where(p => p.PartyId == partyId).Select(p => p.Id).ToList())
            : (null, [best.Item2]);
    }

    /// <summary>The killer first, then everyone else with threat on <paramref name="m"/> who is
    /// still in the world on its face, then (P4, Lib's party rule) the party members of any of
    /// them who stand on its face too, whether they hit it or not.</summary>
    private List<SimPlayer> KillCredit(SimPlayer killer, SimMonster m)
    {
        var credit = new List<SimPlayer> { killer };
        foreach (int id in m.Threat.Keys)
            if (id != killer.Id && _players.TryGetValue(id, out var p) && p.Face == m.SpawnFace)
                credit.Add(p);
        foreach (var fighter in credit.ToList())
            foreach (var member in PartyOnFace(fighter, m.SpawnFace))
                if (!credit.Contains(member)) credit.Add(member);
        return credit;
    }

    // ── Effects ───────────────────────────────────────────────────────────────

    /// <summary>True once per <see cref="CombatRules.CombatTurn"/> while <paramref name="host"/>
    /// has effects: time for one Lib effect tick. The timer starts with the first effect, so a
    /// fresh effect gets a full turn before it first acts.</summary>
    private static bool EffectTurnDue(CombatEntity host, ref float timer, float dt)
    {
        if (host.ActiveEffects.Count == 0) { timer = 0f; return false; }
        timer += dt;
        if (timer < CombatRules.CombatTurn) return false;
        timer -= CombatRules.CombatTurn;
        return true;
    }

    private void TickMonsterEffects(SimMonster m, float dt)
    {
        if (!m.IsAlive || !EffectTurnDue(m.Data, ref m.EffectTickTimer, dt)) return;

        int before = m.Data.CurrentHealth;
        EffectProcessor.Tick(m.Data);
        int lost = before - m.Data.CurrentHealth;
        if (lost <= 0) return;

        var source = m.EffectSourceId is int sid ? _players.GetValueOrDefault(sid) : null;
        if (source == null) return;
        if (m.IsAlive) m.AddThreat(source.Id, CombatRules.PoisonTickThreat);
        m.AddDamage(source.Id, lost);
        _events.Add(new MonsterDamagedEvent(source.Id, m, lost, DamageSource.Poison));
        if (!m.IsAlive)
        {
            Kill(source, m);
            if (source.Target == m) { source.Target = null; source.AutoAttacking = false; }
        }
    }

    private void TickPlayerEffects(SimPlayer p, float dt)
    {
        if (p.IsDead || !EffectTurnDue(p.Character, ref p.EffectTickTimer, dt)) return;

        int before = p.Character.CurrentHealth;
        EffectProcessor.Tick(p.Character);
        int change = p.Character.CurrentHealth - before;
        if (change > 0) _events.Add(new HealedEvent(p.Id, change));
        if (p.Character.CurrentHealth <= 0) PlayerDies(p);
    }

    // ── Monsters step ─────────────────────────────────────────────────────────

    private void StepMonsters(int face, float dt)
    {
        var onFace = _players.Values.Where(p => !p.IsDead && p.Face == face).ToList();
        var targets = onFace.Select(p => new AiTarget(p.Id, p.Position)).ToList();

        foreach (var m in MonstersOnFace(face))
        {
            m.Update(dt, targets, _mesh, targetId => MonsterAttacks(targetId, m));
            TickMonsterEffects(m, dt);
        }
    }

    private void MonsterAttacks(int playerId, SimMonster m)
    {
        if (!_players.TryGetValue(playerId, out var p) || p.IsDead) return;

        int dmg = CombatRules.MonsterAttack(m.Data, p.Character, _rng);
        if (dmg <= 0) { _events.Add(new DodgedEvent(p.Id, m)); return; }

        p.Character.TakeDamage(dmg);
        _events.Add(new PlayerHitEvent(p.Id, m, dmg));
        if (p.Character.CurrentHealth <= 0) PlayerDies(p);
    }

    private void PlayerDies(SimPlayer p)
    {
        // Once, even if several monsters land killing blows in the same tick (the old code
        // applied the death XP penalty again for each).
        if (p.IsDead) return;
        p.IsDead = true;
        p.ClearCombat();
        p.MoveDirection = Vector2.Zero;
        p.CooldownsMutable.Clear();
        p.Character.ActiveEffects.Clear();
        p.EffectTickTimer = 0f;
        p.Character.ApplyDeathXpPenalty();
        _events.Add(new PlayerDiedEvent(p.Id));
    }

    private static void RegenMana(SimPlayer p, float dt)
    {
        // Out of combat only: alive and no target.
        if (p.IsDead || p.Target != null) { p.ManaRegenTimer = 0f; return; }

        p.ManaRegenTimer += dt;
        if (p.ManaRegenTimer < CombatRules.ManaRegenInterval) return;
        p.ManaRegenTimer -= CombatRules.ManaRegenInterval;
        p.Character.CurrentMana = Math.Min(p.Character.MaxMana, p.Character.CurrentMana + CombatRules.ManaRegenAmount(p.Character));
    }
}
