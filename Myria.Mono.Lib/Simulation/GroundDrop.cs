using System.Numerics;
using Myria.Lib.Core.Entities.Items;
using Myria.Mono.Lib.Net;

namespace Myria.Mono.Lib.Simulation;

/// <summary>
/// Loot that didn't fit a full inventory, lying where the monster died. It belongs to the player
/// whose roll it was (everyone rolls their own loot, P3), so only they see it and pick it up.
/// Kept by the <see cref="WorldSim"/>, the realm's online, so it can't be faked or duplicated.
/// </summary>
public sealed class GroundDrop
{
    public int        Id       { get; }
    public int        OwnerId  { get; }
    public Vector2    Position { get; }
    public List<Item> Items    { get; }

    internal GroundDrop(int id, int ownerId, Vector2 position, List<Item> items)
    {
        Id       = id;
        OwnerId  = ownerId;
        Position = position;
        Items    = items;
    }
}

/// <summary>What <see cref="WorldSim.PickUpLoot"/> did. <see cref="Nearby"/>: some of the player's
/// loot lay within reach; <see cref="Full"/>: some of it didn't fit and stays on the ground.</summary>
public sealed record PickupResult(bool Nearby, List<LootLine> PickedUp, bool Full)
{
    public static readonly PickupResult Nothing = new(false, [], false);
}
