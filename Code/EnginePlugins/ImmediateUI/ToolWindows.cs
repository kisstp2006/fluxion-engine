// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Application;
using Fluxion.Core.Commands;
using Fluxion.Core.Configuration;
using Fluxion.Core.World;
using Fluxion.Gui;

namespace Fluxion.Plugins.ImmediateUI;

// The class of the interface's calls, which the Fluxion.Gui namespace would hide from here.
using Gui = Fluxion.Gui.Gui;

/// <summary>The console: what it printed, a line to type commands into with the earlier ones a key away and names
/// completed, and every setting with its value to change.</summary>
public sealed class ConsoleWindow : ToolWindow
{
    private static readonly Vector4 InputColor = new(0.55f, 0.8f, 1, 1);
    private static readonly Vector4 ErrorColor = new(1, 0.45f, 0.4f, 1);
    private static readonly Vector4 ChangedColor = new(1, 0.85f, 0.4f, 1);
    private readonly Dictionary<CVar, string> _edits = [];
    private readonly Dictionary<CVar, string> _labels = [];
    private readonly List<string> _candidates = [];
    private string _line = "";
    private int _printed;
    private bool _focus = true;

    public override string Title => "Console";
    protected internal override Vector2 FirstSize => new(640, 360);

    protected internal override void DrawContents(GameApplication application)
    {
        var console = application.Console;
        if (Gui.CollapsingHeader("Settings"))
        {
            if (Gui.BeginTable("settings", 3, GuiTableFlags.Borders | GuiTableFlags.RowBg | GuiTableFlags.Resizable))
            {
                Gui.TableSetupColumn("Name");
                Gui.TableSetupColumn("Value");
                Gui.TableSetupColumn("About");
                Gui.TableHeadersRow();
                foreach (var cvar in CVars.All)
                {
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
        var lineHeight = Gui.GetFrameHeightWithSpacing();
        if (Gui.BeginChild("lines", new Vector2(0, -lineHeight), border: true))
        {
            foreach (var line in console.Lines)
            {
                if (line.Kind == ConsoleLineKind.Input) Gui.TextColored(InputColor, line.Text);
                else if (line.Kind == ConsoleLineKind.Error) Gui.TextColored(ErrorColor, line.Text);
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
    private const int Frames = 240;
    private const double Milliseconds = 1000;
    private const double Megabytes = 1024 * 1024;
    private readonly float[] _frameMilliseconds = new float[Frames];
    private int _next;
    private int _filled;
    private long _allocatedBefore;

    public override string Title => "Metrics";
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
        Gui.Text($"{(average > 0 ? 1000 / average : 0):F1} frames a second, {average:F2} ms on average, this one {frameMilliseconds:F2} ms");
        Gui.PlotLines("##frames", _frameMilliseconds, _next, "ms a frame", 0, Math.Max(average * 3, 1), new Vector2(0, 80));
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
