// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Diagnostics;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Threading;

namespace Fluxion.Core.Resources;

// Files that changed while they are in use: read again behind the game and exchanged in place.
public sealed partial class ResourceManager
{
    /// <summary>A changed file, and how many of those who hold something of it have not made it again yet.</summary>
    private sealed class ChangedFile(string path, ReloadOutcome outcome)
    {
        public readonly string Path = path;
        public readonly ReloadOutcome Outcome = outcome;
        public readonly List<ReloadWork> Work = [];
        /// <summary>Something is held of it, whether that can be made again or not.</summary>
        public bool IsHeld;
        public int Left;
        public bool WasTaken;
        /// <summary>Why something of it could not be made again, as it was last said: many are made of one file.</summary>
        public string? Problem;
    }

    /// <summary>One piece of work on its way: read, then taken.</summary>
    private sealed class Reloading(ResourceManager owner, ReloadWork work, ChangedFile file)
    {
        public readonly ReloadWork Work = work;
        public readonly ChangedFile File = file;
        public string? Error;

        public void Read()
        {
            try
            {
                Work.Read();
            }
            catch (Exception failure)
            {
                Error = failure.Message;
            }
            owner._reread.Enqueue(this);
        }
    }

    private readonly List<IReloader> _reloaders = [];
    /// <summary>Read again on loading threads, waiting for the game's thread to take them.</summary>
    private readonly ConcurrentQueue<Reloading> _reread = new();
    /// <summary>The files found to go on from a preset that changed, waiting for the game's thread to have them read.</summary>
    private readonly ConcurrentQueue<(List<string> Files, ReloadOutcome Outcome)> _followers = new();
    private Reloading? _taking;
    private readonly List<string> _taken = [];
    private int _reloading;

    /// <summary>Whether files that changed are still being read again.</summary>
    public bool IsReloading => _reloading > 0;

    /// <summary>The files, by their <c>res://</c> paths, of which all that is held has been made again, on the game's thread as
    /// <see cref="Update"/> ends. One that could not be read again is not among them.</summary>
    public event Action<IReadOnlyCollection<string>>? Reloaded;

    /// <summary>Whether something is held that is made of the file at <paramref name="path"/> or of a part of it, and that <see cref="Reload"/> would make again
    /// or tell of. With the path of an <c>.import</c> file that of the file it belongs to is asked for.</summary>
    public bool Holds(string path)
    {
        var file = KeyOf(path);
        if (file.EndsWith(ImportFile.Extension, StringComparison.OrdinalIgnoreCase)) file = file[..^ImportFile.Extension.Length];
        return Array.Exists(_stores, store => store?.HoldsSomeOf(file) == true) || _reloaders.Exists(reloader => reloader.Files.Contains(file, StringComparer.Ordinal));
    }

    public void AddReloader(IReloader reloader)
    {
        ArgumentNullException.ThrowIfNull(reloader);
        _reloaders.Add(reloader);
    }

    public void RemoveReloader(IReloader reloader) => _reloaders.Remove(reloader);

    /// <summary>Reads files again that changed, or how they are brought in: whatever is held of them now is exchanged under its
    /// handle once a loading thread has decoded it, by a later <see cref="Update"/>, and what was there is shown until then.
    /// A file that cannot be read any more is said in the log, and what was read of it before stays. A path may be an asset's,
    /// its <c>.import</c> file's, or a <c>.preset</c>'s, which reads again every file that goes on from it. Files nothing is
    /// held of are passed over. What is made only once, as a skeleton, stays as it is, and a scene that was loaded does too: the next thing made of
    /// its file is as the file is then.
    /// <code>
    /// files.Lay("res://art/hero.png.import", unsaved);
    /// resources.Reload(["res://art/hero.png.import"]);
    /// </code></summary>
    /// <returns>What becomes of each, as it comes about.</returns>
    public ReloadOutcome Reload(IReadOnlyCollection<string> paths)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(paths);
        var files = new HashSet<string>(StringComparer.Ordinal);
        var presets = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            var key = KeyOf(path);
            if (key.EndsWith(ImportFile.PresetExtension, StringComparison.OrdinalIgnoreCase)) presets.Add(key);
            else files.Add(key.EndsWith(ImportFile.Extension, StringComparison.OrdinalIgnoreCase) ? key[..^ImportFile.Extension.Length] : key);
        }
        FollowMadeOf(files);
        foreach (var file in files) _files.ForgetInside(file);
        var outcome = new ReloadOutcome();
        ReloadFiles(files, outcome);
        if (presets.Count > 0) FollowPresets(presets, files, outcome);
        return outcome;
    }

    /// <summary>Adds to <paramref name="files"/> those of what is held that is made of one of them besides its own file.</summary>
    private void FollowMadeOf(HashSet<string> files)
    {
        var changed = new HashSet<string>(files, StringComparer.Ordinal);
        foreach (var file in files)
            if (_files.Assets.TryFindId(file, out var id)) changed.Add(id.ToString());
        foreach (var store in _stores) store?.AddMadeOf(changed, files);
    }

    /// <summary>Has all that is made of these files made again. What is held is gone through once, however many they are.</summary>
    private void ReloadFiles(IReadOnlyCollection<string> paths, ReloadOutcome outcome)
    {
        var files = new Dictionary<string, ChangedFile>(paths.Count, StringComparer.Ordinal);
        foreach (var path in paths) files[path] = new(path, outcome);
        foreach (var store in _stores) store?.AddReloads(this, files);
        foreach (var reloader in _reloaders)
            foreach (var path in reloader.Files.Where(files.ContainsKey).Distinct().ToArray())
                if (reloader.Reload(path) is { } work) files[path].Work.Add(work);
        foreach (var file in files.Values)
        {
            if (file.Work.Count > 0) outcome.Await();
            else if (file.IsHeld) outcome.WasKept(file.Path);
            file.Left = file.Work.Count;
            _reloading += file.Work.Count;
            foreach (var work in file.Work) BackgroundWork.Run(new Reloading(this, work, file).Read);
        }
    }

    /// <summary>Looks behind the game through how each file held is brought in, for those that go on from one of
    /// <paramref name="presets"/>.</summary>
    private void FollowPresets(HashSet<string> presets, HashSet<string> already, ReloadOutcome outcome)
    {
        var held = new HashSet<string>(StringComparer.Ordinal);
        foreach (var store in _stores) store?.AddFiles(held);
        foreach (var reloader in _reloaders) held.UnionWith(reloader.Files);
        held.ExceptWith(already);
        _reloading++;
        outcome.Await();
        BackgroundWork.Run(() =>
        {
            var found = new List<string>();
            // One with a mistake in it is passed over by all that go on from it, which would then have been the same for no reason told.
            foreach (var preset in presets) ImportFile.Check(_files, preset);
            foreach (var file in held)
                try
                {
                    if (ImportFile.FilesOf(_files, file).Any(presets.Contains)) found.Add(file);
                }
                catch (Exception failure)
                {
                    Log.Warning($"{file}: The import settings could not be read ({failure.Message}). The previous version is kept.");
                }
            _followers.Enqueue((found, outcome));
        });
    }

    /// <summary>Takes what was read again until <paramref name="until"/>, a bit of one at least.</summary>
    private void TakeReloads(long until)
    {
        while (_followers.TryDequeue(out var followers))
        {
            ReloadFiles(followers.Files, followers.Outcome);
            followers.Outcome.Arrived();
            _reloading--;
        }
        while (_taking is not null || _reread.TryDequeue(out _taking))
        {
            // What is not done yet has done what is good for one frame.
            if (!Take(_taking, until)) break;
            var file = _taking.File;
            _taking = null;
            _reloading--;
            if (--file.Left == 0)
            {
                if (file.WasTaken) _taken.Add(file.Path);
                if (file.Problem is null) file.Outcome.WasRead(file.Path);
                else file.Outcome.WentWrong(file.Path);
                file.Outcome.Arrived();
            }
            if (Stopwatch.GetTimestamp() >= until) break;
        }
        if (_taken.Count == 0) return;
        string[] taken = [.. _taken];
        _taken.Clear();
        Reloaded?.Invoke(taken);
    }

    /// <summary>Some of one piece of work; true when it is done, or failed for good.</summary>
    private static bool Take(Reloading reloading, long until)
    {
        if (reloading.Error is null)
            try
            {
                if (!reloading.Work.Take(until)) return false;
                reloading.File.WasTaken = true;
                return true;
            }
            catch (Exception failure)
            {
                reloading.Error = failure.Message;
            }
        reloading.Work.LetGo();
        if (reloading.File.Problem == reloading.Error) return true;
        reloading.File.Problem = reloading.Error;
        Log.Warning($"{reloading.File.Path} could not be reloaded ({reloading.Error}). The previous version is kept.");
        return true;
    }

    private abstract partial class Store
    {
        /// <summary>Adds to each file the work that makes again what this has of it.</summary>
        internal abstract void AddReloads(ResourceManager owner, Dictionary<string, ChangedFile> files);

        /// <summary>The files this has something of that could be read again.</summary>
        internal abstract void AddFiles(HashSet<string> files);

        /// <summary>Whether this has something of a file.</summary>
        internal abstract bool HoldsSomeOf(string file);

        /// <summary>The files this has something of that is made of one of <paramref name="changed"/> as well.</summary>
        internal abstract void AddMadeOf(HashSet<string> changed, HashSet<string> files);
    }

    private sealed partial class Store<T>
    {
        internal override void AddReloads(ResourceManager owner, Dictionary<string, ChangedFile> files)
        {
            var named = files.GetAlternateLookup<ReadOnlySpan<char>>();
            for (var slot = 0; slot < _used; slot++)
            {
                ref var entry = ref _entries[slot];
                if (entry.State == ResourceState.None || !named.TryGetValue(FileIn(entry.Path, out var part), out var file)) continue;
                file.IsHeld = true;
                if (!Loader.Reloads(part)) continue;
                Loader.Reloading(file.Path);
                file.Work.Add(new ReloadedResource<T>(owner, this, HandleAt(slot), ++entry.Reloads, entry.Path));
            }
        }

        internal override bool HoldsSomeOf(string file)
        {
            for (var slot = 0; slot < _used; slot++)
                if (_entries[slot] is { State: not ResourceState.None, Path: var key } && key.StartsWith(file, StringComparison.Ordinal) && (key.Length == file.Length || key[file.Length] == AssetDatabase.PartSeparator)) return true;
            return false;
        }

        internal override void AddFiles(HashSet<string> files)
        {
            for (var slot = 0; slot < _used; slot++)
                if (_entries[slot].State != ResourceState.None) AddFile(_entries[slot].Path, files);
        }

        internal override void AddMadeOf(HashSet<string> changed, HashSet<string> files)
        {
            for (var slot = 0; slot < _used; slot++)
                if (_entries[slot].Resource is { } resource && Loader.MadeOf(resource) is { Count: > 0 } madeOf && madeOf.Any(changed.Contains))
                    AddFile(_entries[slot].Path, files);
        }

        private void AddFile(string key, HashSet<string> files)
        {
            var file = FileIn(key, out var part);
            if (Loader.Reloads(part)) files.Add(file.ToString());
        }

        /// <summary>The file that <paramref name="key"/> names, and which part of it: nothing for all of it.</summary>
        private static ReadOnlySpan<char> FileIn(string key, out string part)
        {
            var split = key.IndexOf(AssetDatabase.PartSeparator);
            part = split < 0 ? "" : key[(split + 1)..];
            return split < 0 ? key : key.AsSpan(0, split);
        }
    }

    /// <summary>A resource made of its file again, under the handle it has.</summary>
    /// <param name="number">Which reading of the resource this is: one that a later one overtook is thrown away.</param>
    private sealed class ReloadedResource<T>(ResourceManager owner, Store<T> store,
        Handle<T> handle, int number, string key) : ReloadWork where T : class
    {
        private object? _decoded;
        private T? _made;

        public override void Read() => _decoded = store.Loader.DecodeFile(owner._files.ReadBytes(store.Loader.FileOf(key)), key);

        public override bool Take(long until)
        {
            var slot = store.SlotOf(handle);
            if (slot < 0 || store.At(slot).Reload > number)
            {
                LetGo();
                return true;
            }
            if (_made is null)
            {
                _made = store.Loader.CreateFrom(_decoded!, key);
                _decoded = null;
            }
            var before = store.At(slot).Resource;
            if (before is not null && !store.Loader.MakeReady(_made, before, until)) return false;
            var made = _made;
            _made = null;
            var kept = before is null ? made : store.Loader.Exchange(made, before);
            // Where its first reading is still on its way, that one finds it made and is thrown away.
            store.Made(slot, kept);
            (store.At(slot).Error, store.At(slot).Reload) = (null, number);
            if (before is null || ReferenceEquals(before, made)) return true;
            if (!ReferenceEquals(kept, before)) store.Loader.Exchanged(kept, before);
            store.Loader.Release(ReferenceEquals(kept, made) ? before : made);
            return true;
        }

        public override void LetGo()
        {
            (_decoded as IDisposable)?.Dispose();
            if (_made is not null) store.Loader.Release(_made);
            (_decoded, _made) = (null, null);
        }
    }
}
