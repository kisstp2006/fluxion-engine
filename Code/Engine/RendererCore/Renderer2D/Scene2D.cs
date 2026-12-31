// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer2D;

/// <summary>A world's 2D side: the textures, fonts and animations it draws from, the colour its picture is cleared to,
/// how big the picture is, and the camera it is seen through.</summary>
public sealed class Scene2D : WorldModule
{
    /// <summary>The service the world's 2D things are drawn from; null in a world no <see cref="Graphics2D"/> made.</summary>
    public Graphics2D? Library { get; internal set; }

    /// <summary>What the picture is cleared to by code, over the scene's <see cref="Background2D"/>: null leaves it to that.</summary>
    public Color? ClearColor { get; set; }

    /// <summary>What is seen where nothing is drawn: <see cref="ClearColor"/> while code sets one, or else what the world's
    /// <see cref="Background2D"/> says; null for neither.</summary>
    public Color? Background
    {
        get
        {
            if (ClearColor is { } set) return set;
            Background2D? shown = null;
            foreach (var chunk in World.Entities.Query<Background2D>())
                foreach (ref readonly var background in chunk.Column<Background2D>(0))
                    if (shown is not { } other || background.Priority > other.Priority) shown = background;
            return shown?.Color;
        }
    }

    /// <summary>The picture the world is drawn into, in pixels.</summary>
    public uint Width { get; internal set; } = 1;
    public uint Height { get; internal set; } = 1;
    /// <summary>What the world is drawn larger by to fill its picture, as the display's stretch says
    /// (<see cref="GameArea.Scale"/>): a camera's zoom is on top of it.</summary>
    public float CanvasScale { get; internal set; } = 1;

    public Textures2D Textures => (Library ?? throw new InvalidOperationException("the world has no 2D renderer: turn on the Renderer2D plugin")).Textures;
    public Fonts2D Fonts => (Library ?? throw new InvalidOperationException("the world has no 2D renderer: turn on the Renderer2D plugin")).Fonts;
    public SpriteFramesLibrary SpriteFrames => (Library ?? throw new InvalidOperationException("the world has no 2D renderer: turn on the Renderer2D plugin")).SpriteFrames;

    private Transforms2D _transforms = null!;

    protected override void Initialize()
    {
        _transforms = World.ModuleOrAdd<Transforms2D>();
        var seen = World.ModuleOrAdd<Viewpoint2D>();
        seen.Source = (out Vector2 middle) =>
        {
            var found = TryFindCamera(out _, out var lens, out var placed);
            middle = found ? lens.Target(placed) : default;
            return found;
        };
        seen.Shown = () =>
        {
            var view = View;
            return new(new(view.X, view.Y), view.ZoomY, view.Rotation);
        };
        seen.Width = () => Width / View.ZoomX;
    }

    /// <summary>The camera that a cut asked for (<see cref="CameraCuts"/>), or else the active one with the highest priority, placed where it is in the world; false for none, and the
    /// world is then drawn in pixels from the top left.</summary>
    public bool TryFindCamera(out Entity camera, out Camera2D lens, out Transform2D placed) =>
        TryFindCamera(default, out camera, out lens, out placed);

    /// <summary>The camera belonging to a particular 2D world, or to the main world for none.</summary>
    public bool TryFindCamera(Entity worldRoot, out Entity camera, out Camera2D lens, out Transform2D placed)
    {
        if (World.TryGetModule<CameraCuts>(out var cuts) && TryCamera(cuts.Camera, out camera, out lens, out placed) && World2DOwnership.Of(camera) == worldRoot) return true;
        (camera, lens, placed) = (default, default, default);
        var found = false;
        foreach (var chunk in World.Entities.Query<Transform2D, Camera2D>())
        {
            var places = chunk.Column<Transform2D>(0);
            var cameras = chunk.Column<Camera2D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < cameras.Length; row++)
            {
                ref readonly var candidate = ref cameras[row];
                if (!candidate.Current || (found && candidate.Priority <= lens.Priority)) continue;
                if (World2DOwnership.Of(World.EntityOf(entities[row])) != worldRoot) continue;
                if (!_transforms.TryResolve(entities[row], places[row], 1, out var at)) continue;
                (camera, lens, placed, found) = (World.EntityOf(entities[row]), candidate, at, true);
            }
        }
        return found;
    }

    /// <summary>The camera of <paramref name="entity"/>, where it is in the world; false where that has none, or is not here.</summary>
    private bool TryCamera(EntityId entity, out Entity camera, out Camera2D lens, out Transform2D placed)
    {
        (camera, lens, placed) = (World.EntityOf(entity), default, default);
        if (!World.Entities.IsAlive(entity)) return false;
        ref var found = ref World.Entities.Find<Camera2D>(entity);
        ref var local = ref World.Entities.Find<Transform2D>(entity);
        if (Unsafe.IsNullRef(ref found) || Unsafe.IsNullRef(ref local) || !_transforms.TryResolve(entity, local, 1, out placed)) return false;
        lens = found;
        return true;
    }

    /// <summary>What the world's camera sees on a picture <paramref name="width"/> by <paramref name="height"/>.</summary>
    public View2D ViewOn(float width, float height) => ViewOn(default, width, height);

    /// <summary>The same for the 2D world under <paramref name="worldRoot"/>, whose picture is its own: only the main world is
    /// drawn at the <see cref="CanvasScale"/>.</summary>
    public View2D ViewOn(Entity worldRoot, float width, float height) => ViewOn(worldRoot, width, height, out _);

    /// <param name="camera">Whose view it is; none in a world without a camera.</param>
    internal View2D ViewOn(Entity worldRoot, float width, float height, out Entity camera)
    {
        var scale = worldRoot.IsNone ? CanvasScale : 1;
        return TryFindCamera(worldRoot, out camera, out var lens, out var placed) ? View2D.Through(lens, placed, width, height, scale) : View2D.Screen(width, height, scale);
    }

    /// <summary>What the main picture shows: what <see cref="ViewOn(float, float)"/> says, or where a tool looks instead (<see cref="Viewpoint2D.Tool"/>).</summary>
    public View2D ShownOn(float width, float height) => ShownOn(default, width, height, out _);

    /// <param name="camera">Whose passes are over it: the world's own, wherever the tool looks.</param>
    internal View2D ShownOn(Entity worldRoot, float width, float height, out Entity camera)
    {
        var view = ViewOn(worldRoot, width, height, out camera);
        if (!worldRoot.IsNone || !World.TryGetModule<Viewpoint2D>(out var seen) || seen.Tool is not { } tool) return view;
        return view with { X = tool.Middle.X, Y = tool.Middle.Y, ZoomX = tool.Zoom, ZoomY = tool.Zoom, Rotation = tool.Rotation };
    }

    /// <summary>What the world's camera sees on its picture.</summary>
    public View2D View => ViewOn(Width, Height);

    /// <summary>Where the pointer is in the world.</summary>
    public Vector2 PointerInWorld => View.ToWorld(World.Input.Mouse.Position);
}
