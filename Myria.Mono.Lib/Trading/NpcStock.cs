using System.Collections.Concurrent;
using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Entities.Items;
using Myria.Lib.Core.Entities.NPCs;
using Myria.Lib.Core.Services;
using Myria.Lib.Core.Services.Builder;

namespace Myria.Mono.Lib.Trading;

/// <summary>
/// What an NPC shop sells, by the same rule as Myria.Wpf and the classic realm
/// (<see cref="NpcService.GetEffectiveShopItemNames"/>): a general trader also sells the gear of every
/// class-equipment vendor (smith, leathersmith, tailor, artificer, enchanter) its settlement doesn't
/// have, so every class can buy its gear there. Every other NPC sells its own list.
/// </summary>
/// <remarks>The settlement is the room the player stands in (the whole city for a city room), and only
/// when that room has this NPC: standing just outside it, the trader sells its own list. The client
/// shows and the realm sells from this one list, so they always agree.</remarks>
public static class NpcStock
{
    private static readonly ConcurrentDictionary<(string Npc, int Room), IReadOnlyList<Item>> Cache = new();

    public static IReadOnlyList<Item> For(Npc npc, int? roomId)
    {
        if (roomId is not int id || RoomService.GetRoomById(id) is not { } room
            || !room.Npcs.Contains(npc.Id, StringComparer.OrdinalIgnoreCase))
            return npc.ItemRefs;
        return Cache.GetOrAdd((npc.Id, id), _ =>
        {
            var own = new HashSet<string>(npc.ItemRefs.Select(i => i.Id), StringComparer.OrdinalIgnoreCase);
            var extra = NpcService.GetEffectiveShopItemNames(npc, room).Where(i => !own.Contains(i))
                .Select(ItemFactory.CreateItem).OfType<Item>();
            return [.. npc.ItemRefs, .. extra];
        });
    }

    /// <summary>The part of <paramref name="stock"/> a shop window lists for <paramref name="character"/>,
    /// as Wpf's shop does: items for the character's class (or any class), and tools always.</summary>
    public static List<Item> Shown(IEnumerable<Item> stock, Character character) =>
        stock.Where(i => i.IsTool || i.AllowedClasses.Count == 0
                         || i.AllowedClasses.Contains(character.Class, StringComparer.OrdinalIgnoreCase)).ToList();
}
