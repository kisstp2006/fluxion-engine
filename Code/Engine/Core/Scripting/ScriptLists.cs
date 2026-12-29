// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.World;

namespace Fluxion.Core.Scripting;

/// <summary>
/// A list as a graph holds it: by a handle, while the world has the items (<see cref="ScriptLists"/>). A function of the
/// scripting API gives one it made with <see cref="ScriptLists.Pass{T}"/>.
/// <code>
/// [ScriptApi]
/// public static ScriptList&lt;Entity&gt; Lamps(string room)
/// {
///     var lamps = GameWorld.Running!.Lists.Pass&lt;Entity&gt;();
///     foreach (var thing in GameWorld.Running.Groups[room]) lamps.Add(thing);
///     return lamps;
/// }
/// </code>
/// </summary>
public readonly struct ScriptList<T> : IScriptHandle<ScriptList<T>>
{
    private readonly HeldList<T>? _held;
    private readonly uint _generation;

    internal ScriptList(HeldList<T> held) => (_held, _generation) = (held, held.Generation);

    /// <summary>Its items in their order; none for no list. Until something is added or taken out.</summary>
    public ReadOnlySpan<T> Items => _held is null ? [] : CollectionsMarshal.AsSpan(Held.Items);

    public int Count => _held is null ? 0 : Held.Items.Count;

    /// <summary>The one at a place, the first at 0.</summary>
    public T this[int index] => index >= 0 && index < Count ? _held!.Items[index]
        : throw new ArgumentOutOfRangeException(null, $"there is nothing at {index} in a list of {Count}; the first is at 0");

    public void Add(T item) => Held.Items.Add(item);

    /// <summary>Takes out the first that is the same; whether there was one.</summary>
    public bool Remove(T item) => _held is not null && Held.Items.Remove(item);

    public void RemoveAt(int index) => Held.Items.RemoveAt(index);

    public bool Contains(T item) => _held is not null && Held.Items.Contains(item);

    public void Clear()
    {
        if (_held is not null) Held.Items.Clear();
    }

    /// <summary>Holds what another does from now on, each going its own way after.</summary>
    public void Fill(ScriptList<T> from)
    {
        if (_held is not null && ReferenceEquals(_held, from._held)) return;
        var into = Held.Items;
        into.Clear();
        into.AddRange(from.Items);
    }

    public ReadOnlySpan<T>.Enumerator GetEnumerator() => Items.GetEnumerator();

    internal HeldList<T> Held => _held is null ? throw new InvalidOperationException("there is no list here to put anything into")
        : _held.Generation == _generation ? _held : throw new InvalidOperationException(ScriptLists.Gone);

    static ScriptList<T> IScriptHandle<ScriptList<T>>.FromHandle(ulong handle) => handle == 0 ? default : ApiCall.Current<GameWorld>().Lists.Find<T>(handle);

    ulong IScriptHandle<ScriptList<T>>.Handle => _held is null ? 0 : _held.Handle;
}

/// <summary>A list's place in <see cref="ScriptLists"/>, which another has after it: its generation tells whose a handle is.</summary>
internal abstract class HeldList(uint place, Type item)
{
    private const int GenerationBits = 32;

    public uint Generation = 1;

    /// <summary>Its place among what loops go over; less than nought where none does.</summary>
    public int Loop = -1;

    public Type Item => item;

    // Places count from one, so that no list has the handle nought.
    public ulong Handle => ((ulong)Generation << GenerationBits) | (place + 1);

    public static (int Place, uint Generation) Of(ulong handle) => ((int)(uint)handle - 1, (uint)(handle >> GenerationBits));

    public abstract void Empty();
}

internal sealed class HeldList<T>(uint place) : HeldList(place, typeof(T))
{
    public readonly List<T> Items = [];

    public override void Empty() => Items.Clear();
}

/// <summary>
/// A world's lists that graphs hold by handles. One is kept until it is let go of, as a graph's variable; or it passes, as what a
/// function gives, and is gone when the frame ends. A list that is gone leaves its place and its room to the next of its sort, so that
/// they make no garbage while a game is played.
/// </summary>
public sealed class ScriptLists : WorldModule
{
    internal const string Gone = "this list is gone: one that is given lasts until the frame ends, and longer only as a variable";

    private readonly List<HeldList> _places = [];
    private readonly Dictionary<Type, Stack<HeldList>> _free = [];
    private readonly List<HeldList> _passing = [], _looped = [];

    /// <summary>What is asked of whoever runs the loops, kept for the next time.</summary>
    private readonly List<ulong> _asked = [];
    private readonly List<bool> _answers = [];

    protected override void Initialize() { }

    /// <summary>How many there are now.</summary>
    public int Count => _places.Count - _free.Values.Sum(static free => free.Count);

    /// <summary>A new list, until <see cref="LetGo"/>.</summary>
    public ScriptList<T> Keep<T>() => new(Take<T>());

    /// <summary>A new list that is gone when the frame ends.</summary>
    public ScriptList<T> Pass<T>()
    {
        var held = Take<T>();
        _passing.Add(held);
        return new(held);
    }

    /// <summary>Lets go of a kept list; nothing for one that is gone.</summary>
    public void LetGo(ulong handle)
    {
        if (Held(handle) is { } held) LetGo(held);
    }

    /// <summary>The list as it is now, for a loop that goes over it whatever is done to it meanwhile, until <see cref="Done"/>.</summary>
    public ScriptList<T> Loop<T>(ScriptList<T> over)
    {
        if (over.Count == 0) return default;
        var held = Take<T>();
        held.Items.AddRange(over.Items);
        held.Loop = _looped.Count;
        _looped.Add(held);
        return new(held);
    }

    /// <summary>A loop over what <see cref="Loop"/> gave is over.</summary>
    public void Done<T>(ScriptList<T> looped)
    {
        if (looped.Count == 0) return;
        var held = looped.Held;
        if (held.Loop < 0) return;
        var last = _looped[^1];
        (_looped[held.Loop], last.Loop) = (last, held.Loop);
        _looped.RemoveAt(_looped.Count - 1);
        LetGo(held);
    }

    /// <summary>How many loops there are that are not over, with those that were cut off since <see cref="EndLoops()"/>.</summary>
    public int Loops => _looped.Count;

    /// <summary>Lets go of what loops went over that were cut off, as those of a thing that is gone: for whoever knows that no loop goes on.</summary>
    public void EndLoops()
    {
        foreach (var held in _looped) LetGo(held);
        _looped.Clear();
    }

    /// <summary>Says of lists, by their handles in rising order, which a loop still goes over.</summary>
    public delegate void FindLooped(ReadOnlySpan<ulong> lists, Span<bool> looped);

    /// <summary>The same where some loops may go on: <paramref name="find"/> says over which lists.</summary>
    public void EndLoops(FindLooped find)
    {
        _looped.Sort(static (one, other) => one.Handle.CompareTo(other.Handle));
        _asked.Clear();
        foreach (var held in _looped) _asked.Add(held.Handle);
        CollectionsMarshal.SetCount(_answers, _asked.Count);
        find(CollectionsMarshal.AsSpan(_asked), CollectionsMarshal.AsSpan(_answers));
        var left = 0;
        for (var at = 0; at < _asked.Count; at++)
        {
            var held = _looped[at];
            if (_answers[at]) (_looped[left], held.Loop) = (held, left++);
            else LetGo(held);
        }
        _looped.RemoveRange(left, _looped.Count - left);
    }

    protected internal override void OnFrameEnd()
    {
        foreach (var held in _passing) LetGo(held);
        _passing.Clear();
    }

    /// <summary>The list a handle names; throws where it is gone, or is one of something else.</summary>
    public ScriptList<T> Find<T>(ulong handle) => Held(handle) switch
    {
        null => throw new InvalidOperationException(Gone),
        HeldList<T> held => new(held),
        _ => throw new InvalidOperationException($"it is no list of {typeof(T).Name}s"),
    };

    /// <summary>The same where it may be gone. No list at all, the handle nought, is one with nothing in it.</summary>
    public bool TryFind<T>(ulong handle, out ScriptList<T> list)
    {
        var held = Held(handle) as HeldList<T>;
        list = held is null ? default : new(held);
        return held is not null || handle == 0;
    }

    private HeldList? Held(ulong handle)
    {
        var (place, generation) = HeldList.Of(handle);
        return (uint)place < (uint)_places.Count && _places[place].Generation == generation ? _places[place] : null;
    }

    private HeldList<T> Take<T>()
    {
        if (_free.TryGetValue(typeof(T), out var free) && free.TryPop(out var again)) return (HeldList<T>)again;
        var held = new HeldList<T>((uint)_places.Count);
        _places.Add(held);
        return held;
    }

    private void LetGo(HeldList held)
    {
        held.Generation++;
        held.Loop = -1;
        held.Empty();
        if (!_free.TryGetValue(held.Item, out var free)) _free[held.Item] = free = new();
        free.Push(held);
    }
}
