// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Generators;

namespace Fluxion.Assets;

/// <summary>What names what in a project, found in the text of every file and kept on the disk, so that only what changed is
/// read again. An asset is named by its id, by its <c>res://</c> path, in code by its name in <c>GameAssets</c>, or by a
/// model from the model's own folder. It reads
/// the project and writes nothing there, but for <see cref="PutRight"/>. Any thread may ask; comparisons wait for each other.
/// <code>
/// var index = AssetIndex.Open(projectFolder, keptIn: ownFolder);
/// index.Follow(null);                       // everything: once when it is opened, and when changes were missed
/// index.Follow([@"C:\Meadow\art\hero.png"]); // what a watcher told
/// foreach (var user in index.UsedBy(hero)) …
/// index.Keep();
/// </code></summary>
public sealed partial class AssetIndex
{
    private const char Separator = '/';
    /// <summary>With more paths than this it is quicker to look at everything.</summary>
    private const int MostPaths = 2000;
    /// <summary>So many files are read before what was found is taken over.</summary>
    private const int Together = 256;
    private const int MostReaders = 4;
    /// <summary>The clock files are marked by stands still for some milliseconds, so two changes may look like one.</summary>
    private static readonly long UnsureTicks = TimeSpan.FromMilliseconds(100).Ticks;

    private readonly string _file;
    /// <summary>One comparison at a time; only it changes what is known.</summary>
    private readonly Lock _following = new();
    /// <summary>What is known, for those who ask meanwhile.</summary>
    private readonly Lock _guard = new();
    private readonly Dictionary<string, IndexEntry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<AssetId, string> _keeper = [];
    /// <summary>The other files with the same id.</summary>
    private readonly Dictionary<AssetId, SortedSet<string>> _doubled = [];
    private readonly HashSet<AssetId> _undecided = [];
    private readonly Dictionary<AssetId, List<string>> _linkUsers = [], _instanceUsers = [];
    private readonly Dictionary<string, List<string>> _pathUsers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<string>> _besideUsers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<string>> _codeUsers = new(StringComparer.Ordinal);

    // What the comparison that runs found; kept through one that was cancelled, so that the next tells it.
    private readonly Dictionary<AssetId, string?> _before = [];
    private readonly HashSet<AssetId> _claimed = [], _changed = [];
    private readonly HashSet<string> _touched = new(StringComparer.OrdinalIgnoreCase);
    private int _comparison;
    private bool _hasSeenAll, _isKept = true;

    // Made when somebody asks, and forgotten when they are others.
    private IReadOnlyList<IndexedFile>? _files;
    private IReadOnlyList<IndexProblem>? _problems;
    private CodeNames? _names;

    private sealed record CodeNames(IReadOnlyDictionary<string, string> ByPath, IReadOnlyDictionary<string, string> PathOf);

    private AssetIndex(string root, string keptIn)
    {
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        _file = Path.Combine(Path.GetFullPath(keptIn), IndexFile.Name);
    }

    /// <summary>The project's folder.</summary>
    public string Root { get; }

    /// <summary>Reads what was kept in a folder, or begins with nothing. The project itself is not looked at yet.</summary>
    /// <param name="keptIn">A folder of its own for each project, outside it.</param>
    public static AssetIndex Open(string root, string keptIn)
    {
        var index = new AssetIndex(root, keptIn);
        IndexFile.DropLeftOver(Path.GetDirectoryName(index._file)!);
        if (IndexFile.Read(index._file) is not { } kept) return index;
        index._entries.EnsureCapacity(kept.Entries.Count);
        foreach (var (id, path) in kept.Keepers) index._keeper[id] = path;
        foreach (var entry in kept.Entries)
        {
            index._entries[entry.Path] = entry;
            index.AddNames(entry);
            if (!entry.AssetId.IsNone && index._keeper.GetValueOrDefault(entry.Id) != entry.Path) index.AddDoubled(entry.Id, entry.Path);
        }
        index._undecided.UnionWith(kept.Undecided);
        (index._comparison, index._hasSeenAll) = (kept.Comparison, kept.HasSeenAll);
        return index;
    }

    /// <summary>Writes what is known to the disk, if it is not there yet. Without it the next start finds the same again, only
    /// slower.</summary>
    public void Keep()
    {
        lock (_following)
        {
            if (_isKept) return;
            KeptIndex kept;
            lock (_guard)
                kept = new()
                {
                    Entries = [.. _entries.Values], Keepers = [.. _keeper.Select(keeper => (keeper.Key, keeper.Value))], Undecided = [.. _undecided],
                    Comparison = _comparison, HasSeenAll = _hasSeenAll,
                };
            IndexFile.Write(_file, kept);
            _isKept = true;
        }
    }

    // ---- Asking

    /// <summary>All files but those that lie beside an asset, by their paths. Made anew after a change, so a large project's are
    /// better asked for beside the window's thread.</summary>
    public IReadOnlyList<IndexedFile> Files
    {
        get
        {
            lock (_guard) return _files ??= [.. _entries.Values.Where(entry => entry.File.IsThere).Select(Shown).OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase)];
        }
    }

    /// <summary>Every id with the file that has it: what <see cref="AssetDatabase.Take"/> takes.</summary>
    public IReadOnlyList<(AssetId Id, string Path)> Assets
    {
        get
        {
            lock (_guard) return [.. _keeper.Select(keeper => (keeper.Key, keeper.Value))];
        }
    }

    /// <summary>The id a file had when it was read, which its <c>.uid</c> file still says while that was not changed since; null where it has
    /// to be read. So whoever goes through the project itself opens only the few that are others.</summary>
    /// <param name="uidChanged">The last change of the <c>.uid</c> file, in universal time.</param>
    public AssetId? IdWhen(string path, DateTime uidChanged)
    {
        lock (_guard) return _entries.TryGetValue(Inside(path), out var entry) && entry.Uid is { IsThere: true, IsUnsure: false } uid && uid.Changed == uidChanged ? entry.Id : null;
    }

    public IndexedFile? Find(string path)
    {
        lock (_guard) return _entries.TryGetValue(Inside(path), out var entry) && entry.File.IsThere ? Shown(entry) : null;
    }

    public IndexedFile? Find(AssetId id)
    {
        lock (_guard) return _keeper.TryGetValue(id, out var path) ? Shown(_entries[path]) : null;
    }

    /// <summary>What an asset is called in code, <c>Art.Hero</c>; null for one that has no name there.</summary>
    public string? CodeNameOf(string path)
    {
        lock (_guard) return Names.ByPath.GetValueOrDefault(Inside(path));
    }

    /// <summary>The files an asset names.</summary>
    public IReadOnlyList<IndexedFile> Uses(AssetId id) => Find(id) is { } file ? Uses(file.Path) : [];

    /// <summary>The files another names, without itself. For one that is no asset too, as code.</summary>
    public IReadOnlyList<IndexedFile> Uses(string path)
    {
        lock (_guard)
        {
            if (!_entries.TryGetValue(Inside(path), out var entry)) return [];
            return [.. entry.AllNames.Select(Meant).OfType<IndexEntry>().Where(used => used.File.IsThere && used.Path != entry.Path).DistinctBy(used => used.Path)
                .OrderBy(used => used.Path, StringComparer.OrdinalIgnoreCase).Select(Shown)];
        }
    }

    /// <summary>The files that name an asset.</summary>
    public IReadOnlyList<AssetUser> UsedBy(AssetId id) => Find(id) is { } file ? UsedBy(file.Path) : UsersOf(id, null);

    /// <summary>The files that name this one, without itself, by path. One that names it in two ways is there twice.</summary>
    public IReadOnlyList<AssetUser> UsedBy(string path)
    {
        lock (_guard) return _entries.TryGetValue(Inside(path), out var entry) ? UsersOf(entry.AssetId, entry.Path) : [];
    }

    private IReadOnlyList<AssetUser> UsersOf(AssetId id, string? path)
    {
        lock (_guard)
        {
            var users = new List<AssetUser>();
            Add(_linkUsers.GetValueOrDefault(id), UseKind.Link);
            Add(_instanceUsers.GetValueOrDefault(id), UseKind.Instance);
            if (path is not null)
            {
                Add(_pathUsers.GetValueOrDefault(path), UseKind.Path);
                Add(_besideUsers.GetValueOrDefault(path), UseKind.Beside);
                if (Names.ByPath.TryGetValue(path, out var name)) Add(_codeUsers.GetValueOrDefault(name), UseKind.Code);
            }
            return [.. users.Distinct().OrderBy(user => user.Path, StringComparer.OrdinalIgnoreCase)];

            void Add(List<string>? paths, UseKind kind)
            {
                foreach (var user in paths ?? [])
                    if (user != path) users.Add(new(user, kind));
            }
        }
    }

    /// <summary>The assets of which nothing was found that uses them, going from the given ones, from code, and from every file
    /// that has no id, as the project's own. Where only the beginning of a path or name is in the code, <c>res://music/</c>, all
    /// that begins so counts as used. That nothing was found is no proof: a person decides.</summary>
    /// <param name="roots">What the game begins with, as its main scene.</param>
    public IReadOnlyList<IndexedFile> NotUsed(IReadOnlyList<AssetId> roots)
    {
        lock (_guard)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var open = new Queue<IndexEntry>();
            foreach (var entry in _entries.Values)
                if (entry.AssetId.IsNone || FileReading.IsCode(entry.Path)) Reach(entry);
            foreach (var root in roots)
                if (_keeper.TryGetValue(root, out var path)) Reach(_entries[path]);
            var beginnings = new HashSet<AssetName>();
            while (open.TryDequeue(out var user))
                foreach (var name in user.AllNames)
                    if (Meant(name) is { } used) Reach(used);
                    else if (name.Kind is UseKind.Path or UseKind.Code && beginnings.Add(name)) ReachAllFrom(name);
            return [.. _entries.Values.Where(entry => entry.File.IsThere && !seen.Contains(entry.Path)).OrderBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase).Select(Shown)];

            void Reach(IndexEntry entry)
            {
                if (seen.Add(entry.Path)) open.Enqueue(entry);
            }

            void ReachAllFrom(AssetName name)
            {
                if (name.Kind == UseKind.Code)
                {
                    foreach (var (called, path) in Names.PathOf)
                        if (called.StartsWith(name.Text + ".", StringComparison.Ordinal)) Reach(_entries[path]);
                    return;
                }
                // $"res://levels/{number}.json"
                var beginning = name.Text.Split('{')[0];
                if (beginning.Length == 0) return;
                foreach (var entry in _entries.Values)
                    if (entry.Path.StartsWith(beginning, StringComparison.OrdinalIgnoreCase)) Reach(entry);
            }
        }
    }

    /// <summary>Ids that two files have, ids whose file is gone, and names of what is not there, by path. Names in code are not
    /// among them, as the compiler tells those.</summary>
    public IReadOnlyList<IndexProblem> Problems
    {
        get
        {
            lock (_guard) return _problems ??= FindProblems();
        }
    }

    private List<IndexProblem> FindProblems()
    {
        var problems = new List<IndexProblem>();
        foreach (var (id, paths) in _doubled)
            foreach (var path in paths) problems.Add(new(IndexProblemKind.DoubledId, path, id, _keeper[id], IsSure: !_undecided.Contains(id)));
        var lost = _entries.Values.Where(entry => !entry.File.IsThere && !entry.Id.IsNone && !Directory.Exists(WholePath(entry.Path))).ToList();
        var nameless = lost.Count == 0 ? [] : _entries.Values.Where(entry => entry.File.IsThere && !entry.Uid.IsThere).ToList();
        var foundAt = lost.ToDictionary(entry => entry.Path, entry => nameless.Where(file => IsMoved(entry, file)).ToList());
        foreach (var entry in lost)
        {
            var places = foundAt[entry.Path];
            // Two that fit, or one that fits two, is a guess.
            var now = places.Count == 1 && foundAt.Values.Count(other => other.Contains(places[0])) == 1 && !_keeper.ContainsKey(entry.Id) ? places[0].Path : null;
            problems.Add(new(IndexProblemKind.LostId, entry.Path, entry.Id, now, IsSure: now is not null));
        }
        foreach (var entry in _entries.Values)
        {
            if (!entry.File.IsThere) continue;
            foreach (var name in entry.IsData ? entry.AllNames : entry.ImportNames)
                if (name.Kind != UseKind.Code && Meant(name) is not { File.IsThere: true } && !IsThereToo(name)) problems.Add(new(IndexProblemKind.MissingAsset, entry.Path, name.Id, Name: name.ToString()));
        }
        return [.. problems.OrderBy(problem => problem.Path, StringComparer.OrdinalIgnoreCase).ThenBy(problem => problem.Kind).ThenBy(problem => problem.Name, StringComparer.Ordinal)];

        // A folder may be named as well, and what lies beside a file.
        bool IsThereToo(AssetName name) => name.Kind == UseKind.Path && (name.Text.Length == 0 || Directory.Exists(WholePath(name.Text))
            || AssetFiles.Beside.Any(beside => name.Text.EndsWith(beside, StringComparison.OrdinalIgnoreCase)) && IsThere(name.Text));
    }

    /// <summary>Whether a file that came is the one that went: it came no earlier and has the same text, or for one that is
    /// no text the same size, time and pieces.</summary>
    private static bool IsMoved(IndexEntry gone, IndexEntry file) =>
        gone.Last.IsThere && gone.Last.Size > 0 && file.Since >= gone.Since && file.File.Size == gone.Last.Size
        && file.Content == gone.Content && file.Sample == gone.Sample && (gone.Content != 0 || gone.Sample != 0 && file.File.Time == gone.Last.Time);

    /// <summary>Puts right what <see cref="Problems"/> told: a copy gets an id of its own, and a <c>.uid</c> file goes to where its
    /// asset is now, with the import settings. A problem that is another by now is passed over. For an id nobody knows the owner of,
    /// a person picks the file that gets another: <c>problem with { Path = problem.Other, Other = problem.Path }</c> turns it round.
    /// While files are still being copied or a branch is changed, wait: a move is a copy until the first file is gone.</summary>
    public IndexChanges PutRight(IEnumerable<IndexProblem> problems)
    {
        lock (_following)
        {
            var paths = new List<string>();
            foreach (var problem in problems)
            {
                if (problem.Other is not { } other) continue;
                var (file, otherFile) = (WholePath(problem.Path), WholePath(other));
                if (problem.Kind == IndexProblemKind.DoubledId && File.Exists(file) && File.Exists(otherFile) && HasId(file, problem.Id) && HasId(otherFile, problem.Id))
                    File.WriteAllText(file + AssetDatabase.UidExtension, new AssetId(Id.Uuid.Random()) + "\n");
                else if (problem.Kind == IndexProblemKind.LostId && !File.Exists(file) && File.Exists(otherFile) && !File.Exists(otherFile + AssetDatabase.UidExtension) && HasId(file, problem.Id))
                {
                    if (File.Exists(file + FileReading.ImportExtension) && !File.Exists(otherFile + FileReading.ImportExtension))
                        File.Move(file + FileReading.ImportExtension, otherFile + FileReading.ImportExtension);
                    File.Move(file + AssetDatabase.UidExtension, otherFile + AssetDatabase.UidExtension);
                }
                else continue;
                paths.Add(problem.Path);
                paths.Add(other);
            }
            return Follow(paths);
        }

        static bool HasId(string file, AssetId id)
        {
            try { return FileReading.ReadId(file + AssetDatabase.UidExtension) == id; }
            catch (Exception gone) when (gone is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    // ---- For what a move changes

    /// <summary>The assets by their names in code, and the files whose names by path or folder may be others: they name what goes, or go themselves.</summary>
    internal (IReadOnlyDictionary<string, string> PathOf, HashSet<string> Users) NamesForMove(Func<string, bool> isMoved)
    {
        lock (_guard)
        {
            var users = _pathUsers.Concat(_besideUsers).Where(path => isMoved(path.Key)).SelectMany(path => path.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
            users.UnionWith(_besideUsers.SelectMany(path => path.Value).Where(isMoved));
            return (Names.PathOf, users);
        }
    }

    internal IReadOnlyList<string> PathsWithId()
    {
        lock (_guard) return [.. _entries.Values.Where(entry => !entry.Id.IsNone).Select(entry => entry.Path)];
    }

    /// <summary>The files whose code has one of these names, or the name of a folder they are in by itself.</summary>
    internal IReadOnlySet<string> CodeUsersOf(IEnumerable<string> names)
    {
        lock (_guard)
        {
            var (users, folders) = (new HashSet<string>(StringComparer.OrdinalIgnoreCase), new HashSet<string>());
            foreach (var name in names)
            {
                users.UnionWith(_codeUsers.GetValueOrDefault(name, []));
                for (var end = name.LastIndexOf('.'); end > 0; end = name.LastIndexOf('.', end - 1)) folders.Add(name[..end]);
            }
            foreach (var folder in folders)
                users.UnionWith(_codeUsers.GetValueOrDefault(folder, []).Where(user => _entries[user].Names.Contains(new AssetName(UseKind.Code, default, folder))));
            return users;
        }
    }

    internal bool IsThere(string path) => File.Exists(WholePath(path));

    // ---- Shared by them

    private static IndexedFile Shown(IndexEntry entry) => new(entry.Path, entry.AssetId, entry.File.Size, entry.File.Changed, entry.Content);

    private string WholePath(string path) => Path.Combine(Root, path.Replace(Separator, Path.DirectorySeparatorChar));

    /// <summary>A path as the index has it, from <c>res://…</c>, a whole path, or one from the project's folder; empty for the
    /// folder itself.</summary>
    internal string Inside(string path)
    {
        if (path.StartsWith(NameFinder.PathScheme, StringComparison.Ordinal)) path = path[NameFinder.PathScheme.Length..];
        else if (Path.IsPathRooted(path)) path = Path.GetRelativePath(Root, path);
        path = path.Replace(Path.DirectorySeparatorChar, Separator).Trim(Separator);
        return path == "." ? "" : path;
    }

    private CodeNames Names
    {
        get
        {
            if (_names is not null) return _names;
            var byPath = GameAssetNames.Of(_entries.Values.Where(entry => !entry.Id.IsNone).Select(entry => entry.Path));
            return _names = new(new Dictionary<string, string>(byPath, StringComparer.OrdinalIgnoreCase), byPath.ToDictionary(name => name.Value, name => name.Key, StringComparer.Ordinal));
        }
    }

    /// <summary>The file a name means, which may be gone.</summary>
    private IndexEntry? Meant(AssetName name)
    {
        if (name.IsById) return _keeper.TryGetValue(name.Id, out var keeper) ? _entries[keeper] : null;
        if (name.Kind is UseKind.Path or UseKind.Beside) return _entries.GetValueOrDefault(name.Text);
        return PathOfCode(name.Text, Names.PathOf) is { } path ? _entries[path.Path] : null;
    }

    /// <summary>The asset a name in code begins with, <c>Art.Hero</c> in <c>Art.Hero.ToString</c>, and how long its own name
    /// is.</summary>
    internal static (string Path, int Length)? PathOfCode(string text, IReadOnlyDictionary<string, string> pathOf)
    {
        for (var end = text.IndexOf('.'); ; end = text.IndexOf('.', end + 1))
        {
            var length = end < 0 ? text.Length : end;
            if (pathOf.TryGetValue(text[..length], out var path)) return (path, length);
            if (end < 0) return null;
        }
    }
}
