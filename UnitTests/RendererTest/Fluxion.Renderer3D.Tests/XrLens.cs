// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Plugins.XR;
using Fluxion.Plugins.XR.Testing;
using Fluxion.Renderer3D;
using Fluxion.Rhi;
using Fluxion.Xr;
using Fluxion.Xr.Simulation;

/// <summary>What a headset's lenses hide of the eyes, a wall filling both: none of it shaded but the ring of tiles next to
/// what the eye sees, all of it black and at no depth, what the eye sees as it is without, and nothing hidden on the
/// monitor or with an empty area; through the simulated headset, each eye's area read as the session begins and again
/// when the runtime changes it, and none without the extension.</summary>
static class XrLens
{
    /// <summary>The eyes' side: large enough that most of what the lens hides is tiles hidden with all round them.</summary>
    private const uint Side = 320;
    private const int Frames = 8;
    /// <summary>How far from the lens's edge, in pixels, a pixel's middle must be to be weighed as hidden or seen.</summary>
    private const float EdgeMargin = 1;
    /// <summary>The scales the eyes are drawn at, their own size and the VR preset's upscaled, each with the least share of
    /// the hidden pixels drawn it leaves unshaded: the ring of tiles next to what is seen is shaded, and 0.55 of the
    /// hidden pixels are not at 320 pixels, 0.42 at 224.</summary>
    private static readonly (float Scale, double LeastUnshaded)[] Scales = [(1, 0.5), (QualityPreset3D.Vr.RenderScale, 0.38)];
    /// <summary>How far apart in eight-bit sRGB a seen pixel may be with and without the hidden area.</summary>
    private const int SeenTolerance = 1;
    /// <summary>A grey wall far enough behind the grey box to fill both eyes, lit by the sun from above and in front.</summary>
    private const float WallDistance = 3, WallSide = 16, WallThickness = 0.01f, Grey = 0.8f, BoxSide = 0.3f, SunLux = 2000;
    private static readonly Vector3 BoxPlace = new(0, 0, -1.2f);
    private static readonly Quaternion SunTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 4);
    /// <summary>Where nothing was shaded the surfaces are left at one; the wall and the box are farther than a metre.</summary>
    private const float Unshaded = 1;
    /// <summary>The sides of the polygon of a changed area, as the simulated runtime makes it.</summary>
    private const int ChangedSegments = 8;
    private const int TriangleCorners = 3;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        TheLensesHideTheirAreas(graphics, files, path, check);
        TheHeadsetReadsTheHiddenAreas(graphics, files, path, check);
        AChangedAreaIsReadAgain(graphics, files, path, check);
        WithoutTheExtensionNothingIsHidden(graphics, files, path, check);
    }

    /// <summary>TheLensesHideTheirAreas, NothingIsShadedThere and TheSeenPictureStays: each eye drawn with the simulated
    /// runtime's area for its lens, at its size and upscaled, leaves every hidden pixel black at no depth, most of them
    /// unshaded, and every seen pixel shaded and as without the area; an empty area changes nothing, nor does the area on
    /// the monitor.</summary>
    private static void TheLensesHideTheirAreas(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        HiddenArea3D Area(FieldOfView3D lens)
        {
            var mesh = SimulatedVisibilityMask.Ellipse(Fov(lens)).Hidden;
            var area = new HiddenArea3D();
            area.Set(mesh.Vertices, mesh.Indices);
            return area;
        }
        foreach (var (scale, leastUnshaded) in Scales)
        {
            var (plain, _) = Drawn(graphics, files, path, null, null, scale, read: false);
            var (hidden, read) = Drawn(graphics, files, path, Area(Xr.LeftLens), Area(Xr.RightLens), scale, read: true);
            var (drawn, depths, surfaces, monitor) = read!.Value;
            var at = $"{path}, drawn at {drawn} of {Side}";
            for (var eye = XrHeadset.Left; eye <= XrHeadset.Right; eye++)
            {
                var (name, lens) = eye == XrHeadset.Left ? ("left", Xr.LeftLens) : ("right", Xr.RightLens);
                var (colours, where) = (hidden[eye], Classified(lens, Side));
                int hiddenCount = 0, black = 0, shownBefore = 0, nowhere = 0, apart = 0;
                for (var pixel = 0; pixel < where.Length; pixel++)
                {
                    if (where[pixel] > 0)
                    {
                        hiddenCount++;
                        black += colours[pixel * 4] == 0 && colours[pixel * 4 + 1] == 0 && colours[pixel * 4 + 2] == 0 ? 1 : 0;
                        shownBefore += plain[eye][pixel * 4 + 1] > 0 ? 1 : 0;
                        nowhere += depths[eye][pixel * 4] == 0 ? 1 : 0;
                    }
                    else if (where[pixel] < 0)
                        for (var channel = 0; channel < 3; channel++) apart = Math.Max(apart, Math.Abs(colours[pixel * 4 + channel] - plain[eye][pixel * 4 + channel]));
                }
                var drawnWhere = Classified(lens, drawn);
                int drawnHidden = 0, unshaded = 0, seenUnshaded = 0;
                for (var pixel = 0; pixel < drawnWhere.Length; pixel++)
                {
                    var shaded = surfaces[eye][pixel * 4 + 1] != Unshaded;
                    if (drawnWhere[pixel] > 0) (drawnHidden, unshaded) = (drawnHidden + 1, unshaded + (shaded ? 0 : 1));
                    else if (drawnWhere[pixel] < 0) seenUnshaded += shaded ? 0 : 1;
                }
                check(hiddenCount > 0 && black == hiddenCount && shownBefore == hiddenCount && nowhere == hiddenCount,
                      $"{at}: the {name} eye leaves the {hiddenCount} pixels its lens hides black and at no depth, the wall there without: {black} black, {nowhere} at no depth, {shownBefore} showed it");
                check(seenUnshaded == 0 && Limit.AtLeast((double)unshaded / Math.Max(drawnHidden, 1), leastUnshaded),
                      $"{at}: and of the {drawnHidden} drawn shades {unshaded} not, and every seen pixel: {seenUnshaded} seen left unshaded");
                check(Limit.AtMost(apart, SeenTolerance), $"{at}: the {name} eye shows what it sees as without the hidden area: {apart} apart at the most");
            }
            if (scale != 1) continue;
            var (empty, _) = Drawn(graphics, files, path, new HiddenArea3D(), new HiddenArea3D(), scale, read: false);
            for (var eye = XrHeadset.Left; eye <= XrHeadset.Right; eye++)
                check(empty[eye].AsSpan().SequenceEqual(plain[eye]), $"{at}: an empty hidden area changes nothing in eye {eye}");
            check(monitor[1] > 0 && monitor[(Side * Side - 1) * 4 + 1] > 0, $"{at}: the monitor's picture after the eyes hides nothing in its corners: {monitor[1]}, {monitor[(Side * Side - 1) * 4 + 1]}");
        }
    }

    private readonly record struct Read(uint DrawnSide, float[][] Depths, float[][] Surfaces, byte[] Monitor);

    /// <summary>Both eyes of the wall drawn <see cref="Frames"/> times at <paramref name="scale"/> on a fresh stage with the
    /// hidden areas given, read; and where <paramref name="read"/>, the side they were drawn at, their depth and the
    /// surfaces their shading left, and the monitor's picture drawn after.</summary>
    private static (byte[][] Colours, Read? Read) Drawn(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, HiddenArea3D? left,
                                                        HiddenArea3D? right, float scale, bool read)
    {
        using var stage = Lit(graphics, files, path);
        using var eyes = new Xr.Eyes(graphics.Device, Side);
        var renderer = stage.Renderer;
        renderer.RenderScale = scale;
        for (var frame = 0; frame < Frames; frame++)
        {
            stage.Step();
            renderer.RenderEyes(graphics, eyes.Left with { Hidden = left }, eyes.Right with { Hidden = right }, out _, out _);
        }
        byte[][] colours = [eyes.Read(eyes.Left), eyes.Read(eyes.Right)];
        if (!read) return (colours, null);
        float[] Floats(Texture texture, uint side)
        {
            var floats = new float[side * side * 4];
            renderer.ReadLinear(texture, floats);
            return floats;
        }
        var (drawn, _) = renderer.DrawnSize;
        var depths = new[] { Floats(eyes.Left.Depth, Side), Floats(eyes.Right.Depth, Side) };
        // The left eye's surfaces are read before the monitor's frame draws over them.
        var surfaces = new[] { Floats(renderer.ShadedSurfaces, drawn), Floats(renderer.SecondEye!.ShadedSurfaces, drawn) };
        return (colours, new Read(drawn, depths, surfaces, Xr.Monitor(stage, Side, Side, 1)));
    }

    /// <summary>The grey box before the grey wall, both matte, lit by the sun from above and in front, before a camera
    /// at the origin exposed as set.</summary>
    private static Stage Lit(GraphicsDevice graphics, GameFiles files, GeometryPath3D path)
    {
        var stage = Lighting.Lit(graphics, files, path, out _);
        stage.Camera.Get<Transform3D>().Value.Position = Vector3.Zero;
        var grey = Lighting.Matte(stage, "grey", new Vector4(Grey, Grey, Grey, 1));
        stage.Place(stage.Mesh("grey box", Mesh3D.Box(new Vector3(BoxSide), grey)), BoxPlace);
        stage.Place(stage.Mesh("grey wall", Mesh3D.Box(new Vector3(WallSide, WallSide, WallThickness), grey)), new Vector3(0, 0, -WallDistance));
        stage.World.Spawn(new Transform3D { Rotation = SunTurn }, new DirectionalLight3D { Illuminance = SunLux, Body = CelestialBody3D.None });
        return stage;
    }

    /// <summary>TheHeadsetReadsTheHiddenAreas: the simulated runtime offers each eye's mask, which the headset reads as
    /// the session begins, and the images the runtime shows are black where the lenses hide them and show the wall where
    /// they do not.</summary>
    private static void TheHeadsetReadsTheHiddenAreas(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var run = Shown(graphics, files, path, check, mask: true);
        for (var eye = XrHeadset.Left; eye <= XrHeadset.Right; eye++)
        {
            var wanted = SimulatedVisibilityMask.Ellipse(eye == XrHeadset.Left ? RhiSwapchainImages.TestHeadset.LeftFov : RhiSwapchainImages.TestHeadset.RightFov).Hidden;
            var area = run.Headset.Eye(eye).Hidden;
            check(area is not null && area.Points.SequenceEqual(wanted.Vertices) && area.Corners.SequenceEqual(wanted.Indices),
                  $"{path}: eye {eye} has the hidden area the runtime gives: {area?.Corners.Length / TriangleCorners} triangles of its {wanted.Indices.Length / TriangleCorners}");
            var (hidden, seen) = Seen(graphics, run, eye);
            check(hidden.Black == hidden.Count && seen.Black == 0, $"{path}: and its image is black where the lens hides it and nowhere else: {hidden.Black} of {hidden.Count} and {seen.Black} of {seen.Count}");
        }
    }

    /// <summary>AChangedAreaIsReadAgain: the runtime changes the left eye's mask to none, and then to a coarser polygon's,
    /// telling the session each time: the headset reads it again, and the left image follows it while the right keeps its
    /// own.</summary>
    private static void AChangedAreaIsReadAgain(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var run = Shown(graphics, files, path, check, mask: true);
        var area = run.Headset.Eye(XrHeadset.Left).Hidden!;
        var revision = area.Revision;
        run.Simulated.SetVisibilityMask(XrHeadset.Left, SimulatedVisibilityMask.None);
        run.Frame();
        var (leftHidden, _) = Seen(graphics, run, XrHeadset.Left);
        var (rightHidden, _) = Seen(graphics, run, XrHeadset.Right);
        check(area.IsEmpty && area.Revision > revision && leftHidden.Black == 0 && rightHidden.Black == rightHidden.Count,
              $"{path}: a mask the runtime takes away is read again, the left eye showing the wall where it hid it and the right still black: {leftHidden.Black} and {rightHidden.Black} of {rightHidden.Count} black");
        var coarser = SimulatedVisibilityMask.Ellipse(RhiSwapchainImages.TestHeadset.LeftFov, ChangedSegments);
        run.Simulated.SetVisibilityMask(XrHeadset.Left, coarser);
        run.Frame();
        (leftHidden, _) = Seen(graphics, run, XrHeadset.Left, ChangedSegments);
        check(area.Corners.SequenceEqual(coarser.Hidden.Indices) && leftHidden.Black == leftHidden.Count,
              $"{path}: and one it changes again, the left eye black where the new one hides: {area.Corners.Length / TriangleCorners} triangles, {leftHidden.Black} of {leftHidden.Count} black");
    }

    /// <summary>WithoutTheExtensionNothingIsHidden: a runtime without the visibility mask's extension leaves the eyes
    /// nothing hidden, and their images show the wall in every corner.</summary>
    private static void WithoutTheExtensionNothingIsHidden(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var run = Shown(graphics, files, path, check, mask: false);
        for (var eye = XrHeadset.Left; eye <= XrHeadset.Right; eye++)
        {
            var (hidden, seen) = Seen(graphics, run, eye);
            check(run.Headset.Eye(eye).Hidden is null && hidden.Black == 0 && seen.Black == 0,
                  $"{path}: without the extension eye {eye} hides nothing and shows the wall everywhere: {hidden.Black} of {hidden.Count} black where a lens would hide");
        }
    }

    /// <summary>The red box's headset run, an unlit grey wall behind it, the headset showing the game with the focus.</summary>
    private static Xr.HeadsetRun Shown(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check, bool mask)
    {
        var run = Xr.HeadsetRun.Open(graphics, files, path, check, mask: mask);
        var wall = run.Stage.Resources.Add("lens wall", new Material { Name = "lens wall", Color = new Vector4(Grey, Grey, Grey, 1), Unlit = true });
        run.Stage.Place(run.Stage.Mesh("lens wall", Mesh3D.Box(new Vector3(WallSide, WallSide, WallThickness), wall)), new Vector3(0, 0, -WallDistance));
        run.Frame();
        run.Simulated.Show();
        run.Simulated.Focus();
        for (var frame = 0; frame < Frames; frame++) run.Frame();
        return run;
    }

    /// <summary>How many of the pixels of <paramref name="eye"/>'s image the runtime last showed that a lens of the
    /// simulated runtime's polygon of <paramref name="segments"/> sides hides, and of those it lets be seen, are black.</summary>
    private static ((int Count, int Black) Hidden, (int Count, int Black) Seen) Seen(GraphicsDevice graphics, Xr.HeadsetRun run, int eye,
                                                                                      int segments = SimulatedVisibilityMask.DefaultSegments)
    {
        var side = RhiSwapchainImages.EyeSize;
        var rgba = new byte[side * side * 4];
        graphics.Device.ReadTexture(run.Headset.Eye(eye).Color, rgba);
        var where = Classified(eye == XrHeadset.Left ? Xr.LeftLens : Xr.RightLens, side, segments);
        (int Count, int Black) hidden = default, seen = default;
        for (var pixel = 0; pixel < where.Length; pixel++)
        {
            var black = rgba[pixel * 4] == 0 && rgba[pixel * 4 + 1] == 0 && rgba[pixel * 4 + 2] == 0 ? 1 : 0;
            if (where[pixel] > 0) hidden = (hidden.Count + 1, hidden.Black + black);
            else if (where[pixel] < 0) seen = (seen.Count + 1, seen.Black + black);
        }
        return (hidden, seen);
    }

    /// <summary>Each pixel of an eye <paramref name="side"/> square seen through <paramref name="lens"/>: 1 where its
    /// middle is outside the simulated runtime's polygon of <paramref name="segments"/> sides by
    /// <see cref="EdgeMargin"/> or more, so that the lens hides it; −1 where it is that far inside; 0 between.</summary>
    private static sbyte[] Classified(FieldOfView3D lens, uint side, int segments = SimulatedVisibilityMask.DefaultSegments)
    {
        var ring = SimulatedVisibilityMask.Ellipse(Fov(lens), segments).LineLoop.Vertices;
        var (left, right, up, down) = (MathF.Tan(lens.Left), MathF.Tan(lens.Right), MathF.Tan(lens.Up), MathF.Tan(lens.Down));
        var points = ring.Select(point => new Vector2((point.X - left) / (right - left), (up - point.Y) / (up - down)) * side).ToArray();
        var middle = points.Aggregate(Vector2.Zero, (sum, point) => sum + point) / points.Length;
        var result = new sbyte[side * side];
        for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
            {
                var place = new Vector2(x + 0.5f, y + 0.5f);
                var outside = float.MinValue;
                for (var corner = 0; corner < points.Length; corner++)
                {
                    var (from, to) = (points[corner], points[(corner + 1) % points.Length]);
                    var across = Vector2.Normalize(new Vector2(to.Y - from.Y, from.X - to.X));
                    if (Vector2.Dot(across, middle - from) > 0) across = -across;
                    outside = MathF.Max(outside, Vector2.Dot(across, place - from));
                }
                result[y * side + x] = (sbyte)(outside >= EdgeMargin ? 1 : outside <= -EdgeMargin ? -1 : 0);
            }
        return result;
    }

    private static Fovf Fov(FieldOfView3D lens) => new() { AngleLeft = lens.Left, AngleRight = lens.Right, AngleUp = lens.Up, AngleDown = lens.Down };
}
