// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.Scripting;
using Fluxion.Core.Time;

namespace Fluxion.Core.Project;

/// <summary>What the game is called, what it opens with, and how it starts and ends. Read while it runs with
/// <c>application.Settings&lt;ApplicationSettings&gt;()</c>: a menu shows its <see cref="Version"/>.</summary>
[ProjectSettings("application", Label = "Application")]
public sealed class ApplicationSettings
{
    /// <summary>The window's title and the player's folder, where the program names no other.</summary>
    public string Name = "";
    /// <summary>A line or two about the game.</summary>
    [Multiline] public string Description = "";
    /// <summary>The game's own version, <c>1.2.0</c>.</summary>
    public string Version = "";
    /// <summary>The window's picture, a <c>res://</c> or <c>uid://</c> path: any size and shape, fitted into a square.</summary>
    public string Icon = "";
    /// <summary>The scene the game starts in, a <c>res://</c> or <c>uid://</c> path.</summary>
    public string MainScene = "";
    /// <summary>Words to find the project by in a list of them.</summary>
    public string[] Tags = [];
    /// <summary>The most frames a second until the player chooses; nought for no limit.</summary>
    [Usual(0, 360)] public int MaxFps;
    /// <summary>The player's folder, <c>user://</c>, in the system's folder for programs' data: <c>Studio/Game</c> keeps a
    /// studio's games together. Empty for the game's name.</summary>
    public string UserFolder = "";
    /// <summary>Whether the window's close button ends the game. Where not, <see cref="Application.GameApplication.CloseRequested"/> is
    /// all that comes of it, and the game asks the player first.</summary>
    public bool QuitOnClose = true;
    /// <summary>What the window shows until the first frame: a colour, and a picture in the middle of it.</summary>
    public Color SplashColor = Color.Black;
    public string SplashImage = "";
    /// <summary>Whether a minimised game goes on at its pace, as one others play in too; without it, it runs ten times a second.</summary>
    public bool RunsMinimized;
    /// <summary>How many runs' logs are kept in the player's folder, the newest.</summary>
    [Usual(1, 100)] public int LogsKept = 5;
}

public enum WindowMode : byte
{
    Windowed,
    Minimized,
    Maximized,
    /// <summary>The whole screen, at the resolution it has.</summary>
    Fullscreen,
    /// <summary>The whole screen for the game alone, switched to the window's size.</summary>
    ExclusiveFullscreen,
}

public enum WindowPlacement : byte
{
    CenterOfPrimaryScreen,
    /// <summary>In the middle of <see cref="DisplaySettings.Screen"/>.</summary>
    CenterOfScreen,
    /// <summary>At <see cref="DisplaySettings.Position"/>.</summary>
    Absolute,
}

/// <summary>How frames are shown against the screen's refresh.</summary>
public enum VsyncMode : byte
{
    /// <summary>One a refresh, never torn.</summary>
    Enabled,
    /// <summary>As fast as they are drawn; they may tear.</summary>
    Disabled,
    /// <summary>One a refresh, but one that comes late is shown at once.</summary>
    Adaptive,
    /// <summary>As fast as they are drawn, the newest shown at each refresh, never torn.</summary>
    Mailbox,
}

/// <summary>The game's window, and how the game is fitted into it.</summary>
[ProjectSettings("display", Label = "Display")]
public sealed class DisplaySettings
{
    /// <summary>The size the game is made at, in pixels: what <see cref="StretchMode"/> scales from, and the window's size
    /// unless <see cref="WindowWidth"/> and <see cref="WindowHeight"/> say another.</summary>
    [Usual(1, 7680), Unit("px")] public uint Width = 1280, Height = 720;
    /// <summary>The window's size where it is not the game's, as for pixel art made small; nought for the game's.</summary>
    [Usual(0, 7680), Unit("px")] public uint WindowWidth, WindowHeight;
    public WindowMode Mode;
    public WindowPlacement InitialPosition;
    /// <summary>The screen it opens on, counted from nought.</summary>
    [UsedWhen(nameof(InitialPosition), nameof(WindowPlacement.CenterOfScreen))] public int Screen;
    /// <summary>The top left of the window's content on the desktop.</summary>
    [Unit("px"), UsedWhen(nameof(InitialPosition), nameof(WindowPlacement.Absolute))] public Vector2 Position;
    public bool Resizable = true;
    /// <summary>With no frame and no title bar.</summary>
    public bool Borderless;
    public bool AlwaysOnTop;
    /// <summary>The least the player may drag the window to; nought for no least.</summary>
    [Usual(0, 7680), Unit("px")] public uint MinWidth, MinHeight;
    /// <summary>Until the player chooses whether frames wait for the screen.</summary>
    public VsyncMode VsyncMode;
    /// <summary>How the game, made at <see cref="Width"/> by <see cref="Height"/>, is shown in a window of another
    /// size: see <see cref="DisplayStretch"/>.</summary>
    public StretchMode StretchMode;
    /// <summary>What becomes of a window of another shape than the game's.</summary>
    public StretchAspect StretchAspect;
    /// <summary>How much larger the game is drawn, on top of how it is fitted.</summary>
    [Usual(0.5, 4)] public float StretchScale = 1;
    /// <summary>Whether it is made larger by any number or only by whole ones.</summary>
    public StretchScaling StretchScaleMode;
    /// <summary>What the bars are beside a game that does not fill its window.</summary>
    public Color BarColor = Color.Black;
    /// <summary>A picture for the pointer, 256 pixels a side at most, and the pixel of it that points.</summary>
    public string MouseCursor = "";
    [Unit("px")] public Vector2 MouseCursorHotspot;
    /// <summary>Whether the screen stays lit while the game runs: one played with a controller hears no key or mouse for long.</summary>
    public bool KeepScreenOn = true;

    /// <summary>The size the window opens at.</summary>
    internal (uint Width, uint Height) WindowSize => (WindowWidth > 0 ? WindowWidth : Width, WindowHeight > 0 ? WindowHeight : Height);

    internal DisplayStretch Stretch => new()
    {
        Mode = StretchMode, Aspect = StretchAspect, Scale = StretchScale, Scaling = StretchScaleMode, Width = Width, Height = Height,
    };
}

/// <summary>What the game is drawn with.</summary>
[ProjectSettings("rendering", Label = "Rendering")]
public sealed class RenderingSettings
{
    /// <summary>The GPU interface, where the program asks for none. Auto is the one the plugins that are on draw best with: Direct3D 12 with the 3D
    /// renderer, and Direct3D 11 without.</summary>
    public Fluxion.Rhi.Backend Backend = Fluxion.Rhi.Backend.Auto;
    /// <summary>Which graphics card, on a computer with two: the fast one, or the one that spares the battery. OpenGL takes the
    /// system's.</summary>
    public Fluxion.Rhi.Adapter Adapter = Fluxion.Rhi.Adapter.HighPerformance;
    /// <summary>What a frame starts from.</summary>
    public Color ClearColor = Color.Black;
    /// <summary>The longest side a surface in 3D keeps a picture at, halved until it fits, where its <c>.import</c> does not say:
    /// nought keeps every picture as large as its file.</summary>
    [Usual(0, 16384), Unit("px")] public int TextureMaxSize;
    /// <summary>Whether surfaces in 3D keep their pictures compressed, in a quarter of the memory, where a picture's
    /// <c>.import</c> does not say.</summary>
    public bool TextureCompression = true;
    /// <summary>Whether surfaces' pictures stay in the computer's memory once the graphics card has them. Without it they are read from the
    /// disk again where they are wanted once more: by a second view of the world on another renderer, or as finer levels are streamed in.</summary>
    public bool KeepPicturesInMemory;
    /// <summary>Whether the parts models' meshes are cut into for drawing stay in the computer's memory once the graphics card has them.
    /// Without it they are read from the disk again where they are wanted once more, as finer levels are streamed in.</summary>
    public bool KeepMeshletsInMemory;
}

/// <summary>The fonts of all words of the game that name none of their own: labels in the 2D and the 3D world, and the interface's
/// controls where <c>ui.font</c> does not say another.</summary>
[ProjectSettings("text", Label = "Text")]
public sealed class TextSettings
{
    /// <summary>The default font. None is the system's own, or in the 2D world the first one the game loads.</summary>
    [AssetFilter(".ttf", ".otf")] public AssetId Font;
    /// <summary>The fonts for letters the text's own font lacks, as of another language: the first that has a letter gives it.
    /// None shows a box for it.</summary>
    [AssetFilter(".ttf", ".otf")] public AssetId[] FallbackFonts = [];
}

/// <summary>How much of a frame loading may take, while the game goes on or shows its loading screen: more loads sooner, less keeps frames even.</summary>
[ProjectSettings("loading", Label = "Loading")]
public sealed class LoadingSettings
{
    /// <summary>For how long a frame may take in pictures, sounds and other files read in the background.</summary>
    [Usual(0.5, 16), Unit("ms")] public float ResourceMilliseconds = 2;
    /// <summary>For how long a frame may take in a scene that opens in the background, and make its entities.</summary>
    [Usual(0.5, 32), Unit("ms")] public float SceneMilliseconds = 8;
    /// <summary>For how long a frame may make the entities of a world's layers as they come near.</summary>
    [Usual(0.5, 16), Unit("ms")] public float LayerMilliseconds = 2;
    /// <summary>How many layers are read at a time: more fill a fast disk, and only wait for a slow one.</summary>
    [Usual(1, 32)] public int LayersReadAtOnce = 4;

    internal TimeSpan ResourceTime => TimeSpan.FromMilliseconds(ResourceMilliseconds);
    internal TimeSpan SceneTime => TimeSpan.FromMilliseconds(SceneMilliseconds);
    internal TimeSpan LayerTime => TimeSpan.FromMilliseconds(LayerMilliseconds);
}

/// <summary>The fixed steps physics and the fixed systems run at.</summary>
[ProjectSettings("time", Label = "Time")]
public sealed class TimeSettings
{
    /// <summary>How often physics and the fixed systems run.</summary>
    [Usual(30, 240), Unit("Hz")] public float FixedStepsPerSecond = 1 / FrameTime.DefaultFixedDelta;
    /// <summary>The most steps one frame runs, before a slow machine runs slow instead.</summary>
    [Usual(1, 32)] public int MaxFixedSteps = FrameTime.DefaultMaxFixedSteps;
    /// <summary>The longest a frame may claim to have been: a stall slows the game for a moment instead of moving everything through
    /// the walls.</summary>
    [Usual(0.05, 1), Unit("s")] public float LongestFrame = FrameTime.DefaultMaxDelta;

    internal void ApplyTo(FrameTime time)
    {
        if (FixedStepsPerSecond > 0) time.FixedDelta = 1 / FixedStepsPerSecond;
        time.MaxFixedSteps = Math.Max(MaxFixedSteps, 1);
        if (LongestFrame > 0) time.MaxDelta = LongestFrame;
    }
}

/// <summary>The actions the game's player has, which <see cref="GameState.InputActions"/> goes over, and how far a controller's sticks and
/// triggers go before they count.
/// <code>
/// "input": { "actions": [{ "name": "jump", "bindings": [{ "type": "key", "key": "space" }] }] }
/// </code></summary>
[ProjectSettings("input", Label = "Input")]
public sealed class InputSettings
{
    public InputActionDefinition[] Actions = [];
    /// <summary>How far a stick leans before it counts, of its whole way: a worn stick rests off its middle. An action has a dead zone
    /// of its own.</summary>
    [Range(0, 0.99)] public float StickDeadzone = 0.2f;
    /// <summary>How far a trigger goes before it counts, of its whole way.</summary>
    [Range(0, 0.99)] public float TriggerDeadzone = 0.1f;
    /// <summary>How far a stick or a trigger goes before the player counts as using the controller and is told its buttons: a resting
    /// stick's drift does not.</summary>
    [Range(0, 1)] public float DeviceThreshold = 0.5f;

    internal void ApplyTo(InputManager input)
    {
        input.Gamepads.StickDeadzone = StickDeadzone;
        input.Gamepads.TriggerDeadzone = TriggerDeadzone;
        input.Gamepads.DeviceThreshold = DeviceThreshold;
    }
}

/// <summary>What fingers and the mouse do for each other, and what makes a gesture. A dp is a 160th of an inch, the same under a finger on
/// any screen.</summary>
[ProjectSettings("touch", Label = "Touch")]
public sealed class TouchSettings
{
    /// <summary>Whether a finger moves and presses the mouse as well.</summary>
    public bool MouseFromTouch = true;
    /// <summary>Whether the left mouse button is a finger as well: to try a game made for a touch screen.</summary>
    public bool TouchFromMouse;
    /// <summary>Whether a wheel turned with Ctrl is a pinch as well.</summary>
    public bool PinchFromCtrlWheel = true;
    /// <summary>How far a finger may stray and still tap or press long.</summary>
    [Usual(4, 40), Unit("dp")] public float TapSlop = 10;
    /// <summary>How long a finger held still is a long press after.</summary>
    [Usual(0.2, 2), Unit("s")] public float LongPressDelay = 0.5f;
    /// <summary>How soon a second tap counts with the first.</summary>
    [Usual(0.1, 1), Unit("s")] public float DoubleTapDelay = 0.3f;
    /// <summary>How near a second tap counts with the first.</summary>
    [Usual(20, 300), Unit("dp")] public float DoubleTapSlop = 100;
    /// <summary>How far a finger goes at least for a swipe.</summary>
    [Usual(10, 200), Unit("dp")] public float SwipeDistance = 30;
    /// <summary>How fast a finger goes at least as it lifts for a swipe.</summary>
    [Usual(50, 2000), Unit("dp/s")] public float SwipeSpeed = 300;
    /// <summary>How much one notch of a wheel turned with Ctrl pinches: 1.1 is a tenth larger.</summary>
    [Usual(1.01, 2), Unit("x"), UsedWhen(nameof(PinchFromCtrlWheel), "true")] public float PinchPerNotch = 1.1f;
    /// <summary>How long the wheel rests before its next turn is a new pinch.</summary>
    [Usual(0.1, 1), Unit("s"), UsedWhen(nameof(PinchFromCtrlWheel), "true")] public float WheelPinchPause = 0.3f;

    internal void ApplyTo(InputManager input)
    {
        input.Mouse.FromTouch = MouseFromTouch;
        input.Touch.FromMouse = TouchFromMouse;
        input.Touch.PinchFromCtrlWheel = PinchFromCtrlWheel;
        input.Touch.TapSlop = TapSlop;
        input.Touch.LongPressDelay = LongPressDelay;
        input.Touch.DoubleTapDelay = DoubleTapDelay;
        input.Touch.DoubleTapSlop = DoubleTapSlop;
        input.Touch.SwipeDistance = SwipeDistance;
        input.Touch.SwipeSpeed = SwipeSpeed;
        input.Touch.PinchPerNotch = PinchPerNotch;
        input.Touch.WheelPinchPause = WheelPinchPause;
    }
}

/// <summary>A layer of a <see cref="LayerList"/>, counted from nought, that the engine has a use of its own for: an inspector shows it by this
/// name among the project's, not to be changed.</summary>
[AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
public sealed class ReservedLayerAttribute(int layer, string name) : FieldHintAttribute
{
    public int Layer { get; } = layer;
    public string Name { get; } = name;
}

/// <summary>The kinds of layers there are, each with 32 of its own: what collides with what, and which camera sees what.</summary>
public enum LayerKind : byte { Physics2D, Physics3D, Render2D, Render3D }

/// <summary>What the project calls its layers, the first name the first layer's.
/// <code>
/// var layers = Application.Settings&lt;LayerNames&gt;();
/// collider.CollisionMask = layers.Physics3D.Mask("walls", "player");
/// </code></summary>
[ProjectSettings("layer_names", Label = "Layer names")]
public sealed class LayerNames
{
    public LayerList Physics2D = LayerList.Empty;
    public LayerList Physics3D = LayerList.Empty;
    public LayerList Render2D = LayerList.Empty;
    /// <summary>The last two are the 3D renderer's own (<c>RenderLayers3D</c>).</summary>
    [ReservedLayer(OwnEyesLayer, OwnEyesName), ReservedLayer(OthersEyesLayer, OthersEyesName)] public LayerList Render3D = LayerList.Empty;

    /// <summary>The layers of one kind.</summary>
    public LayerList Of(LayerKind kind) => kind switch
    {
        LayerKind.Physics2D => Physics2D, LayerKind.Physics3D => Physics3D, LayerKind.Render2D => Render2D, _ => Render3D,
    };

    /// <summary>The render layers, counted from nought, of what only a headset's eyes see and of what they alone do not, and what they are
    /// called wherever layers are shown.</summary>
    public const int OwnEyesLayer = 30, OthersEyesLayer = 31;
    public const string OwnEyesName = "Only the wearer's eyes", OthersEyesName = "All but the wearer's eyes";
}

/// <summary>What a copy of the game for its players has and lacks.
/// <code>
/// "export": { "leave_out": ["Art/Drafts/*", "*.psd"], "graphics": ["d3d12", "d3d11"] }
/// </code></summary>
[ProjectSettings("export", Label = "Export")]
public sealed class ExportSettings
{
    /// <summary>The files that stay behind besides the code and what is hidden, by names with <c>*</c> and <c>?</c>: one with a <c>/</c>
    /// is a path from the project's folder, any other a file's name in every folder.</summary>
    public string[] LeaveOut = [];
    /// <summary>The graphics interfaces for which the copy brings what a player's first start would otherwise make: shaders compiled,
    /// pictures compressed, meshes cut. None brings nothing, and where the project does not say it is the one the game is
    /// drawn with by itself (<see cref="RenderingSettings.Backend"/>).</summary>
    public Fluxion.Rhi.Backend[]? Graphics;
}

/// <summary>The names of up to 32 layers of one kind, and the masks they make.</summary>
public sealed class LayerList(IReadOnlyList<string> names) : ISettingValue<LayerList>
{
    /// <summary>As many as a mask has bits.</summary>
    public const int MaxLayers = 32;

    public static LayerList Empty { get; } = new([]);

    public IReadOnlyList<string> Names { get; } = names.Count <= MaxLayers ? names
        : throw new ArgumentException($"there are {MaxLayers} layers, and {names.Count} are named", nameof(names));

    /// <summary>What a layer, counted from nought, is called; empty for one with no name.</summary>
    public string this[int layer] => (uint)layer < (uint)Names.Count ? Names[layer] : "";

    /// <summary>The layers of these names as a mask; throws for a name no layer has.</summary>
    public uint Mask(params ReadOnlySpan<string> layers)
    {
        var mask = 0u;
        foreach (var name in layers) mask |= TryFind(name, out var layer) ? 1u << layer : throw new KeyNotFoundException($"no layer is called \"{name}\"");
        return mask;
    }

    public bool TryFind(string name, out int layer)
    {
        for (layer = 0; layer < Names.Count; layer++)
            if (name.Length > 0 && Names[layer] == name) return true;
        layer = 0;
        return false;
    }

    static bool ISettingValue<LayerList>.TryReadSetting(JsonElement value, [NotNullWhen(true)] out LayerList? read)
    {
        read = SettingsValues.Strings(value) is { Length: <= MaxLayers } names ? new LayerList(names) : null;
        return read is not null;
    }

    static void ISettingValue<LayerList>.WriteSetting(Utf8JsonWriter writer, LayerList value)
    {
        writer.WriteStartArray();
        foreach (var name in value.Names) writer.WriteStringValue(name);
        writer.WriteEndArray();
    }
}
