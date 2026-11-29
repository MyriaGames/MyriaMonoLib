using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Entities.Items;
using Myria.Mono.Lib.Actions;

namespace Myria.Mono.Lib.Trading;

/// <summary>
/// One line of a trade offer. Equipment is offered as the piece itself (<see cref="Piece"/>), so
/// its upgrade level and craft quality travel with it; everything else stacks by id and is offered
/// as an id and an amount.
/// </summary>
public sealed record TradeLine(string ItemId, int Quantity, EquipmentItem? Piece = null);

/// <summary>What one side of a trade puts on the table.</summary>
public sealed class TradeOffer
{
    public List<TradeLine> Lines { get; } = new();
    public long Gold { get; set; }
}

/// <summary>
/// The rules of a trade between two players (MP5), the same wherever it runs: what may be offered,
/// whether a trade can still go through when both are ready, and the swap itself. Gold moves 1:1
/// (no fame bonus: the classic realm's fix for gold created by passing it back and forth).
/// </summary>
public static class TradeRules
{
    /// <summary>Lines per offer, so one offer stays readable in the trade window.</summary>
    public const int MaxLines = 12;

    // Reasons, the client words them.
    public const string NotOwned        = "not_owned";
    public const string NotEnough       = "not_enough_amount";
    public const string AlreadyOffered  = "already_offered";
    public const string TooManyLines    = "too_many_lines";
    public const string GoldNotOwned    = "gold_not_available";
    public const string GoldCapacity    = "gold_capacity";
    public const string InventoryFull   = "inventory_full";
    public const string ItemGone        = "item_not_available";

    /// <summary>
    /// The line <paramref name="quantity"/> of the inventory item <paramref name="item"/> would add
    /// to <paramref name="offer"/>, or why it can't: equipment one piece at a time (and each piece
    /// once), stackables no more than the character holds in total.
    /// </summary>
    public static (TradeLine? Line, string? Error) Line(Character c, TradeOffer offer, ItemRef item, int quantity)
    {
        var items = c.Inventory.Items;
        Item? found = item.InventoryIndex >= 0 && item.InventoryIndex < items.Count && items[item.InventoryIndex].Id == item.Id
            ? items[item.InventoryIndex]
            : items.FirstOrDefault(i => i.Id == item.Id);
        if (found is null) return (null, NotOwned);

        if (found is EquipmentItem piece)
        {
            if (offer.Lines.Any(l => ReferenceEquals(l.Piece, piece)))
                // Same id, another piece of it? Take the next one not yet offered.
                piece = items.OfType<EquipmentItem>().FirstOrDefault(e => e.Id == item.Id
                            && !offer.Lines.Any(l => ReferenceEquals(l.Piece, e)))!;
            if (piece is null) return (null, AlreadyOffered);
            if (offer.Lines.Count >= MaxLines) return (null, TooManyLines);
            return (new TradeLine(piece.Id, 1, piece), null);
        }

        if (quantity <= 0) return (null, NotEnough);
        long offered = offer.Lines.Where(l => l.Piece is null && l.ItemId == found.Id).Sum(l => (long)l.Quantity);
        if (Held(c, found.Id) < offered + quantity) return (null, NotEnough);
        if (offered == 0 && offer.Lines.Count >= MaxLines) return (null, TooManyLines);
        return (new TradeLine(found.Id, quantity), null);
    }

    /// <summary>Adds <paramref name="line"/> to the offer (a stackable merges into its line).</summary>
    public static void Add(TradeOffer offer, TradeLine line)
    {
        int i = line.Piece is null ? offer.Lines.FindIndex(l => l.Piece is null && l.ItemId == line.ItemId) : -1;
        if (i >= 0) offer.Lines[i] = offer.Lines[i] with { Quantity = offer.Lines[i].Quantity + line.Quantity };
        else offer.Lines.Add(line);
    }

    /// <summary>Why a trade can't go through right now (the characters changed since the offers
    /// were made, or the goods don't fit), or null.</summary>
    public static string? Problem(Character a, TradeOffer fromA, Character b, TradeOffer fromB)
    {
        if (!Owns(a, fromA) || !Owns(b, fromB)) return ItemGone;
        if (!a.Money.CanAfford(fromA.Gold) || !b.Money.CanAfford(fromB.Gold)) return GoldNotOwned;
        if (!CanReceive(a, fromA.Gold, fromB.Gold) || !CanReceive(b, fromB.Gold, fromA.Gold)) return GoldCapacity;
        if (!Fits(b, fromA, fromB) || !Fits(a, fromB, fromA)) return InventoryFull;
        return null;
    }

    /// <summary>Swaps the offers. Check <see cref="Problem"/> first: this assumes it found none.</summary>
    public static void Execute(Character a, TradeOffer fromA, Character b, TradeOffer fromB)
    {
        // Everything leaves first, so slots a side gives away are free for what it receives.
        var toB = Take(a, fromA);
        var toA = Take(b, fromB);
        foreach (var item in toB) b.Inventory.AddItem(item, b, "trade");
        foreach (var item in toA) a.Inventory.AddItem(item, a, "trade");

        if (fromA.Gold > 0 && a.Money.TrySpend(fromA.Gold)) b.Money.TryAdd(fromA.Gold);
        if (fromB.Gold > 0 && b.Money.TrySpend(fromB.Gold)) a.Money.TryAdd(fromB.Gold);
    }

    private static long Held(Character c, string id)
        => c.Inventory.Items.Where(i => i.Id == id && i is not EquipmentItem).Sum(i => (long)i.StackSize);

    private static bool Owns(Character c, TradeOffer offer)
        => offer.Lines.All(l => l.Piece is { } piece
            ? c.Inventory.Items.Any(i => ReferenceEquals(i, piece))
            : l.Quantity > 0 && Held(c, l.ItemId) >= offer.Lines.Where(o => o.Piece is null && o.ItemId == l.ItemId).Sum(o => (long)o.Quantity));

    // Money capacity once the own payment has left.
    private static bool CanReceive(Character c, long pays, long gets)
        => c.Money.IsUnlimited || gets <= c.Money.Capacity - (c.Money.Balance.BronzeTotal - pays);

    /// <summary>Whether everything in <paramref name="incoming"/> fits <paramref name="c"/> together:
    /// room in its matching stacks first, then new slots, against the free slots plus the slots its
    /// own outgoing pieces free up (outgoing stacks may only shrink, so they aren't counted).</summary>
    internal static bool Fits(Character c, TradeOffer incoming, TradeOffer outgoing)
    {
        long slotsNeeded = incoming.Lines.Count(l => l.Piece is not null);
        foreach (var line in incoming.Lines.Where(l => l.Piece is null))
        {
            var stacks = c.Inventory.Items.Where(i => i.Id == line.ItemId && i is not EquipmentItem).ToList();
            int max = stacks.Count > 0 ? Math.Max(1, stacks[0].MaxStackSize) : DefaultMaxStack(line.ItemId);
            long left = line.Quantity - stacks.Sum(s => (long)Math.Max(0, s.MaxStackSize - s.StackSize));
            if (left > 0) slotsNeeded += (left + max - 1) / max;
        }
        long free = c.Inventory.Capacity - c.Inventory.Items.Count + outgoing.Lines.Count(l => l.Piece is not null);
        return slotsNeeded <= free;
    }

    // A stackable the receiver doesn't hold yet: Lib's factory template knows its stack size.
    private static int DefaultMaxStack(string id)
        => Myria.Lib.Core.Services.Builder.ItemFactory.TryCreateItem(id, out var template) && template is not null
            ? Math.Max(1, template.MaxStackSize) : 1;

    /// <summary>Removes an offer's goods from <paramref name="c"/>: the pieces themselves, and new
    /// items for the stackables (taken from its stacks).</summary>
    private static List<Item> Take(Character c, TradeOffer offer)
    {
        var moved = new List<Item>();
        foreach (var line in offer.Lines)
        {
            if (line.Piece is { } piece)
            {
                c.Inventory.RemoveItem(piece);
                moved.Add(piece);
                continue;
            }
            int remaining = line.Quantity;
            foreach (var stack in c.Inventory.Items.Where(i => i.Id == line.ItemId && i is not EquipmentItem)
                                                   .OrderBy(i => i.StackSize).ToList())
            {
                if (remaining <= 0) break;
                int take = Math.Min(stack.StackSize, remaining);
                remaining -= take;
                var part = stack.CloneOne();
                part.StackSize = take;
                moved.Add(part);
                stack.StackSize -= take;
                if (stack.StackSize <= 0) c.Inventory.RemoveItem(stack);
            }
        }
        return moved;
    }
}
