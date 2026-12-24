// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;

namespace Fluxion.Core.Scenes;

/// <summary>What an entity's object in a scene's text says of its being a layer, seen before anything is made of it.</summary>
internal readonly record struct LayerText(bool IsLayer, bool IsInstance, string? Scene, bool IsAlwaysThere, bool FromStart)
{
    /// <summary>Whether it is made when a viewpoint is near, or by code, and let go again.</summary>
    public bool ComesAndGoes => IsLayer && !IsAlwaysThere && (IsInstance || Scene is not null);

    /// <summary>Whether it is not made with the scene.</summary>
    public bool IsLeftOut => ComesAndGoes && !FromStart;

    /// <summary>Whether any entity of a scene may be a layer: most scenes are looked through once and never again.</summary>
    public static bool IsIn(ReadOnlySpan<byte> scene) => scene.IndexOf("\"SceneLayer\""u8) >= 0;

    /// <summary>Reads ahead in the entity's object the reader is at.</summary>
    public static LayerText Of(Utf8JsonReader json)
    {
        var found = new LayerText();
        if (json.TokenType != JsonTokenType.StartObject) return found;
        while (SceneReader.NextField(ref json))
        {
            var isInstance = json.ValueTextEquals(Scenes.Scene.InstanceKey);
            var isLayer = json.ValueTextEquals(Scenes.Scene.LayerKey);
            json.Read();
            if (isInstance) found = found with { IsInstance = json.TokenType == JsonTokenType.String };
            if (isLayer && json.TokenType == JsonTokenType.StartObject) found = OfComponent(ref json, found with { IsLayer = true });
            else json.Skip();
        }
        return found;
    }

    private static LayerText OfComponent(ref Utf8JsonReader json, LayerText found)
    {
        while (SceneReader.NextField(ref json))
        {
            var (isScene, isLoad, isFromStart) = (json.ValueTextEquals(Scenes.Scene.LayerSceneKey), json.ValueTextEquals("load"u8), json.ValueTextEquals("from_start"u8));
            json.Read();
            if (isScene && json.TokenType == JsonTokenType.String) found = found with { Scene = json.GetString() };
            else if (isLoad) found = found with { IsAlwaysThere = json.TokenType == JsonTokenType.String ? json.ValueTextEquals("always"u8) : json.TokenType == JsonTokenType.Number && json.GetInt32() == (int)LayerLoad.Always };
            else if (isFromStart) found = found with { FromStart = json.TokenType == JsonTokenType.True };
            json.Skip();
        }
        return found;
    }
}
