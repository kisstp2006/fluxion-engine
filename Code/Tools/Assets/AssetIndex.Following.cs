// SPDX-License-Identifier: MIT OR Apache-2.0
using System.IO.Enumeration;
using Fluxion.Core.Assets;

namespace Fluxion.Assets;

public sealed partial class AssetIndex
{
    /// <summary>A file to be read, and what is known of it.</summary>
    private sealed record Look(string Path, IndexEntry? Known, FoundFile Found, bool IsNamed);

    /// <summary>Looks at what may have changed, and reads only what did. Gives what is different since the last time it came to
    /// its end; what it was told of a comparison that was cancelled is among that.</summary>
    /// <param name="paths">Files and folders that came, went or changed, from the project's folder or whole; one that lies
    /// beside an asset counts for it. Null for all there is, compared by size and time: the first comparison, and
    /// one after another was cancelled, look at all in any case.</param>
    /// <param name="progress">How many of the files to be read are done.</param>
    /// <exception cref="DirectoryNotFoundException">The project's folder is not there. Nothing is forgotten.</exception>
    public IndexChanges Follow(IReadOnlyCollection<string>? paths, CancellationToken cancelled = default, IProgress<(int Done, int All)>? progress = null)
    {
        lock (_following)
        {
            if (!Directory.Exists(Root)) throw new DirectoryNotFoundException($"the project's folder {Root} is not there");
            _comparison++;
            var found = new Dictionary<string, FoundFile>(StringComparer.OrdinalIgnoreCase);
            var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var gone = new List<string>();
            var inside = paths?.Select(Inside).Where(IsLookedAt).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var isAll = _mustSeeAll || inside is null || inside.Count > MostPaths || inside.Contains("");
            _mustSeeAll = true;
            if (isAll) FindIn(Root, found, cancelled);
            else
            {
                inside!.UnionWith(_unread);
                foreach (var path in inside) FindAt(path, found, named, gone, cancelled);
            }
            DropMissing(found, isAll ? null : gone);

            var looks = new List<Look>();
            foreach (var file in found.Values)
            {
                var path = file.Path!;
                var known = _entries.GetValueOrDefault(path);
                if (known is null || IsOther(known.File, file.File) || IsOther(known.Uid, file.Uid) || IsOther(known.Import, file.Import) || known.Path != path || named.Contains(path))
                    looks.Add(new(path, known, file, named.Contains(path)));
            }
            // Always in one order, so that the same project gives the same answers.
            looks.Sort((one, other) => string.CompareOrdinal(one.Path, other.Path));
            ReadAll(looks, cancelled, progress);
            _hasSeenAll = true;
            _mustSeeAll = false;
            return Told();
        }

        static bool IsOther(FileMark known, FileMark found) => known.IsUnsure || !known.IsSame(found);
    }

    /// <summary>What happened while nobody looked, or was not looked at to the end, is not known.</summary>
    private bool _mustSeeAll = true;
    /// <summary>Files another program held the last time.</summary>
    private readonly HashSet<string> _unread = new(StringComparer.OrdinalIgnoreCase);

    private static bool IsLookedAt(string path)
    {
        if (path.Length == 0) return true;
        var parts = path.Split(Separator);
        return !parts[^1].StartsWith('.') && !Path.IsPathRooted(path) && !parts.SkipLast(1).Any(AssetDatabase.IsPassedOver);
    }

    /// <summary>The asset a file belongs to, <c>art/hero.png</c> for <c>art/hero.png.uid</c>.</summary>
    private static ReadOnlySpan<char> AssetOf(ReadOnlySpan<char> path, out ReadOnlySpan<char> beside)
    {
        foreach (var extension in AssetFiles.Beside)
            if (path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                beside = extension;
                return path[..^extension.Length];
            }
        beside = default;
        return path;
    }

    private void FindIn(string folder, Dictionary<string, FoundFile> found, CancellationToken cancelled)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };
        var files = new FileSystemEnumerable<(string Path, long Size, long Time)>(folder, (ref FileSystemEntry file) => (file.ToFullPath(), file.Length, file.LastWriteTimeUtc.UtcTicks), options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry file) => !file.IsDirectory && !file.FileName.StartsWith('.'),
            ShouldRecursePredicate = (ref FileSystemEntry inner) => !AssetDatabase.IsPassedOver(inner.FileName.ToString()),
        };
        var now = DateTime.UtcNow.Ticks;
        foreach (var (path, size, time) in files)
        {
            cancelled.ThrowIfCancellationRequested();
            Add(path, size, time, now, found);
        }
    }

    private void Add(string wholePath, long size, long time, long now, Dictionary<string, FoundFile> found)
    {
        var path = wholePath[(Path.EndsInDirectorySeparator(Root) ? Root.Length : Root.Length + 1)..].Replace(Path.DirectorySeparatorChar, Separator);
        var asset = AssetOf(path, out var beside).ToString();
        ref var file = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(found, asset, out _);
        var mark = new FileMark(size, time, now - time < UnsureTicks);
        file.Path ??= asset;
        if (beside.IsEmpty) (file.Path, file.File) = (asset, mark);
        else if (beside.SequenceEqual(AssetDatabase.UidExtension)) file.Uid = mark;
        else file.Import = mark;
    }

    /// <summary>Looks at one path a watcher told of: a file with what lies beside it, or a folder with all in it.</summary>
    private void FindAt(string path, Dictionary<string, FoundFile> found, HashSet<string> named, List<string> gone, CancellationToken cancelled)
    {
        var whole = WholePath(path);
        gone.Add(path);
        if (Directory.Exists(whole))
        {
            if (!AssetDatabase.IsPassedOver(Path.GetFileName(whole))) FindIn(whole, found, cancelled);
            return;
        }
        var asset = AssetOf(path, out _).ToString();
        gone.Add(asset);
        named.Add(asset);
        var folder = Path.GetDirectoryName(WholePath(asset))!;
        if (!Directory.Exists(folder)) return;
        var (name, now) = (Path.GetFileName(asset), DateTime.UtcNow.Ticks);
        // Asked of the folder, which says how the name is written there.
        foreach (var each in (string[])["", .. AssetFiles.Beside])
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles(name + each))
                Add(file.FullName, file.Length, file.LastWriteTimeUtc.Ticks, now, found);
    }

    /// <summary>Forgets the files that were not found where they were looked for.</summary>
    /// <param name="places">Files and folders that were looked at; null for all.</param>
    private void DropMissing(Dictionary<string, FoundFile> found, List<string>? places)
    {
        var looked = places?.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = _entries.Values.Where(entry => !found.ContainsKey(entry.Path) && WasLookedFor(entry.Path)).ToList();
        lock (_guard)
            foreach (var entry in missing)
            {
                Replace(entry, null);
                _unread.Remove(entry.Path);
            }
        _unread.RemoveWhere(path => WasLookedFor(path) && !found.ContainsKey(path));

        bool WasLookedFor(string path)
        {
            if (looked is null) return true;
            var lookup = looked.GetAlternateLookup<ReadOnlySpan<char>>();
            for (var left = path.AsSpan(); ; left = left[..left.LastIndexOf(Separator)])
            {
                if (lookup.Contains(left)) return true;
                if (!left.Contains(Separator)) return false;
            }
        }
    }

    private void ReadAll(List<Look> looks, CancellationToken cancelled, IProgress<(int Done, int All)>? progress)
    {
        var read = new (IndexEntry Entry, bool IsRead)[Together];
        for (var start = 0; start < looks.Count; start += Together)
        {
            cancelled.ThrowIfCancellationRequested();
            var count = Math.Min(Together, looks.Count - start);
            if (count == 1) read[0] = Read(looks[start]);
            else Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(MostReaders, Environment.ProcessorCount) }, each => read[each] = Read(looks[start + each]));
            lock (_guard)
                for (var each = 0; each < count; each++)
                {
                    Replace(looks[start + each].Known, read[each].Entry);
                    if (read[each].IsRead) _unread.Remove(read[each].Entry.Path);
                    else _unread.Add(read[each].Entry.Path);
                }
            progress?.Report((start + count, looks.Count));
        }
    }

    /// <summary>Reads of a file what is another by now.</summary>
    private (IndexEntry Entry, bool IsRead) Read(Look look)
    {
        var known = look.Known ?? new(look.Path) { Since = _comparison };
        var entry = known with { Path = look.Path };
        var (whole, found, isRead) = (WholePath(look.Path), look.Found, true);
        if (Differs(known.File, found.File))
        {
            if (!found.File.IsThere) entry = entry with { File = default, Names = [], IsData = false };
            else if (Try(() => FileReading.Read(whole, look.Path)) is { } file)
                entry = entry with { File = found.File, Last = found.File, Content = file.Content, Sample = file.Sample, IsData = file.IsData, Names = file.Names };
            else entry = entry with { File = found.File with { IsUnsure = true }, Last = found.File };
            if (known.File.IsThere != found.File.IsThere) entry = entry with { Since = _comparison };
        }
        if (Differs(known.Uid, found.Uid))
        {
            if (!found.Uid.IsThere) entry = entry with { Uid = default, Id = default };
            else if (Try(() => (object)FileReading.ReadId(whole + AssetDatabase.UidExtension)) is AssetId id) entry = entry with { Uid = found.Uid, Id = id };
            else entry = entry with { Uid = found.Uid with { IsUnsure = true } };
        }
        if (Differs(known.Import, found.Import))
        {
            if (!found.Import.IsThere) entry = entry with { Import = default, ImportNames = [] };
            else if (Try(() => FileReading.Read(whole + FileReading.ImportExtension, look.Path + FileReading.ImportExtension)) is { } import) entry = entry with { Import = found.Import, ImportNames = import.Names };
            else entry = entry with { Import = found.Import with { IsUnsure = true } };
        }
        return (entry, isRead);

        bool Differs(FileMark was, FileMark now) => look.IsNamed && now.IsThere || was.IsUnsure || !was.IsSame(now);

        T? Try<T>(Func<T> read) where T : class
        {
            try { return read(); }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException)
            {
                isRead = false;
                return null;
            }
        }
    }

    // ---- Taking over what was found

    private void Replace(IndexEntry? known, IndexEntry? now)
    {
        if (known is not null)
        {
            RemoveNames(known);
            _entries.Remove(known.Path);
        }
        if (now is not null)
        {
            _entries[now.Path] = now;
            AddNames(now);
        }
        var (idBefore, idNow) = (known?.AssetId ?? AssetId.None, now?.AssetId ?? AssetId.None);
        var isMoved = known?.Path != now?.Path;
        if (idBefore != idNow || isMoved)
        {
            // Another file with the new id comes in before this one is let go: which of them was there first is known then.
            if (!idNow.IsNone) Claim(idNow, now!.Path, known is not null && idBefore == idNow ? known.Path : null);
            if (!idBefore.IsNone && idBefore != idNow) Release(idBefore, known!.Path);
        }
        if (known?.Id != now?.Id || isMoved) _names = null;
        var hasChanged = !IsSame(known?.File, now?.File) || known?.Content != now?.Content;
        var hasImportChanged = !IsSame(known?.Import, now?.Import);
        if (known is not null && now is not null && !idNow.IsNone && (hasChanged || hasImportChanged)) _changed.Add(idNow);
        if (hasChanged || hasImportChanged || isMoved || idBefore != idNow || known?.Id != now?.Id)
        {
            _touched.Add((now ?? known)!.Path);
            (_files, _problems) = (null, null);
        }
        _isKept = false;

        static bool IsSame(FileMark? one, FileMark? other) => (one ?? default).IsSame(other ?? default);
    }

    /// <summary>Notes which file had an id before this comparison.</summary>
    private void Remember(AssetId id) => _before.TryAdd(id, _keeper.GetValueOrDefault(id));

    /// <param name="formerPath">What the same file was called before, where only its spelling changed.</param>
    private void Claim(AssetId id, string path, string? formerPath)
    {
        Remember(id);
        if (formerPath is not null)
        {
            if (_keeper.GetValueOrDefault(id) == formerPath) _keeper[id] = path;
            else if (_doubled.TryGetValue(id, out var others) && others.Remove(formerPath)) others.Add(path);
        }
        else if (_keeper.TryAdd(id, path)) _claimed.Add(id);
        else
        {
            AddDoubled(id, path);
            // Both came at once, so neither is known to be the first.
            if (_claimed.Contains(id) || !_hasSeenAll) _undecided.Add(id);
        }
    }

    private void AddDoubled(AssetId id, string path)
    {
        if (!_doubled.TryGetValue(id, out var others)) _doubled.Add(id, others = new(StringComparer.OrdinalIgnoreCase));
        others.Add(path);
    }

    private void Release(AssetId id, string path)
    {
        Remember(id);
        var others = _doubled.GetValueOrDefault(id);
        if (_keeper.GetValueOrDefault(id) != path) others?.Remove(path);
        else if (others is null) _keeper.Remove(id);
        else
        {
            // The first is gone. One copy is then where it is now; of several, nobody knows.
            _keeper[id] = others.Min!;
            others.Remove(others.Min!);
            _claimed.Add(id);
            if (others.Count > 0) _undecided.Add(id);
        }
        if (others is not { Count: 0 }) return;
        _doubled.Remove(id);
        _undecided.Remove(id);
    }

    private void AddNames(IndexEntry entry)
    {
        foreach (var name in entry.AllNames) EachUserList(name, isMade: true, users => users.Add(entry.Path));
    }

    private void RemoveNames(IndexEntry entry)
    {
        foreach (var name in entry.AllNames) EachUserList(name, isMade: false, users => users.Remove(entry.Path));
    }

    /// <summary>Gives the lists in which the users of a name are. In code an asset's name may go on, <c>Art.Hero.ToString</c>, so
    /// each beginning of it has one.</summary>
    private void EachUserList(AssetName name, bool isMade, Action<List<string>> act)
    {
        if (name.Kind == UseKind.Link) In(_linkUsers, name.Id);
        else if (name.Kind == UseKind.Instance) In(_instanceUsers, name.Id);
        else if (name.Kind == UseKind.Path) In(_pathUsers, name.Text);
        else if (name.Kind == UseKind.Beside) In(_besideUsers, name.Text);
        else
            for (var end = name.Text.IndexOf('.'); ; end = name.Text.IndexOf('.', end + 1))
            {
                In(_codeUsers, end < 0 ? name.Text : name.Text[..end]);
                if (end < 0) break;
            }

        void In<T>(Dictionary<T, List<string>> users, T key) where T : notnull
        {
            if (!users.TryGetValue(key, out var list))
            {
                if (!isMade) return;
                users.Add(key, list = []);
            }
            act(list);
            if (list.Count == 0) users.Remove(key);
        }
    }

    /// <summary>What is different since the last time somebody was told.</summary>
    private IndexChanges Told()
    {
        var (added, moved, gone) = (new List<AssetId>(), new List<(AssetId, string)>(), new List<AssetId>());
        foreach (var (id, before) in _before)
        {
            var now = _keeper.GetValueOrDefault(id);
            if (before is null && now is not null) added.Add(id);
            else if (before is not null && now is null) gone.Add(id);
            else if (before is not null && before != now) moved.Add((id, before));
        }
        var isNew = added.ToHashSet();
        var changes = new IndexChanges(added, [.. _changed.Where(id => _keeper.ContainsKey(id) && !isNew.Contains(id))], moved, gone, [.. _touched], [.. _unread]);
        _before.Clear();
        _claimed.Clear();
        _changed.Clear();
        _touched.Clear();
        return changes;
    }
}
