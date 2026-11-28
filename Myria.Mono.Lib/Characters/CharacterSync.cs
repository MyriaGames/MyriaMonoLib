using System.Collections;
using System.Reflection;
using Myria.Lib.Core.Entities.Characters;

namespace Myria.Mono.Lib.Characters;

/// <summary>
/// Online, the Mono realm owns the character and sends it again whenever play changed it (kills,
/// deaths). The client keeps one <see cref="Character"/> object that the screen, the HUD and the
/// inventory all hold, so the realm's version is copied <em>into</em> it instead of replacing it.
///
/// Copies every public read/write instance property, and refills the read-only collections
/// (active effects, equipment). Generic on purpose: a field Lib adds later comes along without a
/// change here. Event subscriptions (like LeveledUp) are untouched.
/// </summary>
public static class CharacterSync
{
    private static readonly PropertyInfo[] Settable = typeof(Character)
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0
                    && p.GetSetMethod() is not null && p.GetGetMethod() is not null)
        .ToArray();

    private static readonly PropertyInfo[] Collections = typeof(Character)
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.CanRead && p.GetSetMethod() is null && p.GetIndexParameters().Length == 0
                    && (typeof(IList).IsAssignableFrom(p.PropertyType) || typeof(IDictionary).IsAssignableFrom(p.PropertyType)))
        .ToArray();

    public static void CopyInto(Character target, Character source)
    {
        foreach (var p in Settable)
            p.SetValue(target, p.GetValue(source));

        foreach (var p in Collections)
        {
            switch (p.GetValue(target), p.GetValue(source))
            {
                case (IDictionary to, IDictionary from):
                    to.Clear();
                    foreach (DictionaryEntry e in from) to[e.Key] = e.Value;
                    break;
                case (IList to, IList from):
                    to.Clear();
                    foreach (var item in from) to.Add(item);
                    break;
            }
        }
    }
}
