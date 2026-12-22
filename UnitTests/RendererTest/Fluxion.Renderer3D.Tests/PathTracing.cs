// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The light found by following paths: rays meeting what they would meet were every triangle tried, a room that
/// glows and a body under an even sky as bright as they reckon, every kind of light giving a wall what it should, and the
/// paths gathered up to what was asked for and again when the view changes.</summary>
static class PathTracing
{
    private const float Grey = 0.5f, Aimed = 0.25f, Tolerance = 0.03f;
    /// <summary>Half the side of the block of pixels a measure averages.</summary>
    private const int Block = 6;
    private const int Samples = 128, Bounces = 12;

    /// <summary>The tree alone, on the CPU: rays through a heap of triangles, all in one place among them.</summary>
    public static void Tree(Action<bool, string> check)
    {
        const int Triangles = 3000, Same = 100, Rays = 2000;
        var random = new Random(7);
        Vector3 Any(float reach) => new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle()) * (2 * reach) - new Vector3(reach);
        var corners = new Vector3[(Triangles + Same) * 3];
        for (var triangle = 0; triangle < Triangles + Same; triangle++)
        {
            var place = triangle < Triangles ? Any(10) : new Vector3(3);
            for (var corner = 0; corner < 3; corner++) corners[triangle * 3 + corner] = triangle < Triangles ? place + Any(1) : place + Vector3.One * corner * (corner - 1.5f);
        }
        var tree = new TriangleTree3D(corners);
        check(tree.Order.Order().SequenceEqual(Enumerable.Range(0, Triangles + Same)), "path tracing: the tree holds every triangle once");
        var (apart, met) = (0, 0);
        for (var ray = 0; ray < Rays; ray++)
        {
            var (origin, way) = (Any(12), Vector3.Normalize(Any(1)));
            var nearest = float.MaxValue;
            for (var triangle = 0; triangle < Triangles + Same; triangle++) nearest = MathF.Min(nearest, Meets(corners, triangle, origin, way));
            var found = Nearest(tree, corners, origin, way);
            if (found != nearest) apart++;
            if (nearest < float.MaxValue) met++;
        }
        check(apart == 0 && met > Rays / 10, $"path tracing: rays through the tree meet what they meet with every triangle tried ({apart} of {Rays} do not, {met} meet one)");
        check(new TriangleTree3D([]).Nodes.Length == 1, "path tracing: a tree of nothing is one empty box");
    }

    private static float Nearest(TriangleTree3D tree, Vector3[] corners, Vector3 origin, Vector3 way)
    {
        var waiting = new Stack<uint>([0u]);
        var nearest = float.MaxValue;
        while (waiting.TryPop(out var at))
        {
            var node = tree.Nodes[(int)at];
            var (low, high) = ((node.Low - origin) / way, (node.High - origin) / way);
            var (near, far) = (Vector3.Min(low, high), Vector3.Max(low, high));
            // A share wider than the box: the test is of the tree, not of the last bit.
            if (MathF.Max(near.X, MathF.Max(near.Y, near.Z)) > MathF.Min(far.X, MathF.Min(far.Y, far.Z)) + 1e-3f) continue;
            if (node.Count == 0 && node.First > 0)
            {
                waiting.Push(node.First);
                waiting.Push(node.First + 1);
            }
            for (var index = node.First; index < node.First + node.Count; index++) nearest = MathF.Min(nearest, Meets(corners, tree.Order[index], origin, way));
        }
        return nearest;
    }

    private static float Meets(Vector3[] corners, int triangle, Vector3 origin, Vector3 way)
    {
        var (corner, second, third) = (corners[triangle * 3], corners[triangle * 3 + 1] - corners[triangle * 3], corners[triangle * 3 + 2] - corners[triangle * 3]);
        var p = Vector3.Cross(way, third);
        var facing = Vector3.Dot(second, p);
        if (facing == 0) return float.MaxValue;
        var from = origin - corner;
        var u = Vector3.Dot(from, p) / facing;
        var q = Vector3.Cross(from, second);
        var v = Vector3.Dot(way, q) / facing;
        var along = Vector3.Dot(third, q) / facing;
        return u >= 0 && v >= 0 && u + v <= 1 && along > 0 ? along : float.MaxValue;
    }

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        Glowing(graphics, files, path, check);
        Furnace(graphics, files, path, check);
        Lights(graphics, files, path, check);
        Gathering(graphics, files, path, check);
    }

    private static PathTracing3D Asked => new() { Samples = Samples, Bounces = Bounces, PathsAFrame = int.MaxValue };

    /// <summary>The picture once every path is gathered, in nits.</summary>
    private static float[] Traced(Stage stage, Texture target, float nits)
    {
        PictureEffects.Expose(stage, nits, Aimed);
        // The first frame has the change, which begins the gathering again.
        var picture = stage.DrawInto(target);
        for (var frame = 0; stage.Scene.PathsTraced < Samples && frame < Samples; frame++) picture = stage.DrawInto(target);
        for (var at = 0; at < picture.Length; at++) picture[at] *= nits / (Aimed * PictureEffects.Shown);
        return picture;
    }

    private static float Around(float[] picture, uint width, (int X, int Y) at)
    {
        var (sum, count) = (0f, 0);
        for (var y = at.Y - Block; y <= at.Y + Block; y++)
            for (var x = at.X - Block; x <= at.X + Block; x++, count++) sum += picture[(y * (int)width + x) * 4 + 1];
        return sum / count;
    }

    private static bool Close(float measured, float expected) => Limit.AtMost(MathF.Abs(measured - expected), expected * Tolerance);

    /// <summary>Inside a closed box that glows and sends half of what it gets back: each time round adds half the last.</summary>
    private static void Glowing(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Nits = 100, Side = 30;
        using var stage = PictureEffects.Linear(graphics, files, path, out _, out var target);
        stage.Camera.Add(Asked);
        var glowing = stage.Resources.Add("glowing", new Material
        {
            Name = "glowing", Color = new Vector4(Grey, Grey, Grey, 1), Specular = 0, Roughness = 1, Emission = new Vector3(Nits), DoubleSided = true,
        });
        stage.Place(stage.Mesh("box", Mesh3D.Box(new Vector3(Side), glowing)), Vector3.Zero);
        // The first surface, and one more for each bounce and for the light it is met by.
        var expected = Nits * (1 - MathF.Pow(Grey, Bounces + 2)) / (1 - Grey);
        var picture = Traced(stage, target, expected);
        var measured = Around(picture, graphics.Width, ((int)graphics.Width / 2, (int)graphics.Height / 2));
        check(Lighting.Finite(picture), $"{path}: paths followed in a closed box have no NaN and nothing infinite");
        check(Close(measured, expected), $"{path}: paths in a closed box that glows gather {expected:0.0} nits ({measured:0.0})");
        graphics.Device.Destroy(target);
    }

    /// <summary>Bodies that lose no light, under light from everywhere: they cannot be told from it.</summary>
    private static void Furnace(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Nits = 100;
        foreach (var (what, metallic, specular, roughness) in ((string, float, float, float)[])
                 [("matt", 0, 0, 1), ("shiny", 0, 1, 0.3f), ("rough metal", 1, 1, 0.8f), ("smooth metal", 1, 1, 0.2f)])
        {
            using var stage = PictureEffects.Linear(graphics, files, path, out var environment, out var target);
            environment.Get<Environment3D>().Value.AmbientIntensity = Nits;
            stage.Camera.Add(Asked);
            var white = stage.Resources.Add("white", new Material { Name = "white", Metallic = metallic, Specular = specular, Roughness = roughness });
            stage.Place(stage.Mesh("ball", Mesh3D.Sphere(1, material: white)), Vector3.Zero);
            var measured = Around(Traced(stage, target, Nits), graphics.Width, stage.PixelOf(Vector3.Zero));
            check(Close(measured, Nits), $"{path}: paths off a white {what} ball under {Nits} nits from everywhere bring it back ({measured:0.0})");
            graphics.Device.Destroy(target);
        }
    }

    /// <summary>Each kind of light alone before a grey wall, as the renderer's own light is tested.</summary>
    private static void Lights(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = PictureEffects.Linear(graphics, files, path, out _, out var target);
        stage.Camera.Add(Asked);
        stage.Place(stage.Mesh("wall", Mesh3D.Plane(20, Lighting.Matte(stage, "grey", new Vector4(Grey, Grey, Grey, 1)))), Vector3.Zero,
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2));
        var middle = stage.PixelOf(Vector3.Zero);
        void Measure<T>(Vector3 place, T light, float illuminance, string what) where T : unmanaged
        {
            var lamp = stage.World.Spawn(Transform3D.At(place), light);
            var expected = Grey * illuminance / MathF.PI;
            var measured = Around(Traced(stage, target, expected), graphics.Width, middle);
            check(Close(measured, expected), $"{path}: paths find {what} giving the wall {expected:0.###} nits ({measured:0.###})");
            lamp.Destroy();
        }
        const float Candela = 100, Nits = 100, FarAway = 1000, Radius = 0.5f;
        Measure(new Vector3(0, 0, 3), new DirectionalLight3D { Illuminance = 1000 }, 1000, "a sun of 1000 lux");
        Measure(Vector3.UnitZ * 2, new PointLight3D { Intensity = Candela, Unit = LightUnit3D.Candela, Range = FarAway }, Candela / 4, "a point light");
        Measure(Vector3.UnitZ * 2, new PointLight3D { Intensity = Candela, Unit = LightUnit3D.Candela, Range = FarAway, Radius = Radius }, Candela / 4, "a ball of light");
        Measure(Vector3.UnitZ * 4, SpotLight3D.Of(Candela * 4 * MathF.PI, MathF.PI / 4, FarAway), Candela / 16, "a spot light");
        Measure(Vector3.UnitZ * 3, new AreaLight3D
        {
            Shape = AreaShape3D.Disc, Width = Radius * 2, Height = Radius * 2, Intensity = Nits, Unit = LightUnit3D.Nits, Range = FarAway,
        }, MathF.PI * Nits * Radius * Radius / (Radius * Radius + 9), "a disc");
        graphics.Device.Destroy(target);
    }

    /// <summary>The paths stop at what was asked for, stay while nothing changes and begin again when something does.</summary>
    private static void Gathering(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = PictureEffects.Linear(graphics, files, path, out _, out var target);
        var ball = stage.Place(stage.Mesh("ball", Mesh3D.Sphere(1, material: PictureEffects.Glowing(stage, "glowing", 100))), Vector3.Zero);
        stage.DrawInto(target);
        check(stage.Scene.PathsTraced == 0, $"{path}: no paths are followed for a camera that asks for none");
        // The picture's pixels once a frame: a path each.
        stage.Camera.Add(new PathTracing3D { Samples = 4, PathsAFrame = (int)(graphics.Width * graphics.Height) });
        stage.DrawInto(target, 8);
        check(stage.Scene.PathsTraced == 4, $"{path}: as many paths are followed as were asked for ({stage.Scene.PathsTraced} of 4)");
        ball.Get<Transform3D>().Value.Position += Vector3.UnitX;
        stage.DrawInto(target);
        check(stage.Scene.PathsTraced is 1, $"{path}: the paths begin again when something moves ({stage.Scene.PathsTraced})");
        stage.DrawInto(target, 6);
        stage.Camera.Get<Transform3D>().Value.Position += Vector3.UnitX;
        stage.DrawInto(target);
        check(stage.Scene.PathsTraced is 1, $"{path}: and when the camera does ({stage.Scene.PathsTraced})");
        graphics.Device.Destroy(target);
    }
}
