// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Plugins;
using Fluxion.Gui;
using Fluxion.Platform;

namespace Fluxion.Plugins.ImmediateUI;

// The class of the interface's calls, which the Fluxion.Gui namespace would hide from here.
using Gui = Fluxion.Gui.Gui;

/// <summary>A window of the tool interface: drawn each frame it is open, between the frame's start and its picture.</summary>
public abstract class ToolWindow
{
    public abstract string Title { get; }
    public bool Open { get; set; }

    /// <summary>Draws the window's insides with <see cref="Gui"/>; <see cref="Gui.Begin(string, ref bool, GuiWindowFlags)"/>
    /// and its end are the tool interface's.</summary>
    protected internal abstract void DrawContents(GameApplication application);

    /// <summary>Where and how large it first opens.</summary>
    protected internal virtual Vector2 FirstPlace => new(20, 20);
    protected internal virtual Vector2 FirstSize => new(480, 320);
}

/// <summary>The tool interface: one Fluxion GUI context drawn over the game as the last layer, its windows opened by
/// their keys, and the game's own immediate-mode windows drawn through <see cref="Draw"/>. Keys and the mouse it is
/// using do not reach the game's input.</summary>
public sealed class ToolInterface : GameService
{
    private const float FallbackFrameSeconds = 1f / 60;
    private readonly GameApplication _application;
    private readonly ImmediateUISettings _settings;
    private readonly GuiContext _gui;
    private readonly Layer _layer;
    private readonly PlatformEventHandler _listener;
    private readonly List<ToolWindow> _windows = [];
    private GuiRhiRenderer? _renderer;
    private GuiPlatformBackend? _backend;
    private bool _frameOpen;

    public ToolInterface(GameApplication application, ImmediateUISettings settings)
    {
        _application = application;
        _settings = settings;
        _gui = Gui.CreateContext();
        _gui.IO.FontGlobalScale = settings.Scale;
        _gui.IO.IniFilename = null;
        _layer = new Layer(this);
        _listener = OnEvent;
        Console = Add(new ConsoleWindow());
        Metrics = Add(new MetricsWindow());
        Profile = Add(new ProfileWindow());
    }

    public ConsoleWindow Console { get; }
    public MetricsWindow Metrics { get; }
    public ProfileWindow Profile { get; }
    public IReadOnlyList<ToolWindow> Windows => _windows;

    /// <summary>The game's own windows, drawn each frame with <see cref="Gui"/> after the tool windows.</summary>
    public event Action? Draw;

    /// <summary>Whether the interface is using the keyboard or the mouse this frame.</summary>
    public bool WantsKeyboard => _gui.IO.WantCaptureKeyboard;
    public bool WantsMouse => _gui.IO.WantCaptureMouse;

    public TWindow Add<TWindow>(TWindow window) where TWindow : ToolWindow
    {
        _windows.Add(window);
        return window;
    }

    protected override void Start()
    {
        if (_application.Graphics is { } graphics)
        {
            _renderer = new GuiRhiRenderer(graphics.Device, new GuiRhiRendererOptions(GraphicsDevice.ColorFormat));
            _renderer.UpdateFontTexture(_gui.FontAtlas);
            graphics.AddLayer(_layer);
        }
        if (_application.Window is { } window) _backend = new GuiPlatformBackend(_application.Context, window, _gui);
        _application.AddEventListener(_listener);
    }

    private bool OnEvent(in Event happened)
    {
        if (happened.Kind == EventKind.Key && happened.Key.Action == KeyAction.Press && Toggled(happened.Key.Key)) return true;
        if (_backend is null) return false;
        Gui.SetCurrentContext(_gui);
        var read = _backend.ProcessEvent(happened);
        return read && happened.Kind switch
        {
            EventKind.Key or EventKind.Char or EventKind.Preedit or EventKind.TextEdited or EventKind.TextDone => _gui.IO.WantCaptureKeyboard,
            EventKind.MouseButton or EventKind.Scroll or EventKind.Cursor => _gui.IO.WantCaptureMouse,
            _ => false,
        };
    }

    private bool Toggled(Key key)
    {
        var window = key == _settings.ConsoleKey ? Console : key == _settings.MetricsKey ? Metrics : key == _settings.ProfileKey ? (ToolWindow)Profile : null;
        if (window is null) return false;
        window.Open = !window.Open;
        return true;
    }

    protected override void Update()
    {
        Gui.SetCurrentContext(_gui);
        // A frame begun but never drawn (a hidden window) is ended before the next.
        if (_frameOpen) Gui.Render();
        if (_backend is not null) _backend.NewFrame();
        else
        {
            var graphics = _application.Graphics;
            _gui.IO.DisplaySize = graphics is null ? new Vector2(1, 1) : new Vector2(graphics.Width, graphics.Height);
            _gui.IO.DeltaTime = _application.LastFrameSeconds > 0 ? (float)_application.LastFrameSeconds : FallbackFrameSeconds;
        }
        Gui.NewFrame();
        _frameOpen = true;
        foreach (var window in _windows)
        {
            if (!window.Open) continue;
            Gui.SetNextWindowPos(window.FirstPlace, GuiCond.FirstUseEver);
            Gui.SetNextWindowSize(window.FirstSize, GuiCond.FirstUseEver);
            var open = true;
            if (Gui.Begin(window.Title, ref open)) window.DrawContents(_application);
            Gui.End();
            window.Open = open;
        }
        Draw?.Invoke();
    }

    private void Render(in RenderTarget target)
    {
        if (!_frameOpen || _renderer is null) return;
        Gui.SetCurrentContext(_gui);
        Gui.Render();
        _frameOpen = false;
        _renderer.Render(Gui.GetDrawData(), new GuiRhiTarget(target.Texture, target.Surface, target.Clear));
    }

    protected override void Stop()
    {
        _application.RemoveEventListener(_listener);
        _application.Graphics?.RemoveLayer(_layer);
    }

    protected override void Dispose(bool disposing)
    {
        if (!disposing) return;
        _backend?.Dispose();
        _renderer?.Dispose();
        _gui.Dispose();
    }

    /// <summary>The interface's place among the frame's layers: the last.</summary>
    private sealed class Layer(ToolInterface tools) : RenderLayer
    {
        public override int Order => RenderOrder.Tools;
        public override void Render(GraphicsDevice graphics, in RenderTarget target) => tools.Render(target);
    }
}
