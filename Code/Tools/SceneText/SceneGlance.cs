// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;

namespace Fluxion.SceneText;

/// <summary>Tells of a scene what stands in the way of having instances of it, without reading it whole.</summary>
public static class SceneGlance
{
    /// <summary>Whether all in a scene hangs from one thing, as in each that others are made of. It is read only as far as to the second that hangs from
    /// nothing. False for what is no scene.</summary>
    /// <param name="instance">What that one is an instance of; null for any other.</param>
    public static bool IsOneThing(ReadOnlySpan<byte> scene, out string? instance)
    {
        (instance, string? named) = (null, null);
        const int InFile = 1, Entity = 2, InEntity = 3;
        if (scene.StartsWith(Encoding.UTF8.Preamble)) scene = scene[Encoding.UTF8.Preamble.Length..];
        var json = new Utf8JsonReader(scene, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var (isIn, hangs, roots) = (false, false, 0);
        try
        {
            while (json.Read())
                switch (json.TokenType)
                {
                    case JsonTokenType.PropertyName when json.CurrentDepth == InFile: isIn = json.ValueTextEquals("entities"u8); break;
                    case JsonTokenType.StartObject when isIn && json.CurrentDepth == Entity: (hangs, named) = (false, null); break;
                    case JsonTokenType.PropertyName when isIn && json.CurrentDepth == InEntity && json.ValueTextEquals("parent"u8):
                        json.Read();
                        hangs = json.TokenType != JsonTokenType.Null;
                        break;
                    case JsonTokenType.PropertyName when isIn && json.CurrentDepth == InEntity && json.ValueTextEquals("instance"u8):
                        json.Read();
                        named = json.TokenType == JsonTokenType.String ? json.GetString() : null;
                        break;
                    case JsonTokenType.EndObject when isIn && json.CurrentDepth == Entity && !hangs:
                        if (++roots > 1) return false;
                        instance = named;
                        break;
                }
        }
        catch (JsonException) { return false; }
        return roots == 1;
    }
}
