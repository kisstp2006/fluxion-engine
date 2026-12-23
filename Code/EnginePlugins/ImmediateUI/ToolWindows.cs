// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Commands;
using Fluxion.Core.Configuration;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Gui;

namespace Fluxion.Plugins.ImmediateUI;

// The class of the interface's calls, which the Fluxion.Gui namespace would hide from here.
using Gui = Fluxion.Gui.Gui;

/// <summary>The console: what it and the log said, and a line to type commands into with the earlier ones a key away
/// and names completed.</summary>
public sealed class CommandWindow : ToolWindow
{
    private static readonly Vector4 InputColor = new(0.55f, 0.8f, 1, 1);
    private static readonly Vector4 WarningColor = new(1, 0.85f, 0.4f, 1);
    private static readonly Vector4 ErrorColor = new(1, 0.45f, 0.4f, 1);
    private readonly List<string> _candidates = [];
    private string _line = "";
    private int _printed;
    private bool _focus = true;

    public override string Title => "Console";
    public override string Icon => Icons.Terminal;
    protected internal override ConsoleSlot Slot => ConsoleSlot.Console;
    protected internal override Vector2 FirstSize => new(640, 360);

    protected internal override void DrawContents(GameApplication application)
    {
        var console = application.Console;
        var lineHeight = Gui.GetFrameHeightWithSpacing();
        if (Gui.BeginChild("lines", new Vector2(0, -lineHeight), border: true))
        {
            foreach (var line in console.Lines)
            {
                if (line.Kind == ConsoleLineKind.Input) Gui.TextColored(InputColor, line.Text);
                else if (line.Kind == ConsoleLineKind.Error) Gui.TextColored(ErrorColor, line.Text);
                else if (line.Kind == ConsoleLineKind.Warning) Gui.TextColored(WarningColor, line.Text);
                else Gui.TextUnformatted(line.Text);
            }
            // Kept at the bottom while new lines come.
            if (_printed != console.Lines.Count && Gui.GetScrollY() >= Gui.GetScrollMaxY() - lineHeight) Gui.SetScrollHereY(1);
            _printed = console.Lines.Count;
        }
        Gui.EndChild();
        if (_focus)
        {
            Gui.SetKeyboardFocusHere();
            _focus = false;
        }
        if (Gui.InputText("##command", ref _line, flags: GuiInputTextFlags.EnterReturnsTrue))
        {
            Run(console, _line);
            _line = "";
            _focus = true;
        }
        Gui.SameLine();
        if (Gui.Button("Complete")) _line = console.Complete(_line, _candidates);
    }

    /// <summary>Runs a line as if it were typed.</summary>
    public static void Run(CommandConsole console, string line)
    {
        if (!string.IsNullOrWhiteSpace(line)) console.Execute(line);
    }
}

/// <summary>The frame's numbers: how long frames take, drawn as a line, the world's entities and tables, and memory.</summary>
public sealed class MetricsWindow : ToolWindow
{
    private const float GraphHeight = 80;
    /// <summary>The graph's top, in average frames.</summary>
    private const float GraphTop = 3;
    private const int Frames = 240;
    private const double Milliseconds = 1000;
    private const double Megabytes = 1024 * 1024;
    private readonly float[] _frameMilliseconds = new float[Frames];
    private int _next;
    private int _filled;
    private long _allocatedBefore;

    public override string Title => "Metrics";
    public override string Icon => Icons.Gauge;
    protected internal override ConsoleSlot Slot => ConsoleSlot.Stats;
    protected internal override Vector2 FirstPlace => new(20, 400);
    protected internal override Vector2 FirstSize => new(420, 300);

    protected internal override void DrawContents(GameApplication application)
    {
        var frameMilliseconds = (float)(application.LastFrameSeconds * Milliseconds);
        _frameMilliseconds[_next] = frameMilliseconds;
        _next = (_next + 1) % Frames;
        _filled = Math.Min(_filled + 1, Frames);
        var average = 0f;
        foreach (var milliseconds in _frameMilliseconds) average += milliseconds;
        average /= _filled;
        Gui.Text($"{(average > 0 ? Milliseconds / average : 0):F1} frames a second, {average:F2} ms on average, this one {frameMilliseconds:F2} ms");
        Gui.PlotLines("##frames", _frameMilliseconds, _next, "ms a frame", 0, Math.Max(average * GraphTop, 1), new Vector2(0, GraphHeight));
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        Gui.Text($"Memory {GC.GetTotalMemory(false) / Megabytes:F1} MB, {allocated - _allocatedBefore} bytes taken since the last frame");
        _allocatedBefore = allocated;
        Gui.Text($"Collections {GC.CollectionCount(0)} / {GC.CollectionCount(1)} / {GC.CollectionCount(2)}");
        Gui.Text($"Frame {application.FrameCount}");
        if (application.State is { } state && state.World is { } world)
        {
            var stats = world.Entities.Stats;
            Gui.Text($"{stats.Entities} entities in {stats.Archetypes} tables, {stats.ColumnBytes / Megabytes:F2} MB of components");
        }
        var loading = application.Resources.Loading;
        if (!loading.Finished) Gui.ProgressBar(loading.Progress, overlay: "Loading");
    }
}

/// <summary>Each system's time last frame, phase by phase, measured while the window is open.</summary>
public sealed class ProfileWindow : ToolWindow
{
    private static readonly Phase[] Phases = Enum.GetValues<Phase>();
    private GameWorld? _measured;

    public override string Title => "Profile";
    public override string Icon => Icons.GraphBar;
    protected internal override Vector2 FirstPlace => new(520, 20);
    protected internal override Vector2 FirstSize => new(420, 420);

    protected internal override void DrawContents(GameApplication application)
    {
        if (application.State?.World is not { } world)
        {
            Gui.TextUnformatted("No state is running.");
            return;
        }
        if (_measured != world)
        {
            if (_measured is not null) _measured.Schedule.MeasureSystems = false;
            world.Schedule.MeasureSystems = true;
            _measured = world;
        }
        if (!Gui.BeginTable("systems", 2, GuiTableFlags.Borders | GuiTableFlags.RowBg)) return;
        Gui.TableSetupColumn("System");
        Gui.TableSetupColumn("ms");
        Gui.TableHeadersRow();
        foreach (var phase in Phases)
        {
            var systems = world.Schedule.SystemsIn(phase);
            if (systems.Count == 0) continue;
            Gui.TableNextRow();
            Gui.TableNextColumn();
            Gui.TextUnformatted(phase.ToString());
            foreach (var system in systems)
            {
                Gui.TableNextRow();
                Gui.TableNextColumn();
                Gui.TextUnformatted(system.GetType().Name);
                Gui.TableNextColumn();
                Gui.Text($"{system.TimeLastFrame.TotalMilliseconds:F3}");
            }
        }
        Gui.EndTable();
    }
}

/// <summary>Every setting: its name, highlighted when not as made, its value to change, and what it is for.</summary>
public sealed class SettingsWindow : ToolWindow
{
    private static readonly Vector4 ChangedColor = new(1, 0.85f, 0.4f, 1);
    private readonly Dictionary<CVar, string> _edits = [];
    private readonly Dictionary<CVar, string> _labels = [];
    private string _filter = "";

    public override string Title => "Settings";
    public override string Icon => Icons.Settings;
    protected internal override ConsoleSlot Slot => ConsoleSlot.Settings;

    protected internal override void DrawContents(GameApplication application)
    {
        var console = application.Console;
        Gui.InputTextWithHint("##filter", "filter", ref _filter);
        if (Gui.BeginTable("settings", 3, GuiTableFlags.Borders | GuiTableFlags.RowBg | GuiTableFlags.Resizable))
        {
            Gui.TableSetupColumn("Name");
            Gui.TableSetupColumn("Value");
            Gui.TableSetupColumn("About");
            Gui.TableHeadersRow();
            foreach (var cvar in CVars.All)
            {
                if (_filter.Length > 0 && !cvar.Name.Contains(_filter, StringComparison.OrdinalIgnoreCase)) continue;
                Gui.TableNextRow();
                Gui.TableNextColumn();
                if (cvar.IsDefault) Gui.TextUnformatted(cvar.Name);
                else Gui.TextColored(ChangedColor, cvar.Name);
                Gui.TableNextColumn();
                var text = _edits.TryGetValue(cvar, out var editing) ? editing : cvar.ValueText;
                if (!_labels.TryGetValue(cvar, out var label)) _labels[cvar] = label = "##" + cvar.Name;
                if (Gui.InputText(label, ref text)) _edits[cvar] = text;
                if (Gui.IsItemDeactivatedAfterEdit() && _edits.Remove(cvar, out var given) && !cvar.TrySetText(given, out var problem))
                    console.PrintError($"{cvar.Name}: {problem}");
                Gui.TableNextColumn();
                Gui.TextUnformatted(cvar.Description);
            }
            Gui.EndTable();
        }
    }
}

/// <summary>The log: what the engine and the game said, coloured by how much it matters, the less important left
/// out by a choice of level and the rest by a filter.</summary>
public sealed class LogWindow : ToolWindow
{
    private const int Kept = 2000;
    private static readonly string[] Levels = ["Errors", "Serious warnings", "Warnings", "Successes", "Info", "Dev", "Debug"];
    private static readonly Vector4[] Colors =
    [
        new(1, 0.45f, 0.4f, 1), new(1, 0.5f, 0.85f, 1), new(1, 0.85f, 0.4f, 1), new(0.45f, 0.9f, 0.45f, 1),
        new(1, 1, 1, 1), new(0.75f, 0.75f, 0.75f, 1), new(0.55f, 0.55f, 0.55f, 1),
    ];

    private readonly Recorder _recorder = new();
    private int _level = (int)LogLevel.Dev;
    private string _filter = "";
    private int _shown;

    public LogWindow() => Log.AddWriter(_recorder);

    public override string Title => "Log";
    public override string Icon => Icons.DocumentList;
    protected internal override ConsoleSlot Slot => ConsoleSlot.Log;

    /// <summary>Stops recording: the log no longer writes here.</summary>
    public void Detach() => Log.RemoveWriter(_recorder);

    public void Clear() => _recorder.Clear();

    protected internal override void DrawContents(GameApplication application)
    {
        Gui.SetNextItemWidth(160);
        Gui.Combo("##level", ref _level, Levels);
        Gui.SameLine();
        if (Gui.Button("Clear")) _recorder.Clear();
        Gui.SameLine();
        Gui.InputTextWithHint("##filter", "filter", ref _filter);
        if (Gui.BeginChild("entries", new Vector2(0, 0), border: true))
        {
            var count = 0;
            lock (_recorder.Gate)
            {
                foreach (var entry in _recorder.Entries)
                {
                    count++;
                    if ((int)entry.Level > _level || _filter.Length > 0 && !entry.Text.Contains(_filter, StringComparison.OrdinalIgnoreCase)) continue;
                    Gui.TextColored(Colors[(int)entry.Level], entry.Text);
                }
            }
            if (_shown != count && Gui.GetScrollY() >= Gui.GetScrollMaxY() - Gui.GetFrameHeightWithSpacing()) Gui.SetScrollHereY(1);
            _shown = count;
        }
        Gui.EndChild();
    }

    private sealed class Recorder : LogWriter
    {
        private const int Indent = 2;
        public readonly Lock Gate = new();
        public readonly Queue<LogEntry> Entries = new();

        public override void Write(in LogEntry entry)
        {
            var text = entry.Depth == 0 ? entry.Text : new string(' ', entry.Depth * Indent) + entry.Text;
            lock (Gate)
            {
                Entries.Enqueue(entry with { Text = text });
                if (Entries.Count > Kept) Entries.Dequeue();
            }
        }

        public void Clear()
        {
            lock (Gate) Entries.Clear();
        }
    }
}
