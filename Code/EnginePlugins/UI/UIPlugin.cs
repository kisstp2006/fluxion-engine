// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Configuration;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Renderer2D;
using Fluxion.RendererCore.UI;
using FontFace = Fluxion.RendererCore.Fonts.Font;
using Event = Fluxion.Platform.Event;

namespace Fluxion.Plugins.UI;

/// <summary>The game's interface. Turned on by <c>"UI"</c> in <c>plugins.enabled</c>; a world's
/// <see cref="Interface"/> is what its systems lay it out with.</summary>
[Plugin("Fluxion UI", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "In-game user interface with containers, buttons, input fields, lists, windows and themes.")]
public sealed class UIPlugin : GamePlugin;

/// <summary>The interface's settings: which font it is set in, how big, and the theme it starts in.</summary>
[ProjectSettings("ui", Label = "User Interface")]
public sealed class UISettings
{
    /// <summary>A path of the game's, or empty for the <see cref="TextSettings.Font"/> of all words, and where that is none the system's
    /// own.</summary>
    public string Font = "";
    /// <summary>How big everything is drawn, on top of the screen's own scale.</summary>
    [Usual(0.5, 3)] public float Scale = 1;
    /// <summary>How big everything is drawn, on top of <see cref="Scale"/>, while a headset shows the game.</summary>
    [Usual(0.5, 3)] public float HeadsetScale = 1;
    /// <summary>The smallest a control's letters are while a headset shows the game, as font sizes are given; nought for as
    /// they are.</summary>
    [Usual(0, 72)] public ushort LeastHeadsetFontSize;
    /// <summary>A theme file of the game's, or empty for the kit's own.</summary>
    public string Theme = "";
    /// <summary>How long the pointer rests on a control before its tooltip shows.</summary>
    [Usual(0, 3), Unit("s")] public float TooltipDelay = 0.6f;
    /// <summary>The widest a tooltip is before its words go on under themselves.</summary>
    [Usual(100, 1000), Unit("px")] public float TooltipWidth = 360;
    /// <summary>Where a tooltip stands from the tip of the pointer: clear of the arrow.</summary>
    [Unit("px")] public Vector2 TooltipOffset = new(12, 18);
    /// <summary>How far a wheel's notch scrolls, times what the system says.</summary>
    [Usual(0.25, 4), Unit("x")] public float ScrollSpeed = 1;
    /// <summary>How long a direction is held before the focus goes on to the next control, and the next after that.</summary>
    [Usual(0.1, 1), Unit("s")] public float RepeatDelay = 0.35f;
    /// <summary>How long the focus stays on each control while a direction is held on.</summary>
    [Usual(0.02, 0.5), Unit("s")] public float RepeatInterval = 0.08f;
}

[ProjectSettings("gui", Label = "Legacy game interface")]
public sealed class LegacyUISettings
{
    public string Theme = "";
    public string Font = "";
    public float Scale = 1;
}

/// <summary>A world's interface: <see cref="Ui"/> is open for the frame from before the world's systems run until it
/// is drawn, so any system lays out what it shows.</summary>
public sealed class Interface : WorldModule
{
    internal UserInterface? Service;
    internal ControlTree? Controls;

    protected override void Initialize() => Controls = new ControlTree(World);

    /// <summary>The scene theme under those the world's controls name themselves, while it is the running state's: null, as
    /// it starts, is the project's, and nothing is none, for a tool that looks the same whatever project it works on.</summary>
    public string? Theme { get; set; }

    /// <summary>What the frame's layout is declared on; null when the plugin is not on.</summary>
    public Ui? Ui => Service?.Ui;

    private static readonly FloatCVar SavedScale = new("ui.player_scale", 1, "How large the player has the interface, on top of what the game has", CVarFlags.Save, LeastPlayerScale, MostPlayerScale);
    private static readonly FloatCVar SavedHeadsetScale = new("ui.player_headset_scale", 1, "How large the player has the interface in a headset, on top of what the game has", CVarFlags.Save, LeastPlayerScale, MostPlayerScale);
    /// <summary>How small and how large a player may have the interface.</summary>
    public const float LeastPlayerScale = 0.5f, MostPlayerScale = 3;

    /// <summary>How large the player has the interface, one for as the game made it, on top of the project's own scale: what a
    /// settings menu's slider sets. Kept from run to run, for every world.</summary>
    public float PlayerScale { get => SavedScale.Value; set => SavedScale.Value = value; }

    /// <summary>The same while a headset shows the game, when it stands in place of <see cref="PlayerScale"/>.</summary>
    public float PlayerHeadsetScale { get => SavedHeadsetScale.Value; set => SavedHeadsetScale.Value = value; }

    internal static float ScaleOfPlayer(bool inHeadset) => (inHeadset ? SavedHeadsetScale : SavedScale).Value;

    /// <summary>The smallest letters are to be now: <see cref="UISettings.LeastHeadsetFontSize"/> while a headset shows the game,
    /// and else nought. Controls keep to it by themselves, and what lays itself out on <see cref="Ui"/> asks.</summary>
    public ushort LeastFontSize => Service?.LeastFontSize ?? 0;

    /// <summary>A font of the project's as a <see cref="TextStyle.Font"/> of what is laid out on <see cref="Ui"/>; nought, the interface's
    /// own, for one that is not there.</summary>
    public ushort FontOf(AssetId font) => Service?.FontOf(font) ?? 0;

    /// <summary>Whether the pointer is over the interface, rather than the game behind it: a game's click there is
    /// the interface's.</summary>
    public bool WantsPointer => Service?.Ui.WantsPointer() ?? false;

    /// <summary>Whether a field has the keys: a game's own keys are the field's then.</summary>
    public bool WantsKeyboard => Service?.Ui.WantsKeyboard() ?? false;
}

/// <summary>Feeds the interface the pointer, the wheel, typed text and the keys that edit a field; opens a frame
/// before the world's systems and draws it over the world.</summary>
public sealed partial class UserInterface : GameService
{
    /// <summary>The smallest a display may say its things are drawn.</summary>
    private const float LeastDisplayScale = 0.1f;

    private const float FallbackFrameSeconds = 1f / 60;
    private const string WindowsEmojiFont = "seguiemj.ttf";
    /// <summary>How far one line of the system's wheel setting scrolls, in the interface's own lengths: at the usual
    /// three lines a notch, forty pixels.</summary>
    private const float PixelsPerLine = 40f / 3f;
    /// <summary>How much of the window a notch scrolls when the system scrolls a page at a time: all of it less an
    /// eighth, so a line of what showed still shows.</summary>
    private const float PageFraction = 0.875f;

    private readonly GameApplication _application;
    private readonly UISettings _settings;
    private readonly TextSettings _text;
    /// <summary>What the interface library has room for (its FX_UI_MAX_FALLBACKS), less the fonts of emoji and of icons.</summary>
    private const int MostFallbackFonts = 31 - 2;
    private readonly PlatformEventHandler _listener;
    private readonly Layer _layer;
    private readonly WorldLayer _worldLayer;
    private WorldInterfaces? _worldInterfaces;
    // Made once with the world interfaces: a method group turned into a delegate every frame is garbage every frame.
    private Func<Entity, InterfaceAssets.Picture?>? _viewPicture;
    private Func<CanvasShader, bool>? _canDraw;
    private InterfaceRenderer? _renderer;
    private InterfaceAssets? _assets;
    /// <summary>The themes worked out so far, by the file under them all.</summary>
    private readonly Dictionary<string, SceneThemes> _themes = new(StringComparer.Ordinal);
    private readonly string _themePath;
    private bool _frameOpen;
    private double _time;
    private float _seconds, _scale = 1;
    private Vector2 _extent;
    private Interface? _activeInterface;
    private ControlTree? _activeControls;
    private byte _cursor;
    private readonly byte[] _typed = new byte[8];

    public UserInterface(GameApplication application, UISettings settings, LegacyUISettings legacy, TextSettings text)
    {
        _application = application;
        (_settings, _text) = (settings, text);
        if (_settings.Font.Length == 0) _settings.Font = legacy.Font;
        if (_settings.Scale == 1) _settings.Scale = legacy.Scale;
        _themePath = _settings.Theme.Length > 0 ? _settings.Theme : legacy.Theme;

        _listener = OnEvent;
        _layer = new Layer(this);
        _worldLayer = new WorldLayer(this);
        Ui = new Ui();
        application.Resources.AddLoader(new CanvasShaderLoader(application.Graphics));
    }

    internal ResourceManager Resources => _application.Resources;
    internal InterfaceRenderer? Renderer => _renderer;
    internal InterfaceAssets? Assets => _assets;

    /// <summary>The themes with <paramref name="theme"/> under them all, or the project's for null.</summary>
    internal SceneThemes ThemesOf(string? theme)
    {
        var path = theme ?? _themePath;
        if (!_themes.TryGetValue(path, out var themes)) _themes[path] = themes = new SceneThemes(_application.Files, path);
        return themes;
    }

    private SceneThemes ActiveThemes => ThemesOf(_activeInterface?.Theme);

    internal InterfaceAssets.Picture? PictureOf(Entity drawer) => _worldInterfaces?.PictureOf(drawer);
    internal void Forget(GameWorld world) => _worldInterfaces?.Forget(world);

    private readonly List<ControlKind> _kinds = [];
    internal List<ControlKind> Kinds => _kinds;

    /// <summary>Adds a kind of control for every world's interface, for as long as the program runs: called once, by the constructor of the
    /// service that has it. One whose component has the name of another's takes that one's place, as when its code was read again.</summary>
    public void AddControl(ControlKind kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        var place = _kinds.FindIndex(other => other.Component.FullName == kind.Component.FullName);
        if (place < 0) _kinds.Add(kind);
        else _kinds[place] = kind;
    }

    /// <summary>Takes a kind of control away again: what is of it is then an empty control.</summary>
    public void RemoveControl(ControlKind kind) => _kinds.Remove(kind);

    public Ui Ui { get; }

    internal Ui? LayoutOf(Entity entity) => World2DOwnership.Of(entity).IsNone ? Ui : _worldInterfaces?.LayoutOf(entity);

    /// <summary>How many draws the last frame's interface took.</summary>
    public int DrawCalls => _renderer?.DrawCalls ?? 0;

    /// <summary>Draws custom interface commands in order, preserving the surrounding UI and its clip.</summary>
    public InterfaceRenderer.CustomDraw? CustomDraw
    {
        get => _renderer?.DrawCustom;
        set
        {
            if (_renderer is not null) _renderer.DrawCustom = value;
        }
    }

    protected override unsafe void Start()
    {
        var (primary, name) = LoadFace();
        if (primary is not null)
        {
            _assets = new InterfaceAssets(_application.Files, _application.Resources, primary, name);
            if (_text.FallbackFonts.Length > MostFallbackFonts)
                Log.Warning($"The user interface uses only the first {MostFallbackFonts} of the project's {_text.FallbackFonts.Length} fallback fonts.");
            foreach (var fallback in _text.FallbackFonts.AsSpan(0, Math.Min(_text.FallbackFonts.Length, MostFallbackFonts)))
                if (PathOf(fallback) is { } path) _assets.AddFallback(path);
            if (OperatingSystem.IsWindows() && MapSystemFont(Fonts2D.SystemFontNamed(WindowsEmojiFont)) is { } emoji) _assets.AddFallback(emoji);
            _assets.AddFallback(new FontFace(Icons.Font));
            Ui.SetMeasurer(&Measure, &LineHeight, (void*)_assets.Context);
            if (_application.Graphics is { } graphics)
            {
                _renderer = new InterfaceRenderer(graphics, primary);
                _assets.Attach(graphics.Device, _renderer.Batcher);
                _worldInterfaces = new WorldInterfaces(application: _application, graphics, _renderer, _assets, () => ActiveThemes, _kinds);
                _viewPicture = _worldInterfaces.PictureOf;
                _canDraw = _renderer.CanDraw;
                graphics.AddLayer(_worldLayer);
                graphics.AddLayer(_layer);
            }
        }
        if (_themePath.Length > 0 && _application.Files.TryReadBytes(_themePath, out var theme) &&
            !SceneThemes.IsSceneTheme(theme) && Ui.ApplyTheme(theme, out var problem) != 0)
            Log.Warning($"UI theme '{_themePath}' could not be applied: {problem}");
        _application.AddEventListener(_listener);
        Resources.AddReloader(this);
    }

    /// <summary>The font of all that names none, and the name of its file where it is the project's.</summary>
    private (FontFace? Face, string? Name) LoadFace()
    {
        try
        {
            var path = _settings.Font.Length > 0 ? _settings.Font : _text.Font.IsNone ? null : PathOf(_text.Font);
            if (path is not null) return (new FontFace(_application.Files.ReadBytes(path)), path);
            return (MapSystemFont(Fonts2D.SystemFontPath), null);
        }
        catch (Exception failed) when (failed is IOException or Fluxion.RendererCore.Fonts.FontException)
        {
            Log.Warning($"No font could be loaded for the user interface ({failed.Message}). The user interface is not drawn.");
            return default;
        }
    }

    /// <summary>A font of the system, kept in its file: the one of emoji alone is 13 MB, of which a game needs a few glyphs. Null where there is none.</summary>
    private static FontFace? MapSystemFont(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            return FontFace.Map(path);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException or Fluxion.RendererCore.Fonts.FontException)
        {
            Log.Warning($"The system font '{path}' could not be loaded ({failed.Message}).");
            return null;
        }
    }

    /// <summary>Where a font of the project's is; null for one that is not there, which is said.</summary>
    private string? PathOf(AssetId font)
    {
        if (_application.Files.Assets.PathOf(font) is { } path) return path;
        Log.Warning($"Font '{font}' from the project settings does not exist and is ignored.");
        return null;
    }

    internal ushort FontOf(AssetId font) => font.IsNone ? (ushort)0 : _assets?.LoadFont(_application.Files.Assets.PathOf(font)) ?? 0;

    internal ushort LeastFontSize { get; private set; }
    /// <summary>How many pixels one unit of the interface is.</summary>
    internal float Scale => _scale;

    protected override void WorldMade(GameWorld world)
    {
        var layer = world.ModuleOrAdd<Interface>();
        layer.Service = this;
        (layer.Controls!.Settings, layer.Controls.Kinds) = (_settings, _kinds);
    }

    protected override void Update()
    {
        // A frame laid out and never drawn - a hidden window, no GPU - is ended before the next.
        if (_frameOpen) Ui.End();
        var seconds = _seconds = _application.LastFrameSeconds > 0 ? (float)_application.LastFrameSeconds : FallbackFrameSeconds;
        _time += seconds;
        Ui.Tick(seconds);
        var input = _application.Input;
        var mouse = input.Mouse;
        // The flat layers have a picture of their own while a headset shows them.
        var inHeadset = _application.Graphics?.Flat is not null;
        var scale = (_settings.Scale > 0 ? _settings.Scale : 1) * Interface.ScaleOfPlayer(inHeadset);
        if (inHeadset && _settings.HeadsetScale > 0) scale *= _settings.HeadsetScale;
        LeastFontSize = inHeadset ? _settings.LeastHeadsetFontSize : (ushort)0;
        var (width, height) = SurfaceSize();
        var surface = Surface.Of(width, height, scale);
        if (_application.Window is { } window)
        {
            // A game made at a size of its own is as large as the window makes it, whatever the display's scale.
            var stretched = _application.Graphics is { Stretch.Mode: not StretchMode.Disabled };
            if (!stretched) scale *= Math.Max(window.ContentScale.X, LeastDisplayScale);
            surface.SafeArea = SafeAreaOf(window);
        }
        scale *= _application.Graphics?.Area.Scale ?? 1;
        surface.Scale = _scale = scale;
        _extent = new(width / scale, height / scale);
        _activeInterface = _application.State?.World is { } world && world.TryGetModule<Interface>(out var layer) ? layer : null;
        var controls = _activeInterface?.Controls;
        if (controls != _activeControls)
        {
            Ui.ClearFocus();
            _activeControls?.ReleaseTouchActions();
            _activeControls = controls;
        }
        var pointer = mouse.Position;
        var down = mouse.IsDown(MouseButton.Left);
        var fromTouch = false;
        foreach (ref readonly var point in input.Touch.Points)
        {
            if (!point.IsMouse) continue;
            (pointer, down, fromTouch) = (point.Position, point.IsDown, true);
            break;
        }
        // A locked pointer steers the game, and one outside the window with no button held is nowhere: neither
        // points at anything in the interface; nor does one whose next click is to be an action's input.
        if (!fromTouch && (input.IsListening || mouse.Locked || !mouse.Inside && !down)) (pointer, down) = (new Vector2(-1, -1), false);
        var modifiers = input.Keyboard.Mods;
        Ui.SetShift((modifiers & Mods.Shift) != 0);
        Ui.SetControl((modifiers & Mods.Control) != 0);
        Ui.SetTouch(fromTouch);
        Ui.SetRepeat(_settings.RepeatDelay, _settings.RepeatInterval);
        Ui.SetPointer(pointer.X, pointer.Y, down);
        if (mouse.Wheel != Vector2.Zero && (modifiers & Mods.Control) == 0) Scroll(mouse, modifiers, height, scale);
        _activeControls?.ProcessTouch(Ui);
        Navigate();
        Ui.Begin(surface);
        _frameOpen = true;
        _activeControls?.Process(Ui, seconds);
        _worldInterfaces?.Update(seconds, Ui);
        if (_activeControls is not null) (_activeControls.ViewPicture, _activeControls.CanDraw, _activeControls.LeastFontSize) = (_viewPicture, _canDraw, LeastFontSize);
        // What is over the interface, or typed into a field, is the interface's: the game's unhandled input is not.
        input.PointerHandled |= Ui.WantsPointer();
        input.KeyboardHandled |= Ui.WantsKeyboard();
    }

    /// <summary>Scrolls what is under the pointer by this frame's wheel, a distance from the system's lines or pages a
    /// notch, and takes the wheel from the game once something scrolled. The wheel counts up as positive and a scroll
    /// moves the content: a turn towards the reader goes on down, or to the right with Shift. A wheel turned with Ctrl
    /// held is left for whoever zooms.</summary>
    private void Scroll(Mouse mouse, Mods modifiers, float height, float scale)
    {
        var distance = WheelScroll(mouse.Wheel, modifiers, _application.Context.ScrollLines, scale, height) * _settings.ScrollSpeed;
        if (Ui.ScrollHovered(distance.X, distance.Y)) mouse.TakeWheel();
    }

    /// <summary>How far the content moves for <paramref name="wheel"/>'s notches, in pixels across and down.</summary>
    internal static Vector2 WheelScroll(Vector2 wheel, Mods modifiers, ScrollLines lines, float scale, float height)
    {
        var notches = (modifiers & Mods.Shift) != 0 && wheel.X == 0 ? new Vector2(-wheel.Y, 0) : wheel;
        var line = PixelsPerLine * scale;
        var across = notches.X * lines.X * line;
        var up = lines.Page ? notches.Y * height * PageFraction : notches.Y * lines.Y * line;
        return new Vector2(across, -up);
    }

    private void Navigate()
    {
        _application.Input.UpdateActions();
        var actions = _application.Input.Actions;
        if (actions.Find("ui_cancel")?.JustPressed == true) Ui.PressEscape();
        if (Ui.HoldsEveryKey()) return;
        // Their keys come through OnEvent, with the system's own repeat.
        bool ActiveOffKeys(string name) => actions.Find(name) is { StrengthOffKeys: > 0 };
        var step = ActiveOffKeys("ui_previous") ? Way.Previous : ActiveOffKeys("ui_next") ? Way.Next : Way.NoWay;
        if (step == Way.NoWay && !Ui.Navigable()) return;
        var editing = Ui.WantsKeyboard();
        bool Active(string name) => actions.Find(name) is { } action &&
            (editing ? action.StrengthOffKeys > 0 : action.IsDown);
        var way = step != Way.NoWay ? step : Active("ui_left") ? Way.LeftWay : Active("ui_right") ? Way.RightWay :
            Active("ui_up") ? Way.Up : Active("ui_down") ? Way.Down : Way.NoWay;
        Ui.HoldNavigation((byte)way);
        Ui.SetActivate(Active("ui_accept"));
    }

    /// <summary>What of the game's own edges a notch or a round corner of the screen covers, in the game's pixels: bars
    /// beside the game keep it clear of them.</summary>
    private Padding SafeAreaOf(Window window)
    {
        var safe = window.SafeArea;
        var (left, top, right, bottom, ratio) = (0f, 0f, 0f, 0f, 1f);
        if (_application.Graphics is { } graphics)
        {
            var (shown, whole) = (graphics.Area.Shown, new Vector2(graphics.WholeWidth, graphics.WholeHeight));
            (left, top, ratio) = (shown.X, shown.Y, graphics.Area.Ratio);
            (right, bottom) = (whole.X - shown.X - shown.Width, whole.Y - shown.Y - shown.Height);
        }
        ushort Covered(float inset, float bar) => (ushort)Math.Clamp((inset - bar) * ratio, 0, ushort.MaxValue);
        return new Padding { Left = Covered(safe.Left, left), Top = Covered(safe.Top, top), Right = Covered(safe.Right, right), Bottom = Covered(safe.Bottom, bottom) };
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
            case EventKind.Key when happened.Key.Action != KeyAction.Release && !Ui.HoldsEveryKey() && !_application.Input.IsListening
                                    && StepOf(happened.Key) is var step && step != Way.NoWay:
                return Ui.Navigate((byte)step);
            case EventKind.TextDone when Ui.WantsKeyboard():
                if (happened.TextDone.Submitted) Ui.SubmitFocused();
                Ui.ClearFocus();
                return true;
            case EventKind.Key when Ui.WantsKeyboard() && happened.Key.Action != KeyAction.Release:
                return Edit(happened.Key.Key, happened.Key.Mods);
            default:
                return false;
        }
    }

    /// <summary>Where a key takes the focus among the controls, by the actions ui_next and ui_previous.</summary>
    private int StepOf(in KeyData key)
    {
        var actions = _application.Input.Actions;
        if (actions.Find("ui_previous")?.HasKey(key) == true) return Way.Previous;
        if (actions.Find("ui_next")?.HasKey(key) != true) return Way.NoWay;
        return (key.Mods & Mods.Shift) != 0 ? Way.Previous : Way.Next;
    }

    private unsafe bool Edit(Key key, Mods mods)
    {
        var shift = (mods & Mods.Shift) != 0;
        var word = (mods & Mods.Control) != 0;
        if (word && key is Key.C or Key.X or Key.V)
        {
            if (key == Key.V)
            {
                var paste = Encoding.UTF8.GetBytes(_application.Context.ClipboardText);
                fixed (byte* bytes = paste)
                    Ui.TextAction(new EditAction { Kind = EditKind.Paste, Text = new Str(bytes, (nuint)paste.Length) });
            }
            else
            {
                var selected = Ui.TextAction(new EditAction { Kind = (byte)(key == Key.C ? EditKind.Copy : EditKind.Cut) });
                if (selected.Len > 0) _application.Context.ClipboardText = selected.ToString();
            }
            return true;
        }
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
        _activeControls?.Draw(Ui, _extent, _scale, _seconds, _assets, ActiveThemes);
        _frameOpen = false;
        var commands = Ui.End();
        _assets?.Upload();
        _renderer.Draw(commands, target, _time, _activeControls is null ? [] : _activeControls.Shaded);
        if (_application.Window is { } window)
        {
            var cursor = Ui.Cursor();
            if (_cursor != cursor)
            {
                _application.SetMouseCursor(cursor == Cursor.None ? Fluxion.Platform.CursorShape.Arrow : (Fluxion.Platform.CursorShape)(cursor - 1));
                _cursor = cursor;
            }
            var editing = Ui.FocusedEdit(out _);
            if (window.TextInput != editing) window.TextInput = editing;
            if (editing && Ui.Caret(out var caret) && _application.Graphics is { } graphics)
            {
                var corner = graphics.Area.ToWindow(new Vector2(caret.X, caret.Y));
                var size = Vector2.Max(new Vector2(caret.Width, caret.Height) / graphics.Area.Ratio, Vector2.One);
                window.SetTextInputArea((int)corner.X, (int)corner.Y, (uint)size.X, (uint)size.Y);
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static unsafe Fluxion.RendererCore.UI.Size Measure(void* context, byte* text, nuint length, TextStyle* style)
    {
        var assets = (InterfaceAssets)GCHandle.FromIntPtr((nint)context).Target!;
        var face = assets.Face(style->Font);
        var scale = face.ScaleFor(style->FontSize);
        var width = assets.Measure(style->Font, style->FontSize, new ReadOnlySpan<byte>(text, (int)length));
        // Spaced letters take their spacing once after every character, as the renderer draws them.
        if (style->LetterSpacing != 0) width += style->LetterSpacing * Encoding.UTF8.GetCharCount(text, (int)length);
        return new Fluxion.RendererCore.UI.Size { Width = width, Height = face.LineHeight(scale) };
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static unsafe float LineHeight(void* context, TextStyle* style)
    {
        var assets = (InterfaceAssets)GCHandle.FromIntPtr((nint)context).Target!;
        var face = assets.Face(style->Font);
        return face.LineHeight(face.ScaleFor(style->FontSize));
    }

    protected override void Stop()
    {
        _application.RemoveEventListener(_listener);
        _activeControls?.ReleaseTouchActions();
        if (_renderer is not null)
        {
            _application.Graphics?.RemoveLayer(_worldLayer);
            _application.Graphics?.RemoveLayer(_layer);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (!disposing) return;
        _worldInterfaces?.Dispose();
        _renderer?.Dispose();
        Ui.Dispose();
        _assets?.Dispose();
    }

    private sealed class Layer(UserInterface ui) : RenderLayer
    {
        public override int Order => RenderOrder.Interface;
        public override bool ReadsTarget => ui is { _frameOpen: true, _renderer: not null, _assets: { } assets } && ui._activeControls?.ReadsScreen(assets.Resources) == true;
        public override void Render(GraphicsDevice graphics, in RenderTarget target) => ui.Render(target);
    }

    private sealed class WorldLayer(UserInterface ui) : RenderLayer
    {
        public override int Order => RenderOrder.World - 1;
        public override bool WritesTarget => false;
        public override void Render(GraphicsDevice graphics, in RenderTarget target) =>
            ui._worldInterfaces?.Render(ui._seconds, ui._time, ui.Ui);
    }
}
