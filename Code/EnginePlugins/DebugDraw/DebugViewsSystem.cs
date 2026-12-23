// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.DebugDraw;
using Fluxion.Ecs;
using Fluxion.Renderer2D;

namespace Fluxion.Plugins.DebugDraw;

/// <summary>Draws the views of <see cref="DebugDrawing.Views"/> that this plugin knows: transforms, 2D and 3D, sprites,
/// cameras and the frame's numbers. The physics draws its own.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineLast, Pause = PauseBehavior.Always)]
public sealed class DrawDebugViews : GameSystem
{
    /// <summary>How long the axes are, in world units; in metres in a 3D world.</summary>
    private const float Reach = 16, Reach3D = 0.5f;
    private const float StatsScale = 2;
    private const float StatsLeft = 12, StatsTop = 12, StatsLine = 22;

    private DebugDrawing _debug = null!;
    private Transforms2D _transforms = null!;
    private Transforms3D _transforms3D = null!;
    private Scene2D _scene = null!;

    protected override void OnAdded()
    {
        _debug = World.ModuleOrAdd<DebugDrawing>();
        _transforms = World.ModuleOrAdd<Transforms2D>();
        _transforms3D = World.ModuleOrAdd<Transforms3D>();
        _scene = World.ModuleOrAdd<Scene2D>();
    }

    protected override void Update()
    {
        if (!_debug.Visible) return;
        ref readonly var views = ref _debug.Views;
        if (!views.Any) return;
        if (views.Transforms)
        {
            DrawTransforms();
            DrawTransforms3D();
        }
        if (views.Sprites) DrawSprites();
        if (views.Cameras) DrawCameras();
        if (views.Stats) DrawStats();
    }

    private void DrawTransforms()
    {
        var pen = _debug.World2D;
        var alpha = Time.Alpha;
        var tree = World.Tree;
        foreach (var chunk in World.Entities.Query<Transform2D>())
        {
            var places = chunk.Column<Transform2D>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < places.Length; row++)
            {
                if (!_transforms.TryResolve(entities[row], places[row], alpha, out var placed)) continue;
                var at = new Vector2(placed.X, placed.Y);
                pen.Axes2D(at, placed.Rotation, Reach);
                var above = tree.ParentOf(entities[row]);
                if (above.IsNone) continue;
                ref var parentLocal = ref World.Entities.Find<Transform2D>(above);
                if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref parentLocal)) continue;
                if (_transforms.TryResolve(above, parentLocal, alpha, out var parent)) pen.Line2D(at, new Vector2(parent.X, parent.Y), Color.Gray);
            }
        }
    }

    /// <summary>Each 3D transform's axes, x red, y green and z blue, and a line to what it hangs from.</summary>
    private void DrawTransforms3D()
    {
        var pen = _debug.World3D;
        var alpha = Time.Alpha;
        var tree = World.Tree;
        foreach (var chunk in World.Entities.Query<Transform3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < places.Length; row++)
            {
                if (!_transforms3D.TryResolve(entities[row], places[row], alpha, out var placed)) continue;
                pen.Axes(placed.Matrix, Reach3D);
                var above = tree.ParentOf(entities[row]);
                if (above.IsNone) continue;
                ref var parentLocal = ref World.Entities.Find<Transform3D>(above);
                if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref parentLocal)) continue;
                if (_transforms3D.TryResolve(above, parentLocal, alpha, out var parent)) pen.Line(placed.Position, parent.Position, Color.Gray);
            }
        }
    }

    private void DrawSprites()
    {
        var pen = _debug.World2D;
        var alpha = Time.Alpha;
        var textures = _scene.Library?.Textures;
        Span<Vector2> corners = stackalloc Vector2[4];
        foreach (var chunk in World.Entities.Query<Transform2D, Sprite2D>())
        {
            var places = chunk.Column<Transform2D>(0);
            var sprites = chunk.Column<Sprite2D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < sprites.Length; row++)
            {
                ref readonly var sprite = ref sprites[row];
                if (!sprite.Visible || !_transforms.TryResolve(entities[row], places[row], alpha, out var placed)) continue;
                var (width, height) = textures?.SizeOf(sprite.Texture) ?? (1u, 1u);
                var size = sprite.SizeOn(width, height);
                float left = -sprite.PivotX * size.X, top = -sprite.PivotY * size.Y;
                corners[0] = placed.Apply(left, top);
                corners[1] = placed.Apply(left + size.X, top);
                corners[2] = placed.Apply(left + size.X, top + size.Y);
                corners[3] = placed.Apply(left, top + size.Y);
                pen.Polygon2D(corners, Color.Magenta);
            }
        }
    }

    private void DrawCameras()
    {
        var pen = _debug.World2D;
        var view = _scene.View;
        Span<Vector2> corners = stackalloc Vector2[4];
        corners[0] = view.ToWorld(new Vector2(0, 0));
        corners[1] = view.ToWorld(new Vector2(view.Width, 0));
        corners[2] = view.ToWorld(new Vector2(view.Width, view.Height));
        corners[3] = view.ToWorld(new Vector2(0, view.Height));
        pen.Polygon2D(corners, Color.White);
        var alpha = Time.Alpha;
        foreach (var chunk in World.Entities.Query<Transform2D, Camera2D>())
        {
            var places = chunk.Column<Transform2D>(0);
            var cameras = chunk.Column<Camera2D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < cameras.Length; row++)
            {
                ref readonly var camera = ref cameras[row];
                if (!camera.Current || camera.FitWidth <= 0 || camera.FitHeight <= 0) continue;
                if (!_transforms.TryResolve(entities[row], places[row], alpha, out var placed)) continue;
                var turned = new Transform2D { X = placed.X, Y = placed.Y, Rotation = camera.Rotation + placed.Rotation };
                float halfWidth = camera.FitWidth / 2, halfHeight = camera.FitHeight / 2;
                corners[0] = turned.Apply(-halfWidth, -halfHeight);
                corners[1] = turned.Apply(halfWidth, -halfHeight);
                corners[2] = turned.Apply(halfWidth, halfHeight);
                corners[3] = turned.Apply(-halfWidth, halfHeight);
                pen.Polygon2D(corners, Color.Cyan);
            }
        }
    }

    private void DrawStats()
    {
        var pen = _debug.Screen.With(textScale: StatsScale);
        var top = StatsTop;
        pen.Print2D(new Vector2(StatsLeft, top), Color.White, $"{Time.FramesPerSecond:F0} fps  {Time.UnscaledDelta * 1000:F2} ms");
        top += StatsLine;
        TextBuilder line = $"{World.Entities.Count} entities";
        foreach (var writer in _debug.StatsWriters) writer(ref line);
        pen.Text2D(new Vector2(StatsLeft, top), line.Text, Color.White);
        if (_scene.Library?.Renderer is { } sprites)
        {
            top += StatsLine;
            var drawn = sprites.Stats;
            pen.Print2D(new Vector2(StatsLeft, top), Color.White, $"{drawn.Drawn} sprites in {drawn.DrawCalls} draws");
        }
    }
}
