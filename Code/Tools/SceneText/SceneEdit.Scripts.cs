// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;

namespace Fluxion.SceneText;

/// <summary>A script of a part of an instance, as the engine finds the one a difference is of: the scripts of one type are counted, and
/// not their places in the list.</summary>
/// <param name="Type">As a scene names it, <c>Game.Door</c>.</param>
/// <param name="Nth">0 for the first of its type the part has, once those the scene takes off are gone.</param>
public readonly record struct ScriptPlace(string Type, int Nth = 0)
{
    /// <summary>The names the type had before: a scene that has one of them means the same scripts.</summary>
    public IReadOnlyList<string> FormerTypes { get; init; } = [];

    internal bool IsOf(string? type) => type is not null && (type == Type || FormerTypes?.Contains(type) == true);
}

// What a scene changes in the scripts an instance's own file gives it.
public sealed partial class SceneEdit
{
    /// <summary>Changes a field of a script of a part of an instance; its other fields stay as the instance's own file has them.</summary>
    /// <param name="part">As for <see cref="SetInside"/>; the instance's own key for its root.</param>
    /// <param name="field">A field, or a path in it, as <c>Bounds/Width</c>; <c>enabled</c> and <c>pause</c> too.</param>
    /// <exception cref="ArgumentException">The entity is no instance, or the field or the JSON is wrong; nothing is changed.</exception>
    public void SetScriptInside(Guid instance, Guid part, string partPath, ScriptPlace script, string field, string json)
    {
        // Wrong ones are found before anything is written.
        SceneRewriter.ValueOf(json);
        if (SceneSyntax.Split(field)[0] == SceneSyntax.Type) throw new ArgumentException("a script's type says which is changed, and is no field of it");
        if (script.Nth < 0) throw new ArgumentException($"there is no script {script.Nth} of {script.Type}");
        var list = ChangeOf(instance, part, partPath) + SceneSyntax.Scripts;
        if (part != instance) Remove(instance, list[..^SceneSyntax.Scripts.Length] + SceneSyntax.Deleted);
        var types = ScriptTypesIn(instance, list);
        var item = $"{{ {Text(SceneSyntax.Type)}: {Text(script.Type)} }}";
        // Those of the type before it are there by their type alone, to be counted.
        for (var missing = script.Nth + 1 - types.Count(script.IsOf); missing > 0; missing--)
        {
            if (types.Count == 0) Set(instance, list, $"[ {item} ]");
            else Set(instance, $"{list}/{types.Count}", item);
            types.Add(script.Type);
        }
        Set(instance, $"{list}/{IndexOf(types, script)}/{field}", json);
    }

    /// <summary>Puts a field of a script back to what the instance's own file has, or all of its fields without a
    /// <paramref name="field"/>.</summary>
    /// <param name="isAdded">Whether the script is one the instance's own file does not have, which stays by its type alone.</param>
    public void PutBackScript(Guid instance, Guid part, ScriptPlace script, string? field = null, bool isAdded = false)
    {
        if (HolderOf(instance, part) is not { } holder) return;
        var list = holder + SceneSyntax.Scripts;
        var types = ScriptTypesIn(instance, list);
        if (IndexOf(types, script) is not (>= 0 and var index)) return;
        foreach (var name in field is null ? FieldsOf(index) : [field]) Remove(instance, $"{list}/{index}/{name}");
        if (field is not null)
        {
            var names = SceneSyntax.Split(field);
            for (var depth = names.Length - 1; depth > 0; depth--)
            {
                var above = $"{list}/{index}/{string.Join('/', names[..depth].Select(SceneSyntax.PathOf))}";
                if (Target(instance).Json(above) is { } left && IsEmpty(left)) Remove(instance, above);
            }
        }
        if (isAdded) return;
        // One without a difference is only there for those of its type behind it to be counted.
        for (; index >= 0 && FieldsOf(index).Count == 0 && types.FindLastIndex(script.IsOf) == index; index = types.FindLastIndex(script.IsOf))
        {
            Remove(instance, $"{list}/{index}");
            types.RemoveAt(index);
        }
        if (types.Count == 0) Remove(instance, list);
        if (part != instance) DropWithoutChanges(instance, part);

        List<string> FieldsOf(int at) => Target(instance).Json($"{list}/{at}") is { } item && SceneSyntax.ItemsAt(Encoding.UTF8.GetBytes(item), 0) is { IsList: false } fields
            ? [.. fields.All.Select(each => SceneSyntax.PathOf(each.Name)).Where(name => name != SceneSyntax.Type).Distinct()] : [];
    }

    private static int IndexOf(List<string?> types, ScriptPlace script)
    {
        var before = script.Nth;
        return types.FindIndex(type => script.IsOf(type) && before-- == 0);
    }

    /// <summary>The type of each item of a list of scripts; null for one that says none.</summary>
    private List<string?> ScriptTypesIn(Guid instance, string list)
    {
        if (Target(instance).Json(list) is not { } json) return [];
        using var items = JsonDocument.Parse(json, new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        if (items.RootElement.ValueKind != JsonValueKind.Array) throw new ArgumentException($"{list} is no list of scripts");
        return [.. items.RootElement.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.Object && item.TryGetProperty(SceneSyntax.Type, out var type) && type.ValueKind == JsonValueKind.String ? type.GetString() : null)];
    }
}
