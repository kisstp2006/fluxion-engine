// SPDX-License-Identifier: BSD-3-Clause
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.RendererCore.UI;
using FontFace = Fluxion.RendererCore.Fonts.Font;
using Event = Fluxion.Platform.Event;

namespace Fluxion.Plugins.UI;

/// <summary>The game's interface. Turned on by <c>"UI"</c> in <c>plugins.enabled</c>; a world's
/// <see cref="Interface"/> is what its systems lay it out with.</summary>
[Plugin("UI", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "The game's interface on Fluxion UI: buttons, fields, lists and windows laid out by the game's systems, drawn over the world.")]
public sealed class UIPlugin : GamePlugin;

/// <summary>The interface's settings: which font it is set in, how big, and the theme it starts in.</summary>
[ProjectSettings("ui", Label = "User Interface")]
public sealed class UISettings
{
    /// <summary>A path of the game's, or empty for the system's own.</summary>
    public string Font = "";
    /// <summary>How big everything is drawn, on top of the screen's own scale.</summary>
    public float Scale = 1;
    /// <summary>A theme file of the game's, or empty for the kit's own.</summary>
    public string Theme = "";
}

/// <summary>A world's interface: <see cref="Ui"/> is open for the frame from before the world's systems run until it
/// is drawn, so any system lays out what it shows.</summary>
public sealed class Interface : WorldModule
{
    internal UserInterface? Service;

    protected override void Initialize() { }

    /// <summary>What the frame's layout is declared on; null when the plugin is not on.</summary>
    public Ui? Ui => Service?.Ui;

    /// <summary>Whether the pointer is over the interface, rather than the game behind it: a game's click there is
    /// the interface's.</summary>
    public bool WantsPointer => Service?.Ui.WantsPointer() ?? false;

    /// <summary>Whether a field has the keys: a game's own keys are the field's then.</summary>
    public bool WantsKeyboard => Service?.Ui.WantsKeyboard() ?? false;
}

/// <summary>Feeds the interface the pointer, the wheel, typed text and the keys that edit a field; opens a frame
/// before the world's systems and draws it over the world.</summary>
public sealed class UserInterface : GameService
{
    private const float FallbackFrameSeconds = 1f / 60;
    private const string WindowsSystemFont = "C:/Windows/Fonts/segoeui.ttf";

    private readonly GameApplication _application;
    private readonly UISettings _settings;
    private readonly PlatformEventHandler _listener;
    private readonly Layer _layer;
    private InterfaceRenderer? _renderer;
    private FontFace? _face;
    private GCHandle _faceHandle;
    private bool _frameOpen;
    private double _time;
    private readonly byte[] _typed = new byte[8];

    public UserInterface(GameApplication application, UISettings settings)
    {
        _application = application;
        _settings = settings;
        _listener = OnEvent;
        _layer = new Layer(this);
        Ui = new Ui();
    }

    public Ui Ui { get; }

    /// <summary>How many draws the last frame's interface took.</summary>
    public int DrawCalls => _renderer?.DrawCalls ?? 0;

    protected override unsafe void Start()
    {
        _face = LoadFace();
        if (_face is not null)
        {
            _faceHandle = GCHandle.Alloc(_face);
            Ui.SetMeasurer(&Measure, &LineHeight, (void*)GCHandle.ToIntPtr(_faceHandle));
            if (_application.Graphics is { } graphics)
            {
                _renderer = new InterfaceRenderer(graphics, _face);
                graphics.AddLayer(_layer);
            }
        }
        if (_settings.Theme.Length > 0 && _application.Files.Exists(_settings.Theme) && Ui.ApplyTheme(_application.Files.ReadBytes(_settings.Theme), out var problem) != 0)
            Log.Warning($"the theme {_settings.Theme} was not taken: {problem}");
        _application.AddEventListener(_listener);
    }

    private FontFace? LoadFace()
    {
        try
        {
            if (_settings.Font.Length > 0) return new FontFace(_application.Files.ReadBytes(_settings.Font));
            return OperatingSystem.IsWindows() && File.Exists(WindowsSystemFont) ? new FontFace(File.ReadAllBytes(WindowsSystemFont)) : null;
        }
        catch (Exception failed) when (failed is IOException or Fluxion.RendererCore.Fonts.FontException)
        {
            Log.Warning($"the interface has no font ({failed.Message}): it is laid out and not drawn");
            return null;
        }
    }

    protected override void WorldMade(GameWorld world) => world.ModuleOrAdd<Interface>().Service = this;

    protected override void Update()
    {
        // A frame laid out and never drawn - a hidden window, no GPU - is ended before the next.
        if (_frameOpen) Ui.End();
        var seconds = _application.LastFrameSeconds > 0 ? (float)_application.LastFrameSeconds : FallbackFrameSeconds;
        _time += seconds;
        Ui.Tick(seconds);
        var mouse = _application.Input.Mouse;
        var scale = _settings.Scale > 0 ? _settings.Scale : 1;
        Ui.SetPointer(mouse.Position.X / scale, mouse.Position.Y / scale, (mouse.Held & MouseButtons.Left) != 0);
        if (mouse.Wheel != Vector2.Zero) Ui.ScrollHovered(mouse.Wheel.X, mouse.Wheel.Y);
        var (width, height) = SurfaceSize();
        Ui.Begin(Surface.Of(width / scale, height / scale, scale));
        _frameOpen = true;
        // What is over the interface, or typed into a field, is the interface's: the game's unhandled input is not.
        var input = _application.Input;
        input.PointerHandled |= Ui.WantsPointer();
        input.KeyboardHandled |= Ui.WantsKeyboard();
    }

    private (float Width, float Height) SurfaceSize()
    {
        if (_application.Graphics is { } graphics) return (graphics.Width, graphics.Height);
        if (_application.Window is { } window) return window.FramebufferSize;
        return (1, 1);
    }

    /// <summary>Typed text into the focused field, and the keys that edit it; true for what the field took.</summary>
    private bool OnEvent(in Event happened)
    {
        switch (happened.Kind)
        {
            case EventKind.Char when Ui.WantsKeyboard():
            {
                var rune = new Rune((int)happened.Character.Codepoint);
                var length = rune.EncodeToUtf8(_typed);
                Ui.TypeText(_typed.AsSpan(0, length));
                return true;
            }
            case EventKind.Key when Ui.WantsKeyboard() && happened.Key.Action != KeyAction.Release:
                return Edit(happened.Key.Key, happened.Key.Mods);
            default:
                return false;
        }
    }

    private bool Edit(Key key, Mods mods)
    {
        var shift = (mods & Mods.Shift) != 0;
        var word = (mods & Mods.Control) != 0;
        EditAction action = key switch
        {
            Key.Backspace => new EditAction { Kind = (byte)(word ? EditKind.BackspaceWord : EditKind.Backspace) },
            Key.Delete => new EditAction { Kind = (byte)(word ? EditKind.DeleteWord : EditKind.Delete) },
            Key.Left => Move(word ? MoveTo.WordLeft : MoveTo.Left, shift),
            Key.Right => Move(word ? MoveTo.WordRight : MoveTo.Right, shift),
            Key.Up => Move(MoveTo.Up, shift),
            Key.Down => Move(MoveTo.Down, shift),
            Key.Home => Move(word ? MoveTo.TextStart : MoveTo.Start, shift),
            Key.End => Move(word ? MoveTo.TextEnd : MoveTo.End, shift),
            Key.Enter or Key.KpEnter => new EditAction { Kind = EditKind.Submit },
            Key.A when word => new EditAction { Kind = EditKind.SelectAll },
            Key.Z when word => new EditAction { Kind = (byte)(shift ? EditKind.Redo : EditKind.Undo) },
            Key.Y when word => new EditAction { Kind = EditKind.Redo },
            _ => new EditAction { Kind = byte.MaxValue },
        };
        if (action.Kind == byte.MaxValue) return Ui.HoldsEveryKey();
        Ui.TextAction(action);
        return true;
    }

    private static EditAction Move(int to, bool select) => new() { Kind = EditKind.Move, To = (byte)to, Select = select };

    private void Render(in RenderTarget target)
    {
        if (!_frameOpen || _renderer is null) return;
        var commands = Ui.End();
        _frameOpen = false;
        _renderer.Draw(commands, target, _time);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe Fluxion.RendererCore.UI.Size Measure(void* context, byte* text, nuint length, TextStyle* style)
    {
        var face = (FontFace)GCHandle.FromIntPtr((nint)context).Target!;
        var scale = face.ScaleFor(style->FontSize);
        var width = face.Measure(scale, new ReadOnlySpan<byte>(text, (int)length));
        // Spaced letters take their spacing once after every character, as the renderer draws them.
        if (style->LetterSpacing != 0) width += style->LetterSpacing * Encoding.UTF8.GetCharCount(text, (int)length);
        return new Fluxion.RendererCore.UI.Size { Width = width, Height = face.LineHeight(scale) };
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe float LineHeight(void* context, TextStyle* style)
    {
        var face = (FontFace)GCHandle.FromIntPtr((nint)context).Target!;
        return face.LineHeight(face.ScaleFor(style->FontSize));
    }

    protected override void Stop()
    {
        _application.RemoveEventListener(_listener);
        if (_renderer is not null) _application.Graphics?.RemoveLayer(_layer);
    }

    protected override void Dispose(bool disposing)
    {
        if (!disposing) return;
        _renderer?.Dispose();
        Ui.Dispose();
        if (_faceHandle.IsAllocated) _faceHandle.Free();
        _face?.Dispose();
    }

    private sealed class Layer(UserInterface ui) : RenderLayer
    {
        public override int Order => RenderOrder.Interface;
        public override void Render(GraphicsDevice graphics, in RenderTarget target) => ui.Render(target);
    }
}
