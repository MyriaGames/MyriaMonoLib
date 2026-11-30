using System.Text.RegularExpressions;
using Myria.Lib.Core.Entities;
using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Models;
using Myria.Lib.Core.Services.Builder;
using Myria.Lib.Core.Services.Manager;
using Myria.Lib.Core.Systems.Enums;

namespace Myria.Mono.Lib.Characters;

/// <summary>
/// How a new Mono character is made: the one code path for the client's offline creation screen
/// and the Mono realm, which builds the character itself from name + race + class (the client never
/// uploads one). Mono's ruleset differs from the classic clients' on purpose (real-time combat:
/// 100 base HP instead of 30), so this lives here rather than in Myria.Lib.
/// </summary>
public static partial class CharacterCreation
{
    public const int MaxNameLength = 18;

    public enum NameProblem { None, Empty, TooLong, InvalidCharacters }

    /// <summary>Letters, digits, underscore and hyphen, at most <see cref="MaxNameLength"/>. The
    /// name is also part of local save-file names, so path characters never get in.</summary>
    public static NameProblem CheckName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return NameProblem.Empty;
        if (name.Length > MaxNameLength) return NameProblem.TooLong;
        return NameChars().IsMatch(name) ? NameProblem.None : NameProblem.InvalidCharacters;
    }

    public static bool IsSelectableRace(string? race) =>
        !string.IsNullOrWhiteSpace(race) && RaceProfile.All.ContainsKey(race);

    /// <summary>Exists, isn't Runic Mage (rune magic is out of v0.3's scope) and isn't forbidden
    /// for <paramref name="race"/>.</summary>
    public static bool IsSelectableClass(string? race, string? cls) =>
        !string.IsNullOrWhiteSpace(cls) &&
        ClassProfile.All.ContainsKey(cls) &&
        !cls.Equals(CharacterClass.RunicMage, StringComparison.OrdinalIgnoreCase) &&
        !IsForbiddenFor(race, cls);

    /// <summary>The race's own restriction only (what the creation screen greys out).</summary>
    public static bool IsForbiddenFor(string? race, string cls) =>
        race is not null && RaceProfile.All.TryGetValue(race, out var rp) && rp.ForbiddenClasses.Contains(cls);

    /// <summary>A new level-1 character with full HP and MP, its class skills and its starting gear. Game data must be
    /// loaded. The caller validates name, race and class first.</summary>
    public static Character CreateNew(string name, string race, string cls)
    {
        var rp = RaceProfile.All[race];
        var stats = new Stats
        {
            Strength     = 10 + rp.BaseStatBonus.GetValueOrDefault("STR"),
            Dexterity    = 10 + rp.BaseStatBonus.GetValueOrDefault("DEX"),
            Endurance    = 10 + rp.BaseStatBonus.GetValueOrDefault("END"),
            Intelligence = 10 + rp.BaseStatBonus.GetValueOrDefault("INT"),
            Spirit       = 10 + rp.BaseStatBonus.GetValueOrDefault("SPR"),
            BaseHealth   = 100 + rp.BaseHpBonus,
            BaseMana     = 30  + rp.BaseManaBonus,
        };
        var character = new Character(name, stats)
        {
            Race         = race,
            Class        = cls,
            Level        = 1,
            RaceSelected = true,
        };
        // v0.3: the class's full starting set (Lib starting_items.json), worn where it fits, as in Wpf
        // and the classic realm; HP and MP are filled after it, so its bonuses count.
        StartingEquipmentService.GrantStartingEquipment(character);
        SkillFactory.UpdateSkills(character);
        character.CurrentHealth = character.MaxHealth > 0 ? character.MaxHealth : stats.BaseHealth;
        character.CurrentMana   = character.MaxMana   > 0 ? character.MaxMana   : stats.BaseMana;
        return character;
    }

    [GeneratedRegex(@"^[\p{L}\p{N}_-]+$")]
    private static partial Regex NameChars();
}
