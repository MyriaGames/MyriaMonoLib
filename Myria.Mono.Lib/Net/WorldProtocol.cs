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
    public const string AbandonQuest = nameof(AbandonQuest);
    public const string Equip        = nameof(Equip);          // ItemRef, slot key or null
    public const string UseItem      = nameof(UseItem);        // ItemRef (a consumable)
    public const string Unequip      = nameof(Unequip);
    public const string ChangeClass  = nameof(ChangeClass);
    public const string SetActiveJob = nameof(SetActiveJob);
    public const string ChooseJob    = nameof(ChooseJob);      // job id, or null/"" to stop (jobs window)
    public const string AllocateStat = nameof(AllocateStat);   // "STR".."SPR", +1 or -1 (character window)
    public const string Heal         = nameof(Heal);
    public const string PickUpLoot   = nameof(PickUpLoot);   // ActionReply<PickupResult>

    // Client → realm, chat and parties (P4)
    public const string SendChat            = nameof(SendChat);
    public const string InviteToParty       = nameof(InviteToParty);
    public const string AcceptPartyInvite   = nameof(AcceptPartyInvite);
    public const string DeclinePartyInvite  = nameof(DeclinePartyInvite);
    public const string LeaveParty          = nameof(LeaveParty);
    public const string KickFromParty       = nameof(KickFromParty);
    public const string TransferPartyLeader = nameof(TransferPartyLeader);
    public const string SetLootMaster       = nameof(SetLootMaster);   // character name, or null: own rolls

    // Trading (MP5)
    public const string ProposeTrade    = nameof(ProposeTrade);     // character name
    public const string AcceptTrade     = nameof(AcceptTrade);
    public const string DeclineTrade    = nameof(DeclineTrade);
    public const string OfferTradeItem  = nameof(OfferTradeItem);   // ItemRef, quantity
    public const string RemoveTradeLine = nameof(RemoveTradeLine);  // index in the own offer
    public const string SetTradeGold    = nameof(SetTradeGold);     // bronze
    public const string ReadyTrade      = nameof(ReadyTrade);
    public const string CancelTrade     = nameof(CancelTrade);

    // Player shops (MP6)
    public const string OpenShop          = nameof(OpenShop);           // here (a city room)
    public const string CloseShop         = nameof(CloseShop);
    public const string DepositShopItem   = nameof(DepositShopItem);    // ItemRef, quantity
    public const string WithdrawShopItem  = nameof(WithdrawShopItem);   // line index, item id, quantity
    public const string SetShopPrice      = nameof(SetShopPrice);       // line index, item id, bronze (0: off sale)
    public const string BrowseShop        = nameof(BrowseShop);         // owner's character name
    public const string StopBrowsingShop  = nameof(StopBrowsingShop);
    public const string BuyFromShop       = nameof(BuyFromShop);        // owner, line index, item id, quantity

    // Guilds (MP7)
    public const string CreateGuild          = nameof(CreateGuild);          // tag, name
    public const string InviteToGuild        = nameof(InviteToGuild);        // character name (may be offline)
    public const string AcceptGuildInvite    = nameof(AcceptGuildInvite);    // invite id
    public const string DeclineGuildInvite   = nameof(DeclineGuildInvite);   // invite id
    public const string LeaveGuild           = nameof(LeaveGuild);
    public const string KickFromGuild        = nameof(KickFromGuild);        // character name
    public const string PromoteInGuild       = nameof(PromoteInGuild);       // character name
    public const string DemoteInGuild        = nameof(DemoteInGuild);        // character name
    public const string TransferGuildLeader  = nameof(TransferGuildLeader);  // character name
    public const string DisbandGuild         = nameof(DisbandGuild);
    public const string InviteRookieToGuild  = nameof(InviteRookieToGuild);  // character name (below level 20)
    public const string ApplyToGuild         = nameof(ApplyToGuild);         // guild tag or name, message (may be null)
    public const string ApproveGuildApplication = nameof(ApproveGuildApplication); // application id
    public const string RejectGuildApplication  = nameof(RejectGuildApplication);  // application id
    public const string SetGuildApplications = nameof(SetGuildApplications);  // true: open, false: invite only
    public const string BuyGuildHouse        = nameof(BuyGuildHouse);        // here (a city), from the treasury
    public const string FoundGuildBase       = nameof(FoundGuildBase);       // here (the wilds)
    public const string BuildGuildRoom       = nameof(BuildGuildRoom);       // GuildRoomType
    public const string SetGuildRoomRank     = nameof(SetGuildRoomRank);     // GuildRoomType, GuildRank
    public const string DonateToGuild        = nameof(DonateToGuild);        // bronze
    public const string EnterGuildHall       = nameof(EnterGuildHall);       // through the own guild's door nearby
    public const string LeaveGuildHall       = nameof(LeaveGuildHall);       // through the hall's door

    // Friends and blocks (MP8)
    public const string RequestFriend   = nameof(RequestFriend);    // character name (may be offline)
    public const string AcceptFriend    = nameof(AcceptFriend);     // the requester's name
    public const string RemoveFriend    = nameof(RemoveFriend);     // name: unfriend, decline or withdraw
    public const string BlockCharacter  = nameof(BlockCharacter);   // character name
    public const string UnblockCharacter = nameof(UnblockCharacter); // character name

    // Realm → client
    public const string Snapshot  = nameof(Snapshot);
    public const string Events    = nameof(Events);
    public const string Character = nameof(Character);
    public const string Kicked    = nameof(Kicked);
    public const string Chat        = nameof(Chat);          // ChatLine
    public const string PartyInvite = nameof(PartyInvite);   // the inviter's character name
    public const string TradeInvite = nameof(TradeInvite);   // the proposer's character name
    public const string Trade       = nameof(Trade);         // TradeState, or null when the trade ended
    public const string MyShop      = nameof(MyShop);        // ShopState of the own shop, or null: none
    public const string ShopView    = nameof(ShopView);      // ShopView being browsed, or null: closed
    public const string Guild       = nameof(Guild);         // GuildInfo: the own guild (or none) and invites
    public const string Friends     = nameof(Friends);       // FriendsInfo: friends, requests, blocks
}

/// <summary>Chat channels (P4). <see cref="Say"/> reaches the players you can see (within
/// <see cref="WorldMessages.PlayerInterestRadius"/>); <see cref="System"/> lines come from the realm.</summary>
public static class ChatChannels
{
    public const string Say     = "say";
    public const string Party   = "party";
    public const string Global  = "global";
    public const string Whisper = "whisper";
    public const string Guild   = "guild";     // MP7
    public const string System  = "system";

    public static bool IsSendable(string channel) => channel is Say or Party or Global or Whisper or Guild;
}

/// <summary>
/// One chat line (P4). Players' lines carry <see cref="From"/> and <see cref="Text"/>; a whisper
/// you sent comes back to you with <see cref="To"/> set. Realm notices are <see cref="ChatChannels.System"/>
/// lines with a <see cref="Code"/> (see <see cref="ChatCodes"/>) and its <see cref="Args"/>, so the
/// client words them in its own language.
/// </summary>
public sealed record ChatLine(string Channel, string? From, string Text, string? To = null,
                              string? Code = null, List<string>? Args = null);

/// <summary>Codes of the realm's system chat lines.</summary>
public static class ChatCodes
{
    public const string TooFast         = "too_fast";           // sending too many messages
    public const string NotOnline       = "not_online";         // {0}: name
    public const string NotInParty      = "not_in_party";
    public const string InviteSent      = "invite_sent";        // {0}: name
    public const string InviteDeclined  = "invite_declined";    // {0}: name
    public const string NoInvite        = "no_invite";
    public const string AlreadyInParty  = "already_in_party";   // {0}: name
    public const string PartyFull       = "party_full";
    public const string NotLeader       = "not_leader";
    public const string NotAMember      = "not_a_member";       // {0}: name
    public const string CantTargetSelf  = "cant_target_self";
    public const string Joined          = "joined";             // {0}: name
    public const string Left            = "left";               // {0}: name
    public const string Kicked          = "kicked";             // {0}: name
    public const string YouWereKicked   = "you_were_kicked";
    public const string NewLeader       = "new_leader";         // {0}: name
    public const string Disbanded       = "disbanded";
    public const string LootMasterSet   = "loot_master_set";    // {0}: name
    public const string LootMasterOff   = "loot_master_off";    // everyone rolls their own again

    // Trading (MP5)
    public const string TradeInviteSent = "trade_invite_sent";  // {0}: name
    public const string TradeDeclined   = "trade_declined";     // {0}: name
    public const string TradeNoInvite   = "trade_no_invite";
    public const string TradeBusy       = "trade_busy";         // {0}: name (already trading)
    public const string TradeSelfBusy   = "trade_self_busy";    // you're already trading
    public const string TradeTooFar     = "trade_too_far";      // {0}: name
    public const string TradeCancelled  = "trade_cancelled";    // {0}: who cancelled (or left)
    public const string TradeFailed     = "trade_failed";       // {0}: TradeRules reason
    public const string TradeRefused    = "trade_refused";      // {0}: TradeRules reason (an offer change)
    public const string TradeDone       = "trade_done";         // {0}: partner

    // Player shops (MP6)
    public const string ShopOpened      = "shop_opened";
    public const string ShopClosed      = "shop_closed";
    public const string ShopRefused     = "shop_refused";       // {0}: ShopRules reason
    public const string ShopSold        = "shop_sold";          // {0}: buyer, {1}: item name key, {2}: amount, {3}: price, {4}: fee (bronze)
    public const string ShopBought      = "shop_bought";        // {0}: item name key, {1}: amount, {2}: price (bronze), {3}: seller
    public const string ShopGone        = "shop_gone";          // {0}: owner (closed, or out of reach)

    // Guilds (MP7)
    public const string GuildRefused      = "guild_refused";      // {0}: GuildReasons code
    public const string GuildCreated      = "guild_created";      // {0}: guild name, {1}: tag
    public const string GuildInviteSent   = "guild_invite_sent";  // {0}: name
    public const string GuildInvited      = "guild_invited";      // {0}: guild name, {1}: tag, {2}: inviter
    public const string GuildInviteDeclined = "guild_invite_declined"; // {0}: name
    public const string GuildJoined       = "guild_joined";       // {0}: name
    public const string GuildLeft         = "guild_left";         // {0}: name
    public const string GuildKicked       = "guild_kicked";       // {0}: name
    public const string GuildYouWereKicked = "guild_you_were_kicked"; // {0}: guild name
    public const string GuildRankChanged  = "guild_rank_changed"; // {0}: name, {1}: GuildRank
    public const string GuildNewLeader    = "guild_new_leader";   // {0}: name
    public const string GuildDisbanded    = "guild_disbanded";    // {0}: guild name
    public const string NotInGuild        = "not_in_guild";
    public const string GuildApplied      = "guild_applied";      // {0}: guild name (to the applicant)
    public const string GuildApplication  = "guild_application";  // {0}: applicant (to the guild's officers)
    public const string GuildApplicationRejected = "guild_application_rejected"; // {0}: guild name
    public const string GuildApplications = "guild_applications"; // {0}: "open" or "closed"
    public const string GuildHallAcquired = "guild_hall_acquired"; // {0}: "House" or "Base"
    public const string GuildRoomBuilt    = "guild_room_built";   // {0}: GuildRoomType
    public const string GuildRoomRank     = "guild_room_rank";    // {0}: GuildRoomType, {1}: GuildRank
    public const string GuildDonated      = "guild_donated";      // {0}: name, {1}: bronze
    public const string GuildHallLeft     = "guild_hall_left";    // you were taken out (no longer allowed)

    // Friends and blocks (MP8)
    public const string FriendRefused     = "friend_refused";     // {0}: FriendReasons code
    public const string FriendRequestSent = "friend_request_sent"; // {0}: name
    public const string FriendRequested   = "friend_requested";   // {0}: name (to the one asked)
    public const string FriendAdded       = "friend_added";       // {0}: name (both sides)
    public const string FriendRemoved     = "friend_removed";     // {0}: name
    public const string FriendOnline      = "friend_online";      // {0}: name
    public const string FriendOffline     = "friend_offline";     // {0}: name
    public const string Blocked           = "blocked";            // {0}: name
    public const string Unblocked         = "unblocked";          // {0}: name
    public const string CantMessage       = "cant_message";       // {0}: name (it blocked you)
}

/// <summary>Why a friend or block request was refused (MP8); the client words them.</summary>
public static class FriendReasons
{
    public const string NoSuchCharacter = "no_such_character";   // also when it blocked you
    public const string Self            = "self";
    public const string AlreadyFriends  = "already_friends";     // or a request is already open
    public const string NoRequest       = "no_request";
    public const string NotFriends      = "not_friends";
    public const string AlreadyBlocked  = "already_blocked";
    public const string NotBlocked      = "not_blocked";
    public const string TooMany         = "too_many";
}

/// <summary>A friend as the friends window lists them; <see cref="Place"/>: where they are if online.</summary>
public sealed record FriendState(string Name, int Level, string Class, bool Online, string? Place = null);

/// <summary>The player's friends (MP8): accepted friends, requests to and from it, and whom it blocks.</summary>
public sealed record FriendsInfo(List<FriendState> Friends, List<string> Incoming, List<string> Outgoing, List<string> Blocked);

/// <summary>Why a guild request was refused (MP7); the client words them.</summary>
public static class GuildReasons
{
    public const string AlreadyInGuild     = "already_in_guild";
    public const string InvalidName        = "invalid_name";
    public const string InvalidTag         = "invalid_tag";
    public const string NameTaken          = "name_taken";
    public const string TagTaken           = "tag_taken";
    public const string NotInGuild         = "not_in_guild";
    public const string InsufficientRank   = "insufficient_rank";
    public const string NoSuchCharacter    = "no_such_character";
    public const string TargetInGuild      = "target_in_guild";
    public const string AlreadyInvited     = "already_invited";
    public const string GuildFull          = "guild_full";
    public const string NoInvite           = "no_invite";
    public const string InviteExpired      = "invite_expired";
    public const string NotAMember         = "not_a_member";
    public const string EqualOrHigherRank  = "equal_or_higher_rank";
    public const string LeaderMustTransfer = "leader_must_transfer";
    public const string CantPromote        = "cant_promote";
    public const string CantDemote         = "cant_demote";
    public const string Self               = "self";
    public const string TooHighForRookie   = "too_high_for_rookie";
    public const string RookiesFull        = "rookies_full";
    public const string NoSuchGuild        = "no_such_guild";
    public const string NotAccepting       = "not_accepting";
    public const string AlreadyApplied     = "already_applied";
    public const string NoApplication      = "no_application";
    public const string MessageTooLong     = "message_too_long";
    public const string HasProperty        = "has_property";
    public const string NoProperty         = "no_property";
    public const string NotACity           = "not_a_city";
    public const string NotTheWilds        = "not_the_wilds";
    public const string DoorTooClose       = "door_too_close";
    public const string NoFreePlot         = "no_free_plot";
    public const string NotEnoughInTreasury = "not_enough_in_treasury";
    public const string RoomBuilt          = "room_built";
    public const string RoomNotBuilt       = "room_not_built";
    public const string MissingMaterials   = "missing_materials";
    public const string InvalidRank        = "invalid_rank";
    public const string NotEnoughMoney     = "not_enough_money";
    public const string NotAtDoor          = "not_at_door";
}

/// <summary>Guild ranks (MP7), the classic realm's: officers invite and kick, the leader runs it.
/// <see cref="Rookie"/>: a new player (below level 20) the guild sponsors: bonus XP, and a commission
/// on its NPC purchases goes to the treasury.</summary>
public enum GuildRank { Rookie = 0, Member = 1, Elite = 2, Ward = 3, Officer = 4, Leader = 5 }

/// <summary>The rooms of a guild house or base (MP7 slice 3), in the plot's face order
/// (Navigation.GuildPlots). The gathering place (entrance hall) always exists.</summary>
public enum GuildRoomType { GatheringPlace = 0, Deposit = 1, Treasury = 2, OfficersHall = 3, LeaderOffice = 4 }

/// <summary>A guild house (in a city, bought) or base (in the wilds, built from materials).</summary>
public enum GuildPropertyType { House = 0, Base = 1 }

/// <summary>One room of the guild's house or base: built yet, and the lowest rank that may enter.</summary>
public sealed record GuildRoomState(GuildRoomType Room, bool Built, GuildRank MinRank);

/// <summary>The guild's house or base (MP7 slice 3): what it is, where its door stands, its rooms.</summary>
public sealed record GuildHallState(GuildPropertyType Type, float DoorX, float DoorZ, string? Place, List<GuildRoomState> Rooms);

/// <summary>A guild's door in the world (everyone sees them; only its members go in).</summary>
public sealed record GuildDoorState(string Tag, string GuildName, GuildPropertyType Type, float X, float Z);

/// <summary>One member of the player's guild, as the guild window lists them.</summary>
public sealed record GuildMemberState(string Name, GuildRank Rank, int Level, string Class, bool Online);

/// <summary>The player's guild (MP7): its name, tag, the player's rank and the roster; the treasury,
/// whether it takes applications, and (for officers and the leader) the applications waiting.</summary>
public sealed record GuildState(string Name, string Tag, GuildRank MyRank, List<GuildMemberState> Members,
                                long Treasury = 0, bool ApplicationsOpen = true, List<GuildApplicationState>? Applications = null,
                                GuildHallState? Hall = null);

/// <summary>A guild invite waiting for the player's answer; <see cref="AsRookie"/>: to join as a rookie.</summary>
public sealed record GuildInviteState(int Id, string GuildName, string Tag, string Inviter, bool AsRookie = false);

/// <summary>Someone asking to join the guild, as officers see it.</summary>
public sealed record GuildApplicationState(int Id, string Name, int Level, string Class, string? Message);

/// <summary>What the realm sends about guilds: the own guild (null: none) and pending invites.</summary>
public sealed record GuildInfo(GuildState? Guild, List<GuildInviteState> Invites);

/// <summary>One member of the player's party, as the party frames show them.
/// <see cref="Near"/>: within sight, so they share kills and group heals.</summary>
public sealed record PartyMemberState(string Name, string Class, int Level, int Hp, int MaxHp, bool Dead, bool Near);

/// <summary>One line of a trade offer: Lib's item id and name key, how many, and for equipment
/// its upgrade level and craft quality (the piece itself changes hands).</summary>
public sealed record TradeLineState(string ItemId, string Name, int Quantity, int UpgradeLevel = 0, float CraftQuality = 1f);

/// <summary>One line of a player shop's stock (MP6): its index (purchases name it with the item id,
/// in case the stock changed), Lib's item id and name key, how many, the unit price in bronze (null:
/// stored, not for sale) and, for equipment, its upgrade level and craft quality.</summary>
public sealed record ShopLineState(int Index, string ItemId, string Name, int Quantity, long? Price,
                                   int UpgradeLevel = 0, float CraftQuality = 1f);

/// <summary>The own shop (MP6). <see cref="Open"/>: buyers see it now (owner in its room, or a
/// Merchant's Seal in the stock); <see cref="Remote"/>: open while away, so sales pay the fee.</summary>
public sealed record ShopState(int RoomId, float X, float Z, List<ShopLineState> Stock, bool Open, bool Remote);

/// <summary>Another player's shop being browsed (MP6): only what's for sale.</summary>
public sealed record ShopView(string Owner, List<ShopLineState> Listings);

/// <summary>A shop stall in sight (MP6): whose, and where. <see cref="Open"/> is false only for the
/// player's own shop while buyers can't see it.</summary>
public sealed record ShopSpotState(string Owner, float X, float Z, bool Open = true);

/// <summary>A running trade (MP5) as one side sees it. Any change to an offer clears both ready flags.</summary>
public sealed record TradeState(string Partner, List<TradeLineState> Mine, List<TradeLineState> Theirs,
                                long MyGold, long TheirGold, bool ImReady, bool TheyAreReady);

/// <summary>The player's party (P4): its leader's name and every member, the player included.</summary>
public sealed record PartyState(string Leader, List<PartyMemberState> Members, string? LootMaster = null);

/// <summary>Answer to EnterWorld. On success the character as the realm has it (Lib save JSON),
/// where it stands, and the world's time of day.</summary>
/// <see cref="VisitedFaces"/>: the navmesh faces it has explored, for the world map.
public sealed record EnterWorldResult(bool Ok, string? Error, string? CharacterJson,
                                      float X, float Z, float TimeOfDay, List<int>? VisitedFaces = null)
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
    int Hp, int MaxHp, int State, bool Stunned, bool Poisoned, float RespawnIn,
    string? Target = null,    // the name of the player it's after (the target frame shows it)
    int Face = -1);           // its face (the player's own or a neighbour's)

/// <summary>Another player near this one (P3): enough to draw them, name them and show their
/// health. <see cref="Class"/> is Lib's class id (<c>CharacterClass</c>).</summary>
public sealed record OtherPlayerState(
    int Id, string Name, string Class, int Level,
    float X, float Z, float Yaw, int Face,
    int Hp, int MaxHp, bool Dead, int? TargetId, bool Attacking, string? GuildTag = null);

/// <summary>The world around the player, sent 10 times a second: itself, the monsters on its face
/// and the other players within <see cref="WorldMessages.PlayerInterestRadius"/>.
/// <see cref="LastInputSeq"/> is the last movement input the realm has applied.</summary>
public sealed record WorldSnapshot(long Tick, float TimeOfDay, int LastInputSeq,
                                   PlayerState Self, List<MonsterState> Monsters,
                                   List<OtherPlayerState> Players, PartyState? Party = null,
                                   List<GroundDropState>? Drops = null, List<ShopSpotState>? Shops = null,
                                   List<int>? LockedFaces = null, List<GuildDoorState>? GuildDoors = null);

/// <summary>A monster's loot on the ground that the player may pick up (MP5: the party, or player,
/// with the most damage owns it; with a loot master only they see it).</summary>
public sealed record GroundDropState(int Id, float X, float Z);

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
/// effect's name. Kills carry what dropped for the player and what completed in
/// <see cref="Items"/>/<see cref="Quests"/>, and in <see cref="Text"/> the party's loot master when
/// the drop is theirs to pick up.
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
