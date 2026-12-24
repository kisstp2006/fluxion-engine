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
    private const string ProjectScheme = "res://";
    private const char Separator = '/';
    /// <summary>What a build makes.</summary>
    private static readonly string[] BuiltFolders = ["bin", "obj", "zig-out", "zig-pkg"];

    private readonly Dictionary<AssetId, string> _pathById = [];
    private readonly Dictionary<string, AssetId> _idByPath = new(StringComparer.Ordinal);
    /// <summary>Parts an importer added; kept through a rescan, and found at their file's path wherever it moves.</summary>
    private readonly Dictionary<AssetId, (AssetId Owner, string Name)> _parts = [];
    private readonly Lock _guard = new();
    private bool _scanned;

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
            lock (_guard)
            {
                if (!_scanned) ScanAll();
                return _pathById.Count;
            }
        }
    }

    /// <summary>Every asset with its path from the project's root, in the order of the paths.</summary>
    public IReadOnlyList<(AssetId Id, string Path)> List()
    {
        lock (_guard)
        {
            if (!_scanned) ScanAll();
            return [.. _pathById.Select(asset => (asset.Key, asset.Value)).OrderBy(asset => asset.Value, StringComparer.OrdinalIgnoreCase)];
        }
    }

    /// <summary>Forgets what it knew and reads every <c>.uid</c> file again: after files were moved outside the
    /// engine.</summary>
    public void Rescan()
    {
        lock (_guard) ScanAll();
    }

    /// <summary>Takes over what another has found already, a tool that follows the files itself, in place of reading every
    /// <c>.uid</c> file. Paths are from the project's root; of two with one id the first counts.</summary>
    public void Take(IReadOnlyList<(AssetId Id, string Path)> all)
    {
        lock (_guard)
        {
            _pathById.Clear();
            _idByPath.Clear();
            _scanned = true;
            foreach (var (id, path) in all) Remember(id, path);
        }
    }

    /// <summary>Follows a file or a folder that was moved with the <c>.uid</c> files in it, without looking at the disc. Where that
    /// is a folder nothing is looked for in, it is forgotten.</summary>
    public void Moved(string from, string to)
    {
        var (before, now) = (Plain(from), Plain(to));
        lock (_guard)
        {
            if (!_scanned) return;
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

    /// <summary>Reads the <c>.uid</c> file of one asset that came, unless its id is another's.</summary>
    internal void TryAdd(string relative)
    {
        lock (_guard)
        {
            relative = relative.Replace(Path.DirectorySeparatorChar, Separator);
            if (_scanned && !relative.Split(Separator).SkipLast(1).Any(IsPassedOver) && File.Exists(Path.Combine(ProjectRoot, relative)) && ReadId(Path.Combine(ProjectRoot, relative + UidExtension)) is { } id) Remember(id, relative);
        }
    }

    private void ScanAll()
    {
        _pathById.Clear();
        _idByPath.Clear();
        _scanned = true;
        if (OverlayRoot is { } overlay && Directory.Exists(overlay)) Scan(overlay, overlay);
        Scan(ProjectRoot, ProjectRoot);
    }

    private void Scan(string root, string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*" + UidExtension))
        {
            var asset = file[..^UidExtension.Length];
            if (File.Exists(asset) && ReadId(file) is { } id) Remember(id, Path.GetRelativePath(root, asset).Replace(Path.DirectorySeparatorChar, Separator));
        }
        foreach (var inner in Directory.EnumerateDirectories(folder))
        {
            var name = Path.GetFileName(inner);
            if (IsPassedOver(name)) continue;
            try
            {
                Scan(root, inner);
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
    public string? RelativePathOf(AssetId id)
    {
        lock (_guard)
        {
            if (_parts.TryGetValue(id, out var part))
                return FilePathOf(part.Owner) is { } owner ? owner + PartSeparator + part.Name : null;
            return FilePathOf(id);
        }
    }

    private string? FilePathOf(AssetId id)
    {
        if (_pathById.TryGetValue(id, out var relative)) return relative;
        if (_scanned) return null;
        ScanAll();
        return _pathById.GetValueOrDefault(id);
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
        string? relative;
        lock (_guard) relative = _parts.ContainsKey(id) ? null : FilePathOf(id);
        if (relative is null) return null;
        var native = relative.Replace(Separator, Path.DirectorySeparatorChar);
        return OverlayRoot is { } overlay && Path.Combine(overlay, native) is var laidOver && File.Exists(laidOver) ? laidOver : Path.Combine(ProjectRoot, native);
    }

    /// <summary>The id of the asset at a <c>res://</c> path or a path from the root, for code and the console; a
    /// part's, at its file's path and its name, once an importer added it.</summary>
    public bool TryFindId(string path, out AssetId id)
    {
        var relative = WithoutScheme(path);
        var split = relative.IndexOf(PartSeparator);
        lock (_guard)
        {
            if (split < 0) return TryFindFileId(relative, out id);
            id = TryFindFileId(relative[..split], out var owner) ? owner.Part(relative[(split + 1)..]) : AssetId.None;
            return _parts.ContainsKey(id);
        }
    }

    private bool TryFindFileId(string relative, out AssetId id)
    {
        if (_idByPath.TryGetValue(relative, out id)) return true;
        if (_scanned) return false;
        ScanAll();
        return _idByPath.TryGetValue(relative, out id);
    }

    /// <summary>The asset's id, made and written into a new <c>.uid</c> file beside it when it has none: an author's
    /// act, done by saving, not by a game loading.</summary>
    public AssetId EnsureId(string path)
    {
        if (TryFindId(path, out var known)) return known;
        var relative = WithoutScheme(path);
        var file = Path.Combine(ProjectRoot, relative.Replace(Separator, Path.DirectorySeparatorChar));
        if (!File.Exists(file)) throw new FileNotFoundException($"no asset at {ProjectScheme}{relative} to give an id", file);
        var id = new AssetId(Uuid.Random());
        // One line: the id and a line end.
        File.WriteAllText(file + UidExtension, id + "\n");
        lock (_guard) Remember(id, relative);
        return id;
    }
}
