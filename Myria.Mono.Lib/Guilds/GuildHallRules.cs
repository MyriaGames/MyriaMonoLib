using Myria.Mono.Lib.Net;

namespace Myria.Mono.Lib.Guilds;

/// <summary>What building one room of a guild base takes from the builder's bags.</summary>
public sealed record MaterialCost(string ItemId, int Amount);

/// <summary>
/// The rules of guild houses and bases (MP7 slice 3), from the classic realm's GuildPropertyService
/// and guild_config.json, with the prices read as silver (the classic numbers, in its smallest coin,
/// made a house all but free): a house in a city costs <see cref="HousePrice"/> from the treasury and
/// its rooms <see cref="HouseRoomPrice"/>; a base in the wilds is free to claim and its rooms are
/// built from materials (<see cref="BaseRoomCost"/>). Both start with the gathering place. Each room
/// has a lowest rank that may enter it; rookies enter none.
/// </summary>
public static class GuildHallRules
{
    public const long Silver = 1_000;
    public const long HousePrice = 200 * Silver;
    /// <summary>How close to a door one must stand to use it, and how far apart two doors must be.</summary>
    public const float DoorRange = 4f;
    public const float DoorSpacing = 12f;

    public static long HouseRoomPrice(GuildRoomType room) => room switch
    {
        GuildRoomType.Deposit      => 50 * Silver,
        GuildRoomType.Treasury     => 100 * Silver,
        GuildRoomType.OfficersHall => 75 * Silver,
        GuildRoomType.LeaderOffice => 150 * Silver,
        _                          => 0,
    };

    public static IReadOnlyList<MaterialCost> BaseRoomCost(GuildRoomType room) => room switch
    {
        GuildRoomType.Deposit      => [new("stone", 100), new("wood", 50)],
        GuildRoomType.Treasury     => [new("iron_ingot", 30), new("stone", 80)],
        GuildRoomType.OfficersHall => [new("wood", 60), new("iron_ingot", 20)],
        GuildRoomType.LeaderOffice => [new("stone", 60), new("iron_ingot", 40), new("wood", 40)],
        _                          => [],
    };

    /// <summary>The rank a new room asks for (classic defaults).</summary>
    public static GuildRank DefaultMinRank(GuildRoomType room) => room switch
    {
        GuildRoomType.Treasury     => GuildRank.Ward,
        GuildRoomType.OfficersHall => GuildRank.Officer,
        GuildRoomType.LeaderOffice => GuildRank.Leader,
        _                          => GuildRank.Member,
    };

    /// <summary>Whether a room's lowest rank may be set to <paramref name="rank"/>: members at least
    /// (rookies stay outside), and the leader's office stays the leader's.</summary>
    public static bool ValidMinRank(GuildRoomType room, GuildRank rank)
        => rank is >= GuildRank.Member and <= GuildRank.Leader
           && (room != GuildRoomType.LeaderOffice || rank == GuildRank.Leader);

    /// <summary>Whether a member of this rank may enter a room asking for <paramref name="minRank"/>.</summary>
    public static bool MayEnter(GuildRank rank, GuildRank minRank) => rank != GuildRank.Rookie && rank >= minRank;
}
