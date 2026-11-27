using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Services;

namespace Myria.Mono.Lib.Characters;

/// <summary>
/// A character as JSON in Myria.Lib's save format: the Mono realm stores characters this way, and
/// the client reads what the realm sends back with the same code. Game data must be loaded.
/// Straight through to Lib (MONO-007), so every load-time migration Lib adds (retired races, split
/// equipment stacks, ...) reaches Mono characters too.
/// </summary>
public static class CharacterJson
{
    public static string Serialize(Character character) => CharacterService.SerializeCharacter(character);

    public static Character? Deserialize(string json) => CharacterService.DeserializeCharacter(json);
}
