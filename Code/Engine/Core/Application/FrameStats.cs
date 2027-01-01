// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Diagnostics;

namespace Fluxion.Core.Application;

/// <summary>What each frame cost, kept while <c>--stats report.json</c> asks and written there as JSON when the game
/// ends, its form numbered by <c>fluxion_frame_stats</c> for a script to read: how long each frame took from the one
/// before, the work in it with the wait for the next left out, the game's systems and the draw; how long its thread was busy, waits for the
/// graphics card left out too; the memory that thread took, with how often the garbage collector ran; what the parts of the frames took on the
/// thread, how long it was busy with them, and what they took on the graphics card (<see cref="FrameParts"/>);
/// and where the memory is as the game ends (<see cref="MemoryReport"/>). The first <see cref="WarmUp"/> frames of a long enough run are left out: shaders are made and pictures read then.</summary>
/// <example><code>game --stats d3d11.json --vsync off --frames 600</code></example>
public sealed class FrameStats(string path, int expectedFrames)
{
    /// <summary>The frames left out at the start.</summary>
    public const int WarmUp = 10;
    /// <summary>The most frames kept: an hour at sixty a second, and then the report is of the first hour.</summary>
    public const int Most = 60 * 60 * 60;
    /// <summary>How many of the slowest frames a report names.</summary>
    public const int SlowestKept = 12;
    /// <summary>How many of the parts that took longest a report names, of all frames and of each of the slowest.</summary>
    public const int PartsKept = 40, PartsOfSlowest = 6;
    /// <summary>The report's form, written as <c>fluxion_frame_stats</c>.</summary>
    public const int FormatVersion = 1;

    /// <summary>One frame, in milliseconds.</summary>
    public readonly record struct Frame(float FrameMs, float WorkMs, float SystemsMs, float DrawMs)
    {
        /// <summary>How long the thread of the frames was busy in it, all its waits left out; <see cref="Add"/> sets it.</summary>
        public float BusyMs { get; init; }
        /// <summary>The bytes that thread took in it; <see cref="Add"/> sets it.</summary>
        public long AllocatedBytes { get; init; }
        /// <summary>The garbage collections in it, of any generation and on any thread; <see cref="Add"/> sets it.</summary>
        public int Collections { get; init; }
    }

    /// <summary>The middle and the spread of one number over the frames.</summary>
    public readonly record struct Spread(double Mean, double P50, double P95, double P99, double Max)
    {
        /// <summary>The numbers' mean, middle, 95th and 99th from the bottom, and most; sorted in place.</summary>
        public static Spread Of(Span<double> numbers)
        {
            if (numbers.IsEmpty) return default;
            var sum = 0.0;
            foreach (var number in numbers) sum += number;
            numbers.Sort();
            return new(sum / numbers.Length, At(numbers, 0.5), At(numbers, 0.95), At(numbers, 0.99), numbers[^1]);
        }

        private static double At(ReadOnlySpan<double> sorted, double share) =>
            sorted[(int)Math.Round((sorted.Length - 1) * share, MidpointRounding.AwayFromZero)];
    }

    // Sized for the run up front; a longer one grows it now and then, only while stats are kept.
    private Frame[] _frames = new Frame[Math.Clamp(expectedFrames, 1, Most)];
    private int _count;
    private long _allocatedBefore, _busyBefore = ThreadWork.Ticks;
    // A collection of an older generation counts for the youngest too.
    private int _collectionsBefore = GC.CollectionCount(0);

    /// <summary>What each part took in all frames after the warm-up, in those of it, and, in ticks, in the slowest of all.</summary>
    private readonly Dictionary<string, FrameParts.Took> _parts = new(StringComparer.Ordinal), _partsOfWarmUp = new(StringComparer.Ordinal);
    private readonly List<(int Frame, float WorkMs, (string Name, long Ticks)[] Parts)> _partsOfSlowest = [];

    public string Path { get; } = path;

    /// <summary>Every frame kept so far, the warm-up included.</summary>
    public ReadOnlySpan<Frame> Frames => _frames.AsSpan(0, _count);

    /// <summary>The frames a report is of: all but the warm-up, when there are enough.</summary>
    public ReadOnlySpan<Frame> Kept => LeavesWarmUpOut ? Frames[WarmUp..] : Frames;
    private bool LeavesWarmUpOut => _count > WarmUp * 2;

    /// <summary>Keeps a frame that ended just now, with the memory taken since the one before. Called on the thread the
    /// frames run on.</summary>
    public void Add(in Frame frame)
    {
        var (allocated, collections, busy) = (GC.GetAllocatedBytesForCurrentThread(), GC.CollectionCount(0), ThreadWork.Ticks);
        var whole = frame with
        {
            BusyMs = (float)Milliseconds(busy - _busyBefore),
            AllocatedBytes = _count == 0 ? 0 : allocated - _allocatedBefore, Collections = collections - _collectionsBefore,
        };
        if (_count == _frames.Length)
        {
            if (_count >= Most) return;
            Array.Resize(ref _frames, Math.Min(_count * 2, Most));
        }
        AddParts(_count, whole.WorkMs);
        _frames[_count++] = whole;
        // Read again, so that room made for more frames is not taken for the game's.
        (_allocatedBefore, _collectionsBefore, _busyBefore) = (GC.GetAllocatedBytesForCurrentThread(), collections, ThreadWork.Ticks);
    }

    private void AddParts(int frame, float workMs)
    {
        var parts = FrameParts.OfFrame;
        if (parts.Count == 0) return;
        AddTo(frame < WarmUp ? _partsOfWarmUp : _parts, parts);
        var isRoom = _partsOfSlowest.Count < SlowestKept + WarmUp;
        if (isRoom || workMs > _partsOfSlowest[^1].WorkMs)
        {
            if (!isRoom) _partsOfSlowest.RemoveAt(_partsOfSlowest.Count - 1);
            var at = _partsOfSlowest.FindIndex(kept => kept.WorkMs < workMs);
            _partsOfSlowest.Insert(at < 0 ? _partsOfSlowest.Count : at, (frame, workMs, [.. parts.Select(static part => (part.Key, part.Value.Ticks)).OrderByDescending(static part => part.Ticks).Take(PartsOfSlowest)]));
        }
        parts.Clear();
    }

    private static void AddTo(Dictionary<string, FrameParts.Took> sums, Dictionary<string, FrameParts.Took> parts)
    {
        foreach (var (name, took) in parts) CollectionsMarshal.GetValueRefOrAddDefault(sums, name, out _) += took;
    }

    /// <summary>Writes the report to <see cref="Path"/> and says it in the log.</summary>
    public void Finish(string backend, MemoryReport? memory = null)
    {
        var kept = Kept;
        var numbers = new double[kept.Length];
        var frameMs = SpreadOf(kept, numbers, static frame => frame.FrameMs);
        var workMs = SpreadOf(kept, numbers, static frame => frame.WorkMs);
        var busyMs = SpreadOf(kept, numbers, static frame => frame.BusyMs);
        var systemsMs = SpreadOf(kept, numbers, static frame => frame.SystemsMs);
        var drawMs = SpreadOf(kept, numbers, static frame => frame.DrawMs);
        var allocatedBytes = SpreadOf(kept, numbers, static frame => frame.AllocatedBytes);
        var collections = 0;
        foreach (ref readonly var frame in kept) collections += frame.Collections;
        Log.Info($"{kept.Length} frames: {frameMs.Mean:F2} ms per frame (95th percentile {frameMs.P95:F2} ms, maximum {frameMs.Max:F2} ms), work {workMs.Mean:F2} ms, drawing {drawMs.Mean:F2} ms, {allocatedBytes.Mean:F0} bytes allocated per frame, {collections} garbage collections.");
        try
        {
            using var file = File.Create(Path);
            using var writer = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true });
            writer.WriteStartObject();
            writer.WriteNumber("fluxion_frame_stats", FormatVersion);
            writer.WriteString("backend", backend);
            writer.WriteNumber("frames", kept.Length);
            WriteSpread(writer, "frame_ms", frameMs);
            WriteSpread(writer, "work_ms", workMs);
            WriteSpread(writer, "busy_ms", busyMs);
            WriteSpread(writer, "systems_ms", systemsMs);
            WriteSpread(writer, "draw_ms", drawMs);
            WriteSpread(writer, "allocated_bytes", allocatedBytes);
            writer.WriteNumber("collections", collections);
            WriteSlowest(writer, kept);
            if (!LeavesWarmUpOut) AddTo(_parts, _partsOfWarmUp);
            var counted = Math.Max(1, kept.Length);
            WriteParts(writer, "parts_ms", _parts.Select(part => (part.Key, Milliseconds(part.Value.Ticks) / counted)));
            WriteParts(writer, "parts_busy_ms", _parts.Select(part => (part.Key, Milliseconds(part.Value.Worked) / counted)));
            WriteParts(writer, "card_ms", FrameParts.OfCard.Select(pass => (pass.Pass, pass.Mean * _parts.GetValueOrDefault(pass.Pass).Times / counted)));
            WriteParts(writer, "card_p10_ms", FrameParts.OfCard.Select(static pass => (pass.Pass, pass.Quick)));
            WriteParts(writer, "card_p50_ms", FrameParts.OfCard.Select(static pass => (pass.Pass, pass.Middle)));
            WriteParts(writer, "card_most_ms", FrameParts.OfCard.Select(static pass => (pass.Pass, pass.Most)));
            memory?.Write(writer);
            writer.WriteEndObject();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"Frame statistics could not be written to {Path}: {failure.Message}");
        }
    }

    private static Spread SpreadOf(ReadOnlySpan<Frame> frames, double[] numbers, Func<Frame, double> measure)
    {
        for (var at = 0; at < frames.Length; at++) numbers[at] = measure(frames[at]);
        return Spread.Of(numbers.AsSpan(0, frames.Length));
    }

    private static double Milliseconds(long ticks) => Stopwatch.GetElapsedTime(0, ticks).TotalMilliseconds;

    /// <summary>The parts that took longest, those first.</summary>
    private static void WriteParts(Utf8JsonWriter writer, string name, IEnumerable<(string Name, double Milliseconds)> parts)
    {
        const int Digits = 4;
        writer.WriteStartObject(name);
        foreach (var part in parts.OrderByDescending(static part => part.Milliseconds).Take(PartsKept)) writer.WriteNumber(part.Name, Math.Round(part.Milliseconds, Digits));
        writer.WriteEndObject();
    }

    private static void WriteSpread(Utf8JsonWriter writer, string name, in Spread spread)
    {
        writer.WriteStartObject(name);
        writer.WriteNumber("mean", spread.Mean);
        writer.WriteNumber("p50", spread.P50);
        writer.WriteNumber("p95", spread.P95);
        writer.WriteNumber("p99", spread.P99);
        writer.WriteNumber("max", spread.Max);
        writer.WriteEndObject();
    }

    /// <summary>The frames that worked longest, the slowest first, each with what it spent its time on.</summary>
    private void WriteSlowest(Utf8JsonWriter writer, ReadOnlySpan<Frame> kept)
    {
        var order = new int[kept.Length];
        for (var at = 0; at < order.Length; at++) order[at] = at;
        var frames = kept.ToArray();
        Array.Sort(order, (first, second) => frames[second].WorkMs.CompareTo(frames[first].WorkMs));
        writer.WriteStartArray("slowest");
        foreach (var at in order.AsSpan(0, Math.Min(order.Length, SlowestKept)))
        {
            var frame = frames[at];
            writer.WriteStartObject();
            writer.WriteNumber("frame", at);
            writer.WriteNumber("work_ms", frame.WorkMs);
            writer.WriteNumber("systems_ms", frame.SystemsMs);
            writer.WriteNumber("draw_ms", frame.DrawMs);
            writer.WriteNumber("allocated_bytes", frame.AllocatedBytes);
            writer.WriteNumber("collections", frame.Collections);
            var ofRun = at + _count - kept.Length;
            if (_partsOfSlowest.Find(slow => slow.Frame == ofRun).Parts is { } parts) WriteParts(writer, "parts_ms", parts.Select(static part => (part.Name, Milliseconds(part.Ticks))));
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }
}
