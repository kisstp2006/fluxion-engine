// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.RendererCore.UI;

namespace Fluxion.Plugins.UI;

/// <summary>The controls of a world, the running state's or any other, drawn into a picture at a scale and with a theme
/// of their own, for a game's screens to be looked at inside a tool's window. Nothing in it is pointed at or pressed: the
/// world's controls are never told of it.
/// <code>
/// using var screens = new InterfaceView(userInterface, world, theme: "res://themes/game.json");
/// screens.Draw(new RenderTarget(default, picture, 1280, 720, Color4.Black), seconds);
/// var clicked = screens.ControlAt(pointer);
/// </code></summary>
public sealed class InterfaceView : IDisposable
{
    private readonly UserInterface _service;
    private readonly GameWorld _world;
    private readonly ControlTree _controls;
    private readonly SceneThemes _themes;
    private readonly Ui _layout = new();
    private double _time;

    /// <param name="service">What draws interfaces, with its fonts and pictures.</param>
    /// <param name="world">The world whose controls are drawn.</param>
    /// <param name="theme">The scene theme under those the controls name themselves: a file, nothing for none, and null for
    /// the project's.</param>
    public unsafe InterfaceView(UserInterface service, GameWorld world, string? theme = null)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(world);
        (_service, _world) = (service, world);
        _themes = service.ThemesOf(theme);
        _controls = new ControlTree(world) { Kinds = service.Kinds, ViewPicture = service.PictureOf, CanDraw = service.Renderer is { } renderer ? renderer.CanDraw : null };
        if (service.Assets is { } assets) _layout.SetMeasurer(&UserInterface.Measure, &UserInterface.LineHeight, (void*)assets.Context);
    }

    /// <summary>How many of the picture's pixels a pixel of the controls' own sizes is.</summary>
    public float Scale { get; set; } = 1;

    /// <summary>Whether something in it moves by itself, so that the next frame would look otherwise.</summary>
    public bool Moving => _layout.Animating();

    /// <summary>Lays the controls out in <paramref name="target"/> and draws them over what is there, or over its clear
    /// colour, <paramref name="seconds"/> after the last time.</summary>
    public void Draw(in RenderTarget target, float seconds)
    {
        _time += seconds;
        // Twice: what is as large as what it holds is known only once that was laid out.
        LayOut(target, 0);
        _layout.End();
        LayOut(target, seconds);
        var commands = _layout.End();
        if (_service.Renderer is not { } renderer) return;
        _service.Assets?.Upload();
        renderer.Draw(commands, target, _time, _controls.Shaded);
    }

    private void LayOut(in RenderTarget target, float seconds)
    {
        var scale = Scale > 0 ? Scale : 1;
        _layout.Tick(seconds);
        _layout.SetPointer(-1, -1, false);
        _layout.Begin(Fluxion.RendererCore.UI.Surface.Of(target.Width, target.Height, scale));
        _controls.Draw(_layout, new Vector2(target.Width, target.Height) / scale, scale, seconds, _service.Assets, _themes);
    }

    /// <summary>Where <paramref name="control"/> is in the picture last drawn, in its pixels from the top left; none for one
    /// that was not drawn.</summary>
    public ControlBounds? BoundsOf(Entity control)
    {
        if (control.IsNone || !ReferenceEquals(control.World, _world)) return null;
        return _layout.BoxOf(ControlTree.Id(control, stackalloc byte[ControlTree.IdLength]), out var box) ? new ControlBounds(box.X, box.Y, box.Width, box.Height) : null;
    }

    /// <summary>The controls at <paramref name="point"/> of the picture last drawn, the topmost first, into
    /// <paramref name="found"/>. One clipped away there by a control above it is left out.</summary>
    public void ControlsAt(Vector2 point, List<Entity> found)
    {
        found.Clear();
        var met = new List<(Entity Control, Standing Standing)>();
        var drawn = new Dictionary<Entity, int>();
        foreach (var control in _controls.Shown) drawn[control] = drawn.Count;
        foreach (var control in _controls.Shown)
            if (control.IsAlive && BoundsOf(control) is { } bounds && bounds.Contains(point) && StandingOf(control, drawn, point) is { } standing)
                met.Add((control, standing));
        met.Sort(static (one, other) => other.Standing.CompareTo(one.Standing));
        foreach (var (control, _) in met) found.Add(control);
    }

    /// <summary>The topmost control at <paramref name="point"/>, or none.</summary>
    public Entity ControlAt(Vector2 point)
    {
        var found = new List<Entity>();
        ControlsAt(point, found);
        return found.Count > 0 ? found[0] : Entity.None;
    }

    /// <summary>How high a control lies: by the highest layer it is in, an open popup's over the scene's own; then by when what
    /// holds it, a control placed by its anchors, was drawn, for those are drawn after all that is laid out in rows; then by
    /// when it was drawn itself.</summary>
    private readonly record struct Standing(int Layer, int Holder, int Drawn) : IComparable<Standing>
    {
        public int CompareTo(Standing other) => (Layer, Holder, Drawn).CompareTo((other.Layer, other.Holder, other.Drawn));
    }

    /// <summary>None for a control that is clipped away at <paramref name="point"/>.</summary>
    private Standing? StandingOf(Entity control, Dictionary<Entity, int> drawn, Vector2 point)
    {
        var (layer, holder, popup) = (0, -1, false);
        for (var above = control; !above.IsNone; above = above.Parent)
        {
            if (!above.TryGet<Control>(out var own)) continue;
            // An open popup is not clipped by what it hangs from.
            if (above != control && !popup && (own.Value.Clip || above.Has<ScrollContainer>()) && BoundsOf(above) is { } window && !window.Contains(point)) return null;
            var opens = above.Has<Popup>();
            var isRoot = above.Has<CanvasLayer>() || above.Has<Viewport>();
            if (holder < 0 && (opens || isRoot || own.Value.Placement == ControlPosition.Anchored)) holder = drawn.GetValueOrDefault(above);
            if (opens) layer = Math.Max(layer, ControlTree.LayerOfPopup(own.Value.SortOrder));
            else if (above.TryGet<CanvasLayer>(out var canvas)) layer = Math.Max(layer, canvas.Value.Layer);
            else if (above.TryGet<Viewport>(out var viewport)) layer = Math.Max(layer, viewport.Value.Layer);
            popup |= opens;
        }
        return new Standing(layer, holder, drawn[control]);
    }

    public void Dispose()
    {
        _service.Forget(_world);
        _layout.Dispose();
    }
}

/// <summary>A control's box on a picture, in pixels from its top left.</summary>
public readonly record struct ControlBounds(float X, float Y, float Width, float Height)
{
    public bool Contains(Vector2 point) => point.X >= X && point.Y >= Y && point.X < X + Width && point.Y < Y + Height;
}
