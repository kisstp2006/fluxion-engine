// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Fluxion.SceneText;

// What a scene changes inside an instance: a list in the instance's own object, an item for each part that differs.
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
        Remove(instance, $"{change}/{SceneSyntax.Deleted}");
        Set(instance, $"{change}/{path}", json);
    }

    /// <summary>Puts a changed value back to what the instance's own file has. A component left with no changed field goes too,
    /// unless <paramref name="isAdded"/>: one the file does not have is there by its name alone.</summary>
    public void PutBack(Guid instance, Guid part, string path, bool isAdded = false)
    {
        if (IndexOfChange(instance, part) is not (>= 0 and var index)) return;
        var change = $"{SceneSyntax.Changes}/{index}";
        Remove(instance, $"{change}/{path}");
        var names = SceneSyntax.Split(path);
        for (var depth = names.Length - 1; depth > 0 && !(isAdded && depth == 1); depth--)
        {
            var above = $"{change}/{string.Join('/', names[..depth])}";
            if (Target(instance).Json(above) is { } left && IsEmpty(left)) Remove(instance, above);
        }
        if (Target(instance).Changes[index] is { IsDeleted: false, Changed.Count: 0 }) PutBack(instance, part);
    }

    /// <summary>Puts a part back to what the instance's own file has, one that was deleted too.</summary>
    public void PutBack(Guid instance, Guid part)
    {
        if (IndexOfChange(instance, part) is not (>= 0 and var index)) return;
        Remove(instance, Target(instance).Changes.Count == 1 ? SceneSyntax.Changes : $"{SceneSyntax.Changes}/{index}");
    }

    /// <summary>Has the instance be without a component or a script its own file gives the part. Of scripts of one type the second
    /// is <c>Game.Turret#2</c>.</summary>
    public void TakeOffInside(Guid instance, Guid part, string partPath, string name)
    {
        var change = ChangeOf(instance, part, partPath);
        Remove(instance, $"{change}/{name}");
        var list = $"{change}/{SceneSyntax.Removed}";
        if (Target(instance).Json(list) is not { } removed) Set(instance, list, $"[{Text(name)}]");
        else if (SceneSyntax.ItemsAt(Encoding.UTF8.GetBytes(removed), 0) is { } items && !HasText(removed, items, name)) Set(instance, $"{list}/{items.All.Count}", Text(name));
    }

    /// <summary>Has the instance be without a part, and what hangs from it there.</summary>
    public void DeleteInside(Guid instance, Guid part, string partPath)
    {
        var change = ChangeOf(instance, part, partPath);
        foreach (var name in Target(instance).Changes[IndexOfChange(instance, part)].Changed) Remove(instance, $"{change}/{name}");
        Set(instance, $"{change}/{SceneSyntax.Deleted}", "true");
    }

    /// <summary>The path of the part's item among the instance's changes, which is added when there is none.</summary>
    private string ChangeOf(Guid instance, Guid part, string partPath)
    {
        var target = Target(instance);
        if (target.Instance is null) throw new ArgumentException($"{_file.PathOf(target)} is no instance, and what it holds is changed itself");
        if (IndexOfChange(instance, part) is >= 0 and var index) return $"{SceneSyntax.Changes}/{index}";
        var item = $"{{ {Text(SceneSyntax.Uuid)}: {Text(part.ToString())}, {Text(SceneSyntax.Path)}: {Text(partPath)} }}";
        var count = target.Changes.Count;
        if (count == 0) Set(instance, SceneSyntax.Changes, $"[ {item} ]");
        else Set(instance, $"{SceneSyntax.Changes}/{count}", item);
        return $"{SceneSyntax.Changes}/{count}";
    }

    private int IndexOfChange(Guid instance, Guid part)
    {
        var changes = Target(instance).Changes;
        for (var index = 0; index < changes.Count; index++)
            if (changes[index].Part == part) return index;
        return -1;
    }

    private static bool IsEmpty(string json) => SceneSyntax.ItemsAt(Encoding.UTF8.GetBytes(json), 0) is { All.Count: 0 };

    private static bool HasText(string json, SceneItems items, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        return items.All.Any(item => bytes.AsSpan(item.ValueStart..item.ValueEnd).SequenceEqual(Encoding.UTF8.GetBytes(Text(text))));
    }

    private static string Text(string text) => $"\"{JsonEncodedText.Encode(text, JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\"";
}
