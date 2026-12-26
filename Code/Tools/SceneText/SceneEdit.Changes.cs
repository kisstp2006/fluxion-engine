// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Fluxion.SceneText;

// What a scene changes inside an instance: a list in the instance's own object, an item for each part that differs. What differs of
// the instance's root stands in that object itself, and a call takes the root like any other part, by the instance's key.
public sealed partial class SceneEdit
{
    /// <summary>Changes a value of a part of an instance, at a path such as <c>SpotLight3D/intensity</c>, <c>enabled</c> or
    /// <c>scripts</c>; everything else of the part stays as the instance's own file has it.</summary>
    /// <param name="part">The part's UUID as this file sees it, which the engine works out from the instance's.</param>
    /// <param name="partPath">Where the part is in the instance, written beside its UUID for people: <c>Arm/Lamp</c>.</param>
    /// <exception cref="ArgumentException">The entity is no instance, or the path or the JSON is wrong; nothing is changed.</exception>
    public void SetInside(Guid instance, Guid part, string partPath, string path, string json)
    {
        if (path is SceneSyntax.Uuid or SceneSyntax.Path or SceneSyntax.Deleted) throw new ArgumentException($"{path} says which part is changed, and is not a value of it");
        // A wrong value is found before anything is written.
        SceneRewriter.ValueOf(json);
        SceneSyntax.Split(path);
        var change = ChangeOf(instance, part, partPath);
        if (part != instance) Remove(instance, change + SceneSyntax.Deleted);
        Set(instance, change + path, json);
    }

    /// <summary>Puts a changed value back to what the instance's own file has. A component left with no changed field goes too,
    /// unless <paramref name="isAdded"/>: one the file does not have is there by its name alone.</summary>
    public void PutBack(Guid instance, Guid part, string path, bool isAdded = false)
    {
        if (HolderOf(instance, part) is not { } change) return;
        var names = SceneSyntax.Split(path);
        if (names[0] == SceneSyntax.Removed)
        {
            PutBackTakenOff(instance, part, change, names);
            return;
        }
        Remove(instance, change + path);
        for (var depth = names.Length - 1; depth > 0 && !(isAdded && depth == 1); depth--)
        {
            var above = change + string.Join('/', names[..depth].Select(SceneSyntax.PathOf));
            if (Target(instance).Json(above) is { } left && IsEmpty(left)) Remove(instance, above);
        }
        DropWithoutChanges(instance, part);
    }

    /// <summary>Puts a part back to what the instance's own file has, one that was deleted too.</summary>
    public void PutBack(Guid instance, Guid part)
    {
        if (IndexOfChange(instance, part) is not (>= 0 and var index)) return;
        Remove(instance, Target(instance).Changes.Count == 1 ? SceneSyntax.Changes : $"{SceneSyntax.Changes}/{index}");
    }

    /// <summary>Has the instance be without a component or a script its own file gives the part. Of scripts of one type the second
    /// is <c>Game.Turret#2</c>, counted as the instance's own file has them, also when the first is taken off. What the scene changes in
    /// it goes too.</summary>
    /// <param name="formerTypes">The names a script's type had before, by which the scene may name it.</param>
    public void TakeOffInside(Guid instance, Guid part, string partPath, string name, IReadOnlyList<string>? formerTypes = null)
    {
        var change = ChangeOf(instance, part, partPath);
        Remove(instance, change + SceneSyntax.PathOf(name));
        var list = change + SceneSyntax.Removed;
        var removed = NamesIn(instance, list);
        if (removed.Contains(name)) return;
        RemoveScriptItem(instance, change + SceneSyntax.Scripts, ScriptPlace.Of(name, formerTypes), removed);
        if (Target(instance).Json(list) is null) Set(instance, list, $"[{Text(name)}]");
        else Set(instance, $"{list}/{removed.Count}", Text(name));
    }

    /// <summary>Puts back what was taken off a part: all of it at the path <c>removed</c>, or one at <c>removed/1</c>.</summary>
    private void PutBackTakenOff(Guid instance, Guid part, string change, string[] path)
    {
        var list = change + SceneSyntax.Removed;
        var removed = NamesIn(instance, list);
        for (var index = removed.Count - 1; index >= 0; index--)
        {
            if (path.Length > 1 && path[1] != index.ToString(CultureInfo.InvariantCulture)) continue;
            var name = removed[index];
            Remove(instance, $"{list}/{index}");
            removed.RemoveAt(index);
            if (name is not null && !removed.Contains(name)) MakeRoomForScript(instance, change + SceneSyntax.Scripts, ScriptPlace.Of(name), removed);
        }
        if (removed.Count == 0) Remove(instance, list);
        DropWithoutChanges(instance, part);
    }

    /// <summary>Has the instance be without a part, and what hangs from it there.</summary>
    public void DeleteInside(Guid instance, Guid part, string partPath)
    {
        if (part == instance) throw new ArgumentException("an instance is deleted itself, and not inside itself");
        var change = ChangeOf(instance, part, partPath);
        foreach (var name in Target(instance).Changes[IndexOfChange(instance, part)].Changed) Remove(instance, change + SceneSyntax.PathOf(name));
        Set(instance, change + SceneSyntax.Deleted, "true");
    }

    /// <summary>Drops the item of a part nothing is said of any more.</summary>
    private void DropWithoutChanges(Guid instance, Guid part)
    {
        if (IndexOfChange(instance, part) is >= 0 and var index && Target(instance).Changes[index] is { IsDeleted: false, Changed.Count: 0 }) PutBack(instance, part);
    }

    /// <summary>What the paths of a part's differences start with; null when it has none.</summary>
    private string? HolderOf(Guid instance, Guid part) =>
        part == instance ? "" : IndexOfChange(instance, part) is >= 0 and var index ? $"{SceneSyntax.Changes}/{index}/" : null;

    /// <summary>As <see cref="HolderOf"/>, the part's item added among the instance's changes when there is none.</summary>
    private string ChangeOf(Guid instance, Guid part, string partPath)
    {
        var target = Target(instance);
        if (target.Instance is null) throw new ArgumentException($"{_file.PathOf(target)} is no instance, and what it holds is changed itself");
        if (HolderOf(instance, part) is { } holder) return holder;
        var item = $"{{ {Text(SceneSyntax.Uuid)}: {Text(part.ToString())}, {Text(SceneSyntax.Path)}: {Text(partPath)} }}";
        var count = target.Changes.Count;
        if (count == 0) Set(instance, SceneSyntax.Changes, $"[ {item} ]");
        else Set(instance, $"{SceneSyntax.Changes}/{count}", item);
        return $"{SceneSyntax.Changes}/{count}/";
    }

    private int IndexOfChange(Guid instance, Guid part)
    {
        var changes = Target(instance).Changes;
        for (var index = 0; index < changes.Count; index++)
            if (changes[index].Part == part) return index;
        return -1;
    }

    private static bool IsEmpty(string json) => SceneSyntax.ItemsAt(Encoding.UTF8.GetBytes(json), 0) is { All.Count: 0 };

    /// <summary>The names in a list of them; null for an item that is none.</summary>
    private List<string?> NamesIn(Guid instance, string list) =>
        ItemsOf(Target(instance), list, "names", item => item.ValueKind == JsonValueKind.String ? item.GetString() : null);

    private static string Text(string text) => $"\"{JsonEncodedText.Encode(text, JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\"";
}
