// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>What is drawn after the opaque surfaces and what goes under them: blended surfaces sorted from the farthest,
/// in the right order on every frame of a moving camera; weighted blending as McGuire and Bavoil's sums say, whatever
/// the order; glass showing what is behind it through its middle, as its volume tints it, and blurred as it is rough;
/// light under a surface spread past where it went in without being made or lost, no checkerboard left; and a thin
/// leaf lit from behind.</summary>
static class Transparency
{
    /// <summary>How far a measured light may be from what it should be, as a share of it, and at least this much.</summary>
    private const float Share = 0.05f, Least = 0.01f;
    private const int Block = 2;
    private const float Opacity = 0.5f;
    private static readonly Quaternion FacingCamera = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
    private static readonly Vector3 WallColour = new(0.5f, 0.5f, 0.5f), Red = new(1, 0, 0), Blue = new(0, 0, 1);
    private static readonly Vector3 Sky = new(0.2f, 0.6f, 0.9f);

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        Action<GraphicsDevice, GameFiles, GeometryPath3D, Action<bool, string>>[] parts = [Sorted, Layers, MeshChanges, Moving, Weighted, Glass, Frosted, Scattering, ScatteredTiles, Leaf];
        foreach (var part in parts)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            part(graphics, files, path, check);
            Console.WriteLine($"  {path}, {part.Method.Name}: {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s");
        }
    }

    /// <summary>A stage lit by nothing, its light read as it is: exposed at one, no curve, scRGB at 80 nits.</summary>
    private static Stage Dark(GraphicsDevice graphics, GameFiles files, GeometryPath3D path)
    {
        var stage = Lighting.Lit(graphics, files, path, out _);
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(1 / 1.2f));
        stage.Renderer.Output = Output3D.ScRgb;
        stage.Renderer.PaperWhite = 80;
        stage.Renderer.Peak = 1_000_000;
        return stage;
    }

    private static float[] Draw(Stage stage, int frames = 2)
    {
        var graphics = stage.Graphics;
        var target = graphics.Device.CreateTexture(new TextureDesc
        {
            Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "transparency test");
        try
        {
            return stage.DrawInto(target, frames);
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    private static Handle<Material> Unlit(Stage stage, string name, Vector3 colour, float opacity = 1, Transparency3D transparency = Transparency3D.Sorted) =>
        stage.Resources.Add(name, new Material
        {
            Name = name, Color = new Vector4(colour, opacity), Unlit = true, AlphaMode = opacity < 1 ? AlphaMode3D.Blend : AlphaMode3D.Opaque,
            Transparency = transparency,
        });

    private static Entity Quad(Stage stage, string name, Handle<Material> material, Vector3 at, float size = 2) =>
        stage.Place(stage.Mesh(name, Mesh3D.Plane(size, material)), at, FacingCamera);

    private static Vector3 Around(float[] picture, uint width, (int X, int Y) at, int half = Block)
    {
        var (sum, count) = (Vector3.Zero, 0);
        for (var y = at.Y - half; y <= at.Y + half; y++)
            for (var x = at.X - half; x <= at.X + half; x++, count++)
            {
                var index = (y * (int)width + x) * 4;
                sum += new Vector3(picture[index], picture[index + 1], picture[index + 2]);
            }
        return sum / count;
    }

    private static bool Close(Vector3 measured, Vector3 expected, float share = Share) =>
        Limit.AtMost(Vector3.Abs(measured - expected), Vector3.Max(Vector3.Abs(expected) * share, new Vector3(Least)));

    /// <summary>A colour with opacity over what is behind.</summary>
    private static Vector3 Over(Vector3 colour, Vector3 behind, float opacity = Opacity) => colour * opacity + behind * (1 - opacity);

    private static string Said(Vector3 colour) => $"({colour.X:0.###}, {colour.Y:0.###}, {colour.Z:0.###})";

    /// <summary>A red sheet and a nearer blue one, half see-through, over a grey wall: blue over red over grey where they
    /// cross, whichever was placed first.</summary>
    private static void Sorted(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var nearFirst in (ReadOnlySpan<bool>)[true, false])
        {
            using var stage = Dark(graphics, files, path);
            Quad(stage, "wall", Unlit(stage, "grey", WallColour), new Vector3(0, 0, -1), 20);
            var (red, blue) = (Unlit(stage, "red", Red, Opacity), Unlit(stage, "blue", Blue, Opacity));
            if (nearFirst) Quad(stage, "near", blue, new Vector3(0.5f, 0, 0.5f));
            Quad(stage, "far", red, new Vector3(-0.5f, 0, 0));
            if (!nearFirst) Quad(stage, "near", blue, new Vector3(0.5f, 0, 0.5f));
            var picture = Draw(stage);
            var crossing = Around(picture, graphics.Width, stage.PixelOf(new Vector3(0, 0, 0)));
            var expected = Over(Blue, Over(Red, WallColour));
            var order = nearFirst ? "the nearer placed first" : "the farther placed first";
            check(Close(crossing, expected), $"{path}: two half see-through sheets blend from the farthest, {order}: {Said(expected)} ({Said(crossing)})");
            var redAlone = Around(picture, graphics.Width, stage.PixelOf(new Vector3(-1.2f, 0, 0)));
            check(Close(redAlone, Over(Red, WallColour)), $"{path}: a sheet alone over the wall, {order} ({Said(redAlone)})");
        }
    }

    /// <summary>However many see-through surfaces cover one pixel, it is toned as the solid one behind them.</summary>
    private static void Layers(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Most = 6;
        const float Dense = 0.6f;
        using var stage = Dark(graphics, files, path);
        Quad(stage, "wall", Unlit(stage, "grey", WallColour), new Vector3(0, 0, -1), 20);
        var sheet = Unlit(stage, "red", WallColour, Dense);
        for (var count = 1; count <= Most; count++)
        {
            Quad(stage, "sheet", sheet, new Vector3(0, 0, count * 0.1f));
            var seen = Around(Draw(stage), graphics.Width, stage.PixelOf(Vector3.Zero));
            check(Close(seen, WallColour), $"{path}: {count} see-through sheets as grey as the wall behind them leave it as it is: {Said(WallColour)} ({Said(seen)})");
        }
    }

    private static void MeshChanges(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path);
        var wall = Quad(stage, "wall", Unlit(stage, "grey", WallColour), new Vector3(0, 0, -1), 20);
        var solid = stage.Mesh("solid", Mesh3D.Plane(2, Unlit(stage, "blue", Blue)));
        var sheet = stage.Mesh("sheet", Mesh3D.Plane(2, Unlit(stage, "red", Red, Opacity)));
        var front = stage.Place(solid, Vector3.Zero, FacingCamera);
        Vector3 Centre() => Around(Draw(stage), graphics.Width, stage.PixelOf(Vector3.Zero));
        check(Close(Centre(), Blue), $"{path}: opaque before changing mesh");
        front.Get<MeshInstance3D>().Value.Mesh = sheet;
        check(Close(Centre(), Over(Red, WallColour)), $"{path}: changing mesh adds a transparent draw");
        wall.Despawn();
        Quad(stage, "replacement", Unlit(stage, "back", Blue), new Vector3(0, 0, -1), 20);
        check(Close(Centre(), Over(Red, Blue)), $"{path}: remapping keeps a transparent draw");
        front.Get<MeshInstance3D>().Value.Mesh = solid;
        check(Close(Centre(), Blue), $"{path}: changing mesh removes the transparent draw");
    }

    /// <summary>Three sheets one behind another, the camera moving across and turning a little each frame: where all three
    /// cross, the blend is the nearest over the middle over the farthest on every frame, and no frame jumps from the one
    /// before.</summary>
    private static void Moving(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Frames = 12;
        using var stage = Dark(graphics, files, path);
        Quad(stage, "wall", Unlit(stage, "grey", WallColour), new Vector3(0, 0, -1), 30);
        var green = new Vector3(0, 1, 0);
        Quad(stage, "first", Unlit(stage, "red", Red, Opacity), new Vector3(-0.4f, 0, 0));
        Quad(stage, "second", Unlit(stage, "green", green, Opacity), new Vector3(0.4f, 0, 0.3f));
        Quad(stage, "third", Unlit(stage, "blue", Blue, Opacity), new Vector3(0, 0.3f, 0.6f));
        var expected = Over(Blue, Over(green, Over(Red, WallColour)));
        var (rightOrder, steady) = (true, true);
        var worst = Vector3.Zero;
        Vector3? before = null;
        for (var frame = 0; frame < Frames; frame++)
        {
            var across = -0.6f + 1.2f * frame / (Frames - 1);
            ref var camera = ref stage.Camera.Get<Transform3D>().Value;
            camera.Position = new Vector3(across, 0, 5);
            camera.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -across * 0.05f);
            var picture = Draw(stage, 1);
            var crossing = Around(picture, graphics.Width, stage.PixelOf(new Vector3(0, 0.1f, 0.3f)), 1);
            if (!Limit.NotChecked(Close(crossing, expected))) (rightOrder, worst) = (false, crossing);
            if (before is { } last && Vector3.Distance(last, crossing) > 0.03f) steady = false;
            before = crossing;
        }
        check(rightOrder, $"{path}: three sheets keep their order on every frame of a moving camera: {Said(expected)}{(rightOrder ? "" : $" ({Said(worst)})")}");
        check(steady, $"{path}: and no frame's blend jumps from the one before");
    }

    /// <summary>The two sheets drawn with weighted blending: their light added up by McGuire and Bavoil's weights for
    /// how far each is, over the weights, covering what both together hide; the same whichever is nearer.</summary>
    private static void Weighted(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        static float WeightAt(float along) => Math.Clamp(10 / (1e-5f + MathF.Pow(along / 5, 2) + MathF.Pow(along / 200, 6)), 0.01f, 3000);
        foreach (var redNear in (ReadOnlySpan<bool>)[false, true])
        {
            using var stage = Dark(graphics, files, path);
            Quad(stage, "wall", Unlit(stage, "grey", WallColour), new Vector3(0, 0, -1), 20);
            var (red, blue) = (Unlit(stage, "red", Red, Opacity, Transparency3D.WeightedBlended), Unlit(stage, "blue", Blue, Opacity, Transparency3D.WeightedBlended));
            var (redDepth, blueDepth) = redNear ? (0.5f, 0f) : (0f, 0.5f);
            Quad(stage, "red sheet", red, new Vector3(-0.5f, 0, redDepth));
            Quad(stage, "blue sheet", blue, new Vector3(0.5f, 0, blueDepth));
            var picture = Draw(stage);
            // The camera is five away, facing the sheets.
            var (redWeight, blueWeight) = (WeightAt(5 - redDepth) * Opacity, WeightAt(5 - blueDepth) * Opacity);
            var average = (Red * redWeight + Blue * blueWeight) / (redWeight + blueWeight);
            var covered = 1 - (1 - Opacity) * (1 - Opacity);
            var expected = average * covered + WallColour * (1 - covered);
            var crossing = Around(picture, graphics.Width, stage.PixelOf(new Vector3(0, 0, 0.25f)));
            check(Close(crossing, expected), $"{path}: weighted blending of two sheets, the {(redNear ? "red" : "blue")} nearer: {Said(expected)} ({Said(crossing)})");
        }
    }

    /// <summary>A ball of clear glass before a coloured wall, nothing lighting it: through its middle the wall as it is,
    /// but for what the glass mirrors away; and with a volume that takes blue and green, the wall so tinted.</summary>
    private static void Glass(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Radius = 0.8f;
        // What clear glass of IOR 1.5 lets through face on: one less its F0 of 0.04.
        const float Through = 0.96f;
        var tint = new Vector3(1, 0.5f, 0.25f);
        foreach (var tinted in (ReadOnlySpan<bool>)[false, true])
        {
            using var stage = Dark(graphics, files, path);
            Quad(stage, "wall", Unlit(stage, "sky", Sky), new Vector3(0, 0, -2), 30);
            var glass = stage.Resources.Add("glass", new Material
            {
                Name = "glass", Color = Vector4.One, Roughness = 0.02f, Transmission = 1, Ior = 1.5f,
                Thickness = tinted ? 2 * Radius : 0, AttenuationColor = tinted ? tint : Vector3.One, AttenuationDistance = tinted ? 2 * Radius : 0,
            });
            stage.Place(stage.Mesh("ball", Mesh3D.Sphere(Radius, 96, 48, glass)), Vector3.Zero);
            var picture = Draw(stage);
            var middle = Around(picture, graphics.Width, stage.PixelOf(new Vector3(0, 0, Radius)), 1);
            var expected = Sky * Through * (tinted ? tint : Vector3.One);
            check(Close(middle, expected, 0.08f), $"{path}: {(tinted ? "tinted glass shows the wall through its volume's colour" : "clear glass shows the wall behind its middle")}: {Said(expected)} ({Said(middle)})");
        }
    }

    /// <summary>Glass before a wall white on the left and black on the right: smooth, the edge is sharp through it;
    /// rough, it is blurred, the steps between neighbouring pixels across it far smaller.</summary>
    private static void Frosted(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        float SharpestStep(float roughness)
        {
            using var stage = Dark(graphics, files, path);
            Quad(stage, "white", Unlit(stage, "white", Vector3.One), new Vector3(-5, 0, -2), 10);
            Quad(stage, "black", Unlit(stage, "black", new Vector3(0.02f)), new Vector3(5, 0, -2), 10);
            var glass = stage.Resources.Add("glass", new Material { Name = "glass", Color = Vector4.One, Roughness = roughness, Transmission = 1, Ior = 1.5f });
            stage.Place(stage.Mesh("ball", Mesh3D.Sphere(1, 96, 48, glass)), Vector3.Zero);
            var picture = Draw(stage);
            var (left, right) = (stage.PixelOf(new Vector3(-0.6f, 0, 1)), stage.PixelOf(new Vector3(0.6f, 0, 1)));
            var sharpest = 0f;
            for (var x = left.X; x < right.X; x++)
            {
                var here = Around(picture, graphics.Width, (x, left.Y), 0);
                var next = Around(picture, graphics.Width, (x + 1, left.Y), 0);
                sharpest = MathF.Max(sharpest, MathF.Abs(next.Y - here.Y));
            }
            return sharpest;
        }
        var (smooth, rough) = (SharpestStep(0.02f), SharpestStep(0.6f));
        check(Limit.Above(smooth, 0.3f) && Limit.Below(rough, smooth * 0.4f),
            $"{path}: rough glass blurs what is behind it: the sharpest step through it {rough:0.###} against {smooth:0.###} through smooth glass");
    }

    /// <summary>A ball lit from the side, with light going under its surface and without: as much light comes off it
    /// either way, more of it reaches past where the sun stops, and no checkerboard is left where it is lit evenly.</summary>
    private static void Scattering(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float SunLux = 3;
        var sunTravels = Vector3.Normalize(new Vector3(-1, 0, -0.2f));
        // Just past the terminator, on the side away from the sun; and a place lit evenly.
        var past = new Vector3(-0.22f, 0, MathF.Sqrt(1 - 0.22f * 0.22f));
        var even = new Vector3(0.6f, 0, 0.8f);
        (float[] Picture, (int X, int Y) Past, (int X, int Y) Even) Ball(float subsurface)
        {
            using var stage = Dark(graphics, files, path);
            var skin = stage.Resources.Add("skin", new Material
            {
                Name = "skin", Color = new Vector4(0.8f, 0.8f, 0.8f, 1), Specular = 0, Roughness = 1, Subsurface = subsurface,
                SubsurfaceRadius = new Vector3(0.08f, 0.04f, 0.02f),
            });
            stage.Place(stage.Mesh("ball", Mesh3D.Sphere(1, 128, 64, skin)), Vector3.Zero);
            var placed = Transform3D.At(Vector3.Zero) with { Rotation = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, sunTravels, Vector3.UnitY)) };
            stage.World.Spawn(placed, new DirectionalLight3D { Illuminance = SunLux });
            return (Draw(stage, 4), stage.PixelOf(past), stage.PixelOf(even));
        }
        var (plain, plainPastAt, _) = Ball(0);
        var (spread, spreadPastAt, lit) = Ball(1);
        var (plainSum, spreadSum) = (0.0, 0.0);
        for (var at = 0; at < plain.Length; at += 4) (plainSum, spreadSum) = (plainSum + plain[at + 1], spreadSum + spread[at + 1]);
        check(Limit.AtMost(Math.Abs(spreadSum - plainSum), plainSum * 0.08),
            $"{path}: light under a surface is spread, not made or lost: {spreadSum:0.#} against {plainSum:0.#} without");
        var (plainPast, spreadPast) = (Around(plain, graphics.Width, plainPastAt, 1).Y, Around(spread, graphics.Width, spreadPastAt, 1).Y);
        check(Limit.Above(spreadPast, plainPast + 0.001f), $"{path}: light under the surface reaches past where the sun stops: {spreadPast:0.####} against {plainPast:0.####}");
        var (worst, mean) = (0f, Around(spread, graphics.Width, lit, 2).Y);
        for (var y = lit.Y - 2; y <= lit.Y + 2; y++)
            for (var x = lit.X - 2; x < lit.X + 2; x++)
                worst = MathF.Max(worst, MathF.Abs(spread[(y * (int)graphics.Width + x) * 4 + 1] - spread[(y * (int)graphics.Width + x + 1) * 4 + 1]));
        check(Limit.Below(worst, mean * 0.1f), $"{path}: no checkerboard is left where the spread light is put back: neighbours differ by {worst:0.####} at most of {mean:0.###}");
    }

    /// <summary>The tiles whose light scatters are counted anew each frame, though frames that scatter none come between: a list that went on
    /// from an earlier count would be written past its end.</summary>
    private static void ScatteredTiles(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Turns = 2;
        using var stage = Dark(graphics, files, path);
        var skin = stage.Resources.Add("skin", new Material { Name = "skin", Subsurface = 1, SubsurfaceRadius = new Vector3(0.08f, 0.04f, 0.02f) });
        Quad(stage, "wall", skin, Vector3.Zero, 20);
        Draw(stage);
        var first = stage.Renderer.SubsurfaceTiles;
        check(first.Listed > 0 && first.Listed <= first.Room, $"{path}: a wall whose light scatters has {first.Listed} tiles listed of the {first.Room} there are");
        for (var turn = 0; turn < Turns; turn++)
        {
            stage.Scene.DebugView = DebugView3D.Overdraw;
            Draw(stage, 1);
            stage.Scene.DebugView = DebugView3D.None;
            Draw(stage, 1);
            var (listed, room) = stage.Renderer.SubsurfaceTiles;
            check(listed == first.Listed, $"{path}: and as many after a frame that scattered none: {listed} of {room} on turn {turn}");
        }
    }

    /// <summary>A thin leaf lit only from behind: as much of the sun as it lets through comes out of its front, a Lambert
    /// surface's worth, and none where it lets none through.</summary>
    private static void Leaf(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float SunLux = 3, Through = 0.6f;
        foreach (var through in (ReadOnlySpan<float>)[0, Through])
        {
            using var stage = Dark(graphics, files, path);
            var leaf = stage.Resources.Add("leaf", new Material
            {
                Name = "leaf", Color = new Vector4(0.3f, 0.8f, 0.2f, 1), Specular = 0, Roughness = 1, DoubleSided = true, DiffuseTransmission = through,
            });
            Quad(stage, "leaf", leaf, Vector3.Zero);
            var placed = Transform3D.At(Vector3.Zero) with { Rotation = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, Vector3.UnitZ, Vector3.UnitY)) };
            stage.World.Spawn(placed, new DirectionalLight3D { Illuminance = SunLux });
            var front = Around(Draw(stage), graphics.Width, stage.PixelOf(Vector3.Zero));
            var expected = new Vector3(SunLux * through / MathF.PI);
            check(Close(front, expected, 0.08f), $"{path}: a leaf lets {through:0.#} of a sun behind it through: {Said(expected)} ({Said(front)})");
        }
    }
}
