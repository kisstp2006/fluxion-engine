// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>Flat mirrors against the same world built once more behind the glass, mirrored, with no glass there: what the glass shows one eye
/// and each of a headset's two is that, near and from the side, in the exposure and the fog of the frame. The world before the glass hides
/// it and what is behind it does not show; a glass nobody sees, or switched off, draws nothing; and two that face each other end.</summary>
static class Mirrors
{
    private const uint Side = 320;
    private const int Frames = 40;
    private const float Ev100 = 7, Glow = 60, FogDensity = 0.02f;
    /// <summary>The glass, turned a little about the height of the world and leaning, and its size in metres.</summary>
    private static readonly Transform3D Glass = new() { Position = new Vector3(0.1f, 0, 0), Rotation = Quaternion.CreateFromYawPitchRoll(0.3f, 0.1f, 0.05f) };
    private const float Width = 2.4f, Height = 1.6f;
    /// <summary>The balls before the glass: where, how large, and what they glow in; the last stands behind the viewer.</summary>
    private static readonly (string Name, Vector3 Place, float Radius, Vector3 Colour)[] Balls =
    [
        ("red", new(-0.5f, 0.1f, 1.1f), 0.18f, new(Glow, 0, 0)), ("green", new(1.1f, -0.25f, 1.4f), 0.25f, new(0, Glow, 0)),
        ("yellow", new(0.5f, 0.3f, 0.35f), 0.12f, new(Glow, Glow, 0)), ("blue", new(1.6f, 0.4f, 4.6f), 0.5f, new(0, Glow / 4, Glow)),
    ];
    /// <summary>Where the viewer looks from: before the glass, close to it, and along it from the side.</summary>
    private static readonly (string Name, Vector3 Place, Vector3 Toward)[] Viewers =
        [("before it", new(0.4f, 0.1f, 2.6f), new(0, 0, 0)), ("close to it", new(-0.1f, 0.2f, 0.45f), new(0.5f, 0, 0)), ("the side", new(-1.7f, 0.2f, 1.5f), new(0.2f, 0, 0.2f))];
    /// <summary>How far from the edges of the glass, as a share of it, its pixels are compared; how far apart in eight-bit sRGB they are on
    /// the mean; from where one is far from what it should be; and the share of them that may be: the edges of the balls.</summary>
    private const float EdgeShare = 0.02f;
    private const double MeanApart = 1;
    private const int Far = 48;
    private const double FarShare = 0.006;
    /// <summary>The least share of the picture the glass is, and how bright in eight-bit sRGB the green ball in it is at the least and is
    /// at the most where it is not shown.</summary>
    private const float LeastShare = 0.03f;
    private const int LeastLit = 128, MostUnlit = 8;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        OneEye(graphics, files, path, check);
        TwoEyes(graphics, files, path, check);
        WhatIsShown(graphics, files, path, check);
    }

    private static void OneEye(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var fog in (bool[])[false, true])
            foreach (var (name, place, toward) in Viewers)
            {
                byte[] Shown(bool mirrored)
                {
                    using var stage = Room(graphics, files, path, mirrored, fog);
                    stage.Camera.Get<Camera3D>().Value.Jitter = true;
                    stage.Camera.Get<Transform3D>().Value = Looking(place, toward);
                    return stage.Draw(Frames);
                }
                var (glass, wanted) = (Shown(true), Shown(false));
                var what = $"{(fog ? "in fog " : "")}{name}";
                Save(glass, graphics.Width, $"mirror {what}");
                Save(wanted, graphics.Width, $"mirror {what} wanted");
                var camera = CameraView3D.From(Camera3D.Perspective(MathF.PI / 3, 0.1f, 200), Looking(place, toward), graphics.Width, graphics.Height, 0);
                Compare(glass, wanted, camera, graphics.Width, graphics.Height, $"{path}: the glass seen from {what} shows the mirrored world", check);
            }
    }

    private static void TwoEyes(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var eyes = new Xr.Eyes(graphics.Device, Side);
        var (_, place, toward) = Viewers[0];
        var head = Looking(place, toward);
        (byte[] Left, byte[] Right) Shown(bool mirrored)
        {
            using var stage = Room(graphics, files, path, mirrored, fog: false);
            stage.Camera.Get<Transform3D>().Value = head;
            for (var frame = 0; frame < Frames; frame++) stage.Renderer.RenderEyes(graphics, eyes.Left, eyes.Right, out _, out _);
            if (mirrored) check(stage.Renderer.MirrorViews!.Count == (2, 1), $"{path}: each eye has a view of the glass of its own: {stage.Renderer.MirrorViews.Count}");
            var pictures = (eyes.Read(eyes.Left), eyes.Read(eyes.Right));
            stage.Renderer.ReleaseEyes();
            if (mirrored) check(stage.Renderer.MirrorViews!.Count.Kept == 1, $"{path}: and the right one's is let go of with the eye");
            return pictures;
        }
        var (glass, wanted) = (Shown(true), Shown(false));
        foreach (var (name, picture, truth, eye) in (ReadOnlySpan<(string, byte[], byte[], StereoEye3D)>)
                 [("left", glass.Left, wanted.Left, eyes.Left), ("right", glass.Right, wanted.Right, eyes.Right)])
        {
            Save(picture, Side, $"mirror {name} eye");
            Save(truth, Side, $"mirror {name} eye wanted");
            var camera = CameraView3D.From(Camera3D.Perspective(MathF.PI / 3, 0.1f, 200), Transform3D.Compose(head, Transform3D.At(eye.Position)), Side, Side, 0, offAxis: eye.Lens);
            Compare(picture, truth, camera, Side, Side, $"{path}: the glass shows the {name} eye the mirrored world", check);
        }
    }

    private static void WhatIsShown(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Room(graphics, files, path, mirrored: true, fog: false);
        var (_, place, toward) = Viewers[0];
        stage.Camera.Get<Transform3D>().Value = Looking(place, toward);
        var views = stage.Renderer.MirrorViews!;
        Entity mirror = default;
        foreach (var chunk in stage.World.Entities.Query<Mirror3D>()) mirror = stage.World.EntityOf(chunk.Entities[0]);
        (int, int, int) At(byte[] picture, int ball) => Pictures.At(picture, graphics.Width, stage.PixelOf(Mirrored(Balls[ball].Place)));
        var all = stage.Draw(2);
        check(views.Count == (1, 1) && At(all, 1).Item2 > LeastLit, $"{path}: a glass that is seen is drawn, and the green ball in it: {At(all, 1)}");

        mirror.Get<Mirror3D>().Value.Tint = new Fluxion.Core.Graphics.Color(1, 0, 1);
        check(At(stage.Draw(2), 1).Item2 < MostUnlit, $"{path}: a glass that throws back no green shows none");
        mirror.Get<Mirror3D>().Value.Tint = Fluxion.Core.Graphics.Color.White;
        // The balls are on the first layer.
        mirror.Get<Mirror3D>().Value.Layers = ~1u;
        check(At(stage.Draw(2), 1).Item2 < MostUnlit, $"{path}: a glass shows the layers it is told alone");
        mirror.Get<Mirror3D>().Value.Layers = uint.MaxValue;
        mirror.Get<Mirror3D>().Value.Reach = 1;
        check(At(stage.Draw(2), 1).Item2 < MostUnlit, $"{path}: and as far as it is told alone");
        mirror.Get<Mirror3D>().Value.Reach = 0;

        // Another glass faces the first, behind the viewer; then one beside it that is seen too.
        var facing = stage.World.Spawn(new Transform3D { Position = Glass.Position + Vector3.Transform(new Vector3(0, 0, 6), Glass.Rotation), Rotation = Glass.Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) }, Mirror3D.Of(Width, Height));
        stage.Draw(2);
        check(views.Count == (1, 1) && views.Renderers.All(renderer => renderer.MirrorViews is null), $"{path}: a glass behind the viewer that faces the first adds nothing: {views.Count}");
        facing.Get<Transform3D>().Value = Glass with { Position = Glass.Position + new Vector3(-0.6f, 0.9f, 0.3f) };
        stage.Draw(2);
        check(views.Count == (2, 2), $"{path}: two that are seen are both drawn: {views.Count}");
        facing.Despawn();
        stage.Draw(2);
        check(views.Count == (1, 1), $"{path}: one that is gone is let go of: {views.Count}");

        foreach (var (name, looking) in (ReadOnlySpan<(string, Transform3D)>)
                 [("looks away", Looking(place, place * 2 - toward)), ("is behind it", Looking(Vector3.Transform(new Vector3(0, 0, -2), Glass.Rotation), Glass.Position))])
        {
            stage.Camera.Get<Transform3D>().Value = looking;
            stage.Draw(2);
            check(views.Count.Drawn == 0 && !stage.Renderer.PassesOn.Any(pass => pass.StartsWith("mirrors")), $"{path}: nothing is drawn for a glass while its viewer {name}");
        }
        stage.Camera.Get<Transform3D>().Value = Looking(place, toward);
        mirror.Get<Mirror3D>().Value.Enabled = false;
        stage.Draw(2);
        check(views.Count == (0, 0), $"{path}: nor while it is off, and its view is let go of: {views.Count}");
    }

    private static Stage Room(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, bool mirrored, bool fog)
    {
        var stage = Lighting.Lit(graphics, files, path, out var environment);
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(Ev100);
        if (fog)
        {
            ref var air = ref environment.Get<Environment3D>().Value;
            (air.Fog, air.FogDensity) = (true, FogDensity);
            air.AmbientIntensity = Glow;
        }
        foreach (var (name, place, radius, colour) in Balls)
        {
            var material = stage.Resources.Add(name, new Material { Name = name, Color = new Vector4(0, 0, 0, 1), Emission = colour, Specular = 0, Roughness = 1 });
            var ball = stage.Mesh($"{name} ball", Mesh3D.Sphere(radius, material: material));
            stage.Place(ball, place);
            if (!mirrored) stage.Place(ball, Mirrored(place));
        }
        if (mirrored)
        {
            stage.World.Spawn(Glass, Mirror3D.Of(Width, Height));
            // Behind the glass, where only a view through it would show it.
            var white = stage.Resources.Add("white", new Material { Name = "white", Color = new Vector4(0, 0, 0, 1), Emission = new Vector3(Glow), Specular = 0 });
            stage.Place(stage.Mesh("behind", Mesh3D.Sphere(0.5f, material: white)), Vector3.Transform(new Vector3(0, 0, -0.8f), Glass.Rotation) + Glass.Position);
        }
        return stage;
    }

    /// <summary>Where the glass shows <paramref name="place"/>.</summary>
    private static Vector3 Mirrored(Vector3 place)
    {
        var outward = Vector3.Transform(Vector3.UnitZ, Glass.Rotation);
        return place - 2 * Vector3.Dot(place - Glass.Position, outward) * outward;
    }

    private static Transform3D Looking(Vector3 from, Vector3 toward) => new() { Position = from, Rotation = Transform3D.Facing(toward - from, Vector3.UnitY) ?? Quaternion.Identity };

    /// <summary>The pixels of the glass in both pictures.</summary>
    private static void Compare(byte[] picture, byte[] wanted, in CameraView3D camera, uint width, uint height, string what, Action<bool, string> check)
    {
        var (sum, count, far) = (0.0, 0, 0);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                if (camera.RayThrough(new Vector2(x + 0.5f, y + 0.5f), new Vector2(width, height)) is not var (from, along)) continue;
                var (start, way) = (Vector3.Transform(from - Glass.Position, Quaternion.Conjugate(Glass.Rotation)), Vector3.Transform(along, Quaternion.Conjugate(Glass.Rotation)));
                var at = start - way * (start.Z / way.Z);
                if (start.Z / way.Z >= 0 || MathF.Abs(at.X) > Width * (0.5f - EdgeShare) || MathF.Abs(at.Y) > Height * (0.5f - EdgeShare)) continue;
                var (one, other) = (Pictures.At(picture, width, (x, y)), Pictures.At(wanted, width, (x, y)));
                var apart = Math.Max(Math.Abs(one.R - other.R), Math.Max(Math.Abs(one.G - other.G), Math.Abs(one.B - other.B)));
                (sum, count) = (sum + apart, count + 1);
                if (apart > Far) far++;
            }
        check(count > width * height * LeastShare, $"{what}: over {count} pixels");
        check(Limit.AtMost(sum / count, MeanApart) && Limit.AtMost(far / (double)count, FarShare), $"{what}: {sum / count:F3} apart on the mean, {far} of {count} pixels far");
    }

    private static void Save(byte[] picture, uint width, string name)
    {
        if (Environment.GetEnvironmentVariable("FLUXION_TEST_PICTURES") is { Length: > 0 } folder)
            File.WriteAllBytes(Path.Combine(folder, name.Replace(' ', '-') + ".png"), Fluxion.Image.Image.EncodePng(picture, (int)width, picture.Length / 4 / (int)width));
    }
}
