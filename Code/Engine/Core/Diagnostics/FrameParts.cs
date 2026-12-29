// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Fluxion.Core.Diagnostics;

/// <summary>What each part of a frame took, for the report of a game played with <c>--stats</c>: the systems, the layers that are drawn, the passes of the
/// 3D world as the thread records them, and as the graphics card draws them. Of a part with others in it, only what it took itself is counted, so that the
/// parts of a frame add up to the frame.
/// <code>using (FrameParts.Of("paths")) FindPaths();</code>
/// While no report is kept this costs next to nothing.</summary>
public static class FrameParts
{
    private static readonly Dictionary<string, (long Ticks, int Times)> Taken = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, (double Sum, double Most, int Count)> CardTaken = new(StringComparer.Ordinal);
    /// <summary>The names of kinds of things, put together once: made anew in each frame they would be in the report as the game's memory.</summary>
    private static readonly Dictionary<Type, string> Names = [];
    private static Thread? _thread;
    /// <summary>What the parts took that ended within the open one.</summary>
    private static long _within;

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
        ref var kept = ref CollectionsMarshal.GetValueRefOrAddDefault(CardTaken, pass, out _);
        kept = (kept.Sum + milliseconds, Math.Max(kept.Most, milliseconds), kept.Count + 1);
    }

    /// <summary>Counts from now on what this thread does.</summary>
    internal static void Begin()
    {
        Taken.Clear();
        CardTaken.Clear();
        Names.Clear();
        (_thread, _within) = (Thread.CurrentThread, 0);
    }

    internal static void End() => _thread = null;

    /// <summary>What each part took since the last time, in ticks of <see cref="Stopwatch"/>, and how many times it was there. The caller empties it.</summary>
    internal static Dictionary<string, (long Ticks, int Times)> OfFrame => Taken;

    /// <summary>What each pass took on the graphics card each time it was there, in the mean and at most.</summary>
    internal static IEnumerable<(string Pass, double Mean, double Most)> OfCard => CardTaken.Select(static kept => (kept.Key, kept.Value.Sum / kept.Value.Count, kept.Value.Most));

    public readonly ref struct Part
    {
        private readonly string? _name;
        private readonly long _began, _withinBefore;

        internal Part(string name)
        {
            (_name, _withinBefore) = (name, _within);
            _within = 0;
            _began = Stopwatch.GetTimestamp();
        }

        public void Dispose()
        {
            if (_name is null) return;
            var took = Stopwatch.GetTimestamp() - _began;
            ref var taken = ref CollectionsMarshal.GetValueRefOrAddDefault(Taken, _name, out _);
            taken = (taken.Ticks + took - _within, taken.Times + 1);
            _within = _withinBefore + took;
        }
    }
}
