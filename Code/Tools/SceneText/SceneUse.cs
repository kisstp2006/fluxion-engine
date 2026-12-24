// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text.Json;

namespace Fluxion.SceneText;

/// <summary>A place in a scene where an entity names a UUID.</summary>
/// <param name="Entity">Who names it, by its key.</param>
/// <param name="Path">Where, as <see cref="SceneEntity.Json"/> takes it: <c>scripts/0/Target</c>.</param>
/// <param name="Named">The UUID.</param>
public readonly record struct SceneUse(Guid Entity, string Path, Guid Named)
{
    /// <summary>Every place where an entity names a UUID, from its <see cref="SceneEntity.Object"/>, whose memory is never written to
    /// again: another thread may be asked while the scene is worked on.</summary>
    /// <param name="entity">Its key.</param>
    public static IReadOnlyList<SceneUse> In(Guid entity, ReadOnlyMemory<byte> text)
    {
        var found = new List<SceneUse>();
        var json = new Utf8JsonReader(text.Span, SceneSyntax.Reading);
        if (json.Read()) Find(ref json, entity, "", static _ => true, found);
        return found;
    }

    /// <summary>Every place in an entity's object where a wanted UUID is a value, in the file's order. Its own and its parent's are no
    /// uses, nor is that of a part whose changes it holds.</summary>
    internal static void Find(ref Utf8JsonReader json, Guid entity, string path, Func<Guid, bool> isWanted, List<SceneUse> found)
    {
        if (SceneSyntax.UuidOf(ref json) is { } uuid && isWanted(uuid)) found.Add(new(entity, path, uuid));
        if (json.TokenType is not (JsonTokenType.StartObject or JsonTokenType.StartArray)) return;
        var isList = json.TokenType == JsonTokenType.StartArray;
        for (var item = 0; json.Read() && json.TokenType is not (JsonTokenType.EndObject or JsonTokenType.EndArray); item++)
        {
            var name = item.ToString(CultureInfo.InvariantCulture);
            if (!isList)
            {
                name = SceneSyntax.PathOf(SceneSyntax.TextOf(ref json));
                json.Read();
            }
            if (SaysWhoItIs(path, name)) json.Skip();
            else Find(ref json, entity, path.Length == 0 ? name : $"{path}/{name}", isWanted, found);
        }
    }

    private static bool SaysWhoItIs(string path, string name)
    {
        if (name is not (SceneSyntax.Uuid or SceneSyntax.Parent)) return false;
        // The change itself, changes/3, and not what is deeper in it.
        return path.Length == 0 || name == SceneSyntax.Uuid && path.StartsWith(ChangesStart, StringComparison.Ordinal) && !path.AsSpan(ChangesStart.Length).Contains('/');
    }

    private const string ChangesStart = SceneSyntax.Changes + "/";
}
