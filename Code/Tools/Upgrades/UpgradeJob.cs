// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Fluxion.Upgrades;

/// <summary>A project as the steps of an upgrade change it: nothing is written, and each step finds what those before it made.</summary>
public sealed class UpgradeJob
{
    private const string SceneHeader = "fluxion_scene", Entities = "entities", Changes = "changes", Code = ".cs", CodeProject = ".csproj";
    /// <summary>What is built or kept by tools, and is made anew.</summary>
    internal static readonly string[] LeftFolders = ["bin", "obj", ".git", ".vs", ".idea", ".vscode", ".fluxion"];

    private readonly string _project;
    private readonly Lazy<CodeText> _code;
    /// <summary>By their paths from the project's folder, with slashes.</summary>
    private readonly SortedDictionary<string, Lazy<byte[]>> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly SortedDictionary<string, byte[]> _changed = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IReadOnlyList<JsonPlace>> _places = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<FileEdit>> _edits = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<HandWork> _byHand = [];

    /// <param name="engine">The folder of the engine that the project is to fit.</param>
    internal UpgradeJob(string project, string engine)
    {
        _project = project;
        _code = new(() => new CodeText(engine, _files.Where(static file => file.Key.EndsWith(CodeProject, StringComparison.OrdinalIgnoreCase)).Select(static file => file.Value.Value)));
        foreach (var file in FilesOf(project))
        {
            var path = Path.Combine(project, file);
            _files[file] = new(() => File.ReadAllBytes(path));
        }
    }

    /// <summary>What is left to do by hand in one file.</summary>
    internal sealed record HandWork(string File, int Line, string Text, string Advice);

    /// <summary>The files that were changed, as they are to be.</summary>
    internal IReadOnlyDictionary<string, byte[]> Changed => _changed;

    /// <summary>A project's own files, from its folder.</summary>
    internal static IEnumerable<string> FilesOf(string project)
    {
        IEnumerable<string> In(DirectoryInfo folder) => folder.EnumerateFiles().Select(file => Path.GetRelativePath(project, file.FullName).Replace('\\', '/'))
            .Concat(folder.EnumerateDirectories().Where(static inner => !LeftFolders.Contains(inner.Name, StringComparer.OrdinalIgnoreCase) && inner.LinkTarget is null).SelectMany(In));
        return In(new(project));
    }

    /// <summary>Has one step run, and gives what it changed and what it leaves to do by hand.</summary>
    internal (IReadOnlyList<ChangedFile> Changed, IReadOnlyList<HandWork> ByHand) Do(UpgradeStep step)
    {
        _edits.Clear();
        _byHand.Clear();
        step.Run(this);
        var changed = new List<ChangedFile>();
        foreach (var (file, edits) in _edits.OrderBy(static edited => edited.Key, StringComparer.OrdinalIgnoreCase))
        {
            FileEdit[] inOrder = [.. edits.OrderBy(static edit => edit.Place)];
            var before = BytesOf(file);
            changed.Add(new(file, FileEdits.Show(before, inOrder)));
            _changed[file] = FileEdits.Apply(before, inOrder);
            _places.Remove(file);
        }
        return (changed, [.. _byHand]);
    }

    /// <summary>Gives a property, a field or a method of a type another name wherever C# code uses it, by what the code means and not by its letters.</summary>
    /// <param name="type">With its namespace; types that derive from it count as it.</param>
    public void RenameMember(string type, string member, string newName) => ChangeCode(code => code.Renamed(type, member, newName));

    /// <summary>Gives a type another name, or another namespace, wherever C# code names it.</summary>
    /// <param name="type">With its namespace, as is <paramref name="newType"/>.</param>
    public void RenameType(string type, string newType) => ChangeCode(code => code.Renamed(type, newType));

    /// <summary>Gives a component another name in the scenes, and wherever a file names one of its fields, as a timeline or a graph does.</summary>
    public void RenameComponent(string component, string newName)
    {
        EditScenes(place => place.IsKey && IsComponent(place.Path, component), (place, _) => Key(place, newName));
        EditTexts(text => text.StartsWith(component + ".", StringComparison.Ordinal) ? newName + text[component.Length..] : null);
    }

    /// <summary>Gives a component's field another name in the scenes, and wherever a file names it.</summary>
    public void RenameField(string component, string field, string newName)
    {
        EditFields(component, field, (place, _) => Key(place, newName));
        EditTexts(text => text == $"{component}.{field}" ? $"{component}.{newName}" : null);
    }

    /// <summary>Gives a component's field another value in the scenes, as for one that is counted in another unit.</summary>
    /// <param name="value">From what is there; as JSON.</param>
    public void ChangeField(string component, string field, Func<JsonElement, string> value)
    {
        EditFields(component, field, (place, bytes) =>
        {
            using var read = JsonDocument.Parse(bytes.AsMemory(place.ValueStart..place.ValueEnd));
            return new(place.ValueStart, place.ValueEnd - place.ValueStart, value(read.RootElement));
        });
    }

    /// <summary>Tells each line of the files with an ending that holds a word, for what nobody but a person can change.</summary>
    /// <param name="advice">What to do there, in a few words: <c>use u_color</c>.</param>
    public void ByHand(string ending, string word, string advice)
    {
        foreach (var file in _files.Keys.Where(file => file.EndsWith(ending, StringComparison.OrdinalIgnoreCase)))
            foreach (var (number, line) in Encoding.UTF8.GetString(BytesOf(file)).Split('\n').Index())
                if (HasWord(line, word)) _byHand.Add(new(file, number + 1, line.Trim(), advice));
    }

    private static bool HasWord(string line, string word)
    {
        static bool IsPart(char letter) => char.IsLetterOrDigit(letter) || letter == '_';
        for (var at = line.IndexOf(word, StringComparison.Ordinal); at >= 0; at = line.IndexOf(word, at + 1, StringComparison.Ordinal))
            if ((at == 0 || !IsPart(line[at - 1])) && (at + word.Length == line.Length || !IsPart(line[at + word.Length]))) return true;
        return false;
    }

    private byte[] BytesOf(string file) => _changed.GetValueOrDefault(file) ?? _files[file].Value;

    private void Add(string file, FileEdit edit)
    {
        if (!_edits.TryGetValue(file, out var edits)) _edits[file] = edits = [];
        if (!edits.Exists(other => other.Place == edit.Place)) edits.Add(edit);
    }

    /// <summary>Goes over the code until nothing is found any more: what a name means may be known only once another one is changed, as in <c>all.Where(one => one.Tint > 1).First().Tint</c>.</summary>
    private void ChangeCode(Func<CodeText, IEnumerable<(string File, FileEdit Edit)>> change)
    {
        string[] sources = [.. _files.Keys.Where(static file => file.EndsWith(Code, StringComparison.OrdinalIgnoreCase))];
        for (var isNew = true; isNew;)
        {
            _code.Value.Take(sources.Select(file => (file, FileEdits.Apply(BytesOf(file), EditsOf(file)))));
            (string File, FileEdit Edit)[] found = [.. change(_code.Value).Select(each => (each.File, FileEdits.Before(each.Edit, EditsOf(each.File))))];
            isNew = found.Length > 0;
            foreach (var (file, edit) in found) Add(file, edit);
        }
    }

    /// <summary>What the step that runs has changed in a file so far, in the order of the places.</summary>
    private IReadOnlyList<FileEdit> EditsOf(string file) => _edits.TryGetValue(file, out var edits) ? [.. edits.OrderBy(static edit => edit.Place)] : [];

    private static FileEdit Key(JsonPlace place, string name) => new(place.Start, place.Length, $"\"{JsonEncodedText.Encode(name, JavaScriptEncoder.UnsafeRelaxedJsonEscaping)}\"");

    private IEnumerable<(string File, IReadOnlyList<JsonPlace> Places)> JsonFiles()
    {
        foreach (var file in _files.Keys)
        {
            if (!_places.TryGetValue(file, out var places)) _places[file] = places = MayBeJson(file) ? JsonPlaces.In(BytesOf(file)) : [];
            if (places.Count > 0) yield return (file, places);
        }
    }

    /// <summary>Looks at the first bytes only, so that no picture and no sound is read.</summary>
    private bool MayBeJson(string file)
    {
        if (_changed.TryGetValue(file, out var changed)) return JsonPlaces.IsJson(changed);
        Span<byte> first = stackalloc byte[64];
        using var read = File.OpenRead(Path.Combine(_project, file));
        return JsonPlaces.IsJson(first[..read.ReadAtLeast(first, first.Length, throwOnEndOfStream: false)]);
    }

    private void EditFields(string component, string field, Func<JsonPlace, byte[], FileEdit> edit) =>
        EditScenes(place => place.IsKey && place.Text == field && IsComponent(place.Path[..^1], component), edit);

    /// <param name="edit">Given the place, and the file it is in.</param>
    private void EditScenes(Func<JsonPlace, bool> isWanted, Func<JsonPlace, byte[], FileEdit> edit)
    {
        foreach (var (file, places) in JsonFiles().Where(static file => file.Places.Any(static place => place is { Text: SceneHeader, Path.Length: 1 })))
            foreach (var place in places.Where(isWanted)) Add(file, edit(place, BytesOf(file)));
    }

    /// <summary>Whether a path leads to a component of an entity, or to what a scene changes of one in an instance.</summary>
    private static bool IsComponent(string[] path, string component) => path.Length > 0 && path[^1] == component && path[..^1] is [Entities, JsonPlaces.Item] or [Entities, JsonPlaces.Item, Changes, JsonPlaces.Item];

    private void EditTexts(Func<string, string?> changed)
    {
        foreach (var (file, places) in JsonFiles())
            foreach (var place in places)
                if (!place.IsKey && changed(place.Text) is { } text) Add(file, Key(place, text));
    }
}
