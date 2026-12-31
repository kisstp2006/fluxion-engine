// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.Application;
using Fluxion.Core.Resources;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>The files that a timeline names, and those that the timelines inside it name: asked for as soon as somebody may play it and read in the
/// background, so that nothing waits for a file once it plays. Held until the player goes.</summary>
public sealed class TimelineAssets
{
    private abstract class Asked
    {
        /// <summary>Goes on with it: whether it is read, or cannot be.</summary>
        public abstract bool Read();
        public abstract void LetGo();
    }

    private sealed class Asked<T>(ResourceManager resources, string name) : Asked where T : class
    {
        /// <summary>The whole file that this is a part of, or it itself, on its way in the background.</summary>
        private ResourceManager.LoadingFile? _file = resources.LoadFile(name, component: "");
        private bool _isLetGo;

        public Handle<T> Handle { get; private set; }

        public override bool Read()
        {
            if (_isLetGo || _file is { Finished: false }) return _isLetGo;
            if (Handle.IsNone) Handle = resources.LoadAsync<T>(name);
            _file?.LetGo();
            _file = null;
            return resources.StateOf(Handle) != ResourceState.Loading;
        }

        public Handle<T> Now()
        {
            if (Handle.IsNone) Handle = resources.Load<T>(name);
            return Handle;
        }

        public override void LetGo()
        {
            _isLetGo = true;
            _file?.LetGo();
            _file = null;
            if (!Handle.IsNone) resources.Release(Handle);
            Handle = default;
        }
    }

    private sealed class AskedAhead(ResourceManager.LoadingFile file) : Asked
    {
        public override bool Read() => file.Finished;

        public override void LetGo() => file.LetGo();
    }

    /// <summary>How long a frame reads what only the game's thread can; one file at least.</summary>
    private static readonly TimeSpan LongestReading = TimeSpan.FromMilliseconds(2);

    private readonly ResourceManager _resources;
    private readonly bool _readsAtOnce;
    private readonly Dictionary<(Type Kind, string Name), Asked> _asked = [];
    private readonly List<Asked> _onTheirWay = [];
    private readonly Queue<Action> _later = [];
    private readonly HashSet<Timeline> _taken = new(ReferenceEqualityComparer.Instance);
    private readonly HeldResources _values = new();
    /// <summary>What the values of keys hold, each by itself.</summary>
    private readonly HashSet<HeldResources> _keyValues = [];

    internal TimelineAssets(GameApplication application, bool readsAtOnce) => (Application, _resources, _readsAtOnce) = (application, application.Resources, readsAtOnce);

    public GameApplication Application { get; }

    /// <summary>Counts up when one more is there.</summary>
    internal int Changes { get; private set; }

    /// <summary>Whether all that was asked for is there, or cannot be had.</summary>
    public bool AreRead => _onTheirWay.Count == 0 && _later.Count == 0;

    /// <summary>Whether something is still to be read that only the game's thread can.</summary>
    internal bool HasLater => _later.Count > 0;

    /// <summary>How much of what was asked for is there, nought to one.</summary>
    internal float Share => 1 - (float)(_onTheirWay.Count + _later.Count) / Math.Max(_asked.Count + _later.Count, 1);

    /// <summary>The resource that a track names, <c>uid://…</c>; none while its file is on its way. It is asked for now if it was not before.</summary>
    public Handle<T> Of<T>(string name) where T : class
    {
        if (name.Length == 0) return default;
        if (!_asked.TryGetValue((typeof(T), name), out var asked))
        {
            _asked[(typeof(T), name)] = asked = new Asked<T>(_resources, name);
            if (!_readsAtOnce && !asked.Read()) _onTheirWay.Add(asked);
        }
        var typed = (Asked<T>)asked;
        return _readsAtOnce ? typed.Now() : typed.Handle;
    }

    /// <summary>The same, itself: null while it is on its way, and for one that cannot be had.</summary>
    public T? Get<T>(string name) where T : class => Get(Of<T>(name), name);

    /// <summary>The same for one whose handle is known.</summary>
    internal T? Get<T>(Handle<T> handle, string name) where T : class => Instead?.GetValueOrDefault(name) as T ?? _resources.Get(handle);

    /// <summary>What is taken in place of files, by the names that blocks have for them; null for nothing, as in a game.</summary>
    internal Dictionary<string, object>? Instead { get; init; }

    /// <summary>Why a resource cannot be had, or that it is on its way.</summary>
    public string WhyNot<T>(string name) where T : class
    {
        if (name.Length == 0) return "no file is set";
        var handle = Of<T>(name);
        return _resources.ErrorOf(handle) ?? $"{name} is still loading";
    }

    /// <summary>The same for each key whose value names a file.</summary>
    internal void ReadFor(string component, IReadOnlyList<TimelineKey> keys)
    {
        foreach (var key in keys)
            if (FileIn(key) is { } file) ReadFor(component, file);
    }

    /// <summary>The file that a key's value names, <c>uid://…</c> or <c>res://…</c>; null for any other value.</summary>
    internal static string? FileIn(in TimelineKey key) =>
        key.Value.StartsWith("\"uid://", StringComparison.Ordinal) || key.Value.StartsWith("\"res://", StringComparison.Ordinal) ? key.Value.Trim('"') : null;

    /// <summary>Has the file that a key gives to a field of <paramref name="component"/> read in the background, as an opening scene has.</summary>
    public void ReadFor(string component, string name)
    {
        // A file may be read as something else for another component.
        var asked = (typeof(ResourceManager.LoadingFile), $"{component} {name}");
        if (_readsAtOnce || _asked.ContainsKey(asked) || _resources.LoadFile(name, component) is not { } file) return;
        _onTheirWay.Add(_asked[asked] = new AskedAhead(file));
    }

    /// <summary>Has something read that can only be read on the game's thread, such as a sound: a little a frame.</summary>
    public void Later(Action read)
    {
        if (_readsAtOnce) read();
        else _later.Enqueue(read);
    }

    /// <summary>Holds, until the player goes, the resources that <paramref name="work"/> takes hold of, as by giving a component's field a
    /// text.</summary>
    public T Hold<T>(Func<T> work) => _values.While(_resources, work);

    /// <summary>What holds the resources of one key's value: until <see cref="LetGo(IEnumerable{HeldResources})"/>, or until the player goes.</summary>
    internal HeldResources ForValue()
    {
        var held = new HeldResources();
        _keyValues.Add(held);
        return held;
    }

    /// <summary>Lets go of what keys held whose values are not needed any more.</summary>
    internal void LetGo(IEnumerable<HeldResources> values)
    {
        foreach (var held in values)
            if (_keyValues.Remove(held)) held.LetGo();
    }

    /// <summary>What a key's value holds is another's to let go of.</summary>
    internal void HandOver(HeldResources value) => _keyValues.Remove(value);

    /// <summary>Asks for all that the tracks of a timeline name.</summary>
    internal void Take(Timeline timeline)
    {
        if (!_taken.Add(timeline)) return;
        foreach (var track in timeline.Tracks)
            if (!track.IsOff) timeline.AsPlayed(track, out _, out _).ReadAhead(this);
    }

    /// <summary>A frame's part of the reading: whether all is there.</summary>
    internal bool Read()
    {
        for (var at = _onTheirWay.Count - 1; at >= 0; at--)
        {
            if (!_onTheirWay[at].Read()) continue;
            _onTheirWay.RemoveAt(at);
            Changes++;
        }
        TakeInner();
        // Those that are read already take no time at all.
        for (var started = Stopwatch.GetTimestamp(); _later.TryDequeue(out var read);)
        {
            read();
            Changes++;
            if (Stopwatch.GetElapsedTime(started) >= LongestReading) break;
        }
        return AreRead;
    }

    /// <summary>What the timelines inside name, once they are there themselves.</summary>
    private void TakeInner()
    {
        if (Changes == _innerSeen) return;
        _innerSeen = Changes;
        _inner.Clear();
        foreach (var asked in _asked.Values)
            if (asked is Asked<Timeline> { Handle: var handle } && _resources.Get(handle) is { } timeline && !_taken.Contains(timeline)) _inner.Add(timeline);
        foreach (var timeline in _inner) Take(timeline);
    }

    private readonly List<Timeline> _inner = [];
    private int _innerSeen = -1;

    internal void LetGo()
    {
        foreach (var asked in _asked.Values) asked.LetGo();
        _asked.Clear();
        _onTheirWay.Clear();
        _later.Clear();
        _taken.Clear();
        LetGo([.. _keyValues]);
        _values.LetGo();
    }
}
