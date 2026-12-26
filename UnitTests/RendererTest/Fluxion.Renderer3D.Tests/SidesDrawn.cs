// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>Which sides of its triangles a surface shows: a ball looked at from outside and from inside, with a smaller one behind the side
/// that is hidden, in every way of being seen through, on the mesh's own surfaces and worn, mirrored or not; lit from its inside; followed
/// by paths; met by a pointer; and a floor that reaches behind the eye.</summary>
static class SidesDrawn
{
    private static readonly Vector3 Red = new(1, 0, 0), Green = new(0, 1, 0), Blue = new(0, 0, 1);
    private const float Radius = 1, CoreRadius = 0.35f, Half = 0.5f;
    /// <summary>Where the camera stands (Stage).</summary>
    private static readonly Vector3 Eye = new(0, 0, 5);
    /// <summary>On the ball and beside the smaller one.</summary>
    private static readonly Vector3 Beside = new(0.65f, 0, 0);

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var worn in (bool[])[false, true])
            foreach (var mirrored in (bool[])[false, true])
                Ball(graphics, files, path, worn, mirrored, check);
        BehindTheEye(graphics, files, path, check);
        BackBeforeFront(graphics, files, path, check);
        LitInside(graphics, files, path, check);
        Followed(graphics, files, path, check);
        Met(graphics, files, path, check);
    }

    private static Handle<Material> Plain(Stage stage, string name, Vector3 colour) => stage.Resources.Add(name, new Material { Color = new Vector4(colour, 1), Unlit = true });

    private static void Ball(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, bool worn, bool mirrored, Action<bool, string> check)
    {
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        SurfaceShaders.Quad(stage, "wall", Plain(stage, "wall", Red), new Vector3(0, 0, -3), 40);
        stage.Place(stage.Mesh("core", Mesh3D.Sphere(CoreRadius, 24, 12, Plain(stage, "core", Blue))), Vector3.Zero);
        var handle = stage.Resources.Add("ball", new Material { Unlit = true });
        var material = stage.Resources.Get(handle)!;
        // The mesh's own shows the other side than the worn one does, for it to be the worn one that counts.
        var own = stage.Resources.Add("own", new Material { Unlit = true });
        var ball = stage.Place(stage.Mesh("ball", Mesh3D.Sphere(Radius, 48, 24, worn ? own : handle)), Vector3.Zero, scale: new Vector3(mirrored ? -1 : 1, 1, 1));
        if (worn) ball.Add(new Material3D { Material = handle });

        foreach (var (alpha, transparency) in ((AlphaMode3D, Transparency3D)[])
                 [(AlphaMode3D.Opaque, default), (AlphaMode3D.Mask, default), (AlphaMode3D.Blend, Transparency3D.Sorted), (AlphaMode3D.Blend, Transparency3D.WeightedBlended)])
        {
            var isSolid = alpha != AlphaMode3D.Blend;
            // One layer of the ball over what is behind it, and two.
            Vector3 Over(Vector3 behind) => isSolid ? Green : (Green + behind) * Half;
            foreach (var cull in Enum.GetValues<Cull3D>())
            {
                (material.AlphaMode, material.Transparency, material.Cull, material.Color) = (alpha, transparency, cull, new Vector4(Green, isSolid ? 1 : Half));
                material.Changed();
                stage.Resources.Get(own)!.Cull = cull == Cull3D.Back ? Cull3D.Disabled : Cull3D.Back;
                stage.Resources.Get(own)!.Changed();
                var outside = Seen(Vector3.Zero, Vector3.Zero, Beside);
                Vector3[] expected = [cull == Cull3D.Front ? Blue : Over(Blue), cull == Cull3D.Disabled ? Over(Over(Red)) : Over(Red)];
                Check(outside, expected, "outside");
                // The ball round the camera: what is ahead is the smaller one that stayed, and the wall.
                var inside = Seen(Eye, Vector3.Zero, Beside);
                expected = cull == Cull3D.Back ? [Blue, Red] : [Over(Blue), Over(Red)];
                Check(inside, expected, "inside");

                void Check(Vector3[] measured, Vector3[] wanted, string from) =>
                    check(measured.Zip(wanted).All(pair => SurfaceShaders.Close(pair.First, pair.Second)),
                        $"{path}: a {(mirrored ? "mirrored " : "")}ball whose {(worn ? "worn" : "own")} material is {alpha} {(isSolid ? "" : transparency)} and culls {cull}, from {from}: "
                        + $"{string.Join(", ", wanted.Select(SurfaceShaders.Said))} ({string.Join(", ", measured.Select(SurfaceShaders.Said))})");
            }
        }

        Vector3[] Seen(Vector3 at, params Vector3[] places)
        {
            ball.Get<Transform3D>().Value.Position = at;
            var picture = SurfaceShaders.Draw(stage);
            return [.. places.Select(place => SurfaceShaders.Around(stage, picture, place))];
        }
    }

    /// <summary>Two triangles as large as a field, over or under the camera: they reach behind it, and are seen from the side they show alone.</summary>
    private static void BehindTheEye(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Field = 200, Height = 1;
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        var handle = Plain(stage, "field", Green);
        var material = stage.Resources.Get(handle)!;
        stage.Place(stage.Mesh("field", Mesh3D.Plane(Field, handle)), Vector3.Zero);
        ref var camera = ref stage.Camera.Get<Transform3D>().Value;
        foreach (var cull in Enum.GetValues<Cull3D>())
        {
            (material.Cull, var measured) = (cull, new Vector3[2]);
            material.Changed();
            foreach (var (at, side) in ((int, float)[])[(0, Height), (1, -Height)])
            {
                camera.Position = Eye + new Vector3(0, side, 0);
                // As far over the middle of the picture as the field is under or over the eye there.
                var picture = SurfaceShaders.Draw(stage);
                measured[at] = Block(picture, graphics.Width, (int)graphics.Width / 2, (int)(graphics.Height * (side > 0 ? 0.75f : 0.25f)));
            }
            Vector3[] expected = [cull == Cull3D.Front ? Vector3.Zero : Green, cull == Cull3D.Back ? Vector3.Zero : Green];
            check(measured.Zip(expected).All(pair => SurfaceShaders.Close(pair.First, pair.Second)),
                $"{path}: a field that reaches behind the eye and culls {cull}, from over and under it ({string.Join(", ", measured.Select(SurfaceShaders.Said))})");
        }
    }

    private static Vector3 Block(float[] picture, uint width, int x, int y)
    {
        var at = (y * (int)width + x) * 4;
        return new Vector3(picture[at], picture[at + 1], picture[at + 2]);
    }

    /// <summary>A see-through mesh of two sheets, the farther with its back to the eye: whichever stands first in the mesh, the nearer is laid over the
    /// farther.</summary>
    private static void BackBeforeFront(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        SurfaceShaders.Quad(stage, "wall", Plain(stage, "wall", Red), new Vector3(0, 0, -3), 40);
        // Green on the left for the nearer sheet, blue on the right for the farther.
        const int Side = 8;
        var texels = new byte[Side * Side * 4];
        for (var at = 0; at < Side * Side; at++) (texels[at * 4 + 1], texels[at * 4 + 2], texels[at * 4 + 3]) = at % Side < Side / 2 ? ((byte)255, (byte)0, (byte)255) : ((byte)0, (byte)255, (byte)255);
        var picture = stage.Resources.Add("two", Picture.FromRgba(Side, Side, texels));
        var handle = stage.Resources.Add("sheets", new Material { Unlit = true, Color = new Vector4(1, 1, 1, Half), Picture = picture, AlphaMode = AlphaMode3D.Blend, DoubleSided = true });
        var expected = (Green + (Blue + Red) * Half) * Half;
        foreach (var nearerFirst in (bool[])[false, true])
        {
            var entity = stage.Place(stage.Mesh($"sheets {nearerFirst}", Sheets(handle, nearerFirst)), Vector3.Zero);
            var measured = SurfaceShaders.Around(stage, SurfaceShaders.Draw(stage), Vector3.Zero);
            check(SurfaceShaders.Close(measured, expected), $"{path}: a see-through mesh's backs are behind its fronts, the {(nearerFirst ? "nearer" : "farther")} first in it: {SurfaceShaders.Said(expected)} ({SurfaceShaders.Said(measured)})");
            entity.Despawn();
        }
    }

    private static Mesh3D Sheets(Handle<Material> material, bool nearerFirst)
    {
        const float Apart = 0.5f;
        Vector3[] corners = [new(-1, -1, 0), new(1, -1, 0), new(1, 1, 0), new(-1, 1, 0)];
        uint[] toward = [0, 1, 2, 0, 2, 3], away = [4, 6, 5, 4, 7, 6];
        return new Mesh3D([.. corners.Select(corner => corner with { Z = Apart }), .. corners.Select(corner => corner with { Z = -Apart })],
            [.. Enumerable.Repeat(Vector3.UnitZ, 4), .. Enumerable.Repeat(-Vector3.UnitZ, 4)],
            [.. Enumerable.Repeat(new Vector2(0.25f, 0.5f), 4), .. Enumerable.Repeat(new Vector2(0.75f, 0.5f), 4)],
            nearerFirst ? [.. toward, .. away] : [.. away, .. toward], [new MeshSurface3D(0, 12, material)]);
    }

    /// <summary>A hollow ball that shows its inside alone is lit there as one that shows both.</summary>
    private static void LitInside(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        var handle = Lighting.Matte(stage, "room", new Vector4(Half, Half, Half, 1), doubleSided: true);
        var material = stage.Resources.Get(handle)!;
        stage.Place(stage.Mesh("room", Mesh3D.Sphere(4, 48, 24, handle)), Eye);
        stage.World.Spawn(Transform3D.At(Eye + Vector3.UnitY), new PointLight3D { Intensity = 5000, Range = 20 });
        Vector3 Wall() => SurfaceShaders.Around(stage, SurfaceShaders.Draw(stage), Vector3.Zero);
        var both = Wall();
        material.Cull = Cull3D.Front;
        material.Changed();
        var inside = Wall();
        check(Limit.AtLeast(both.Y, 1) && SurfaceShaders.Close(inside, both), $"{path}: a room that shows its inside alone is lit there ({SurfaceShaders.Said(both)}, {SurfaceShaders.Said(inside)})");
    }

    /// <summary>The eye's paths pass by the side that is not drawn, too.</summary>
    private static void Followed(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Nits = 100;
        using var stage = PictureEffects.Linear(graphics, files, path, out _, out var target);
        stage.Camera.Add(new PathTracing3D { Samples = 4, Bounces = 1, PathsAFrame = int.MaxValue });
        var byCard = (graphics.Device.Caps.Features & Features.RayQueries) != 0;
        stage.Place(stage.Mesh("core", Mesh3D.Sphere(CoreRadius, 24, 12, PictureEffects.Glowing(stage, "core", 0))), Vector3.Zero);
        var handle = PictureEffects.Glowing(stage, "ball", Nits);
        var material = stage.Resources.Get(handle)!;
        stage.Place(stage.Mesh("ball", Mesh3D.Sphere(Radius, 48, 24, handle)), Vector3.Zero);
        foreach (var rays in byCard ? (bool[])[false, true] : [false])
        foreach (var (cull, expected) in ((Cull3D, float)[])[(Cull3D.Back, Nits), (Cull3D.Front, 0), (Cull3D.Disabled, Nits)])
        {
            stage.Camera.Get<PathTracing3D>().Value.HardwareRays = rays;
            material.Cull = cull;
            material.Changed();
            var picture = PathTracing.Traced(stage, target, Nits);
            var (middle, beside) = (PathTracing.Around(picture, graphics.Width, stage.PixelOf(Vector3.Zero)), PathTracing.Around(picture, graphics.Width, stage.PixelOf(Beside)));
            check(Limit.AtMost(MathF.Abs(middle - expected), 2) && Limit.AtMost(MathF.Abs(beside - Nits), 2), $"{path}: paths {(rays ? "of the card" : "of the shader")} from outside a ball that culls {cull}: {expected} ({middle:0.0}) and {Nits} beside its core ({beside:0.0})");
        }
        graphics.Device.Destroy(target);
    }

    private static void Met(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        var handle = Plain(stage, "ball", Green);
        var material = stage.Resources.Get(handle)!;
        stage.Place(stage.Mesh("ball", Mesh3D.Sphere(Radius, 48, 24, handle)), Vector3.Zero);
        var picker = new Picker3D(stage.Resources);
        foreach (var (cull, near, within) in ((Cull3D, float, float)[])[(Cull3D.Back, 4, float.NaN), (Cull3D.Front, 6, 1), (Cull3D.Disabled, 4, 1)])
        {
            material.Cull = cull;
            float Reach(Vector3 from) => picker.PickAt(stage.World, from, -Vector3.UnitZ) is { } met ? met.Distance : float.NaN;
            var (outside, inside) = (Reach(Eye), Reach(Vector3.Zero));
            check(Limit.AtMost(MathF.Abs(outside - near), 0.02f) && (float.IsNaN(within) ? float.IsNaN(inside) : Limit.AtMost(MathF.Abs(inside - within), 0.02f)),
                $"{path}: a pointer meets of a ball that culls {cull} the side that is seen ({outside}, {inside})");
        }
    }
}
