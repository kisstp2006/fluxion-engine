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

    /// <summary>The script a name of what is taken off says, <c>Game.Door#2</c>: there <see cref="Nth"/> counts all the instance's own
    /// file has.</summary>
    internal static ScriptPlace Of(string name, IReadOnlyList<string>? formerTypes = null)
    {
        var mark = name.LastIndexOf('#');
        var isNumbered = int.TryParse(name.AsSpan(mark + 1), out var number) && mark > 0 && number > 0;
        return new(isNumbered ? name[..mark] : name, isNumbered ? number - 1 : 0) { FormerTypes = formerTypes ?? [] };
    }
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
        foreach (var name in field is null ? FieldsOf(instance, $"{list}/{index}") : [field]) Remove(instance, $"{list}/{index}/{name}");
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
        if (types.FindLastIndex(script.IsOf) == index) DropUncounted(instance, list, types, script);
        if (types.Count == 0) Remove(instance, list);
        if (part != instance) DropWithoutChanges(instance, part);
    }

    /// <summary>Takes the differences of a script that is taken off out of the list, so that those behind it still go to their own.</summary>
    /// <param name="removed">What is taken off already, and so not counted in the list.</param>
    private void RemoveScriptItem(Guid instance, string list, ScriptPlace script, List<string?> removed)
    {
        var types = ScriptTypesIn(instance, list);
        if (IndexOf(types, AmongThoseLeft(script, removed)) is not (>= 0 and var index)) return;
        Remove(instance, $"{list}/{index}");
        types.RemoveAt(index);
        // Those before it may have been there only for it to be counted. One behind it may be a script the scene adds, and stays.
        if (types.FindLastIndex(script.IsOf) is >= 0 and var last && last < index) DropUncounted(instance, list, types, script);
        if (types.Count == 0) Remove(instance, list);
    }

    /// <summary>Has a script that is put back be counted again, for those behind it in the list to go to their own.</summary>
    private void MakeRoomForScript(Guid instance, string list, ScriptPlace script, List<string?> removed)
    {
        var types = ScriptTypesIn(instance, list);
        if (IndexOf(types, AmongThoseLeft(script, removed)) is not (>= 0 and var index)) return;
        Set(instance, $"{list}/{types.Count}", $"{{ {Text(SceneSyntax.Type)}: {Text(types[index]!)} }}");
        MoveItem(instance, list, types.Count, index);
    }

    /// <summary>A script counted among all of its type, as it is counted once those taken off are gone.</summary>
    private static ScriptPlace AmongThoseLeft(ScriptPlace script, List<string?> removed) => script with
    {
        Nth = script.Nth - removed.OfType<string>().Distinct().Select(name => ScriptPlace.Of(name)).Count(gone => script.IsOf(gone.Type) && gone.Nth < script.Nth),
    };

    /// <summary>Drops the last scripts of a type while nothing differs in them: such a one is only there for those of its type behind it
    /// to be counted.</summary>
    private void DropUncounted(Guid instance, string list, List<string?> types, ScriptPlace script)
    {
        while (types.FindLastIndex(script.IsOf) is >= 0 and var last && FieldsOf(instance, $"{list}/{last}").Count == 0)
        {
            Remove(instance, $"{list}/{last}");
            types.RemoveAt(last);
        }
    }

    /// <summary>The fields a script of a list says, its type left out.</summary>
    private List<string> FieldsOf(Guid instance, string item) =>
        Target(instance).Json(item) is { } json && SceneSyntax.ItemsAt(Encoding.UTF8.GetBytes(json), 0) is { IsList: false } fields
            ? [.. fields.All.Select(each => SceneSyntax.PathOf(each.Name)).Where(name => name != SceneSyntax.Type).Distinct()] : [];

    private static int IndexOf(List<string?> types, ScriptPlace script)
    {
        var before = script.Nth;
        return types.FindIndex(type => script.IsOf(type) && before-- == 0);
    }

    /// <summary>The type of each item of a list of scripts; null for one that says none.</summary>
    private List<string?> ScriptTypesIn(Guid instance, string list) => ItemsOf(Target(instance), list, "scripts", TypeOf);

    private static string? TypeOf(JsonElement script) =>
        script.ValueKind == JsonValueKind.Object && script.TryGetProperty(SceneSyntax.Type, out var type) && type.ValueKind == JsonValueKind.String ? type.GetString() : null;

    /// <summary>What is made of each item of a list; none when there is no list.</summary>
    private static List<string?> ItemsOf(SceneEntity entity, string list, string what, Func<JsonElement, string?> read)
    {
        if (entity.Json(list) is not { } json) return [];
        using var items = JsonDocument.Parse(json, SceneSyntax.ReadingValues);
        if (items.RootElement.ValueKind != JsonValueKind.Array) throw new ArgumentException($"{list} is no list of {what}");
        return [.. items.RootElement.EnumerateArray().Select(read)];
    }
}
