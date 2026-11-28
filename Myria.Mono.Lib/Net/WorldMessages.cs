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
    /// <summary>What <paramref name="player"/> sees: itself and the monsters on its face.</summary>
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

        var monsters = sim.MonstersOnFace(player.Face).Select(Monster).ToList();
        return new WorldSnapshot(tick, timeOfDay, lastInputSeq, self, monsters);
    }

    public static MonsterState Monster(SimMonster m) => new(
        m.Id, m.Data.Id, m.Position.X, m.Position.Y, m.Yaw,
        m.Data.CurrentHealth, m.Data.MaxHealth, (int)m.State, m.IsStunned, m.IsPoisoned,
        m.IsRespawning ? m.RespawnTimeRemaining : 0f);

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
                                     Items: KillSummary.From(k.Reward).Loot.ToList(),
                                     Quests: k.Reward.QuestsCompleted.Select(q => q.Name).ToList(),
                                     Dropped: k.Reward.Dropped.Count),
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
