// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Text.Json;
using Fluxion.Core.Graphics;

namespace Fluxion.Core.Diagnostics;

/// <summary>What holds much of the computer's memory and can say how much: see <see cref="Application.GameApplication.MemoryHolders"/>.</summary>
public interface IMemoryHolder
{
    /// <summary>Says each kind of thing it holds, with <see cref="MemoryReport.Add"/>.</summary>
    void AddTo(MemoryReport report);
}

/// <summary>Where a game's memory is: the computer's by the holders that say theirs, the graphics card's by the labels of its
/// textures and buffers. The console's <c>memory</c> says it, and a report of <c>--stats</c> has it as the game ends.</summary>
public sealed class MemoryReport
{
    private const double Megabyte = 1 << 20;
    /// <summary>The console says holders of less than this together.</summary>
    private const long Small = 1 << 20;

    /// <summary>One holder: how many things, and their bytes.</summary>
    public readonly record struct Row(string Holder, int Count, long Bytes);

    private readonly List<Row> _onComputer = [];

    /// <summary>What the holders said, who has the most first.</summary>
    public IReadOnlyList<Row> OnComputer => _onComputer;
    /// <summary>What each holder has on the graphics card, who has the most first.</summary>
    public IReadOnlyList<Row> OnCard { get; private set; } = [];
    /// <summary>All the process has of the computer's memory, and at most had at once.</summary>
    public long ProcessBytes { get; private set; }
    public long MostProcessBytes { get; private set; }
    /// <summary>What of it is .NET's: in use after a full collection, and all it holds on to.</summary>
    public long ManagedBytes { get; private set; }
    public long ManagedHeldBytes { get; private set; }

    /// <summary>Says how much of the computer's memory <paramref name="holder"/> has in <paramref name="count"/> things.</summary>
    public void Add(string holder, int count, long bytes)
    {
        if (count > 0) _onComputer.Add(new Row(holder, count, bytes));
    }

    /// <summary>Asks all of them, after a full collection, for which the game stands still a moment.</summary>
    public static MemoryReport Of(IEnumerable<IMemoryHolder> holders, GraphicsDevice? graphics)
    {
        using var process = Process.GetCurrentProcess();
        var report = new MemoryReport
        {
            ManagedBytes = GC.GetTotalMemory(forceFullCollection: true), ManagedHeldBytes = GC.GetGCMemoryInfo().TotalCommittedBytes,
            ProcessBytes = process.PrivateMemorySize64, MostProcessBytes = process.PeakPagedMemorySize64,
            OnCard = graphics is null ? [] : [.. graphics.Device.Held.List().Select(held => new Row(held.Holder.Length > 0 ? held.Holder : "no label", held.Count, (long)held.Bytes))],
        };
        foreach (var holder in holders) holder.AddTo(report);
        report._onComputer.Sort((one, other) => other.Bytes.CompareTo(one.Bytes));
        return report;
    }

    /// <summary>It in lines for a person.</summary>
    public IEnumerable<string> Lines()
    {
        yield return $"The process has {ProcessBytes / Megabyte:F0} MB and had {MostProcessBytes / Megabyte:F0} MB at most; .NET uses {ManagedBytes / Megabyte:F0} MB of the {ManagedHeldBytes / Megabyte:F0} MB it holds.";
        foreach (var line in LinesOf("On the computer", OnComputer)) yield return line;
        foreach (var line in LinesOf("On the graphics card", OnCard)) yield return line;
    }

    private static IEnumerable<string> LinesOf(string where, IReadOnlyList<Row> rows)
    {
        if (rows.Count == 0) yield break;
        yield return $"{where}, {rows.Sum(row => row.Bytes) / Megabyte:F0} MB:";
        foreach (var row in rows.Where(row => row.Bytes >= Small)) yield return $"  {row.Bytes / Megabyte,7:F1} MB  {row.Holder} ({row.Count})";
        if (rows.Where(row => row.Bytes < Small).ToList() is { Count: > 0 } small) yield return $"  {small.Sum(row => row.Bytes) / Megabyte,7:F1} MB  smaller ones ({small.Sum(row => row.Count)})";
    }

    internal void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject("memory");
        writer.WriteNumber("process_bytes", ProcessBytes);
        writer.WriteNumber("most_process_bytes", MostProcessBytes);
        writer.WriteNumber("managed_bytes", ManagedBytes);
        writer.WriteNumber("managed_held_bytes", ManagedHeldBytes);
        WriteRows("on_computer", OnComputer);
        WriteRows("on_card", OnCard);
        writer.WriteEndObject();

        void WriteRows(string name, IReadOnlyList<Row> rows)
        {
            writer.WriteStartArray(name);
            foreach (var row in rows)
            {
                writer.WriteStartObject();
                writer.WriteString("holder", row.Holder);
                writer.WriteNumber("count", row.Count);
                writer.WriteNumber("bytes", row.Bytes);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        }
    }
}
