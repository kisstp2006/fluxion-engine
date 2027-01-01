// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Fluxion.Core.Diagnostics;

/// <summary>What each part of a frame took, for the report of a game played with <c>--stats</c>: the systems, the layers that are drawn, the passes of the
/// 3D world as the thread records them, and as the graphics card draws them. Of a part with others in it, only what it took itself is counted, so that the
/// parts of a frame add up to the frame. How much of that the thread was at work, and did not wait, is counted beside it.
/// <code>using (FrameParts.Of("paths")) FindPaths();</code>
/// While no report is kept this costs next to nothing.</summary>
public static class FrameParts
{
    /// <summary>What a part took, in ticks of <see cref="Stopwatch"/>, how much of it the thread was at work, and how many times it was there.</summary>
    internal readonly record struct Took(long Ticks, long Worked, int Times)
    {
        public static Took operator +(Took one, Took other) => new(one.Ticks + other.Ticks, one.Worked + other.Worked, one.Times + other.Times);
    }

    private static readonly Dictionary<string, Took> Taken = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, List<double>> CardTaken = new(StringComparer.Ordinal);
    /// <summary>The names of kinds of things, put together once: made anew in each frame they would be in the report as the game's memory.</summary>
    private static readonly Dictionary<Type, string> Names = [];
    private static Thread? _thread;
    /// <summary>What the parts took that ended within the open one.</summary>
    private static Took _within;

    /// <summary>Whether a report is kept, for work that is only done for it.</summary>
    public static bool AreKept => _thread is not null;

    /// <summary>The part named so lasts until what is returned is disposed. Work of the same name in one frame is added up.</summary>
    public static Part Of(string name) => _thread is not null && _thread == Thread.CurrentThread ? new(name) : default;

    /// <summary>A part named after a kind of thing.</summary>
    public static Part Of(object thing) => _thread is not null && _thread == Thread.CurrentThread ? new(NameOf(thing.GetType())) : default;

    /// <summary>That of a kind within another one says both: many have a "Layer".</summary>
    private static string NameOf(Type kind)
    {
        ref var name = ref CollectionsMarshal.GetValueRefOrAddDefault(Names, kind, out _);
        return name ??= kind.DeclaringType is { } outer ? $"{outer.Name}.{kind.Name}" : kind.Name;
    }

    /// <summary>What a pass took on the graphics card, in milliseconds, in one frame that it has finished.</summary>
    public static void AddCard(string pass, double milliseconds)
    {
        const int usualFrames = 1024;
        ref var kept = ref CollectionsMarshal.GetValueRefOrAddDefault(CardTaken, pass, out _);
        (kept ??= new(usualFrames)).Add(milliseconds);
    }

    /// <summary>Counts from now on what this thread does.</summary>
    internal static void Begin()
    {
        Taken.Clear();
        CardTaken.Clear();
        Names.Clear();
        (_thread, _within) = (Thread.CurrentThread, default);
    }

    internal static void End() => _thread = null;

    /// <summary>What each part took since the last time. The caller empties it.</summary>
    internal static Dictionary<string, Took> OfFrame => Taken;

    /// <summary>What each pass took on the graphics card each time it was there: in the mean, in its quickest tenth, as often more as less, and at most. Where
    /// other programs use the card too, the middle tells more than the mean, and the quickest tenth what it takes by itself.</summary>
    internal static IEnumerable<(string Pass, double Mean, double Quick, double Middle, double Most)> OfCard => CardTaken.Select(static kept =>
    {
        const int Tenth = 10;
        double[] ordered = [.. kept.Value.Order()];
        return (kept.Key, ordered.Average(), ordered[ordered.Length / Tenth], ordered[ordered.Length / 2], ordered[^1]);
    });

    public readonly ref struct Part
    {
        private readonly string? _name;
        private readonly long _began, _workedBefore;
        private readonly Took _withinBefore;

        internal Part(string name)
        {
            (_name, _withinBefore) = (name, _within);
            _within = default;
            (_workedBefore, _began) = (ThreadWork.Ticks, Stopwatch.GetTimestamp());
        }

        public void Dispose()
        {
            if (_name is null) return;
            var took = new Took(Stopwatch.GetTimestamp() - _began, ThreadWork.Ticks - _workedBefore, 0);
            ref var taken = ref CollectionsMarshal.GetValueRefOrAddDefault(Taken, _name, out _);
            taken += new Took(took.Ticks - _within.Ticks, took.Worked - _within.Worked, 1);
            _within = _withinBefore + took;
        }
    }
}
