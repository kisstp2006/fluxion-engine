// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.Plugins;
using Fluxion.Gui;
using Fluxion.Platform;

namespace Fluxion.Plugins.ImmediateUI;

// The class of the interface's calls, which the Fluxion.Gui namespace would hide from here.
using Gui = Fluxion.Gui.Gui;

/// <summary>Where a window goes when the developer console opens, as in ez: the stats on the left, the console in the
/// middle, the log on the top right and the settings on the bottom right, all below the menu bar.</summary>
public enum ConsoleSlot : byte { None, Stats, Console, Log, Settings }

/// <summary>A window of the tool interface: drawn each frame it is open, between the frame's start and its picture.</summary>
public abstract class ToolWindow
{
    public abstract string Title { get; }
    /// <summary>Its icon in the menu: one of <see cref="Icons"/>, or empty for none.</summary>
    public virtual string Icon => "";
    /// <summary>What the menu calls it.</summary>
    internal string MenuLabel => field ??= Icon + ToolInterface.AfterIcon + Title;
    /// <summary>Open by itself, with or without the developer console: what its own key turns over.</summary>
    public bool Open { get; set; }
    /// <summary>Shown while the developer console is open: what the menu's <c>Windows</c> turns over.</summary>
    public bool ShownWithConsole { get; set; } = true;
    /// <summary>Where it goes when the developer console opens; None keeps it where it was.</summary>
    protected internal virtual ConsoleSlot Slot => ConsoleSlot.None;

    /// <summary>Draws the window's insides with <see cref="Gui"/>; <see cref="Gui.Begin(string, ref bool, GuiWindowFlags)"/>
    /// and its end are the tool interface's.</summary>
    protected internal abstract void DrawContents(GameApplication application);

    /// <summary>Where and how large it first opens.</summary>
    protected internal virtual Vector2 FirstPlace => new(20, 20);
    protected internal virtual Vector2 FirstSize => new(480, 320);
}

/// <summary>The tool interface: one Fluxion GUI context drawn over the game as the last layer. The developer console
/// opens with F1 or the key left of 1: the menu bar, the console, and the log, stats and settings windows the menu's
/// <c>Windows</c> has on, laid out as in ez; F9 opens the menu bar alone, F2 the metrics and F3 the profile by
/// themselves. The game's own immediate-mode windows are drawn through <see cref="Draw"/>. Keys and the mouse it is
/// using do not reach the game's input.</summary>
public sealed class ToolInterface : GameService
{
    private const float FallbackFrameSeconds = 1f / 60;
    private const float ConsoleBackgroundAlpha = 0.94f;
    /// <summary>How many frames the layout is applied for after it changed, while the windows settle their sizes.</summary>
    private const int LayoutFrames = 3;
    private const float StatsShare = 0.25f, ConsoleShare = 0.45f;
    /// <summary>How many frames are made after a script last drew, so one that draws each frame always has one.</summary>
    private const int ScriptFrames = 2;
    /// <summary>How far an icon goes down to have its middle at that of the words' capitals, in the font's pixels.</summary>
    private const float IconDrop = 1;
    /// <summary>What is between an icon and the words after it.</summary>
    internal const string AfterIcon = "  ";
    private const string ConsoleLabel = Icons.Terminal + AfterIcon + "Developer console", ConsoleWindowLabel = Icons.Window + AfterIcon + "Console window",
        ClearConsoleLabel = Icons.Trash + AfterIcon + "Clear console", ClearLogLabel = Icons.DocumentList + AfterIcon + "Clear log",
        ClearErrorsLabel = Icons.WarningTriangle + AfterIcon + "Clear errors on screen", QuitLabel = Icons.ExitRight + AfterIcon + "Quit",
        ResetLayoutLabel = Icons.WindowContent + AfterIcon + "Reset layout";
    /// <summary>The menu's own icons, which are there the first time it opens; any other is made when text first has it.</summary>
    private const string MenuIcons = Icons.Terminal + Icons.Window + Icons.Trash + Icons.DocumentList + Icons.WarningTriangle + Icons.ExitRight + Icons.WindowContent;

    private readonly GameApplication _application;
    private readonly ImmediateUISettings _settings;
    private GuiContext? _gui;
    private readonly Layer _layer;
    private readonly PlatformEventHandler _listener;
    private readonly List<ToolWindow> _windows = [];
    private GuiRhiRenderer? _renderer;
    private GuiPlatformBackend? _backend;
    private bool _frameOpen;
    private int _scriptFrames;
    private int _layoutFrames = LayoutFrames;
    private Vector2 _laidOutFor;
    /// <summary>The last the window said of the pointer, which an interface shown again starts from.</summary>
    private Event? _pointer;
    /// <summary>The mouse buttons held, by bit, and which of them the interface was pressed with.</summary>
    private uint _held, _taken;
    private bool _shown;
    /// <summary>The console's key that was last given a name, which is worked out again only for another.</summary>
    private Key _namedKey = Key.Unknown;
    private string? _keyName;

    public ToolInterface(GameApplication application, ImmediateUISettings settings)
    {
        _application = application;
        _settings = settings;
        _layer = new Layer(this);
        _listener = OnEvent;
        Metrics = Add(new MetricsWindow());
        Console = Add(new CommandWindow());
        Log = Add(new LogWindow());
        Settings = Add(new SettingsWindow());
        Profile = Add(new ProfileWindow { ShownWithConsole = false });
        if (application.Plugins.TryGetService<AnimationResources>(out _)) Animators = Add(new AnimatorWindow { ShownWithConsole = false });
        About = Add(new AboutWindow { ShownWithConsole = false });
    }

    public CommandWindow Console { get; }
    public LogWindow Log { get; }
    public SettingsWindow Settings { get; }
    public MetricsWindow Metrics { get; }
    public ProfileWindow Profile { get; }
    /// <summary>Null in a game without the Animation plugin.</summary>
    public AnimatorWindow? Animators { get; }
    public AboutWindow About { get; }
    public IReadOnlyList<ToolWindow> Windows => _windows;

    /// <summary>Whether the developer console is open: the menu bar and the windows shown with it.</summary>
    public bool ConsoleOpen
    {
        get => _application.Console.Shown;
        set
        {
            if (value && !_application.Console.Shown) _layoutFrames = LayoutFrames;
            _application.Console.Shown = value;
        }
    }

    /// <summary>Whether the menu bar is open without the console.</summary>
    public bool MenuOpen { get; set; }

    /// <summary>The game's own windows, drawn each frame with <see cref="Gui"/> after the tool windows.</summary>
    public event Action? Draw;

    /// <summary>The tool interface of the application running: what a script's <see cref="Scripting.Gui"/> calls draw
    /// into.</summary>
    internal static ToolInterface? Running { get; private set; }

    /// <summary>Whether the interface is using the keyboard or the mouse this frame.</summary>
    public bool WantsKeyboard => _gui is { } gui && gui.IO.WantCaptureKeyboard;
    public bool WantsMouse => _gui is { } gui && gui.IO.WantCaptureMouse;

    /// <summary>Whether anything of the interface is shown: while nothing is, it makes no frame, and until something
    /// first is, it has no context, font or renderer at all.</summary>
    public bool Showing
    {
        get
        {
            if (ConsoleOpen || MenuOpen || Draw is not null || _scriptFrames > 0) return true;
            foreach (var window in _windows)
                if (window.Open) return true;
            return false;
        }
    }

    public TWindow Add<TWindow>(TWindow window) where TWindow : ToolWindow
    {
        _windows.Add(window);
        return window;
    }

    /// <summary>Puts the console's windows where they start again, over the next frames.</summary>
    public void ResetLayout() => _layoutFrames = LayoutFrames;

    protected override void Start()
    {
        _application.Graphics?.AddLayer(_layer);
        _application.AddEventListener(_listener);
        Running = this;
    }

    /// <summary>What a script's call to draw asks first: frames keep coming while it draws, and whether one is open
    /// to draw into now, the world updating between the frame's start and its picture.</summary>
    internal bool ScriptDraws()
    {
        _scriptFrames = ScriptFrames;
        if (!_frameOpen || _gui is null) return false;
        Gui.SetCurrentContext(_gui);
        return true;
    }

    /// <summary>Ends the frame: the windows a script left open first.</summary>
    private void EndFrame()
    {
        Scripting.Gui.EndLeftOpen();
        Gui.Render();
        _frameOpen = false;
    }

    /// <summary>What the menu says opens the console: its key, the second where the first is none, and null for neither.</summary>
    internal string? ConsoleKeyName
    {
        get
        {
            var key = _settings.ConsoleKey != Key.Unknown ? _settings.ConsoleKey : _settings.SecondConsoleKey;
            if (key != _namedKey) (_namedKey, _keyName) = (key, key == Key.Unknown ? null : InputBinding.OfKey(key).ToString());
            return _keyName;
        }
    }

    /// <summary>The context, its font on the GPU and the window's backend, made the first time something is shown.</summary>
    private GuiContext Ready()
    {
        if (_gui is { } made) return made;
        var gui = _gui = Gui.CreateContext();
        gui.IO.FontGlobalScale = _settings.Scale;
        gui.IO.IniFilename = null;
        AddIcons(gui.FontAtlas);
        if (_application.Graphics is { } graphics)
        {
            _renderer = new GuiRhiRenderer(graphics.Device, new GuiRhiRendererOptions(GraphicsDevice.ColorFormat));
            _renderer.UpdateFontTexture(gui.FontAtlas);
        }
        if (_application.Window is { } window) _backend = new GuiPlatformBackend(_application.Context, window, gui);
        return gui;
    }

    /// <summary>The engine's icons as characters of the tools' font.</summary>
    private void AddIcons(GuiFontAtlas atlas)
    {
        atlas.AddFontDefault();
        if (!TrueTypeFont.TryLoad(Icons.Font, out var icons)) return;
        var atOnce = MenuIcons.Concat(_windows.SelectMany(window => window.Icon)).Distinct();
        atlas.AddFont(new GuiTrueTypeFontSource(icons, nameof(Icons)) { CharacterRanges = [.. atOnce.Select(icon => (icon, icon))] }, config: new() { MergeMode = true, GlyphOffset = new(0, IconDrop) });
    }

    private bool OnEvent(in Event happened)
    {
        if (happened.Kind == EventKind.Key && happened.Key.Action != KeyAction.Repeat)
        {
            _openedByKey = happened.Key.Action == KeyAction.Press && Toggled(happened.Key.Key);
            if (_openedByKey) return true;
        }
        // A key that opens a window may type its character too, as the one left of 1 does: that is not for its input line.
        if (happened.Kind == EventKind.Char && _openedByKey) return true;
        if (happened.Kind is EventKind.Cursor or EventKind.CursorEnter) _pointer = happened;
        else if (happened.Kind == EventKind.Focus && !happened.State.Value) _held = _taken = 0;
        if (_backend is null || _gui is null || !Showing)
            return happened.Kind == EventKind.MouseButton && TakesButton(happened.Button, wanted: false);
        Gui.SetCurrentContext(_gui);
        var read = _backend.ProcessEvent(happened);
        // While the console is open the game sees no keys at all.
        if (ConsoleOpen && happened.Kind is EventKind.Key or EventKind.Char) return true;
        return read && happened.Kind switch
        {
            EventKind.Key or EventKind.Char or EventKind.Preedit or EventKind.TextEdited or EventKind.TextDone => _gui.IO.WantCaptureKeyboard,
            EventKind.MouseButton => TakesButton(happened.Button, _backend.WantsPointerAt(happened.Button.X, happened.Button.Y)),
            // A drag stays with whoever it began with, wherever it goes.
            EventKind.Cursor => _taken != 0 || _held == 0 && _backend.WantsPointerAt(happened.Cursor.X, happened.Cursor.Y),
            EventKind.Scroll => _pointer is { Kind: EventKind.Cursor } at && _backend.WantsPointerAt(at.Cursor.X, at.Cursor.Y),
            _ => false,
        };
    }

    /// <summary>Whether a button's event is the interface's: a press where it <paramref name="wanted"/> the mouse, and
    /// the release of such a press wherever it comes, so neither the game nor the interface is left with one held.</summary>
    private bool TakesButton(in ButtonData button, bool wanted)
    {
        var bit = 1u << (int)button.Button;
        if (button.Action == KeyAction.Release)
        {
            var taken = (_taken & bit) != 0;
            _held &= ~bit;
            _taken &= ~bit;
            return taken;
        }
        if ((_held & bit) == 0 && wanted) _taken |= bit;
        _held |= bit;
        return (_taken & bit) != 0;
    }

    /// <summary>The last key pressed opened or closed a window, and is down still.</summary>
    private bool _openedByKey;

    private bool Toggled(Key key)
    {
        if (key == Key.Unknown) return false;
        if (key == _settings.ConsoleKey || key == _settings.SecondConsoleKey)
        {
            ConsoleOpen = !ConsoleOpen;
            return true;
        }
        if (key == _settings.MenuKey)
        {
            MenuOpen = !MenuOpen;
            return true;
        }
        var window = key == _settings.MetricsKey ? Metrics : key == _settings.ProfileKey ? (ToolWindow)Profile : null;
        if (window is null) return false;
        window.Open = !window.Open;
        return true;
    }

    protected override void Update()
    {
        if (_scriptFrames > 0) _scriptFrames--;
        if (!Showing)
        {
            // A frame begun but never drawn (a hidden window) is ended, and none begins while nothing is shown.
            if (_frameOpen) EndFrame();
            _shown = false;
            return;
        }
        var gui = Ready();
        Gui.SetCurrentContext(gui);
        if (!_shown)
        {
            // It heard nothing while hidden: no key or button is held for it, and the pointer is where it is now.
            _shown = true;
            gui.IO.ClearInputKeys();
            if (_pointer is { } pointer) _backend?.ProcessEvent(pointer);
        }
        // A frame begun but never drawn (a hidden window) is ended before the next.
        if (_frameOpen) EndFrame();
        if (_backend is not null)
        {
            _backend.NewFrame();
            // While a headset shows the tools, they fill its screen rather than the window.
            if (_application.Graphics is { Flat: { } flat }) gui.IO.DisplaySize = new Vector2(flat.Width, flat.Height) / gui.IO.DisplayFramebufferScale;
        }
        else
        {
            var graphics = _application.Graphics;
            gui.IO.DisplaySize = graphics is null ? new Vector2(1, 1) : new Vector2(graphics.WholeWidth, graphics.WholeHeight);
            gui.IO.DeltaTime = _application.LastFrameSeconds > 0 ? (float)_application.LastFrameSeconds : FallbackFrameSeconds;
        }
        Gui.NewFrame();
        _frameOpen = true;
        var console = ConsoleOpen;
        var menuHeight = console || MenuOpen ? DrawMenuBar() : 0;
        var display = gui.IO.DisplaySize;
        if (display != _laidOutFor)
        {
            _laidOutFor = display;
            _layoutFrames = LayoutFrames;
        }
        var laying = console && _layoutFrames > 0;
        foreach (var window in _windows)
        {
            var withConsole = console && window.ShownWithConsole;
            if (!window.Open && !withConsole) continue;
            if (withConsole && window.Slot != ConsoleSlot.None)
            {
                var (place, size) = SlotOf(window.Slot, display, menuHeight);
                var condition = laying ? GuiCond.Always : GuiCond.FirstUseEver;
                Gui.SetNextWindowPos(place, condition);
                Gui.SetNextWindowSize(size, condition);
                Gui.SetNextWindowBgAlpha(ConsoleBackgroundAlpha);
            }
            else
            {
                Gui.SetNextWindowPos(window.FirstPlace, GuiCond.FirstUseEver);
                Gui.SetNextWindowSize(window.FirstSize, GuiCond.FirstUseEver);
            }
            var open = true;
            if (Gui.Begin(window.Title, ref open)) window.DrawContents(_application);
            Gui.End();
            if (open) continue;
            // Its close button: off by itself, and off with the console when the console has it.
            window.Open = false;
            if (withConsole)
            {
                if (window == Console) ConsoleOpen = false;
                else window.ShownWithConsole = false;
            }
        }
        if (laying) _layoutFrames--;
        Draw?.Invoke();
    }

    /// <summary>The menu bar: the windows to show with the console, and what the console can do. Gives its height.</summary>
    private float DrawMenuBar()
    {
        if (!Gui.BeginMainMenuBar()) return 0;
        if (Gui.BeginMenu("Windows"))
        {
            foreach (var window in _windows)
            {
                if (window == Console || window == About) continue;
                var shown = window.ShownWithConsole;
                if (Gui.MenuItem(window.MenuLabel, null, ref shown)) window.ShownWithConsole = shown;
            }
            Gui.Separator();
            if (Gui.MenuItem(ResetLayoutLabel)) ResetLayout();
            Gui.EndMenu();
        }
        if (Gui.BeginMenu("Actions"))
        {
            if (Gui.MenuItem(ConsoleLabel, ConsoleKeyName, ConsoleOpen)) ConsoleOpen = !ConsoleOpen;
            // Ticked by what is there, which the command line may have decided; changing it is kept for the next start.
            var system = ConsoleWindow.HasWindow;
            if (Gui.MenuItem(ConsoleWindowLabel, null, ref system, ConsoleWindow.IsSupported))
            {
                if (system) ConsoleWindow.Open();
                else ConsoleWindow.Close();
                ConsoleWindow.ShowConsole.Value = system;
            }
            Gui.Separator();
            if (Gui.MenuItem(ClearConsoleLabel)) _application.Console.Execute("clear");
            if (Gui.MenuItem(ClearLogLabel)) Log.Clear();
            if (Gui.MenuItem(ClearErrorsLabel)) _application.Errors.Clear();
            Gui.Separator();
            if (Gui.MenuItem(QuitLabel)) _application.RequestQuit();
            Gui.EndMenu();
        }
        if (Gui.BeginMenu("Help"))
        {
            if (Gui.MenuItem(About.MenuLabel, null, About.Open)) About.Open = !About.Open;
            Gui.EndMenu();
        }
        var height = Gui.GetFrameHeight();
        Gui.EndMainMenuBar();
        return height;
    }

    /// <summary>Where a slot's window goes in a <paramref name="display"/> below a menu bar <paramref name="top"/>
    /// high: side by side when wider than high, bands of the full width when higher.</summary>
    private static (Vector2 Place, Vector2 Size) SlotOf(ConsoleSlot slot, Vector2 display, float top)
    {
        var height = Math.Max(display.Y - top, 1);
        if (display.Y > display.X)
        {
            var band = height / 4;
            var row = slot switch { ConsoleSlot.Console => 0, ConsoleSlot.Log => 1, ConsoleSlot.Stats => 2, _ => 3 };
            return (new Vector2(0, top + row * band), new Vector2(display.X, band));
        }
        float stats = display.X * StatsShare, console = display.X * ConsoleShare, right = display.X - stats - console;
        return slot switch
        {
            ConsoleSlot.Stats => (new Vector2(0, top), new Vector2(stats, height)),
            ConsoleSlot.Console => (new Vector2(stats, top), new Vector2(console, height)),
            ConsoleSlot.Log => (new Vector2(stats + console, top), new Vector2(right, height / 2)),
            _ => (new Vector2(stats + console, top + height / 2), new Vector2(right, height / 2)),
        };
    }

    private void Render(in RenderTarget target)
    {
        if (!_frameOpen || _renderer is null || _gui is null) return;
        Gui.SetCurrentContext(_gui);
        EndFrame();
        _renderer.Render(Gui.GetDrawData(), new GuiRhiTarget(target.Texture, target.Surface, target.Clear));
    }

    protected override void Stop()
    {
        if (Running == this) Running = null;
        _application.RemoveEventListener(_listener);
        _application.Graphics?.RemoveLayer(_layer);
    }

    protected override void Dispose(bool disposing)
    {
        if (!disposing) return;
        Log.Detach();
        ConsoleOpen = false;
        About.Release();
        _backend?.Dispose();
        _renderer?.Dispose();
        _gui?.Dispose();
    }

    /// <summary>The interface's place among the frame's layers: the last.</summary>
    private sealed class Layer(ToolInterface tools) : RenderLayer
    {
        public override int Order => RenderOrder.Tools;
        public override bool CoversWindow => true;
        public override bool MovesOnItsOwn => tools.Showing;
        public override void Render(GraphicsDevice graphics, in RenderTarget target) => tools.Render(target);
    }
}
