// SPDX-License-Identifier: MIT OR Apache-2.0

namespace Fluxion.SceneText;

/// <summary>What a scene changes in one part of an instance.</summary>
/// <param name="Part">The part's UUID as this file sees it; null when the change names none, and does nothing.</param>
/// <param name="Path">Where the part is, for people: the names from the instance to it.</param>
/// <param name="IsDeleted">Whether the instance is without the part.</param>
/// <param name="Changed">What is changed: components, <c>scripts</c>, <c>name</c>, <c>enabled</c>, <c>removed</c> and the like.</param>
public sealed record SceneChange(Guid? Part, string? Path, bool IsDeleted, IReadOnlyList<string> Changed)
{
    internal static SceneChange Read(ReadOnlySpan<byte> text, int start)
    {
        if (SceneSyntax.ItemsAt(text, start) is not { IsList: false } items) return new(null, null, false, []);
        var changed = items.All.Select(item => item.Name).Distinct().Where(name => name is not (SceneSyntax.Uuid or SceneSyntax.Path or SceneSyntax.Deleted)).ToList();
        return new(Guid.TryParse(TextOf(text, items, SceneSyntax.Uuid), out var part) ? part : null, TextOf(text, items, SceneSyntax.Path),
            items.IndexOf(SceneSyntax.Deleted) is >= 0 and var at && text[items.All[at].ValueStart..items.All[at].ValueEnd].SequenceEqual("true"u8), changed);
    }

    private static string? TextOf(ReadOnlySpan<byte> text, SceneItems items, string name)
    {
        if (items.IndexOf(name) is not (>= 0 and var at)) return null;
        var json = new System.Text.Json.Utf8JsonReader(text[items.All[at].ValueStart..items.All[at].ValueEnd], SceneSyntax.Reading);
        return json.Read() && json.TokenType == System.Text.Json.JsonTokenType.String ? SceneSyntax.TextOf(ref json) : null;
    }
}
