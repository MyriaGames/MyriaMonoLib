using System.Numerics;
using Myria.Lib.Core.Entities.Items;
using Myria.Mono.Lib.Net;

namespace Myria.Mono.Lib.Simulation;

/// <summary>
/// A killed monster's loot, lying where it died (one roll per monster). It belongs to the party,
/// or the player, that dealt the monster the most damage: <see cref="Owners"/> are the members in
/// the world at the kill. While the party exists, its current loot master (if any) is the only one
/// who may pick it up; others never can, nor see it. Kept by the <see cref="WorldSim"/>, the
/// realm's online, so it can't be faked or duplicated. It vanishes after
/// <see cref="WorldSim.DropLifetime"/> seconds.
/// </summary>
public sealed class GroundDrop
{
    public int        Id       { get; }
    public Vector2    Position { get; }
    public List<Item> Items    { get; }
    /// <summary>The party that owns it, or null when a player without a party does.</summary>
    public int?       PartyId  { get; }
    /// <summary>Who may pick it up (the winning party's members at the kill, or the one player).</summary>
    public IReadOnlySet<int> Owners => _owners;
    /// <summary>Seconds until it vanishes.</summary>
    public float      ExpiresIn { get; internal set; }

    private readonly HashSet<int> _owners;

    internal GroundDrop(int id, Vector2 position, List<Item> items, int? partyId, IEnumerable<int> owners, float lifetime)
    {
        Id        = id;
        Position  = position;
        Items     = items;
        PartyId   = partyId;
        _owners   = owners.ToHashSet();
        ExpiresIn = lifetime;
    }
}

/// <summary>What <see cref="WorldSim.PickUpLoot"/> did. <see cref="Nearby"/>: loot the player may
/// pick up lay within reach; <see cref="Full"/>: some of it didn't fit and stays on the ground.</summary>
public sealed record PickupResult(bool Nearby, List<LootLine> PickedUp, bool Full)
{
    public static readonly PickupResult Nothing = new(false, [], false);
}
