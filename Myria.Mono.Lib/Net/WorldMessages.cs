using Myria.Mono.Lib.Monsters;
using Myria.Mono.Lib.Simulation;

namespace Myria.Mono.Lib.Net;

/// <summary>
/// Turns the sim's state and events into the game connection's messages (WorldProtocol.cs; the realm's side of
/// the game connection). Pure functions over a <see cref="WorldSim"/>, so they're testable without
/// a server.
/// </summary>
public static class WorldMessages
{
    /// <summary>
    /// Interest management (P3): how far away other players are sent. Monsters are sent per face
    /// (the player's own and its neighbours'; they never leave theirs), players by distance,
    /// so someone walking up from the next face is seen before they step over. Well beyond the
    /// fog in clear weather and far enough for a face's width.
    /// </summary>
    public const float PlayerInterestRadius = 80f;

    /// <summary>What <paramref name="player"/> sees: itself, the monsters on its face and the faces
    /// next to it, and the other
    /// players within <see cref="PlayerInterestRadius"/>, and its own loot on the ground.</summary>
    public static WorldSnapshot Snapshot(WorldSim sim, SimPlayer player, long tick, float timeOfDay, int lastInputSeq)
    {
        var c = player.Character;
        var self = new PlayerState(
            player.Position.X, player.Position.Y, player.Yaw, player.Face,
            c.CurrentHealth, c.MaxHealth, c.CurrentMana, c.MaxMana,
            player.IsDead, player.Target?.Id, player.AutoAttacking,
            new Dictionary<string, float>(player.Cooldowns),
            c.ActiveEffects.Select(e => e.DefinitionId).ToList(),
            player.DiscoveredWaypoints.Order().ToList());

        var monsters = sim.Mesh.WithNeighbours(player.Face).SelectMany(sim.MonstersOnFace).Select(m => Monster(m, sim)).ToList();
        var others = sim.PlayersWithin(player.Position, PlayerInterestRadius)
            .Where(o => o != player).OrderBy(o => o.Id)
            .Select(Other).ToList();
        var drops = sim.DropsOf(player.Id).Select(d => new GroundDropState(d.Id, d.Position.X, d.Position.Y)).ToList();
        return new WorldSnapshot(tick, timeOfDay, lastInputSeq, self, monsters, others, Drops: drops);
    }

    public static OtherPlayerState Other(SimPlayer p) => new(
        p.Id, p.Character.Name, p.Character.Class, p.Character.Level,
        p.Position.X, p.Position.Y, p.Yaw, p.Face,
        p.Character.CurrentHealth, p.Character.MaxHealth, p.IsDead, p.Target?.Id,
        p.AutoAttacking && p.Target is { IsAlive: true });

    public static MonsterState Monster(SimMonster m, WorldSim? sim = null) => new(
        m.Id, m.Data.Id, m.Position.X, m.Position.Y, m.Yaw,
        m.Data.CurrentHealth, m.Data.MaxHealth, (int)m.State, m.IsStunned, m.IsPoisoned,
        m.IsRespawning ? m.RespawnTimeRemaining : 0f,
        m.TargetId is int t ? sim?.GetPlayer(t)?.Character.Name : null, m.SpawnFace);

    /// <summary>The wire form of a sim event, or null for events the client doesn't need.</summary>
    public static NetEvent? Event(SimEvent e) => e switch
    {
        MonsterDamagedEvent d => new(NetEventKind.MonsterDamaged, d.Monster.Id, d.Damage, Crit: d.Crit, Code: d.Source.ToString()),
        MissedEvent m         => new(NetEventKind.Missed, m.Monster.Id),
        DodgedEvent d         => new(NetEventKind.Dodged, d.Monster.Id),
        EffectAppliedEvent fx => new(NetEventKind.EffectApplied, fx.Monster?.Id, Code: fx.Effect.Type.ToString(), Text: fx.Effect.Name),
        ManaRestoredEvent mr  => new(NetEventKind.ManaRestored, Amount: mr.Amount),
        AreaHitEvent a        => new(NetEventKind.AreaHit, Amount: a.TotalDamage, Count: a.Hits),
        HealedEvent h         => new(NetEventKind.Healed, Amount: h.Amount),
        SkillCastEvent s      => new(NetEventKind.SkillCast, Code: s.Skill.Id),
        MonsterKilledEvent k  => new(NetEventKind.MonsterKilled, k.Monster.Id, k.Reward.Xp,
                                     Items: k.Loot.ToList(),
                                     Quests: k.Reward.QuestsCompleted.Select(q => q.Name).ToList(),
                                     Text: k.LootMaster),
        PlayerHitEvent hit    => new(NetEventKind.PlayerHit, hit.Monster.Id, hit.Damage),
        PlayerDiedEvent       => new(NetEventKind.PlayerDied),
        MoveDeniedEvent md    => new(NetEventKind.MoveDenied, Count: md.Room.Id),
        FaceChangedEvent f    => new(NetEventKind.FaceChanged, Count: f.ToFace, Amount: f.FromFace),
        WaypointDiscoveredEvent w => new(NetEventKind.WaypointDiscovered, Count: w.Waypoint.RoomId, Text: w.Waypoint.Name),
        TravelledEvent t      => new(NetEventKind.Travelled, Count: t.Waypoint.RoomId, Text: t.Waypoint.Name),
        _                     => null,
    };

    /// <summary>True for events after which the character itself changed in ways a snapshot doesn't
    /// carry (XP, level, inventory, quests), so the realm sends the character again.</summary>
    public static bool ChangesCharacter(SimEvent e) => e is MonsterKilledEvent or PlayerDiedEvent;

    /// <summary>True for events after which the realm should save soon (worth not losing on a crash).</summary>
    public static bool WorthSaving(SimEvent e) => e is WaypointDiscoveredEvent;
}
