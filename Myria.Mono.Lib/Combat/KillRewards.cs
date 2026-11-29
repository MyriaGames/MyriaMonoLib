using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Entities.Items;
using Myria.Lib.Core.Entities.Monsters;
using Myria.Lib.Core.Entities.NPCs;
using Myria.Lib.Core.Services.Manager;
using Myria.Lib.Core.Systems;
using Myria.Lib.Core.Systems.Enums;

namespace Myria.Mono.Lib.Combat;

/// <summary>What a kill paid out to one character.</summary>
/// <param name="Xp">Experience granted.</param>
/// <param name="Looted">Items that went into the inventory, with the amount each added.</param>
/// <param name="Dropped">Items that didn't fit; the host leaves them on the ground at the kill site.</param>
/// <param name="QuestsCompleted">Quests whose objectives this kill completed.</param>
/// <param name="LootRecipient">Set when the loot went to someone else (the party's loot master):
/// their name. <see cref="Looted"/> and <see cref="Dropped"/> are then theirs.</param>
public sealed record KillReward(long Xp, IReadOnlyList<Item> Looted, IReadOnlyList<Item> Dropped,
                                IReadOnlyList<Quest> QuestsCompleted, string? LootRecipient = null);

/// <summary>
/// Pays a character for a kill: XP, quest kill progress (Lib's QuestManager, so the caps and
/// room-bound objectives match the other clients) and loot (Lib's LootGenerator). Moved out of
/// WorldScreen (P0). With option A the Mono realm calls this, never the client.
/// </summary>
public static class KillRewards
{
    /// <param name="roomId">The room the kill happened in; room-bound quest objectives only count
    /// kills there.</param>
    /// <param name="lootTo">Who gets the loot roll, if not <paramref name="character"/> (a party's
    /// loot master): the items go into their inventory instead.</param>
    public static KillReward Grant(Character character, Monster monster, int? roomId, Character? lootTo = null)
    {
        var receiver = lootTo ?? character;
        character.GainXp(monster.Exp);
        var completed = CreditQuests(character, monster, roomId);

        // AddItem is all-or-nothing per item: whatever doesn't fit is handed back as Dropped.
        var looted  = new List<Item>();
        var dropped = new List<Item>();
        foreach (var rolled in LootGenerator.GetLootFor(monster))
        {
            // Own copy: a monster's fixed loot table hands out the same Item objects every kill,
            // and with a loot master two rolls can land in one inventory.
            var item = rolled.CloneOne();
            item.StackSize = rolled.StackSize;
            int count = item.StackSize; // AddItem drains StackSize while merging into stacks
            if (receiver.Inventory.AddItem(item, receiver))
            {
                var copy = item.CloneOne();
                copy.StackSize = count;
                looted.Add(copy);
            }
            else dropped.Add(item);
        }

        return new KillReward(monster.Exp, looted, dropped, completed);
    }

    /// <summary>Quest kill progress only (no XP, no loot): what a fallen member of a fight gets
    /// when the others finish the monster, as in Lib's group fights.</summary>
    public static KillReward GrantQuestCredit(Character character, Monster monster, int? roomId)
        => new(0, [], [], CreditQuests(character, monster, roomId));

    private static List<Quest> CreditQuests(Character character, Monster monster, int? roomId)
    {
        if (roomId is int r) character.CurrentRoomId = r;
        var inProgress = character.ActiveQuests.Where(q => q.Status == QuestStatus.InProgress).ToList();
        QuestManager.UpdateKillProgress(character, monster.Id);
        return inProgress.Where(q => q.Status == QuestStatus.Completed).ToList();
    }
}
