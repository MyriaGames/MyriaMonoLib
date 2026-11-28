namespace Myria.Mono.Lib.Net;

// The Mono realm's game connection (P2, option A): what the client sends and what the realm
// sends back over SignalR. Shared by both, so they always agree. The client only sends intents;
// the realm runs the WorldSim and answers with snapshots, events and character updates.

/// <summary>Hub path and method names (strings on the wire; kept in one place).</summary>
public static class WorldHubNames
{
    public const string Path = "/hubs/world";

    // Client → realm
    public const string EnterWorld     = nameof(EnterWorld);
    public const string Input          = nameof(Input);
    public const string SetTarget      = nameof(SetTarget);
    public const string StartAutoAttack = nameof(StartAutoAttack);
    public const string StopAutoAttack = nameof(StopAutoAttack);
    public const string UseSkill       = nameof(UseSkill);
    public const string Respawn        = nameof(Respawn);
    public const string TravelTo       = nameof(TravelTo);
    public const string LeaveWorld     = nameof(LeaveWorld);

    // Client → realm, non-combat actions (P4): Actions.CharacterActions run on the realm's
    // character. Each answers an ActionReply<T> with the Lib result type.
    public const string Gather       = nameof(Gather);
    public const string Craft        = nameof(Craft);
    public const string Upgrade      = nameof(Upgrade);
    public const string Buy          = nameof(Buy);
    public const string Sell         = nameof(Sell);
    public const string AcceptQuest  = nameof(AcceptQuest);
    public const string TurnInQuest  = nameof(TurnInQuest);
    public const string Equip        = nameof(Equip);
    public const string Unequip      = nameof(Unequip);
    public const string ChangeClass  = nameof(ChangeClass);
    public const string SetActiveJob = nameof(SetActiveJob);
    public const string Heal         = nameof(Heal);

    // Realm → client
    public const string Snapshot  = nameof(Snapshot);
    public const string Events    = nameof(Events);
    public const string Character = nameof(Character);
    public const string Kicked    = nameof(Kicked);
}

/// <summary>Answer to EnterWorld. On success the character as the realm has it (Lib save JSON),
/// where it stands, and the world's time of day.</summary>
public sealed record EnterWorldResult(bool Ok, string? Error, string? CharacterJson,
                                      float X, float Z, float TimeOfDay)
{
    public static EnterWorldResult Fail(string error) => new(false, error, null, 0, 0, 0);
}

/// <summary>Error codes in <see cref="EnterWorldResult.Error"/>.</summary>
public static class EnterWorldErrors
{
    public const string NotFound        = "not_found";
    public const string Banned          = "banned";
    public const string AlreadyInWorld  = "already_in_world";
}

/// <summary>Why the realm threw a player out of the world (payload of <see cref="WorldHubNames.Kicked"/>).</summary>
public static class KickReasons
{
    public const string Kicked         = "kicked";
    public const string Banned         = "banned";
    public const string SessionRevoked = "session_revoked";
    public const string AccountDeleted = "account_deleted";
    public const string AccountRenamed = "account_renamed";
}

/// <summary>
/// The realm's answer to a non-combat action (P4): the outcome, and the character as it is now
/// when the action changed it (Lib save JSON), so the client shows the new state together with
/// the result. Null after a refusal.
/// </summary>
public sealed record ActionReply<T>(T Result, string? CharacterJson);

/// <summary>Movement input: the direction the player holds (zero to stop), numbered so snapshots
/// can say which input they include (client-side prediction reconciles from there).</summary>
public sealed record InputMessage(int Seq, float DirX, float DirZ);

/// <summary>The local player as the realm sees it. <see cref="Waypoints"/>: room ids of the shrines
/// it has discovered (the realm owns discovery, travel and respawn).</summary>
public sealed record PlayerState(
    float X, float Z, float Yaw, int Face,
    int Hp, int MaxHp, int Mp, int MaxMp,
    bool Dead, int? TargetId, bool AutoAttacking,
    Dictionary<string, float> Cooldowns,
    List<string> Effects,
    List<int> Waypoints);

/// <summary>One monster on the player's face.</summary>
public sealed record MonsterState(
    int Id, int TemplateId, float X, float Z, float Yaw,
    int Hp, int MaxHp, int State, bool Stunned, bool Poisoned, float RespawnIn);

/// <summary>Another player near this one (P3): enough to draw them, name them and show their
/// health. <see cref="Class"/> is Lib's class id (<c>CharacterClass</c>).</summary>
public sealed record OtherPlayerState(
    int Id, string Name, string Class, int Level,
    float X, float Z, float Yaw, int Face,
    int Hp, int MaxHp, bool Dead, int? TargetId, bool Attacking);

/// <summary>The world around the player, sent 10 times a second: itself, the monsters on its face
/// and the other players within <see cref="WorldMessages.PlayerInterestRadius"/>.
/// <see cref="LastInputSeq"/> is the last movement input the realm has applied.</summary>
public sealed record WorldSnapshot(long Tick, float TimeOfDay, int LastInputSeq,
                                   PlayerState Self, List<MonsterState> Monsters,
                                   List<OtherPlayerState> Players);

/// <summary>Kinds of <see cref="NetEvent"/>; mirror the sim's events.</summary>
public enum NetEventKind
{
    MonsterDamaged, Missed, Dodged, EffectApplied, ManaRestored, AreaHit, Healed, SkillCast,
    MonsterKilled, PlayerHit, PlayerDied, MoveDenied, FaceChanged,
    WaypointDiscovered, Travelled,
}

/// <summary>
/// One sim event, flattened for the wire. Which fields mean something depends on
/// <see cref="Kind"/>: <see cref="MonsterId"/> for monster events, <see cref="Amount"/> for damage,
/// heals, mana, XP (kills) or the area total, <see cref="Count"/> for area hits and the room or face
/// ids, <see cref="Code"/> for the damage source, effect type or skill id, <see cref="Text"/> for an
/// effect's name. Kills carry what was looted and completed in <see cref="Items"/>/<see cref="Quests"/>.
/// </summary>
public sealed record NetEvent(
    NetEventKind Kind,
    int? MonsterId = null,
    long Amount = 0,
    int Count = 0,
    bool Crit = false,
    string? Code = null,
    string? Text = null,
    List<LootLine>? Items = null,
    List<string>? Quests = null,
    int Dropped = 0);

/// <summary>An item a kill gave: its name (a locale key or plain) and how many.</summary>
public sealed record LootLine(string Name, int Count);
