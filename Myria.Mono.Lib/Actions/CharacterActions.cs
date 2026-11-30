using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Entities.Items;
using Myria.Lib.Core.Entities.NPCs;
using Myria.Lib.Core.Models.Dto;
using Myria.Lib.Core.Services;
using Myria.Lib.Core.Services.Manager;
using Myria.Lib.Core.Systems.Enums;
using Myria.Lib.Core.Services.Builder;

namespace Myria.Mono.Lib.Actions;

/// <summary>Result for actions the classic realm answers with a plain bool (quests, unequip, class/job).</summary>
public sealed record GameActionResult(bool Success, string? Reason = null)
{
    public static readonly GameActionResult Ok = new(true);
    public static GameActionResult Fail(string reason) => new(false, reason);
}

/// <summary>
/// An item the player picked in the UI: its id plus where it sat in the inventory. Ids aren't
/// unique (two copies of a sword at different upgrade levels share one), so the item at
/// <see cref="InventoryIndex"/> is used when it still has this id, else the first with the id.
/// </summary>
public readonly record struct ItemRef(string Id, int InventoryIndex = -1);

/// <summary>
/// Every non-combat action that changes a character's persistent state (shop, craft, upgrade,
/// quests, equipment, gathering, healer, class/job), with the same Myria.Lib.Core services and
/// checks as the classic realm's GameHub; where Mono's old inline code was weaker, the server's
/// rule is used (noted per method). One set of rules, two hosts (P4): offline Mono runs it on the
/// local character, the Mono realm on the character it holds, so going online changes who decides
/// an outcome, not what the outcome is. Failure reasons are the server's codes.
///
/// "Is this NPC here?" is asked through <paramref name="isNpcHere"/> rather than a room-NPC-list
/// check: Mono stands NPCs inside buildings that can sit on a neighbouring face. Offline the rule
/// is the client's interaction range; the realm, which doesn't build the client's houses, checks
/// that the player stands close to the NPC's room.
/// </summary>
/// <param name="currentRoomId">The room the character stands in (gathering).</param>
/// <param name="isInCombat">Whether a fight is going on (a monster is after the player).
/// Defaults to never, for callers that don't care.</param>
public sealed class CharacterActions(Character player, Func<int?> currentRoomId, Func<string, bool> isNpcHere,
                                     Func<bool>? isInCombat = null, Func<DateTime>? clock = null)
{
    private readonly Func<bool> _isInCombat = isInCombat ?? (() => false);
    private readonly Func<DateTime> _clock = clock ?? (() => DateTime.UtcNow);

    /// <summary>Same cap as GameHub.MaxCraftBatch (A06 F3: unbounded batches overflowed).</summary>
    public const int MaxCraftBatch = 10_000;

    // ── Gathering ─────────────────────────────────────────────────────────────

    public GatherActionResult Gather(int roomId)
    {
        if (currentRoomId() != roomId) return new GatherActionResult(false, "wrong_room", null, 0, 0, null);
        // Not while dead or fighting (the classic realm's V02-018 rule, as for gear).
        if (GearLocked() is { } locked) return new GatherActionResult(false, locked, null, 0, 0, null);
        var room = RoomService.GetRoomById(roomId);
        if (room == null) return new GatherActionResult(false, "no_spots", null, 0, 0, null);

        var o = GatherService.Gather(player, room);
        return Done(o.Result switch
        {
            GatherResult.Success       => new GatherActionResult(true, null, o.ItemId, o.Amount, o.XpGranted, o.JobId),
            GatherResult.NoTool        => new GatherActionResult(false, "no_tool", null, 0, 0, null),
            GatherResult.SkillTooLow   => new GatherActionResult(false, "skill_too_low", null, 0, 0, null),
            GatherResult.InventoryFull => new GatherActionResult(false, "inventory_full", null, 0, 0, null),
            GatherResult.Depleted      => new GatherActionResult(false, "depleted", null, 0, 0, null, 0),
            _                          => new GatherActionResult(false, "no_spots", null, 0, 0, null),
        });
    }

    // ── Crafting / upgrading ──────────────────────────────────────────────────

    public CraftActionResult Craft(string npcId, string recipeOutputId, int quantity)
    {
        if (quantity <= 0 || quantity > MaxCraftBatch) return new CraftActionResult(false, "invalid_quantity", null, 0, 0, null);
        if (!TryNpcHere(npcId, out var npc))            return new CraftActionResult(false, "npc_not_here", null, 0, 0, null);

        var o = CraftExecutionService.Craft(player, npc, recipeOutputId, quantity);
        return new CraftActionResult(o.Success, o.Reason, o.ItemId, o.Amount, o.XpGranted, o.JobId);
    }

    public UpgradeActionResult Upgrade(string npcId, ItemRef item)
    {
        if (!TryNpcHere(npcId, out var npc)) return new UpgradeActionResult(false, "npc_not_here", null, 0, 0, null);
        if (Resolve(item) is not EquipmentItem eq)
            return new UpgradeActionResult(false, "item_not_found", item.Id, 0, 0, null);

        var o = CraftExecutionService.Upgrade(player, npc, eq);
        return new UpgradeActionResult(o.Success, o.Reason, o.ItemId, o.UpgradeLevel, o.XpGranted, o.JobId);
    }

    // ── NPC shop ──────────────────────────────────────────────────────────────

    /// <remarks>Kept on Lib's <c>Npc.BuyItem</c> (refunds when the item doesn't fit, and applies
    /// inventory expansions, which GameHub's version doesn't). The item must be one this NPC
    /// sells here (its own list, plus a general trader's fill-ins, <see cref="Trading.NpcStock"/>).</remarks>
    public NpcShopBuyResult Buy(string npcId, string itemId, int quantity)
    {
        if (quantity <= 0)                   return new NpcShopBuyResult(false, "invalid_quantity", 0, 0);
        if (!TryNpcHere(npcId, out var npc)) return new NpcShopBuyResult(false, "npc_not_here", 0, 0);

        var listed = Trading.NpcStock.For(npc, currentRoomId()).FirstOrDefault(i => string.Equals(i.Id, itemId, StringComparison.OrdinalIgnoreCase));
        if (listed == null) return new NpcShopBuyResult(false, "item_not_sold", 0, 0);

        long totalCost = (long)listed.BuyPrice * quantity;
        var r = npc.BuyItem(player, listed, quantity);
        if (r.Success) return new NpcShopBuyResult(true, null, totalCost, quantity);

        return Done(new NpcShopBuyResult(false, r.MessageKey switch
        {
            "npc.action.buy.notEnoughMoney" => "not_enough_money",
            "npc.action.buy.inventoryFull"  => "inventory_full",
            "npc.action.buy.itemNotFound"   => "invalid_item",
            "npc.action.amount.invalid"     => "invalid_quantity",
            _                               => "cannot_purchase",
        }, totalCost, quantity));
    }

    /// <remarks>Server logic, not Lib's <c>Npc.SellItem</c>: that one removes the item even when
    /// the purse can't hold the payment (GameHub fixed this as "items used to vanish unpaid").</remarks>
    public NpcSellResult Sell(string npcId, ItemRef item, int quantity)
    {
        if (quantity <= 0)          return new NpcSellResult(false, "invalid_quantity", 0, 0);
        if (!TryNpcHere(npcId, out _)) return new NpcSellResult(false, "npc_not_here", 0, 0);

        var inv = Resolve(item);
        if (inv == null)              return new NpcSellResult(false, "not_owned", 0, 0);
        if (inv.StackSize < quantity) return new NpcSellResult(false, "not_enough_amount", 0, 0);

        long totalGain = (long)JobManager.GetSellValue(inv, player) * quantity;
        if (!player.Money.CanHold(totalGain)) return new NpcSellResult(false, "money_full", 0, 0);

        if (inv.StackSize == quantity) player.Inventory.RemoveItem(inv);
        else inv.StackSize -= quantity;
        player.Money.TryAdd(totalGain);

        return new NpcSellResult(true, null, totalGain, quantity);
    }

    // ── Quests ────────────────────────────────────────────────────────────────

    /// <remarks>Server rules (A06 F5): all acceptance conditions plus the giver being here. The old
    /// inline code only checked "not already active".</remarks>
    public GameActionResult AcceptQuest(string questId)
    {
        var quest = QuestManager.GetQuestById(questId);
        if (quest == null)                         return GameActionResult.Fail("unknown_quest");
        if (quest.IsDynamic)                       return GameActionResult.Fail("dynamic_quest");
        if (!QuestManager.IsAcceptable(quest, player)) return GameActionResult.Fail("not_acceptable");
        if (!string.IsNullOrEmpty(quest.GiverNpcId) && !isNpcHere(quest.GiverNpcId) && !RepeatsFromTheQuestList(quest))
            return GameActionResult.Fail("npc_not_here");

        QuestManager.StartQuest(player, quest);
        return GameActionResult.Ok;
    }

    /// <remarks>Server rules (as the classic realm's GameHub): the return NPC must be here, the
    /// objectives are re-verified (item counts recounted from the inventory), the rewards must fit
    /// (GrantRewards drops what doesn't, so a full purse or bag refuses the hand-in instead), and the
    /// required items are taken from the bag (V02: they used to stay, and one stack could serve
    /// several quests).</remarks>
    public GameActionResult TurnInQuest(string questId)
    {
        var active = player.ActiveQuests.FirstOrDefault(q => q.Id == questId);
        if (active == null) return GameActionResult.Fail("not_active");
        if (active.IsDynamic) return Done(GameActionResult.Fail("dynamic_quest")); // realm-only (v0.3 guild quests)
        if (!string.IsNullOrEmpty(active.ReturnNpcIdResolved) && !isNpcHere(active.ReturnNpcIdResolved)
            && !RepeatsFromTheQuestList(active))
            return GameActionResult.Fail("npc_not_here");

        QuestManager.UpdateItemProgress(player);
        if (!QuestManager.ObjectivesMet(active)) return GameActionResult.Fail("objectives_not_met");
        if (!active.CanReceiveRewards(player)) return GameActionResult.Fail("rewards_dont_fit");

        QuestManager.ConsumeRequiredItems(player, active);   // the bag pays the delivery
        active.GrantRewards(player);
        if (active.IsRepeatable)
        {
            if (!player.RepeatableQuestRecords.TryGetValue(active.Id, out var rec))
            {
                rec = new RepeatRecord();
                player.RepeatableQuestRecords[active.Id] = rec;
            }
            if (rec.LastCompletionDate?.Date != DateTime.Today) rec.CompletionsToday = 0;
            rec.TimesCompleted++;
            rec.CompletionsToday++;
            rec.LastCompletionDate = DateTime.Now;
        }
        else
        {
            active.Status = QuestStatus.Returned;
            player.CompletedQuests.Add(active);
        }
        player.ActiveQuests.Remove(active);
        return GameActionResult.Ok;
    }

    /// <summary>Wpf's quest list rule: a repeatable quest this character has finished before can be
    /// taken again and handed in from the quest window, without walking to its NPC. The first run
    /// and every other quest go through the NPC.</summary>
    public bool RepeatsFromTheQuestList(Quest quest) =>
        quest.IsRepeatable && player.RepeatableQuestRecords.TryGetValue(quest.Id, out var rec) && rec.TimesCompleted >= 1;

    /// <remarks>On the realm's character (CON-003 for the classic realm): dropping it only in the
    /// client left the quest active on the server, its counters running, back after the next update.
    /// The shared template is untouched, so the quest can be taken again from its giver.</remarks>
    public GameActionResult AbandonQuest(string questId)
    {
        var active = player.ActiveQuests.FirstOrDefault(q => q.Id == questId);
        if (active == null) return GameActionResult.Fail("not_active");
        player.ActiveQuests.Remove(active);
        return GameActionResult.Ok;
    }

    // ── Equipment ─────────────────────────────────────────────────────────────

    /// <summary>Gear can't be changed mid-fight or while dead (the classic realm's V02-013 rule).</summary>
    private string? GearLocked() => player.CurrentHealth <= 0 ? "dead" : _isInCombat() ? "in_combat" : null;

    /// <param name="slot">A chosen slot key (dropped on a slot in the inventory window, e.g. one of the
    /// ring slots); null: the item's own slot, as Lib picks it.</param>
    public EquipItemResult Equip(ItemRef item, string? slot = null)
    {
        if (GearLocked() is { } locked) return new EquipItemResult(false, locked);
        if (Resolve(item) is not EquipmentItem eq) return new EquipItemResult(false, "item_not_found");
        if (!eq.FitsClass(player))                return new EquipItemResult(false, "wrong_class");
        if (!eq.MeetsLevel(player))               return new EquipItemResult(false, "level_too_low");
        if (slot != null && !EquipmentType.SlotsFor(eq.SlotType, eq.ToolType).Contains(slot, StringComparer.OrdinalIgnoreCase))
            return new EquipItemResult(false, "wrong_slot");

        // Lib's shared rule (v0.3 equipment revamp): the item's slot - the first free ring slot for a
        // ring, the tool slot of its type - and two-handed weapons clear the off-hand.
        if (!player.Inventory.SwapEquipment(eq, player, slot, out var reason))
            return new EquipItemResult(false, reason?.Contains("both hands") == true ? "two_handed" : "cannot_equip");
        return new EquipItemResult(true, null);
    }

    /// <summary>Uses one of a consumable (a potion): not in a fight or while dead, like gear, and not
    /// below its level.</summary>
    /// <summary>Seconds between two items used in a fight: Wpf's rule (<see cref="ConsumableItem.CombatCooldown"/>,
    /// one potion every other turn) in Mono's turns of <see cref="Combat.CombatRules.CombatTurn"/>.</summary>
    public const float ItemCooldownSeconds = (ConsumableItem.CombatCooldown + 1) * Combat.CombatRules.CombatTurn;

    /// <summary>When each character last used an item in a fight. Kept beside the character (not on it:
    /// it's Lib's), so it holds across the realm's per-call actions as long as the character lives.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Character, System.Runtime.CompilerServices.StrongBox<DateTime>>
        LastItemInFight = new();

    /// <summary>Seconds before <paramref name="c"/> may use the next item in a fight (0: now).</summary>
    public static float ItemCooldownLeft(Character c, DateTime now) =>
        LastItemInFight.TryGetValue(c, out var last)
            ? MathF.Max(0f, ItemCooldownSeconds - (float)(now - last.Value).TotalSeconds) : 0f;

    /// <summary>Usable while fighting (Wpf's rule: potions in fights, one every other turn), not
    /// while dead. Out of a fight there's no wait.</summary>
    public GameActionResult UseItem(ItemRef item)
    {
        if (player.CurrentHealth <= 0) return GameActionResult.Fail("dead");
        if (Resolve(item) is not ConsumableItem consumable) return GameActionResult.Fail("not_usable");
        if (!consumable.MeetsLevel(player)) return GameActionResult.Fail("level_too_low");   // v0.3 potion tiers
        bool fighting = _isInCombat();
        var now = _clock();
        if (fighting && ItemCooldownLeft(player, now) > 0f) return GameActionResult.Fail("item_cooldown");
        consumable.Use(player);
        player.Inventory.ConsumeOne(consumable);
        if (fighting) LastItemInFight.AddOrUpdate(player, new(now));
        return GameActionResult.Ok;
    }

    public GameActionResult Unequip(string slot)
    {
        if (GearLocked() is { } locked) return GameActionResult.Fail(locked);
        // any slot key (EquipmentType.AllSlots: Weapon, OffHand, ..., Ring1-Ring6, Accessory, Tool:Ore, ...)
        var item = player.InSlot(slot);
        if (item == null) return GameActionResult.Fail("slot_empty");
        if (!player.Inventory.UnequipSlot(slot, player)) return GameActionResult.Fail("inventory_full");
        return GameActionResult.Ok;
    }

    // ── Class / job ───────────────────────────────────────────────────────────

    public GameActionResult ChangeClass(string npcId, string classId)
    {
        if (!TryNpcHere(npcId, out _)) return GameActionResult.Fail("npc_not_here");
        if (classId.Equals(player.Class, StringComparison.OrdinalIgnoreCase)) return GameActionResult.Fail("same_class");

        if (!ClassManager.SetClass(player, classId))
            return Done(GameActionResult.Fail(ClassManager.GetClassChangeCooldownRemaining(player) > TimeSpan.Zero
                ? "class_cooldown" : "cannot_change_class"));

        SkillFactory.UpdateSkills(player); // rebuild the class's skill list
        return GameActionResult.Ok;
    }

    public GameActionResult SetActiveJob(string npcId, string jobId)
    {
        if (!TryNpcHere(npcId, out var npc)) return GameActionResult.Fail("npc_not_here");
        // Only the job this NPC masters can be taken up here.
        if (string.IsNullOrEmpty(jobId) || !string.Equals(npc.MasterJobId, jobId, StringComparison.OrdinalIgnoreCase))
            return GameActionResult.Fail("no_job");
        if (player.ActiveJobId == jobId)    return GameActionResult.Fail("job_already_active");
        if (!JobManager.CanChangeJob(player)) return GameActionResult.Fail("job_cooldown");

        return JobManager.SetActiveJob(player, jobId) ? GameActionResult.Ok : GameActionResult.Fail("cannot_change_job");
    }

    /// <summary>The jobs window (Wpf's Jobs page): work as any job, or stop working (null or empty),
    /// without its master NPC. Stopping is always allowed; starting waits out the job change
    /// cooldown (<see cref="JobManager.JobChangeCooldown"/>).</summary>
    public GameActionResult ChooseJob(string? jobId)
    {
        if (string.IsNullOrEmpty(jobId))
        {
            if (player.ActiveJobId == null) return GameActionResult.Fail("no_active_job");
            JobManager.SetActiveJob(player, null);
            return GameActionResult.Ok;
        }
        if (JobManager.GetById(jobId) is not { } job) return GameActionResult.Fail("no_job");
        if (player.ActiveJobId == job.Id)              return GameActionResult.Fail("job_already_active");
        if (!JobManager.CanChangeJob(player))          return GameActionResult.Fail("job_cooldown");
        return JobManager.SetActiveJob(player, job.Id) ? GameActionResult.Ok : GameActionResult.Fail("cannot_change_job");
    }

    // ── Attributes ────────────────────────────────────────────────────────────

    /// <summary>The five attributes points can go into (Stats keys).</summary>
    public static readonly string[] Attributes = ["STR", "DEX", "END", "INT", "SPR"];

    /// <summary>The character window's + and − (Wpf's Character page): +1 spends an unused point
    /// (one per level from level 2) on <paramref name="stat"/>, −1 takes back one spent there. The
    /// realm decides, so the points can never be more than the levels earned.</summary>
    public GameActionResult AllocateStat(string stat, int delta)
    {
        string key = (stat ?? "").ToUpperInvariant();
        if (!Attributes.Contains(key)) return GameActionResult.Fail("unknown_stat");
        var s = player.Stats;
        if (delta == 1)
        {
            if (s.UnusedPoints <= 0) return GameActionResult.Fail("no_points");
            s.SetBonus(key, s.GetBonus(key) + 1);
            s.UnusedPoints--;
        }
        else if (delta == -1)
        {
            if (s.GetBonus(key) <= 0) return GameActionResult.Fail("nothing_to_refund");
            s.SetBonus(key, s.GetBonus(key) - 1);
            s.UnusedPoints++;
        }
        else return GameActionResult.Fail("invalid_amount");
        // Taking END or SPR back lowers the maximum: no more HP or MP than that.
        player.CurrentHealth = Math.Min(player.CurrentHealth, player.MaxHealth);
        player.CurrentMana   = Math.Min(player.CurrentMana, player.MaxMana);
        return GameActionResult.Ok;
    }

    // ── Healing ───────────────────────────────────────────────────────────────

    /// <remarks>The server's rule is "a Healer-type NPC in the room". Locally the NPC must offer the
    /// "heal" service, which is what Mono shows the Heal button for. The in-combat refusal is new
    /// for Mono: the old inline code healed anywhere, any time.</remarks>
    public HealActionResult Heal(string npcId)
    {
        if (!TryNpcHere(npcId, out var npc) ||
            !(npc.Type == NpcType.Healer || npc.Services.Contains("heal", StringComparer.OrdinalIgnoreCase)))
            return Vitals(false, "no_healer_here");
        if (_isInCombat()) return Vitals(false, "in_combat");

        player.Heal(int.MaxValue, "Healer");
        player.RestoreMana(int.MaxValue, "Healer");
        return Vitals(true, null);
    }

    private HealActionResult Vitals(bool ok, string? reason) =>
        new(ok, reason, player.CurrentHealth, player.MaxHealth, player.CurrentMana, player.MaxMana);

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static T Done<T>(T result) => result;

    private bool TryNpcHere(string npcId, out Npc npc)
    {
        npc = null!;
        return isNpcHere(npcId) && NpcService.TryGet(npcId, out npc) && npc != null;
    }

    /// <summary>The item at the hinted inventory index if it still has this id, else the first with the id.</summary>
    private Item? Resolve(ItemRef r)
    {
        var items = player.Inventory.Items;
        if (r.InventoryIndex >= 0 && r.InventoryIndex < items.Count && items[r.InventoryIndex].Id == r.Id)
            return items[r.InventoryIndex];
        return items.FirstOrDefault(i => i.Id == r.Id);
    }

}
