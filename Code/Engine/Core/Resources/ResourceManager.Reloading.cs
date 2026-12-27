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
        foreach (var file in files) ReloadFile(file, outcome);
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

    private void ReloadFile(string path, ReloadOutcome outcome)
    {
        var file = new ChangedFile(path, outcome);
        var work = new List<ReloadWork>();
        foreach (var store in _stores) store?.AddReloads(this, path, work);
        foreach (var reloader in _reloaders)
            if (reloader.Reload(path) is { } more) work.Add(more);
        if (work.Count > 0) outcome.Await();
        else if (Array.Exists(_stores, store => store?.HasSomeOf(path) == true)) outcome.WasKept(path);
        file.Left = work.Count;
        _reloading += work.Count;
        foreach (var piece in work) BackgroundWork.Run(new Reloading(this, piece, file).Read);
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
                    Log.Warning($"{file}: how it is brought in cannot be read ({failure.Message}), and it stays as it was");
                }
            _followers.Enqueue((found, outcome));
        });
    }

    /// <summary>Takes what was read again until <paramref name="until"/>, a bit of one at least.</summary>
    private void TakeReloads(long until)
    {
        while (_followers.TryDequeue(out var followers))
        {
            foreach (var path in followers.Files) ReloadFile(path, followers.Outcome);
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
        Log.Warning($"{reloading.File.Path} cannot be read again ({reloading.Error}): what was read of it before stays");
        return true;
    }

    private abstract partial class Store
    {
        /// <summary>The work that makes again what this has of the file at <paramref name="path"/>.</summary>
        internal abstract void AddReloads(ResourceManager owner, string path, List<ReloadWork> work);

        /// <summary>The files this has something of that could be read again.</summary>
        internal abstract void AddFiles(HashSet<string> files);

        /// <summary>Whether this has something of the file at <paramref name="path"/>, whether it could be read again or not.</summary>
        internal abstract bool HasSomeOf(string path);

        /// <summary>The files this has something of that is made of one of <paramref name="changed"/> as well.</summary>
        internal abstract void AddMadeOf(HashSet<string> changed, HashSet<string> files);
    }

    private sealed partial class Store<T>
    {
        internal override void AddReloads(ResourceManager owner, string path, List<ReloadWork> work)
        {
            for (var slot = 0; slot < _used; slot++)
            {
                ref var entry = ref _entries[slot];
                if (entry.State == ResourceState.None || !IsOf(entry.Path, path, out var part) || !Loader.Reloads(part)) continue;
                Loader.Reloading(path);
                work.Add(new ReloadedResource<T>(owner, this, HandleAt(slot), ++entry.Reloads, entry.Path));
            }
        }

        internal override bool HasSomeOf(string path)
        {
            for (var slot = 0; slot < _used; slot++)
                if (_entries[slot].State != ResourceState.None && IsOf(_entries[slot].Path, path, out _)) return true;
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
            var split = key.IndexOf(AssetDatabase.PartSeparator);
            if (Loader.Reloads(split < 0 ? "" : key[(split + 1)..])) files.Add(split < 0 ? key : key[..split]);
        }

        /// <summary>Whether <paramref name="key"/> is the file or a part of it, and which.</summary>
        private static bool IsOf(string key, string file, out string part)
        {
            part = "";
            if (!key.StartsWith(file, StringComparison.Ordinal)) return false;
            if (key.Length == file.Length) return true;
            part = key[(file.Length + 1)..];
            return key[file.Length] == AssetDatabase.PartSeparator;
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
