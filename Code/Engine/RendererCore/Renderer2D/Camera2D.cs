// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Renderer2D;

/// <summary>What the 2D world is seen through: the active one with the highest <see cref="Priority"/>, looking at its
/// transform. <see cref="Fitting"/> always shows a field whole, whatever shape the window is.</summary>
[Component(Name = "Camera2D", SnakeCaseFields = true)]
[GraphNode("Camera in 2D", "Camera", Icon = "camera", Words = "zoom view")]
public struct Camera2D
{
    /// <summary>A limit no world reaches.</summary>
    public const float NoLimit = 10_000_000;

    /// <summary>Screen pixels to a world unit, times the fit's.</summary>
    public float Zoom = 1;
    /// <summary>Always shown whole; nought is no fit.</summary>
    public float FitWidth, FitHeight;
    /// <summary>Clockwise on screen; the world turns the other way.</summary>
    [Handle(HandleShape.Angle), Unit("°")] public float Rotation;
    public short Priority;
    [SavedAs("active")] public bool Current = true;
    /// <summary>The render layers it sees: a picture, a label or a tile map is drawn where one of its own is among them.</summary>
    [LayersOf(Core.Project.LayerKind.Render2D)] public uint CullMask = uint.MaxValue;
    /// <summary>Where it looks, moved from where it is: a shake.</summary>
    [Handle(HandleShape.Offset)] public Vector2 Offset;
    /// <summary>The world's edges it never shows past.</summary>
    public float LimitLeft = -NoLimit, LimitTop = -NoLimit, LimitRight = NoLimit, LimitBottom = NoLimit;

    public Camera2D() { }

    public static Camera2D AtZoom(float zoom) => new() { Zoom = zoom };

    public static Camera2D Fitting(float width, float height) => new() { FitWidth = width, FitHeight = height };

    /// <summary>Where it looks from <paramref name="placed"/>, its offset turned with it.</summary>
    public readonly Vector2 Target(in Transform2D placed)
    {
        var (sine, cosine) = MathF.SinCos(Rotation + placed.Rotation);
        return new(placed.X + Offset.X * cosine - Offset.Y * sine, placed.Y + Offset.X * sine + Offset.Y * cosine);
    }

    /// <summary><paramref name="at"/> kept inside the limits with a view <paramref name="halfWidth"/> and
    /// <paramref name="halfHeight"/> from its middle to its edges.</summary>
    public readonly Vector2 Limited(Vector2 at, float halfWidth, float halfHeight) =>
        new(Within(at.X, LimitLeft, LimitRight, halfWidth), Within(at.Y, LimitTop, LimitBottom, halfHeight));

    private static float Within(float at, float low, float high, float half) =>
        high - low <= 2 * half ? (low + high) / 2 : Math.Clamp(at, low + half, high - half);

    /// <summary>Screen pixels to a world unit on a view <paramref name="width"/> by <paramref name="height"/>.</summary>
    public readonly float PixelsPerUnit(float width, float height) =>
        FitWidth <= 0 || FitHeight <= 0 ? Zoom : Zoom * MathF.Min(width / FitWidth, height / FitHeight);
}

/// <summary>A part of the world drawn into a picture: its middle, how many pixels a unit is, its turn and the
/// picture's size. The box that culls and the matrix that draws are two readings of it.</summary>
public readonly record struct View2D(float X, float Y, float ZoomX, float ZoomY, float Rotation, float Width, float Height, uint CullMask)
{
    /// <summary>The world in pixels, from the top left: what is drawn with no camera. Each is <paramref name="canvasScale"/>
    /// of the picture's.</summary>
    public static View2D Screen(float width, float height, float canvasScale = 1) =>
        new(width / (2 * canvasScale), height / (2 * canvasScale), canvasScale, canvasScale, 0, width, height, uint.MaxValue);

    /// <summary>What <paramref name="camera"/>, placed at <paramref name="placed"/>, sees on a picture
    /// <paramref name="width"/> by <paramref name="height"/>, where a pixel the camera reckons in is
    /// <paramref name="canvasScale"/> of the picture's.</summary>
    public static View2D Through(in Camera2D camera, in Transform2D placed, float width, float height, float canvasScale = 1)
    {
        var scale = camera.PixelsPerUnit(width / canvasScale, height / canvasScale) * canvasScale;
        var zoomX = Positive(scale * placed.ScaleX);
        var zoomY = Positive(scale * placed.ScaleY);
        var middle = camera.Limited(camera.Target(placed), width / (2 * zoomX), height / (2 * zoomY));
        return new(middle.X, middle.Y, zoomX, zoomY, camera.Rotation + placed.Rotation, width, height, camera.CullMask);
    }

    public Vector2 ToScreen(Vector2 point)
    {
        var dx = point.X - X;
        var dy = point.Y - Y;
        var (sine, cosine) = MathF.SinCos(Rotation);
        return new(Width / 2 + (dx * cosine + dy * sine) * ZoomX, Height / 2 + (dy * cosine - dx * sine) * ZoomY);
    }

    public Vector2 ToWorld(Vector2 point)
    {
        var across = (point.X - Width / 2) / ZoomX;
        var down = (point.Y - Height / 2) / ZoomY;
        var (sine, cosine) = MathF.SinCos(Rotation);
        return new(X + across * cosine - down * sine, Y + across * sine + down * cosine);
    }

    /// <summary>The world's box the view sees: wider when it is turned.</summary>
    public (float Left, float Top, float Right, float Bottom) Bounds
    {
        get
        {
            var halfWidth = Width / (2 * ZoomX);
            var halfHeight = Height / (2 * ZoomY);
            if (Rotation != 0)
            {
                var (sine, cosine) = MathF.SinCos(Rotation);
                (sine, cosine) = (MathF.Abs(sine), MathF.Abs(cosine));
                (halfWidth, halfHeight) = (halfWidth * cosine + halfHeight * sine, halfWidth * sine + halfHeight * cosine);
            }
            return (X - halfWidth, Y - halfHeight, X + halfWidth, Y + halfHeight);
        }
    }

    /// <summary>From the world to clip space: y down in the world, up in clip space.</summary>
    public Matrix4x4 Matrix
    {
        get
        {
            var halfWidth = Width / (2 * ZoomX);
            var halfHeight = Height / (2 * ZoomY);
            return Matrix4x4.CreateTranslation(-X, -Y, 0) * Matrix4x4.CreateRotationZ(-Rotation)
                * Matrix4x4.CreateOrthographicOffCenter(-halfWidth, halfWidth, halfHeight, -halfHeight, -1, 1);
        }
    }

    private static float Positive(float zoom) => zoom > 0 && float.IsFinite(zoom) ? zoom : 1;
}
