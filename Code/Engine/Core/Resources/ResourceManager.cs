// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using Fluxion.Core.Assets;
using Fluxion.Core.Application;
using Fluxion.Core.Files;
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;
using Fluxion.Core.Threading;

namespace Fluxion.Core.Resources;

/// <summary>An asset of the project: its path from the project's root, and what it can be read as.</summary>
public sealed record ProjectAsset(AssetId Id, string Path, IReadOnlyList<Type> Kinds);

/// <summary>Every loaded resource, by type, each kept once however many ask for it, and handed out as a
/// <see cref="Handle{T}"/>. <see cref="Load{T}(AssetId)"/> reads and makes it at once, for a loading screen;
/// <see cref="LoadAsync{T}(AssetId)"/> decodes it on a loading thread while the game goes on, and
/// <see cref="Update"/>, each frame, makes what was decoded within <see cref="FinishBudget"/>.
/// <code>
/// var level = resources.LoadAsync&lt;TextResource&gt;(GameAssets.Levels.Two);
/// // each frame:
/// bar.Value = resources.Loading.Progress;
/// if (resources.TryGet(level, out var text)) …
/// </code>
/// A resource is let go when the last who loaded it calls <see cref="Release{T}"/>; its handles then find nothing.
/// Only the game's thread calls it.</summary>
public sealed partial class ResourceManager : IDisposable, IScriptCurrent<ResourceManager>
{
    private const int InitialSlots = 16;
    private static int _nextStoreSlot;

    /// <summary>A resource type's place in every manager's stores, the same in all of them: finding its store is an
    /// array read, not a lookup by type.</summary>
    private static class StoreSlot<T> where T : class
    {
        internal static readonly int Value = Interlocked.Increment(ref _nextStoreSlot) - 1;
    }

    private readonly GameFiles _files;
    private Store?[] _stores = [];
    /// <summary>What reads a file whose parts are resources of their own, by its extension.</summary>
    private readonly Dictionary<string, Action<string>> _wholes = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>What starts reading a file in the background knowing its extension alone.</summary>
    private readonly Dictionary<string, Func<string, LoadingFile?>> _kinds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Type, Func<string, LoadingFile?>> _sceneKinds = [];
    /// <summary>Decoded on loading threads, waiting for the game's thread to make them.</summary>
    private readonly ConcurrentQueue<Decoding> _decoded = new();
    /// <summary>The endings each kind is read from.</summary>
    private readonly Dictionary<Type, List<string>> _endings = [];
    private int _pending;
    private int _done;
    private int _failed;
    private bool _disposed;

    /// <summary>The files the resources are read from.</summary>
    public GameFiles Files => _files;

    /// <summary>Reads through <paramref name="files"/>; text and bytes have their loaders already.</summary>
    public ResourceManager(GameFiles files)
    {
        _files = files;
        AddLoader(new TextLoader());
        AddLoader(new BytesLoader());
    }

    /// <summary>How long <see cref="Update"/> may make decoded resources in a frame; one is always made.</summary>
    public TimeSpan FinishBudget { get; set; } = new LoadingSettings().ResourceTime;

    /// <summary>The background loads since the last time none were left.</summary>
    [ScriptApi, GraphNode("Loading progress", "Scenes", Icon = "loader", Words = "progress resources files")]
    public LoadingReport Loading => new(_pending, _done, _failed);

    /// <summary>Something is on its way in the background, for the first time or read again, and so what is drawn may change.</summary>
    internal bool IsChanging => _pending > 0 || _reloading > 0;

    static ResourceManager IScriptCurrent<ResourceManager>.Current => ApiCall.Current<GameState>().Application.Resources;

    /// <summary>Makes <typeparamref name="T"/> loadable, or changes what loads it.</summary>
    public void AddLoader<T>(ResourceLoader<T> loader) where T : class
    {
        ArgumentNullException.ThrowIfNull(loader);
        var slot = StoreSlot<T>.Value;
        if (slot >= _stores.Length) Array.Resize(ref _stores, slot + 1);
        if (_stores[slot] is Store<T> store) store.Loader = loader;
        else _stores[slot] = new Store<T>(loader);
        AddEndings(typeof(T), loader.Endings);
    }

    /// <summary>Whether something loads <typeparamref name="T"/> yet.</summary>
    public bool Loads<T>() where T : class => StoreOrNull<T>() is not null;

    /// <summary>The older code's loaders made the newer code's, and the stores of its own resource types moved to the
    /// newer types, each resource made again in its slot: a handle to one names it still.</summary>
    [RequiresUnreferencedCode(Scripting.CodeReload.Why)]
    [RequiresDynamicCode(Scripting.CodeReload.Why)]
    internal void SwapCode(Scripting.CodeReload reload)
    {
        foreach (var store in _stores.ToList())
            if (store is not null && store.SwapCode(reload) is { } moved)
            {
                _stores[Array.IndexOf(_stores, store)] = null;
                var (slot, made) = moved;
                if (slot >= _stores.Length) Array.Resize(ref _stores, slot + 1);
                _stores[slot] = made;
            }
    }

    internal AssetDatabase Assets => _files.Assets;

    /// <summary>Has <paramref name="load"/> load a file ending in <paramref name="extension"/>, <c>.glb</c>, when a part of
    /// it is asked for that is not here yet: it adds each part it makes at the file's path, a <c>#</c> and the part's
    /// name.</summary>
    public void AddWhole(string extension, Action<string> load)
    {
        ArgumentException.ThrowIfNullOrEmpty(extension);
        ArgumentNullException.ThrowIfNull(load);
        _wholes[extension] = load;
    }

    /// <summary>Says that files ending in <paramref name="extension"/> are read as a <typeparamref name="T"/>: a scene that
    /// names one has it read on the loading threads before it is opened (<see cref="Scenes.SceneFiles"/>).</summary>
    public void AddKind<T>(string extension) where T : class
    {
        ArgumentException.ThrowIfNullOrEmpty(extension);
        AddEndings(typeof(T), [extension]);
        _kinds[extension] = Ahead<T>;
    }

    private LoadingFile? Ahead<T>(string key) where T : class
    {
        var store = StoreOf<T>();
        if (!store.TryFind(key, out var slot)) return new LoadingFile<T>(this, LoadAsync<T>(key), held: true);
        return store.At(slot).State == ResourceState.Loading ? new LoadingFile<T>(this, store.HandleAt(slot), held: false) : null;
    }

    /// <summary>Says that a file which a component's field of type <paramref name="field"/> names in a scene, with one of that type's
    /// endings (<see cref="AddEndings"/>), is read ahead as a <typeparamref name="T"/> on the loading threads while the scene is on its
    /// way. It is let go once the scene is open: what the component made of it is held elsewhere.</summary>
    /// <param name="isWanted">Whether a file at a path is still to be read, asked on the game's thread; every one is without it.</param>
    public void AddSceneKind<T>(Type field, Func<string, bool>? isWanted = null) where T : class =>
        _sceneKinds[field] = key => isWanted?.Invoke(key) == false || StoreOf<T>().TryFind(key, out _) ? null : new LoadingFile<T>(this, LoadAsync<T>(key), held: true, onlyForScene: true);

    /// <summary>Says that a <paramref name="kind"/> is read from files with <paramref name="endings"/>, for a kind that has no
    /// loader here: a texture's or a sound's id.</summary>
    public void AddEndings(Type kind, IReadOnlyList<string> endings)
    {
        lock (_endings)
        {
            if (!_endings.TryGetValue(kind, out var held)) _endings[kind] = held = [];
            foreach (var ending in endings)
                if (!held.Contains(ending, StringComparer.OrdinalIgnoreCase)) held.Add(ending);
        }
    }

    /// <summary>The endings of the files a <paramref name="kind"/> is read from: what a field of its type can hold. None
    /// for a kind nothing told of.</summary>
    public IReadOnlyList<string> EndingsOf(Type kind)
    {
        lock (_endings) return _endings.TryGetValue(kind, out var held) ? [.. held] : [];
    }

    /// <summary>What the file at <paramref name="path"/> can be read as: a picture is a texture in 2D and a
    /// <c>Picture</c> in 3D.</summary>
    public IReadOnlyList<Type> KindsOf(string path)
    {
        var ending = Path.GetExtension(path);
        lock (_endings) return [.. _endings.Where(kind => kind.Value.Contains(ending, StringComparer.OrdinalIgnoreCase)).Select(kind => kind.Key)];
    }

    /// <summary>The project's assets and what each can be read as, in the order of their paths; with
    /// <paramref name="kind"/>, those that can be read as one.</summary>
    public IReadOnlyList<ProjectAsset> ListAssets(Type? kind = null) =>
        [.. Assets.List().Select(asset => new ProjectAsset(asset.Id, asset.Path, KindsOf(asset.Path))).Where(asset => kind is null || asset.Kinds.Contains(kind))];

    /// <summary>The file at <paramref name="path"/> on its way in the background, asked for now or before, so that what names it later waits for nothing: let go of
    /// it (<see cref="LoadingFile.LetGo"/>) once what names it holds it. Null for one
    /// that is here already, and for one of which nothing says what it is read as: neither the component's field that can hold it, as a <see cref="Handle{T}"/> of
    /// what has a loader, nor <see cref="AddKind{T}"/> nor <see cref="AddSceneKind{T}"/>.</summary>
    /// <param name="component">The component that names it in a scene, by its name there.</param>
    public LoadingFile? LoadFile(string path, string component)
    {
        var key = KeyOf(path);
        if (Scenes.SceneComponents.Find(component) is { } known)
            foreach (var field in known.Fields)
            {
                if (_sceneKinds.TryGetValue(field.Type, out var ahead) && CanBe(field.Type)) return ahead(key);
                if (Array.Find(_stores, store => store?.Handles == field.Type) is { } store && CanBe(store.Kind)) return store.Ahead(this, key);
            }
        // One inside a file is of the kind it is read as; what is made of a whole file comes with it.
        var ending = _wholes.ContainsKey(Path.GetExtension(AssetDatabase.FileOf(key))) ? Path.GetExtension(key) : InnerFiles.EndingAt(key);
        return ending is not null && _kinds.TryGetValue(ending, out var load) ? load(key) : null;

        bool CanBe(Type kind) => EndingsOf(kind).Contains(Path.GetExtension(key), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Every resource of the type that is here, for what looks over all of them, as a count of the memory.</summary>
    public IEnumerable<T> Held<T>() where T : class
    {
        if (StoreOrNull<T>() is not { } store) yield break;
        for (var slot = 0; slot < store.Slots; slot++)
            if (store.At(slot).Resource is { } resource) yield return resource;
    }

    /// <summary>Whether a resource of the type that is here is one that <paramref name="which"/> says yes to: takes no memory, for what asks each
    /// frame.</summary>
    public bool HoldsAny<T>(Func<T, bool> which) where T : class
    {
        ArgumentNullException.ThrowIfNull(which);
        if (StoreOrNull<T>() is not { } store) return false;
        for (var slot = 0; slot < store.Slots; slot++)
            if (store.At(slot).Resource is { } resource && which(resource)) return true;
        return false;
    }

    /// <summary>The resources here that are one of <paramref name="files"/>, by their keys, or a part of one.</summary>
    internal IEnumerable<T> LoadedFrom<T>(HashSet<string> files) where T : class
    {
        if (StoreOrNull<T>() is not { } store) yield break;
        for (var slot = 0; slot < store.Slots; slot++)
        {
            if (store.At(slot) is not { Resource: { } resource, Path: var path }) continue;
            if (files.Contains(AssetDatabase.FileOf(path))) yield return resource;
        }
    }

    /// <summary>Loads the file <paramref name="key"/> is a part of, for its parts to be found.</summary>
    private bool TryLoadWhole(string key)
    {
        var split = key.IndexOf(AssetDatabase.PartSeparator);
        if (split < 0 || !_wholes.TryGetValue(Path.GetExtension(key[..split]), out var load)) return false;
        load(key[..split]);
        return true;
    }

    private Store<T> StoreOf<T>() where T : class =>
        StoreOrNull<T>() ?? throw new InvalidOperationException($"nothing loads a {typeof(T).Name}: give the resources a loader for it first");

    /// <summary>A slot only ever holds its own type's store.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Store<T>? StoreOrNull<T>() where T : class
    {
        var stores = _stores;
        var slot = StoreSlot<T>.Value;
        return (uint)slot < (uint)stores.Length ? Unsafe.As<Store<T>>(stores[slot]) : null;
    }

    /// <summary>The name a resource is kept by: an asset's <c>res://</c> path however it was asked for, a scheme's
    /// path as it is, and the system's full path.</summary>
    internal string KeyOf(string path)
    {
        if (path.StartsWith(AssetId.Scheme, StringComparison.Ordinal))
            return _files.Assets.PathOf(path) ?? path;
        if (path.StartsWith(GameFiles.ProjectScheme, StringComparison.Ordinal) || path.StartsWith(GameFiles.UserScheme, StringComparison.Ordinal)
            || path.StartsWith(GameFiles.ProgramScheme, StringComparison.Ordinal)) return path;
        return Path.GetFullPath(path);
    }

    /// <summary>The asset a key is: by its file, or by the id it names when no file has that id here.</summary>
    private AssetId IdOfKey(string key)
    {
        if (_files.Assets.TryFindId(key, out var id) || AssetId.TryParse(key, out id)) return id;
        // What is read out of a file as an asset of its own has an id before it was ever read.
        var file = AssetDatabase.FileOf(key);
        return file.Length < key.Length && InnerFiles.EndingAt(key) is { } ending && AssetFieldsCatalog.For(ending) is not null && _files.Assets.TryFindId(file, out var owner)
            ? _files.Assets.AddPart(owner, key[(file.Length + 1)..]) : AssetId.None;
    }

    public Handle<T> Load<T>(AssetId id) where T : class => Load<T>(id.ToString());

    /// <summary>What takes note of each resource held from now on; null for nothing. Reading a part of a scene sets it, to let go of
    /// what the part held when it goes.</summary>
    internal HeldResources? Noting { get; set; }

    /// <summary>The resource at <paramref name="path"/>, read and made now if it is not yet: one already loading in
    /// the background is finished now. A file that cannot be had gives a handle in <see cref="ResourceState.Failed"/>.</summary>
    public Handle<T> Load<T>(string path) where T : class
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var store = StoreOf<T>();
        var key = KeyOf(path);
        if (store.TryFind(key, out var slot) || TryLoadWhole(key) && store.TryFind(key, out slot))
        {
            store.At(slot).Holders++;
            FinishNow(store, slot);
            return Noted(store.HandleAt(slot));
        }
        slot = store.Open(key, IdOfKey(key));
        LoadNow(store, slot);
        return Noted(store.HandleAt(slot));
    }

    private Handle<T> Noted<T>(Handle<T> handle) where T : class
    {
        Noting?.Add(this, handle);
        return handle;
    }

    /// <summary>The resource at <paramref name="path"/>, made of <paramref name="decoded"/> where it is not here yet: what its
    /// loader's <see cref="ResourceLoader{T, TDecoded}.Decode"/> gave another loader, which had need of it on a loading
    /// thread.</summary>
    public Handle<T> Load<T>(string path, object decoded) where T : class
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(decoded);
        var store = StoreOf<T>();
        var key = KeyOf(path);
        if (store.TryFind(key, out var slot)) store.At(slot).Holders++;
        else slot = store.Open(key, IdOfKey(key));
        // One that could not be read before can be now.
        if (store.At(slot).State != ResourceState.Ready)
            try
            {
                store.Made(slot, store.Loader.CreateFrom(decoded, key));
                store.At(slot).Error = null;
            }
            catch (Exception failure)
            {
                store.Fail(slot, failure.Message);
            }
        return Noted(store.HandleAt(slot));
    }

    /// <summary>One loading in the background waited for and made: read here where no loading thread has begun it.</summary>
    private void FinishNow<T>(Store<T> store, int slot) where T : class
    {
        if (store.At(slot).State != ResourceState.Loading) return;
        if (store.At(slot).Decoding is { } decoding) decoding.FinishNow();
        else LoadNow(store, slot);
    }

    private void LoadNow<T>(Store<T> store, int slot) where T : class
    {
        var path = store.At(slot).Path;
        try
        {
            var decoded = store.Loader.DecodeFile(_files.ReadBytes(FileOf(store.Loader, path)), path);
            store.Made(slot, store.Loader.CreateFrom(decoded, path));
        }
        catch (Exception failure)
        {
            store.Fail(slot, failure.Message);
        }
    }

    /// <summary>The file a resource is read from: a part that its loader does not know is a file only where something finds it inside
    /// (<see cref="InnerFiles"/>).</summary>
    private static string FileOf<T>(ResourceLoader<T> loader, string key) where T : class
    {
        var split = key.IndexOf(AssetDatabase.PartSeparator);
        return loader.Reloads(split < 0 ? "" : key[(split + 1)..]) ? loader.FileOf(key) : key;
    }

    /// <summary>A resource made in code rather than read from a file, kept under <paramref name="name"/> as a file's
    /// path would be: a test's, or a tool's. A name kept already takes the new resource, which its handles then find.</summary>
    public Handle<T> Add<T>(string name, T resource) where T : class
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(resource);
        var store = StoreOf<T>();
        var key = KeyOf(name);
        if (store.TryFind(key, out var slot)) store.At(slot).Holders++;
        else slot = store.Open(key, IdOfKey(key));
        ref var entry = ref store.At(slot);
        var before = entry.Resource;
        (entry.Resource, entry.State, entry.Error) = (resource, ResourceState.Ready, null);
        if (before is not null && !ReferenceEquals(before, resource))
        {
            store.Loader.Exchanged(resource, before);
            store.Loader.Release(before);
        }
        return Noted(store.HandleAt(slot));
    }

    public Handle<T> LoadAsync<T>(AssetId id) where T : class => LoadAsync<T>(id.ToString());

    /// <summary>The resource at <paramref name="path"/>, decoded on a loading thread and made by a later
    /// <see cref="Update"/>; until then <see cref="Get{T}"/> finds nothing. One loaded or loading already is
    /// shared. A part of a file that is not loaded yet has the whole file loaded at once: load the file in the background
    /// first.</summary>
    public Handle<T> LoadAsync<T>(string path) where T : class => Begin<T>(path, make: null);

    /// <summary>A resource that <paramref name="make"/> makes on a loading thread, kept under <paramref name="name"/> as with <see cref="Add"/>, and there
    /// from a later <see cref="Update"/> on, as with <see cref="LoadAsync{T}(string)"/>: a mesh of many triangles or a picture worked out in code, which
    /// a frame would be held up by. One of that name already is shared, and <paramref name="make"/> not called.</summary>
    public Handle<T> MakeAsync<T>(string name, Func<T> make) where T : class
    {
        ArgumentNullException.ThrowIfNull(make);
        return Begin(name, make);
    }

    private Handle<T> Begin<T>(string path, Func<T>? make) where T : class
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var store = StoreOf<T>();
        var key = KeyOf(path);
        if (store.TryFind(key, out var slot) || make is null && TryLoadWhole(key) && store.TryFind(key, out slot))
        {
            store.At(slot).Holders++;
            return Noted(store.HandleAt(slot));
        }
        slot = store.Open(key, IdOfKey(key));
        if (_pending == 0)
        {
            _done = 0;
            _failed = 0;
        }
        _pending++;
        var handle = Noted(store.HandleAt(slot));
        var decoding = new Decoding<T>(this, store, handle, key, make);
        store.At(slot).Decoding = decoding;
        BackgroundWork.Run(decoding.Execute);
        return handle;
    }

    /// <summary>Makes what the loading threads decoded, until <see cref="FinishBudget"/> is spent: once a frame, by
    /// the application.</summary>
    public void Update()
    {
        if (_decoded.IsEmpty && _reloading == 0) return;
        var until = Stopwatch.GetTimestamp() + (long)(FinishBudget.TotalSeconds * Stopwatch.Frequency);
        while (_decoded.TryDequeue(out var decoding))
        {
            decoding.Finish();
            if (Stopwatch.GetTimestamp() >= until) break;
        }
        if (_reloading > 0) TakeReloads(until);
    }

    /// <summary>Waits for every background load, and for every file read again, and makes it: for a loading screen with nothing else to do.</summary>
    public void FinishAll()
    {
        var spin = new SpinWait();
        while (_pending > 0 || _reloading > 0)
        {
            if (_decoded.TryDequeue(out var decoding)) decoding.Finish();
            else if (_taking is not null || !_reread.IsEmpty || !_followers.IsEmpty) TakeReloads(long.MaxValue);
            else spin.SpinOnce();
        }
    }

    /// <summary>The resource, or null while it loads, when it failed, and for a handle of none or of one let go.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T? Get<T>(Handle<T> handle) where T : class => StoreOrNull<T>()?.Get(handle);

    public bool TryGet<T>(Handle<T> handle, [NotNullWhen(true)] out T? resource) where T : class => (resource = Get(handle)) is not null;

    public ResourceState StateOf<T>(Handle<T> handle) where T : class =>
        StoreOrNull<T>() is { } store && store.SlotOf(handle) is var slot and >= 0 ? store.At(slot).State : ResourceState.None;

    /// <summary>Why a load failed; null for one that did not.</summary>
    public string? ErrorOf<T>(Handle<T> handle) where T : class =>
        StoreOrNull<T>() is { } store && store.SlotOf(handle) is var slot and >= 0 ? store.At(slot).Error : null;

    /// <summary>The file it was loaded from: <c>res://</c> for an asset.</summary>
    public string? PathOf<T>(Handle<T> handle) where T : class =>
        StoreOrNull<T>() is { } store && store.SlotOf(handle) is var slot and >= 0 ? store.At(slot).Path : null;

    /// <summary>The asset's id, which a scene saves in the handle's place; none for a file that is not an asset.</summary>
    public AssetId IdOf<T>(Handle<T> handle) where T : class =>
        StoreOrNull<T>() is { } store && store.SlotOf(handle) is var slot and >= 0 ? store.At(slot).Id : AssetId.None;

    /// <summary>One user fewer: the last lets the resource go, and every handle of it then finds nothing.</summary>
    public void Release<T>(Handle<T> handle) where T : class
    {
        if (_disposed || StoreOrNull<T>() is not { } store || store.SlotOf(handle) is not (var slot and >= 0)) return;
        if (--store.At(slot).Holders == 0) store.Close(slot);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var store in _stores) store?.ReleaseAll();
        _decoded.Clear();
    }

    /// <summary>A file on its way whose type only the resources know.</summary>
    public abstract class LoadingFile
    {
        private protected LoadingFile() { }

        /// <summary>Whether it is here, or cannot be had.</summary>
        public abstract bool Finished { get; }
        public abstract string Path { get; }

        /// <summary>Waits for it and makes it, reading it on this thread where no other has begun to.</summary>
        internal abstract void FinishNow();

        /// <summary>Lets go of what was held of it since it was asked for.</summary>
        public abstract void LetGo();

        /// <summary>Hands that over to <paramref name="next"/>, but for what was read for the opening of a scene alone, which goes.</summary>
        internal abstract void HandTo(HeldResources next);
    }

    private sealed class LoadingFile<T>(ResourceManager owner, Handle<T> handle, bool held, bool onlyForScene = false) : LoadingFile where T : class
    {
        public override bool Finished => owner.StateOf(handle) != ResourceState.Loading;
        public override string Path => owner.PathOf(handle) ?? "";

        internal override void FinishNow()
        {
            var store = owner.StoreOf<T>();
            if (store.SlotOf(handle) is var slot and >= 0) owner.FinishNow(store, slot);
        }

        public override void LetGo()
        {
            if (!held) return;
            held = false;
            owner.Release(handle);
        }

        internal override void HandTo(HeldResources next)
        {
            if (held && !onlyForScene) next.Add(owner, handle);
            else LetGo();
            held = false;
        }
    }

    private abstract partial class Store
    {
        /// <summary>What it holds, and the type of a field that names one.</summary>
        internal abstract Type Kind { get; }
        internal abstract Type Handles { get; }

        /// <summary>Begins to read a file as one of these; null where it is here.</summary>
        internal abstract LoadingFile? Ahead(ResourceManager owner, string key);

        internal abstract void ReleaseAll();

        /// <summary>Its loader and resources of the older code made the newer code's. A store of a type of the older
        /// code gives the newer type's store and its slot, to take its place.</summary>
        [RequiresUnreferencedCode(Scripting.CodeReload.Why)]
        [RequiresDynamicCode(Scripting.CodeReload.Why)]
        internal abstract (int Slot, Store Made)? SwapCode(Scripting.CodeReload reload);
    }

    private sealed partial class Store<T>(ResourceLoader<T> loader) : Store where T : class
    {
        internal override Type Kind => typeof(T);
        internal override Type Handles => typeof(Handle<T>);

        internal override LoadingFile? Ahead(ResourceManager owner, string key) => owner.Ahead<T>(key);

        internal struct Entry
        {
            public T? Resource;
            public string Path;
            public AssetId Id;
            public string? Error;
            /// <summary>Moves on each time the slot is let go, never to 0.</summary>
            public uint Generation;
            public int Holders;
            /// <summary>How many times its file was asked to be read again.</summary>
            public int Reloads;
            /// <summary>Which of those readings it is of now.</summary>
            public int Reload;
            public ResourceState State;
            /// <summary>What reads it in the background, until it is made.</summary>
            public Decoding? Decoding;
        }

        internal ResourceLoader<T> Loader = loader;
        private Entry[] _entries = new Entry[InitialSlots];
        private int _used;
        private readonly Stack<int> _free = new();
        private readonly Dictionary<string, int> _byKey = new(StringComparer.Ordinal);

        internal ref Entry At(int slot) => ref _entries[slot];

        /// <summary>The slots used so far, those let go among them.</summary>
        internal int Slots => _used;

        internal void Made(int slot, T resource) =>
            (_entries[slot].Resource, _entries[slot].State, _entries[slot].Decoding) = (resource, ResourceState.Ready, null);

        internal void Fail(int slot, string error) =>
            (_entries[slot].Error, _entries[slot].State, _entries[slot].Decoding) = (error, ResourceState.Failed, null);

        internal bool TryFind(string key, out int slot) => _byKey.TryGetValue(key, out slot);

        internal Handle<T> HandleAt(int slot) => new((uint)slot, _entries[slot].Generation);

        /// <summary>The slot a handle names while its resource is held; -1 for none and for one let go.</summary>
        internal int SlotOf(Handle<T> handle) =>
            !handle.IsNone && handle.Index < (uint)_used && _entries[handle.Index].Generation == handle.Generation ? (int)handle.Index : -1;

        /// <summary>A free slot never matches a handle: its generation moved on when it was let go, and a slot never
        /// used is generation 0, which only none has, and holds nothing.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal T? Get(Handle<T> handle)
        {
            var entries = _entries;
            var index = handle.Index;
            return index < (uint)entries.Length && entries[index].Generation == handle.Generation ? entries[index].Resource : null;
        }

        internal int Open(string key, AssetId id)
        {
            if (!_free.TryPop(out var slot))
            {
                if (_used == _entries.Length) Array.Resize(ref _entries, _used * 2);
                slot = _used++;
            }
            ref var entry = ref _entries[slot];
            var generation = entry.Generation == 0 ? 1u : entry.Generation;
            entry = new Entry { Path = key, Id = id, Generation = generation, Holders = 1, State = ResourceState.Loading };
            _byKey[key] = slot;
            return slot;
        }

        internal void Close(int slot)
        {
            ref var entry = ref _entries[slot];
            _byKey.Remove(entry.Path);
            if (entry.Resource is { } resource) Loader.Release(resource);
            var next = entry.Generation + 1;
            entry = new Entry { Path = "", Generation = next == 0 ? 1 : next };
            _free.Push(slot);
        }

        [RequiresUnreferencedCode(Scripting.CodeReload.Why)]
        [RequiresDynamicCode(Scripting.CodeReload.Why)]
        internal override (int Slot, Store Made)? SwapCode(Scripting.CodeReload reload)
        {
            if (reload.IsPrevious(typeof(T)))
            {
                if (reload.Newer(typeof(T)) is not { } newer)
                {
                    reload.Lose($"Resource type {typeof(T).Name} does not exist in the new code. Its resources were released.");
                    return null;
                }
                var move = typeof(Store<T>).GetMethod(nameof(MoveTo), BindingFlags.Instance | BindingFlags.NonPublic)!.MakeGenericMethod(newer);
                return ((int, Store)?)move.Invoke(this, [reload]);
            }
            if (reload.IsPrevious(Loader.GetType()) && reload.Remake(Loader) is ResourceLoader<T> loader) Loader = loader;
            for (var slot = 0; slot < _used; slot++)
                if (_entries[slot].Resource is { } resource && reload.IsPrevious(resource.GetType()))
                    _entries[slot].Resource = reload.Remake(resource) as T;
            return null;
        }

        /// <summary>The newer type's store, with each resource made again in its slot and the loader made again.</summary>
        [RequiresUnreferencedCode(Scripting.CodeReload.Why)]
        [RequiresDynamicCode(Scripting.CodeReload.Why)]
        private (int, Store)? MoveTo<TNewer>(Scripting.CodeReload reload) where TNewer : class
        {
            if (reload.Remake(Loader) is not ResourceLoader<TNewer> loader)
            {
                reload.Lose($"The loader of {typeof(T).Name} does not exist in the new code. Its resources were released.");
                return null;
            }
            var made = new Store<TNewer>(loader);
            if (made._entries.Length < _entries.Length) Array.Resize(ref made._entries, _entries.Length);
            for (var slot = 0; slot < _used; slot++)
            {
                ref readonly var entry = ref _entries[slot];
                made._entries[slot] = new Store<TNewer>.Entry
                {
                    Resource = entry.Resource is null ? null : reload.Remake(entry.Resource) as TNewer,
                    Path = entry.Path, Id = entry.Id, Error = entry.Error, Generation = entry.Generation, Holders = entry.Holders, State = entry.State,
                };
            }
            made._used = _used;
            foreach (var slot in _free.Reverse()) made._free.Push(slot);
            foreach (var (key, slot) in _byKey) made._byKey[key] = slot;
            return (StoreSlot<TNewer>.Value, made);
        }

        internal override void ReleaseAll()
        {
            for (var slot = 0; slot < _used; slot++)
                if (_entries[slot].Resource is { } resource)
                {
                    Loader.Release(resource);
                    _entries[slot].Resource = null;
                }
        }
    }

    private abstract class Decoding
    {
        public abstract void Execute();
        /// <summary>On the game's thread, once it is decoded: the resource made, or the load failed. Called again, it does
        /// nothing.</summary>
        internal abstract void Finish();
        /// <summary>On the game's thread: decoded, here where no loading thread has begun to, and finished.</summary>
        internal abstract void FinishNow();
    }

    /// <param name="make">What makes it in code; null where it is read from its file.</param>
    private sealed class Decoding<T>(ResourceManager owner, Store<T> store, Handle<T> handle, string path, Func<T>? make) : Decoding where T : class
    {
        private object? _decoded;
        private string? _error;
        private int _begun;
        private bool _finished;
        private readonly ManualResetEventSlim _isDecoded = new();

        public override void Execute()
        {
            if (Interlocked.Exchange(ref _begun, 1) != 0) return;
            try
            {
                _decoded = make is null ? store.Loader.DecodeFile(owner._files.ReadBytes(FileOf(store.Loader, path)), path) : Made(make);
            }
            catch (Exception failure)
            {
                _error = failure.Message;
            }
            _isDecoded.Set();
            owner._decoded.Enqueue(this);
        }

        private T Made(Func<T> make)
        {
            var made = make();
            store.Loader.Prepare(made);
            return made;
        }

        internal override void FinishNow()
        {
            Execute();
            _isDecoded.Wait();
            Finish();
        }

        internal override void Finish()
        {
            if (_finished) return;
            _finished = true;
            owner._pending--;
            var slot = store.SlotOf(handle);
            // Let go meanwhile, or something made in code took its name.
            if (slot < 0 || store.At(slot).State != ResourceState.Loading)
            {
                if (make is not null && _decoded is T unwanted) store.Loader.Release(unwanted);
                else (_decoded as IDisposable)?.Dispose();
                owner._done++;
                return;
            }
            if (_error is null)
                try
                {
                    store.Made(slot, make is null ? store.Loader.CreateFrom(_decoded!, path) : (T)_decoded!);
                    owner._done++;
                    return;
                }
                catch (Exception failure)
                {
                    _error = failure.Message;
                }
            store.Fail(slot, _error);
            owner._failed++;
        }
    }
}
