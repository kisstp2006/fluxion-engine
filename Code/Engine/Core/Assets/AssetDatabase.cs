// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Id;

namespace Fluxion.Core.Assets;

/// <summary>Where each asset of the project is, by its <see cref="AssetId"/>, learnt from the <c>.uid</c> files under
/// the project's root. Hidden folders and what a build makes (<c>bin</c>, <c>obj</c>) are passed over. The project is
/// gone through the first time an id or a path is not known, and again after <see cref="Rescan"/>. Any thread may ask.
/// <code>
/// var path = assets.PathOf(GameAssets.Art.Hero);             // res://art/hero.png
/// var relative = assets.RelativePathOf(GameAssets.Art.Hero); // art/hero.png
/// if (assets.TryFindId("res://art/hero.png", out var id)) …
/// </code>
/// What an importer makes of a file - a model's meshes, materials, pictures and animations - is kept as the file's
/// parts, each by its <see cref="AssetId.Part"/> id, at the file's path and the part's name after a <c>#</c>:
/// <c>res://models/robot.glb#animations</c>. What is saved spells one by the file's id and the name,
/// <c>uid://…#mesh/0</c>, so that it is found before the file has been read.</summary>
public sealed class AssetDatabase
{
    public const string UidExtension = ".uid";
    public const char PartSeparator = '#';
    /// <summary>The list an exported game has in place of its <c>.uid</c> files, at its root: a line for each asset, its id and its path.</summary>
    public const string ListFile = "fluxion-assets.list";
    /// <summary>What a path from the project's folder begins with.</summary>
    public const string ProjectScheme = "res://";
    private const char Separator = '/';
    /// <summary>What a build makes.</summary>
    private static readonly string[] BuiltFolders = ["bin", "obj", "zig-out", "zig-pkg"];

    /// <summary>What is known of the files. A search through the project fills new ones and puts them in place of these, so that whoever asks
    /// meanwhile is not kept waiting.</summary>
    private Dictionary<AssetId, string> _pathById = [];
    private Dictionary<string, AssetId> _idByPath = new(StringComparer.Ordinal);
    /// <summary>Parts an importer added; kept through a rescan, and found at their file's path wherever it moves.</summary>
    private readonly Dictionary<AssetId, (AssetId Owner, string Name)> _parts = [];
    private readonly Lock _guard = new();
    /// <summary>Held while the project is gone through: one does, and others who need what comes of it wait. It is taken before
    /// <see cref="_guard"/>, never after.</summary>
    private readonly Lock _search = new();
    private bool _scanned;
    /// <summary>What was done to the files here while the project is gone through, which may have missed it; null while it is not.</summary>
    private List<Action>? _meanwhile;

    /// <param name="overlayRoot">A folder laid over the project's, whose files stand before those of the same path.</param>
    public AssetDatabase(string projectRoot, string? overlayRoot = null)
    {
        ProjectRoot = Path.GetFullPath(projectRoot);
        OverlayRoot = overlayRoot is null ? null : Path.GetFullPath(overlayRoot);
    }

    public string ProjectRoot { get; }
    public string? OverlayRoot { get; }

    /// <summary>How many assets it knows, going through the project first if it has not yet.</summary>
    public int Count
    {
        get
        {
            NeedAll();
            lock (_guard) return _pathById.Count;
        }
    }

    /// <summary>Every asset with its path from the project's root, in the order of the paths.</summary>
    public IReadOnlyList<(AssetId Id, string Path)> List()
    {
        NeedAll();
        lock (_guard)
        {
            return [.. _pathById.Select(asset => (asset.Key, asset.Value)).OrderBy(asset => asset.Value, StringComparer.OrdinalIgnoreCase)];
        }
    }

    /// <summary>Whether there is an asset whose file ends in <paramref name="extension"/>, written with its dot.</summary>
    public bool HasAny(string extension)
    {
        NeedAll();
        lock (_guard)
        {
            foreach (var path in _pathById.Values)
                if (path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }

    /// <summary>Forgets what it knew and reads every <c>.uid</c> file again: after files were moved outside the
    /// engine.</summary>
    public void Rescan()
    {
        lock (_search) ScanAll();
    }

    /// <summary>Goes through the project where that was not done yet.</summary>
    private void NeedAll()
    {
        if (IsKnown()) return;
        lock (_search)
            if (!IsKnown()) ScanAll();

        bool IsKnown()
        {
            lock (_guard) return _scanned;
        }
    }

    /// <summary>Whether anything is known: of the whole project, or of what was taken over from the last time, which has to be kept up as well.</summary>
    private bool IsFilled => _scanned || _pathById.Count > 0;

    /// <summary>Takes over what another has found already, a tool that follows the files itself, in place of reading every
    /// <c>.uid</c> file. Paths are from the project's root; of two with one id the first counts.</summary>
    /// <param name="isWhole">False for what was known the last time: it is gone by until something is asked for that is not in it, and the
    /// project is gone through then.</param>
    public void Take(IReadOnlyList<(AssetId Id, string Path)> all, bool isWhole = true)
    {
        lock (_guard) Fill(all, isWhole);
    }

    /// <summary>Takes over what another database of the same project knows now, without a search and without waiting for one: two of one
    /// program, as a tool's own and its engine's, need not both read every <c>.uid</c> file.</summary>
    public void TakeFrom(AssetDatabase other)
    {
        IReadOnlyList<(AssetId, string)> all;
        bool isWhole;
        lock (other._guard) (all, isWhole) = ([.. other._pathById.Select(asset => (asset.Key, asset.Value))], other._scanned);
        if (all.Count > 0 || isWhole) Take(all, isWhole);
    }

    private void Fill(IReadOnlyList<(AssetId Id, string Path)> all, bool isWhole)
    {
        (_pathById, _idByPath, _scanned) = (new(all.Count), new(all.Count, StringComparer.Ordinal), isWhole);
        foreach (var (id, path) in all) Remember(id, path);
    }

    /// <summary>Follows a file or a folder that was moved with the <c>.uid</c> files in it, without looking at the disc. Where that
    /// is a folder nothing is looked for in, it is forgotten.</summary>
    public void Moved(string from, string to)
    {
        var (before, now) = (Plain(from), Plain(to));
        lock (_guard)
        {
            _meanwhile?.Add(Follow);
            if (IsFilled) Follow();
        }

        void Follow()
        {
            var moved = _pathById.Where(asset => asset.Value.Equals(before, StringComparison.OrdinalIgnoreCase) || asset.Value.StartsWith(before + Separator, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var (id, path) in moved)
            {
                _pathById.Remove(id);
                _idByPath.Remove(path);
            }
            foreach (var (id, path) in moved)
            {
                var moving = now + path[before.Length..];
                if (!moving.Split(Separator).SkipLast(1).Any(IsPassedOver)) Remember(id, moving);
            }
        }

        static string Plain(string path) => WithoutScheme(path).Replace(Path.DirectorySeparatorChar, Separator).Trim(Separator);
    }

    /// <summary>Follows files that came, or were moved or renamed, as another that watches the project found them: each with its id and its path from the
    /// project's root. Of two files with one id the one that had it keeps it for as long as it is there.</summary>
    public void Follow(IReadOnlyList<(AssetId Id, string Path)> files)
    {
        lock (_guard)
        {
            _meanwhile?.Add(() => Follow(files));
            if (!IsFilled) return;
            Dictionary<string, AssetId>? now = null;
            foreach (var (id, path) in files)
            {
                if (_pathById.TryGetValue(id, out var before))
                {
                    if (before == path || File.Exists(Path.Combine(ProjectRoot, before)) && !IsAnothers(before, id)) continue;
                    _pathById.Remove(id);
                    _idByPath.Remove(before);
                }
                if (_idByPath.Remove(path, out var other)) _pathById.Remove(other);
                Remember(id, path);
            }

            // It was moved, and what is there came in its place.
            bool IsAnothers(string path, AssetId id)
            {
                if (now is null)
                {
                    now = new(files.Count, StringComparer.Ordinal);
                    foreach (var file in files) now[file.Path] = file.Id;
                }
                return now.TryGetValue(path, out var there) && there != id;
            }
        }
    }

    /// <summary>Reads the <c>.uid</c> file of one asset that came, unless its id is another's.</summary>
    internal void TryAdd(string relative)
    {
        lock (_guard)
        {
            relative = relative.Replace(Path.DirectorySeparatorChar, Separator);
            _meanwhile?.Add(() => TryAdd(relative));
            if (IsFilled && !relative.Split(Separator).SkipLast(1).Any(IsPassedOver) && File.Exists(Path.Combine(ProjectRoot, relative)) && ReadId(Path.Combine(ProjectRoot, relative + UidExtension)) is { } id) Remember(id, relative);
        }
    }

    private void ScanAll()
    {
        lock (_guard) _meanwhile = [];
        var found = new List<(AssetId Id, string Path)>();
        if (OverlayRoot is { } overlay && Directory.Exists(overlay)) Scan(overlay, overlay, found);
        if (!TryReadList(found)) Scan(ProjectRoot, ProjectRoot, found);
        lock (_guard)
        {
            var meanwhile = _meanwhile;
            _meanwhile = null;
            Fill(found, isWhole: true);
            foreach (var again in meanwhile!) again();
        }
    }

    /// <summary>Reads the list where there is one: thousands of small files take a second and more to open.</summary>
    private bool TryReadList(List<(AssetId Id, string Path)> found)
    {
        var list = Path.Combine(ProjectRoot, ListFile);
        if (!File.Exists(list)) return false;
        foreach (var line in File.ReadLines(list))
            if (line.IndexOf(' ') is > 0 and var space && AssetId.TryParse(line.AsSpan(0, space), out var id)) found.Add((id, line[(space + 1)..]));
        return true;
    }

    /// <summary>The list of the assets of the project in <paramref name="root"/> whose <c>.uid</c> files are among
    /// <paramref name="files"/>, paths from there with <c>/</c> between the names.</summary>
    public static byte[] ListOf(string root, IEnumerable<string> files)
    {
        var list = new System.Text.StringBuilder();
        foreach (var file in files)
        {
            if (!file.EndsWith(UidExtension, StringComparison.OrdinalIgnoreCase)) continue;
            var asset = file[..^UidExtension.Length];
            if (File.Exists(Path.Combine(root, asset)) && ReadId(Path.Combine(root, file)) is { } id) list.Append(id).Append(' ').Append(asset).Append('\n');
        }
        return System.Text.Encoding.UTF8.GetBytes(list.ToString());
    }

    private static void Scan(string root, string folder, List<(AssetId Id, string Path)> found)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*" + UidExtension))
        {
            var asset = file[..^UidExtension.Length];
            if (File.Exists(asset) && ReadId(file) is { } id) found.Add((id, Path.GetRelativePath(root, asset).Replace(Path.DirectorySeparatorChar, Separator)));
        }
        foreach (var inner in Directory.EnumerateDirectories(folder))
        {
            var name = Path.GetFileName(inner);
            if (IsPassedOver(name)) continue;
            try
            {
                Scan(root, inner, found);
            }
            catch (Exception gone) when (gone is IOException or UnauthorizedAccessException)
            {
                // Moved away meanwhile, or not ours to read: the rest of the project is still known.
            }
        }
    }

    /// <summary>Whether no asset is looked for in a folder of this name: a hidden one, or one a build makes.</summary>
    public static bool IsPassedOver(string folderName) => folderName.StartsWith('.') || BuiltFolders.Contains(folderName);

    /// <summary>The id in a <c>.uid</c> file; null for one another program is writing or took away as it was found: the next
    /// <see cref="Rescan"/> has it.</summary>
    private static AssetId? ReadId(string file)
    {
        try
        {
            return AssetId.TryParse(File.ReadAllText(file), out var id) ? id : null;
        }
        catch (Exception busy) when (busy is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The first file to claim a UUID keeps it: a file copied with its <c>.uid</c> file is two files and one
    /// UUID, and the copy is the one to be given a new one.</summary>
    private void Remember(AssetId id, string relative)
    {
        if (_pathById.TryAdd(id, relative)) _idByPath.TryAdd(relative, id);
    }

    internal static string WithoutScheme(string path) =>
        path.StartsWith(ProjectScheme, StringComparison.Ordinal) ? path[ProjectScheme.Length..] : path;

    /// <summary>The asset's path from the project's root, <c>art/hero.png</c>, or a part's,
    /// <c>models/robot.glb#animations</c>; null for an id no file has.</summary>
    public string? RelativePathOf(AssetId id) =>
        TryGetPart(id, out var owner, out var name) ? FilePathOf(owner) is { } path ? path + PartSeparator + name : null : FilePathOf(id);

    private string? FilePathOf(AssetId id)
    {
        lock (_guard)
        {
            if (_pathById.TryGetValue(id, out var relative)) return relative;
            if (_scanned) return null;
        }
        NeedAll();
        lock (_guard) return _pathById.GetValueOrDefault(id);
    }

    /// <summary>The file of a path that may name a part of it: <c>res://robot.glb</c> of <c>res://robot.glb#mesh/0</c>.</summary>
    public static string FileOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var split = path.IndexOf(PartSeparator);
        return split < 0 ? path : path[..split];
    }

    /// <summary>Keeps a part of <paramref name="owner"/> an importer made, and gives its id: the same for the same
    /// file and name, every time.</summary>
    public AssetId AddPart(AssetId owner, string name)
    {
        if (owner.IsNone) throw new ArgumentException("a part needs the asset it is part of", nameof(owner));
        if (name.Contains(PartSeparator)) throw new ArgumentException($"a part's name has no '{PartSeparator}'", nameof(name));
        var id = owner.Part(name);
        lock (_guard) _parts[id] = (owner, name);
        return id;
    }

    /// <summary>The file a part was made from, and the part's name; false for an id that is no part.</summary>
    public bool TryGetPart(AssetId id, out AssetId owner, out string name)
    {
        lock (_guard)
        {
            var found = _parts.TryGetValue(id, out var part);
            (owner, name) = (part.Owner, part.Name ?? "");
            return found;
        }
    }

    /// <summary><c>res://</c> and the asset's path from the root.</summary>
    public string? PathOf(AssetId id) => RelativePathOf(id) is { } relative ? ProjectScheme + relative : null;

    /// <summary>The <c>res://</c> path of an asset spelt by its id, <c>uid://…</c>; null for any other text.</summary>
    public string? PathOf(string id) => id.StartsWith(AssetId.Scheme, StringComparison.Ordinal) && TryParse(id, out var asset) ? PathOf(asset) : null;

    /// <summary>An asset's id from how it is saved: <c>uid://…</c>, or a part's, <c>uid://…#mesh/0</c>, which is kept as
    /// its file's from here on; false for any other text.</summary>
    public bool TryParse(string text, out AssetId id)
    {
        var split = text.IndexOf(PartSeparator);
        if (split < 0) return AssetId.TryParse(text, out id);
        id = AssetId.None;
        if (split == text.Length - 1 || !AssetId.TryParse(text.AsSpan(0, split), out var owner) || owner.IsNone) return false;
        id = AddPart(owner, text[(split + 1)..]);
        return true;
    }

    /// <summary>How an asset is saved: <see cref="TryParse"/> reads it back.</summary>
    public string Spell(AssetId id) => TryGetPart(id, out var owner, out var name) ? owner.ToString() + PartSeparator + name : id.ToString();

    /// <summary>The asset's path from a folder of the project (<c>res://levels</c>) or from another asset's folder:
    /// <c>../art/hero.png</c>.</summary>
    public string? RelativePath(AssetId id, string fromFolder)
    {
        if (RelativePathOf(id) is not { } relative) return null;
        var from = Path.Combine(ProjectRoot, WithoutScheme(fromFolder));
        return Path.GetRelativePath(from, Path.Combine(ProjectRoot, relative)).Replace(Path.DirectorySeparatorChar, Separator);
    }

    /// <summary>Where the asset is on the disc, while the project is a folder; a shipped pack has no such place.</summary>
    public string? FileSystemPathOf(AssetId id)
    {
        if (TryGetPart(id, out _, out _) || FilePathOf(id) is not { } relative) return null;
        var native = relative.Replace(Separator, Path.DirectorySeparatorChar);
        return OverlayRoot is { } overlay && Path.Combine(overlay, native) is var laidOver && File.Exists(laidOver) ? laidOver : Path.Combine(ProjectRoot, native);
    }

    /// <summary>The id of the asset at a <c>res://</c> path or a path from the root, for code and the console; a
    /// part's, at its file's path and its name, once an importer added it.</summary>
    public bool TryFindId(string path, out AssetId id)
    {
        var relative = WithoutScheme(path);
        var split = relative.IndexOf(PartSeparator);
        if (split < 0) return TryFindFileId(relative, out id);
        id = TryFindFileId(relative[..split], out var owner) ? owner.Part(relative[(split + 1)..]) : AssetId.None;
        lock (_guard) return _parts.ContainsKey(id);
    }

    private bool TryFindFileId(string relative, out AssetId id)
    {
        lock (_guard)
        {
            if (_idByPath.TryGetValue(relative, out id)) return true;
            if (_scanned) return false;
        }
        NeedAll();
        lock (_guard) return _idByPath.TryGetValue(relative, out id);
    }

    /// <summary>The asset's id, made and written into a new <c>.uid</c> file beside it when it has none, or has another file's as a copy does: an
    /// author's act, done by saving, not by a game loading. One that came with its id since the project was looked through keeps it.</summary>
    public AssetId EnsureId(string path)
    {
        if (TryFindId(path, out var known)) return known;
        var relative = WithoutScheme(path);
        var file = Path.Combine(ProjectRoot, relative.Replace(Separator, Path.DirectorySeparatorChar));
        if (!File.Exists(file)) throw new FileNotFoundException($"no asset at {ProjectScheme}{relative} to give an id", file);
        if (ReadId(file + UidExtension) is not { } id || IsOfAnother(id, relative))
        {
            id = new AssetId(Uuid.Random());
            // One line: the id and a line end.
            File.WriteAllText(file + UidExtension, id + "\n");
        }
        lock (_guard)
        {
            _meanwhile?.Add(() => Remember(id, relative));
            Remember(id, relative);
        }
        return id;
    }

    /// <summary>Whether an id is that of a file that is there, at another path than this one: small and large letters make no other path.</summary>
    private bool IsOfAnother(AssetId id, string relative) =>
        PathOf(id) is { } known && WithoutScheme(known) is var path && !path.Equals(relative, StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(ProjectRoot, path));
}
