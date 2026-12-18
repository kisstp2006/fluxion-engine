// SPDX-License-Identifier: BSD-3-Clause
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>Two eyes drawn as a headset asks: an eye's off-axis projection meeting its field of view's edges, each eye
/// seeing a box from its own place and leaving its depth beside its colour, and the two eyes showing a lit box alike,
/// exposed as set or metered.</summary>
static class Xr
{
    /// <summary>Each eye's side in pixels.</summary>
    public const uint EyeSide = 160;
    /// <summary>Half of the simulated headset's 0.063 m between the eyes.</summary>
    public const float HalfEyes = 0.0315f;

    /// <summary>The eyes of the simulated runtime's default headset, written out: their lenses and places about the head.</summary>
    public static readonly FieldOfView3D LeftLens = new(-0.9f, 0.8f, 0.9f, -1.0f), RightLens = new(-0.8f, 0.9f, 0.9f, -1.0f);
    public static readonly Vector3 LeftPlace = new(-HalfEyes, 0, 0), RightPlace = new(HalfEyes, 0, 0);

    private const float Near = 0.1f, Far = 200;
    private const float MatrixTolerance = 1e-5f, DepthTolerance = 1e-4f, PixelTolerance = 0.75f;
    /// <summary>How far apart in eight-bit sRGB the eyes may show the same lit face, the dither aside.</summary>
    private const int ColourTolerance = 4;
    private const int AgreeingFrames = 16;
    private const float FrameSeconds = 1f / 30;
    private const float BoxSide = 0.1f, BoxThickness = 0.001f, GreySide = 0.3f, Grey = 0.8f, SunLux = 2000;
    private static readonly Vector3 RedPlace = new(0, 0, -0.6f), GreyPlace = new(0, 0, -1.2f);
    /// <summary>The sun's way: down and away from the eyes, so it lights the box from above and in front.</summary>
    private static readonly Quaternion SunTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 4);

    /// <summary>The pixel, from the top left, where <paramref name="point"/> lands for an eye at <paramref name="eye"/>
    /// looking down −z through <paramref name="lens"/>.</summary>
    public static Vector2 Expected(Vector3 point, Vector3 eye, FieldOfView3D lens)
    {
        var tanX = (point.X - eye.X) / (eye.Z - point.Z);
        var tanY = (point.Y - eye.Y) / (eye.Z - point.Z);
        var (tanLeft, tanRight, tanUp, tanDown) = (MathF.Tan(lens.Left), MathF.Tan(lens.Right), MathF.Tan(lens.Up), MathF.Tan(lens.Down));
        return new Vector2((tanX - tanLeft) / (tanRight - tanLeft) * EyeSide, (tanUp - tanY) / (tanUp - tanDown) * EyeSide);
    }

    /// <summary>The mean of the centres of the red pixels of an eight-bit RGBA picture <paramref name="side"/> pixels
    /// square; not a number where none is red.</summary>
    public static Vector2 RedMiddle(byte[] rgba, uint side)
    {
        var (sum, count) = (Vector2.Zero, 0);
        for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
            {
                var at = (y * (int)side + x) * 4;
                if (rgba[at] <= 200 || rgba[at + 1] >= 60 || rgba[at + 2] >= 60) continue;
                sum += new Vector2(x + 0.5f, y + 0.5f);
                count++;
            }
        return count > 0 ? sum / count : new Vector2(float.NaN);
    }

    /// <summary>OffAxisProjectionMeetsTheEdges: points on the edges of the left eye's field of view land on the edges of
    /// the picture, depth is reversed between the planes, and symmetric angles give the plain perspective.</summary>
    public static void Projection(Action<bool, string> check)
    {
        var lens = Camera3D.Perspective(1, Near, Far) with { Jitter = false };
        var view = CameraView3D.From(lens, Transform3D.At(0, 0, 0), EyeSide, EyeSide, 0, offAxis: LeftLens);
        Vector3 Ndc(Vector3 point)
        {
            var clip = Vector4.Transform(new Vector4(point, 1), view.PlainViewProjection);
            return new Vector3(clip.X, clip.Y, clip.Z) / clip.W;
        }
        bool Close(float value, float wanted, float tolerance = MatrixTolerance) => Limit.AtMost(MathF.Abs(value - wanted), tolerance);
        foreach (var distance in (float[])[0.5f, 10])
        {
            var left = Ndc(new Vector3(MathF.Tan(LeftLens.Left) * distance, 0, -distance)).X;
            var right = Ndc(new Vector3(MathF.Tan(LeftLens.Right) * distance, 0, -distance)).X;
            var up = Ndc(new Vector3(0, MathF.Tan(LeftLens.Up) * distance, -distance)).Y;
            var down = Ndc(new Vector3(0, MathF.Tan(LeftLens.Down) * distance, -distance)).Y;
            check(Close(left, -1) && Close(right, 1) && Close(up, 1) && Close(down, -1),
                  $"an eye's edges {distance} m away land on the picture's: {left}, {right}, {up}, {down}");
        }
        var (nearDepth, farDepth) = (Ndc(new Vector3(0, 0, -Near)).Z, Ndc(new Vector3(0, 0, -Far)).Z);
        check(Close(nearDepth, 1) && Close(farDepth, 0), $"an eye's depth is one at the near plane and nought at the far one: {nearDepth}, {farDepth}");
        check(view.Near == Near && view.Far == Far, $"and says the planes it projects with: {view.Near}, {view.Far}");

        const float HalfUp = 0.5f, Aspect = 1.25f;
        var halfAcross = MathF.Atan(MathF.Tan(HalfUp) * Aspect);
        var symmetric = CameraView3D.From(lens, Transform3D.At(0, 0, 0), EyeSide, EyeSide, 0, offAxis: new FieldOfView3D(-halfAcross, halfAcross, HalfUp, -HalfUp));
        var plain = CameraView3D.From(lens with { FieldOfView = 2 * HalfUp }, Transform3D.At(0, 0, 0), Aspect, 1, 0);
        var apart = 0f;
        for (var row = 0; row < 4; row++)
            for (var column = 0; column < 4; column++)
                apart = MathF.Max(apart, MathF.Abs(symmetric.Projection[row, column] - plain.Projection[row, column]));
        check(Limit.AtMost(apart, MatrixTolerance), "symmetric angles give the plain perspective of the same field of view and aspect");
    }

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        Action<GraphicsDevice, GameFiles, GeometryPath3D, Action<bool, string>>[] parts = [EachEyeSeesFromItsOwnPlace, TheEyesAgree];
        foreach (var part in parts)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            part(graphics, files, path, check);
            Console.WriteLine($"  {path}, {part.Method.Name}: {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s");
        }
    }

    /// <summary>EachEyeSeesFromItsOwnPlace and EachEyeLeavesItsDepth: an unlit red box before the camera, seen by each eye
    /// where its place and lens put it, the eyes apart by as much as they should be, and the left eye's depth the box's
    /// where it is and nought around it.</summary>
    private static void EachEyeSeesFromItsOwnPlace(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Camera.Get<Transform3D>().Value.Position = Vector3.Zero;
        var red = stage.Resources.Add("red", new Material { Name = "red", Color = new Vector4(1, 0, 0, 1), Unlit = true });
        stage.Place(stage.Mesh("red box", Mesh3D.Box(new Vector3(BoxSide, BoxSide, BoxThickness), red)), RedPlace);
        using var eyes = new Eyes(graphics.Device);
        var drawn = Draw(stage, eyes, 1, out var near, out var far);
        check(drawn && near == Near && far == Far, $"{path}: the eyes are drawn, through the camera's planes: {drawn}, {near}, {far}");

        var (left, right) = (RedMiddle(eyes.Read(eyes.Left), EyeSide), RedMiddle(eyes.Read(eyes.Right), EyeSide));
        var (leftWanted, rightWanted) = (Expected(RedPlace, LeftPlace, LeftLens), Expected(RedPlace, RightPlace, RightLens));
        check(Limit.AtMost(Vector2.Distance(left, leftWanted), PixelTolerance), $"{path}: the left eye sees the box at {left}, not {leftWanted}");
        check(Limit.AtMost(Vector2.Distance(right, rightWanted), PixelTolerance), $"{path}: the right eye sees it at {right}, not {rightWanted}");
        var (seenApart, wantedApart) = (left.X - right.X, leftWanted.X - rightWanted.X);
        check(Limit.AtMost(MathF.Abs(seenApart - wantedApart), PixelTolerance), $"{path}: the eyes see it {seenApart} pixels apart, not {wantedApart}");

        var depths = new float[EyeSide * EyeSide * 4];
        stage.Renderer.ReadLinear(eyes.Left.Depth, depths);
        float DepthAt(int x, int y) => depths[(y * (int)EyeSide + x) * 4];
        var front = -(RedPlace.Z + BoxThickness / 2);
        var wanted = Near * (Far - front) / (front * (Far - Near));
        var atBox = DepthAt((int)leftWanted.X, (int)leftWanted.Y);
        check(Limit.AtMost(MathF.Abs(atBox - wanted), DepthTolerance), $"{path}: the left eye leaves the box's depth, reversed: {atBox}, not {wanted}");
        check(DepthAt(2, 2) == 0, $"{path}: and nought where nothing is: {DepthAt(2, 2)}");
    }

    /// <summary>TheEyesAgree: a matte grey box lit by a sun from above and in front shows the same colour in both eyes,
    /// once exposed as set and once metered.</summary>
    private static void TheEyesAgree(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var metered in (bool[])[false, true])
        {
            using var stage = Lighting.Lit(graphics, files, path, out _, FrameSeconds);
            stage.Camera.Get<Transform3D>().Value.Position = Vector3.Zero;
            if (metered) stage.Camera.Get<Exposure3D>().Value = new Exposure3D { Metering = Metering3D.Average, Local = false, AdaptToBright = 4, AdaptToDark = 4 };
            var grey = Lighting.Matte(stage, "grey", new Vector4(Grey, Grey, Grey, 1));
            stage.Place(stage.Mesh("grey box", Mesh3D.Box(new Vector3(GreySide), grey)), GreyPlace);
            stage.World.Spawn(new Transform3D { Rotation = SunTurn }, new DirectionalLight3D { Illuminance = SunLux });
            using var eyes = new Eyes(graphics.Device);
            Draw(stage, eyes, AgreeingFrames, out _, out _);
            var (left, right) = (eyes.Read(eyes.Left), eyes.Read(eyes.Right));
            var (leftAt, rightAt) = (Expected(GreyPlace, LeftPlace, LeftLens), Expected(GreyPlace, RightPlace, RightLens));
            var (leftIndex, rightIndex) = (((int)leftAt.Y * (int)EyeSide + (int)leftAt.X) * 4, ((int)rightAt.Y * (int)EyeSide + (int)rightAt.X) * 4);
            var apart = 0;
            for (var channel = 0; channel < 3; channel++) apart = Math.Max(apart, Math.Abs(left[leftIndex + channel] - right[rightIndex + channel]));
            var said = metered ? "metered" : "exposed as set";
            check(left[leftIndex + 1] > 0 && Limit.AtMost(apart, ColourTolerance),
                  $"{path}: the eyes show the lit box alike, {said}: ({left[leftIndex]}, {left[leftIndex + 1]}, {left[leftIndex + 2]}) and ({right[rightIndex]}, {right[rightIndex + 1]}, {right[rightIndex + 2]})");
        }
    }

    /// <summary>Frames of the stage's world stepped as <see cref="Stage.Draw"/> steps them, each drawn for the two eyes;
    /// whether the last found a world and a camera.</summary>
    private static bool Draw(Stage stage, Eyes eyes, int frames, out float near, out float far)
    {
        var drawn = false;
        (near, far) = (0, 0);
        for (var frame = 0; frame < frames; frame++)
        {
            stage.Step();
            drawn = stage.Renderer.RenderEyes(stage.Graphics, eyes.Left, eyes.Right, out near, out far);
        }
        return drawn;
    }

    /// <summary>The two eyes' images, made here as a headset's would be: sRGB colour and 32-bit depth, each
    /// <see cref="EyeSide"/> square.</summary>
    private sealed class Eyes : IDisposable
    {
        private readonly Device _device;

        public Eyes(Device device)
        {
            _device = device;
            Left = Make(LeftPlace, LeftLens, "left");
            Right = Make(RightPlace, RightLens, "right");
        }

        public StereoEye3D Left { get; }
        public StereoEye3D Right { get; }

        public byte[] Read(in StereoEye3D eye)
        {
            var rgba = new byte[EyeSide * EyeSide * 4];
            _device.ReadTexture(eye.Color, rgba);
            return rgba;
        }

        private StereoEye3D Make(Vector3 place, FieldOfView3D lens, string name) => new()
        {
            Position = place, Rotation = Quaternion.Identity, Lens = lens, Width = EyeSide, Height = EyeSide,
            Color = Image(Format.Rgba8UnormSrgb, $"{name} eye"), Depth = Image(Format.Depth32Float, $"{name} eye's depth"),
        };

        private Texture Image(Format format, string label) => _device.CreateTexture(new TextureDesc
        {
            Width = EyeSide, Height = EyeSide, Format = format, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: label);

        public void Dispose()
        {
            foreach (var texture in (ReadOnlySpan<Texture>)[Left.Color, Left.Depth, Right.Color, Right.Depth]) _device.Destroy(texture);
        }
    }
}
