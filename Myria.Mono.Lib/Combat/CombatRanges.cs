using System.Text.Json;

namespace Myria.Mono.Lib.Combat;

/// <summary>
/// Real-time reach that Lib's data doesn't carry (RT2/RT3): per-skill ranges (a short spell next to
/// a long one on the same class, a melee strike on a ranged class) and ranged monsters' attack
/// range. Mono's own data (Data/combat_ranges.json, shipped as Content/combat_ranges.json next to
/// the client and the realm), so the shared skills.json/monsters.json stay as they are; the realm
/// and the client read the same file, so prediction and the realm agree.
/// </summary>
public static class CombatRanges
{
    public static readonly string Path = System.IO.Path.Combine("Content", "combat_ranges.json");

    private static Dictionary<string, float>? _skills;
    private static Dictionary<int, float>? _monsters;
    private static readonly object Gate = new();

    /// <summary>A skill's own reach from the file, or null (the class reach applies).</summary>
    public static float? Skill(string? skillId)
    {
        if (string.IsNullOrEmpty(skillId)) return null;
        Ensure();
        return _skills!.TryGetValue(skillId, out float r) ? r : null;
    }

    /// <summary>A monster's attack range from the file, or null (melee).</summary>
    public static float? Monster(int monsterId)
    {
        Ensure();
        return _monsters!.TryGetValue(monsterId, out float r) ? r : null;
    }

    /// <summary>Replaces the ranges (tests, or a host loading its own file).</summary>
    public static void Set(IReadOnlyDictionary<string, float> skills, IReadOnlyDictionary<int, float> monsters)
    {
        lock (Gate)
        {
            _skills = new(skills, StringComparer.OrdinalIgnoreCase);
            _monsters = new(monsters);
        }
    }

    private static void Ensure()
    {
        if (_skills is not null) return;
        lock (Gate)
        {
            if (_skills is not null) return;
            var skills = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            var monsters = new Dictionary<int, float>();
            string file = System.IO.Path.Combine(AppContext.BaseDirectory, Path);
            if (!File.Exists(file)) file = Path;
            if (File.Exists(file))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                if (doc.RootElement.TryGetProperty("skills", out var s))
                    foreach (var p in s.EnumerateObject())
                        if (p.Value.TryGetSingle(out float r) && r > 0f) skills[p.Name] = r;
                if (doc.RootElement.TryGetProperty("monsters", out var m))
                    foreach (var p in m.EnumerateObject())
                        if (int.TryParse(p.Name, out int id) && p.Value.TryGetSingle(out float r) && r > 0f) monsters[id] = r;
            }
            _monsters = monsters;
            _skills = skills;
        }
    }
}
