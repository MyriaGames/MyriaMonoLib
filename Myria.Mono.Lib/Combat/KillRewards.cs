using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Entities.Items;
using Myria.Lib.Core.Entities.Monsters;
using Myria.Lib.Core.Entities.NPCs;
using Myria.Lib.Core.Services.Manager;
using Myria.Lib.Core.Systems;
using Myria.Lib.Core.Systems.Enums;

namespace Myria.Mono.Lib.Combat;

/// <summary>What a kill paid out to one character (the loot is the monster's, see
/// <see cref="KillRewards.RollLoot"/>).</summary>
/// <param name="Xp">Experience granted.</param>
/// <param name="QuestsCompleted">Quests whose objectives this kill completed.</param>
public sealed record KillReward(long Xp, IReadOnlyList<Quest> QuestsCompleted);

/// <summary>
/// Pays a character for a kill: XP and quest kill progress (Lib's QuestManager, so the caps and
/// room-bound objectives match the other clients). The loot (Lib's LootGenerator) is rolled once
/// per monster and dropped on the ground (<see cref="RollLoot"/>). Moved out of WorldScreen (P0).
/// With option A the Mono realm calls this, never the client.
/// </summary>
public static class KillRewards
{
    /// <param name="roomId">The room the kill happened in; room-bound quest objectives only count
    /// kills there.</param>
    /// <param name="xpBonus">Extra XP as a share of the monster's (a guild rookie's 0.07).</param>
    public static KillReward Grant(Character character, Monster monster, int? roomId, double xpBonus = 0)
    {
        long xp = monster.Exp + (xpBonus > 0 ? (long)(monster.Exp * xpBonus) : 0);
        character.GainXp(xp);
        return new KillReward(xp, CreditQuests(character, monster, roomId));
    }

    /// <summary>Quest kill progress only (no XP): what a fallen member of a fight gets when the
    /// others finish the monster, as in Lib's group fights.</summary>
    public static KillReward GrantQuestCredit(Character character, Monster monster, int? roomId)
        => new(0, CreditQuests(character, monster, roomId));

    /// <summary>The monster's loot, one roll (Lib's LootGenerator), as items of their own: a fixed
    /// loot table hands out the same Item objects every kill.</summary>
    public static List<Item> RollLoot(Monster monster)
        => LootGenerator.GetLootFor(monster).Select(rolled =>
        {
            var item = rolled.CloneOne();
            item.StackSize = rolled.StackSize;
            return item;
        }).ToList();

    private static List<Quest> CreditQuests(Character character, Monster monster, int? roomId)
    {
        if (roomId is int r) character.CurrentRoomId = r;
        var inProgress = character.ActiveQuests.Where(q => q.Status == QuestStatus.InProgress).ToList();
        QuestManager.UpdateKillProgress(character, monster.Id);
        return inProgress.Where(q => q.Status == QuestStatus.Completed).ToList();
    }
}
