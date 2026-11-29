using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Entities.Items;
using Myria.Lib.Core.Entities.Maps;
using Myria.Lib.Core.Services.Regestries;
using Myria.Lib.Core.Systems;
using Myria.Mono.Lib.Actions;

namespace Myria.Mono.Lib.Trading;

/// <summary>One line of a shop's stock: the item itself (its <see cref="Item.StackSize"/> is the
/// amount; equipment is one piece, upgrades kept) and its unit price in bronze, or null when it's
/// only stored, not for sale.</summary>
public sealed class ShopLine(Item item, long? price = null)
{
    public Item  Item  { get; } = item;
    public long? Price { get; set; } = price;
}

/// <summary>
/// A player's shop (MP6): a stall where it was opened, in a city room, with stock moved out of the
/// owner's bags. Buyers see it while the owner is online and either in that room or has a
/// Merchant's Seal in the stock (<see cref="ShopRules.IsOpen"/>). Stored with the owner's
/// character, so a sale saves both in one write.
/// </summary>
public sealed class PlayerShop(int roomId, Vector2 position)
{
    public int            RoomId   { get; } = roomId;
    public Vector2        Position { get; } = position;
    public List<ShopLine> Stock    { get; } = new();

    public bool HasSeal => Stock.Any(l => l.Item.Id == ShopRules.SealItemId && l.Item.StackSize > 0);
}

/// <summary>What a purchase moved: the item's name key, how many, the price paid and the fee kept
/// back from the owner's share (remote sales).</summary>
public sealed record ShopSale(string ItemId, string ItemName, int Quantity, long Total, long Fee)
{
    public long Payout => Total - Fee;
}

/// <summary>
/// The rules of player shops (MP6), the classic realm's, the same wherever they run: opening in a
/// city, stocking, pricing, buying (with a fee when the owner is away) and closing. Equipment moves
/// as the piece itself, so upgrades and craft quality are kept (unlike the classic realm, which
/// stores item ids only).
/// </summary>
public static class ShopRules
{
    public const string SealItemId = "merchant_seal";
    /// <summary>Kept back from a sale while the owner is away (the shop only open by its seal).</summary>
    public const double RemoteSaleFeeRate = 0.02;
    /// <summary>Highest unit price in bronze (the classic cap: price × amount can't overflow).</summary>
    public const long MaxUnitPrice = 1_000_000_000;
    /// <summary>Lines of stock, so the shop window stays one readable list.</summary>
    public const int MaxLines = 24;
    /// <summary>How close a buyer must stand to the stall (world units).</summary>
    public const float BrowseRange = 6f;

    // Reasons, the client words them.
    public const string NotACity       = "not_a_city_room";
    public const string AlreadyOpen    = "already_open";
    public const string NoShop         = "no_shop";
    public const string NotOwned       = TradeRules.NotOwned;
    public const string NotEnough      = TradeRules.NotEnough;
    public const string StorageFull    = "storage_full";
    public const string NotInStock     = "not_in_stock";
    public const string InvalidPrice   = "invalid_price";
    public const string SealNotListed  = "seal_not_listable";
    public const string NoListing      = "no_listing";
    public const string InventoryFull  = TradeRules.InventoryFull;
    public const string NotEnoughGold  = "not_enough_money";
    public const string SellerPurse    = "seller_purse_full";
    public const string ShopClosed     = "shop_closed";
    public const string TooFar         = "too_far";
    public const string OwnShop        = "own_shop";

    /// <summary>Shops open in city rooms only, as on the classic realm.</summary>
    public static bool CanOpenIn(Room? room) => room is not null && CityRegistry.GetCityByRoom(room) is not null;

    /// <summary>Whether buyers see the shop: its owner (online) stands in its room, or a Merchant's
    /// Seal keeps it open.</summary>
    public static bool IsOpen(PlayerShop shop, int? ownerRoomId) => ownerRoomId == shop.RoomId || shop.HasSeal;

    /// <summary>Whether a sale now is remote (owner away, only the seal keeps it open): the fee applies.</summary>
    public static bool IsRemote(PlayerShop shop, int? ownerRoomId) => ownerRoomId != shop.RoomId;

    /// <summary>Moves <paramref name="quantity"/> of the inventory item <paramref name="item"/> into
    /// the stock. Equipment one piece at a time, as its own line; stackables onto their line (which
    /// keeps its price) or a new, unpriced one.</summary>
    public static string? Deposit(Character c, PlayerShop shop, ItemRef item, int quantity)
    {
        var items = c.Inventory.Items;
        Item? found = item.InventoryIndex >= 0 && item.InventoryIndex < items.Count && items[item.InventoryIndex].Id == item.Id
            ? items[item.InventoryIndex]
            : items.FirstOrDefault(i => i.Id == item.Id);
        if (found is null) return NotOwned;

        if (found is EquipmentItem piece)
        {
            if (shop.Stock.Count >= MaxLines) return StorageFull;
            c.Inventory.RemoveItem(piece);
            shop.Stock.Add(new ShopLine(piece));
            return null;
        }

        if (quantity <= 0) return NotEnough;
        var stacks = items.Where(i => i.Id == found.Id && i is not EquipmentItem).OrderBy(i => i.StackSize).ToList();
        if (stacks.Sum(s => (long)s.StackSize) < quantity) return NotEnough;
        var line = shop.Stock.FirstOrDefault(l => l.Item is not EquipmentItem && l.Item.Id == found.Id);
        if (line is null && shop.Stock.Count >= MaxLines) return StorageFull;

        int remaining = quantity;
        foreach (var stack in stacks)
        {
            if (remaining <= 0) break;
            int take = Math.Min(stack.StackSize, remaining);
            remaining -= take;
            stack.StackSize -= take;
            if (stack.StackSize <= 0) c.Inventory.RemoveItem(stack);
        }
        if (line is not null) line.Item.StackSize += quantity;
        else
        {
            var stored = found.CloneOne();
            stored.StackSize = quantity;
            shop.Stock.Add(new ShopLine(stored));
        }
        return null;
    }

    /// <summary>The stock line at <paramref name="index"/> if it still holds <paramref name="itemId"/>
    /// (the window may show an older state), else null.</summary>
    public static ShopLine? LineAt(PlayerShop shop, int index, string itemId)
        => index >= 0 && index < shop.Stock.Count && shop.Stock[index].Item.Id == itemId ? shop.Stock[index] : null;

    /// <summary>Moves up to <paramref name="quantity"/> of a stock line back into the owner's bags,
    /// if it fits.</summary>
    public static string? Withdraw(Character c, PlayerShop shop, int index, string itemId, int quantity)
    {
        if (LineAt(shop, index, itemId) is not { } line) return NotInStock;
        if (quantity <= 0) return NotEnough;
        int take = Math.Min(quantity, line.Item.StackSize);
        if (!c.Inventory.CanAdd(line.Item, take)) return InventoryFull;
        c.Inventory.AddItem(TakeFrom(shop, line, take), c, "shop");
        return null;
    }

    /// <summary>Lists a stock line at <paramref name="price"/> bronze a unit, or with null takes it
    /// off sale. The seal is never for sale.</summary>
    public static string? SetPrice(PlayerShop shop, int index, string itemId, long? price)
    {
        if (LineAt(shop, index, itemId) is not { } line) return NotInStock;
        if (line.Item.Id == SealItemId) return SealNotListed;
        if (price is <= 0 or > MaxUnitPrice) return InvalidPrice;
        line.Price = price;
        return null;
    }

    /// <summary>
    /// <paramref name="buyer"/> buys <paramref name="quantity"/> of a listed line from
    /// <paramref name="owner"/>'s shop: the buyer pays, the owner gets the price less the fee
    /// (<paramref name="remote"/>), the goods move. Checks everything first and changes nothing on
    /// a refusal. Opening hours and distance are the host's to check.
    /// </summary>
    public static (ShopSale? Sale, string? Error) Buy(Character buyer, Character owner, PlayerShop shop,
                                                      int index, string itemId, int quantity, bool remote)
    {
        if (ReferenceEquals(buyer, owner)) return (null, OwnShop);
        if (LineAt(shop, index, itemId) is not { Price: long price } line) return (null, NoListing);
        if (price <= 0 || price > MaxUnitPrice) return (null, NoListing);
        if (quantity <= 0 || quantity > line.Item.StackSize) return (null, NotInStock);

        long total = price * quantity;   // ≤ 10^9 × int.MaxValue, far below long.MaxValue
        long fee = remote ? (long)Math.Round(total * RemoteSaleFeeRate, MidpointRounding.AwayFromZero) : 0;
        if (!buyer.Money.CanAfford(total)) return (null, NotEnoughGold);
        if (!owner.Money.IsUnlimited && total - fee > owner.Money.Capacity - owner.Money.Balance.BronzeTotal)
            return (null, SellerPurse);
        if (!buyer.Inventory.CanAdd(line.Item, quantity)) return (null, InventoryFull);
        if (!buyer.Money.TrySpend(total)) return (null, NotEnoughGold);

        owner.Money.TryAdd(total - fee);
        string name = line.Item.Name;
        buyer.Inventory.AddItem(TakeFrom(shop, line, quantity), buyer, "shop");
        return (new ShopSale(itemId, name, quantity, total, fee), null);
    }

    /// <summary>Closes the shop: the whole stock goes back into the owner's bags, or nothing does
    /// (it must all fit, the classic realm's fix for items lost on a full inventory).</summary>
    public static string? Close(Character c, PlayerShop shop)
    {
        var incoming = new TradeOffer();
        foreach (var line in shop.Stock)
            TradeRules.Add(incoming, line.Item is EquipmentItem piece
                ? new TradeLine(piece.Id, 1, piece)
                : new TradeLine(line.Item.Id, line.Item.StackSize));
        if (!TradeRules.Fits(c, incoming, new TradeOffer())) return InventoryFull;

        foreach (var line in shop.Stock) c.Inventory.AddItem(line.Item, c, "shop");
        shop.Stock.Clear();
        return null;
    }

    /// <summary>Removes <paramref name="quantity"/> from a line and returns them as an item of their
    /// own (the piece itself for equipment); an emptied line goes.</summary>
    private static Item TakeFrom(PlayerShop shop, ShopLine line, int quantity)
    {
        if (line.Item is EquipmentItem || quantity >= line.Item.StackSize)
        {
            shop.Stock.Remove(line);
            return line.Item;
        }
        var part = line.Item.CloneOne();
        part.StackSize = quantity;
        line.Item.StackSize -= quantity;
        return part;
    }

    // ── Storage ───────────────────────────────────────────────────────────────

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new ItemConverter() },
    };

    /// <summary>The shop as JSON (items in Lib's item format), for storing with the owner.</summary>
    public static string Serialize(PlayerShop shop)
    {
        var lines = new JsonArray();
        foreach (var line in shop.Stock)
            lines.Add(new JsonObject
            {
                ["Price"] = line.Price,
                ["Item"]  = JsonNode.Parse(JsonSerializer.Serialize(line.Item, Json)),
            });
        return new JsonObject
        {
            ["RoomId"] = shop.RoomId,
            ["X"]      = shop.Position.X,
            ["Z"]      = shop.Position.Y,
            ["Stock"]  = lines,
        }.ToJsonString();
    }

    /// <summary>A shop from <see cref="Serialize"/>'s JSON; null for none or unreadable JSON.
    /// Lines whose item can't be read are dropped.</summary>
    public static PlayerShop? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            if (JsonNode.Parse(json) is not JsonObject o) return null;
            var shop = new PlayerShop(o["RoomId"]!.GetValue<int>(),
                                      new Vector2(o["X"]!.GetValue<float>(), o["Z"]!.GetValue<float>()));
            foreach (var node in o["Stock"]?.AsArray() ?? [])
            {
                if (node?["Item"] is not { } itemNode) continue;
                if (JsonSerializer.Deserialize<Item>(itemNode.ToJsonString(), Json) is not { } item) continue;
                shop.Stock.Add(new ShopLine(item, node["Price"]?.GetValue<long?>()));
            }
            return shop;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or NullReferenceException)
        {
            return null;
        }
    }
}
