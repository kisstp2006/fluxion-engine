// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Plugins.XR;
using Fluxion.Plugins.XR.Testing;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;
using Fluxion.Rhi;
using Fluxion.Xr;
using Fluxion.Xr.Simulation;

/// <summary>Two eyes drawn as a headset asks: an eye's off-axis projection meeting its field of view's edges, each eye
/// seeing a box from its own place and leaving its depth beside its colour, the two eyes showing a lit box alike,
/// exposed as set or metered, under one sky and through one fog grid, and without depth of field, motion blur or a lens, the
/// VR preset holding its floor, and the box drawn through the simulated headset into the images its runtime shows, the
/// frame timed on the GPU.</summary>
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
    private const float MatrixTolerance = 1e-5f, DepthTolerance = 1e-4f, PixelTolerance = 0.75f, PlaceTolerance = 1e-5f;
    /// <summary>How far apart in eight-bit sRGB the eyes may show the same lit face, the dither aside.</summary>
    private const int ColourTolerance = 4;
    private const int AgreeingFrames = 16;
    /// <summary>The headset's frames while it is not visible, and while it shows the box.</summary>
    private const int HiddenFrames = 3, ShownFrames = 3;
    /// <summary>The frames drawn before the headset's own frames are weighed, more than the 120 with no new pipeline
    /// after which the device stores its pipelines, once; and how many are weighed.</summary>
    private const int WarmFrames = 130, SteadyFrames = 100;
    private const float FrameSeconds = 1f / 30;
    /// <summary>The window the left eye is mirrored into, and how near the box must be to where the eye's picture,
    /// scaled and centred, puts it.</summary>
    private const uint WindowWidth = 256, WindowHeight = 192;
    private const float MirrorTolerance = 1.5f, MirrorPlaceTolerance = 1e-4f;
    /// <summary>A pixel of the window's bar beside the mirrored eye.</summary>
    private static readonly (int X, int Y) BarPixel = (5, 96);
    private const float BoxSide = 0.1f, BoxThickness = 0.001f, GreySide = 0.3f, Grey = 0.8f, SunLux = 2000;
    private static readonly Vector3 RedPlace = new(0, 0, -0.6f), GreyPlace = new(0, 0, -1.2f);
    /// <summary>A point of the sky, far beyond the grey box up and to the right, that both eyes see the same way.</summary>
    private static readonly Vector3 SkyPoint = new(3000, 4000, -10000);
    /// <summary>The passes that work out the fog's cells, which a second eye integrates from its owner's.</summary>
    private static readonly string[] FogCellPasses = ["fog reach", "fog cells"];
    /// <summary>A box of fog round the eyes and the grey box, and the frames its cells gather over.</summary>
    private const float FogSide = 3, FogDensity = 0.5f;
    private static readonly Vector3 FogMiddle = new(0, 0, -1);
    private const int FogFrames = 32;
    /// <summary>A small thick puff of fog near the eyes, up and to the right of the grey box, before a wall far behind
    /// it: what each eye sees of the puff is as far apart as the puff is near.</summary>
    private const float PuffSide = 0.2f, PuffDensity = 12;
    private static readonly Vector3 PuffPlace = new(0.2f, 0.15f, -0.6f), FarWallPlace = new(0, 0, -5), FarWallSize = new(12, 12, 0.1f);
    /// <summary>A shadowed lamp whose light reaches no farther than the strip only the right eye sees, to its right: 0.19 m
    /// outside the left eye's frustum and 0.16 m inside the right's.</summary>
    private static readonly Vector3 StripLampPlace = new(2.3f, 0, -2);
    private const float StripLampRange = 0.12f;
    /// <summary>How far apart in eight-bit sRGB an eye may show the fog integrated from the cells both read and from cells
    /// of its own, at the most and on the mean over the picture: 4 and 0.33 measured on every backend, at the puff's rim.</summary>
    private const int SharedFogMost = 5;
    private const double SharedFogMean = 0.38;
    /// <summary>A lamp before the wall, up and beside the grey box; and how far apart an eye may show the shadows both read and
    /// its own, at a shadow's edge and on the mean: two pictures of its own are 12 and 0.45 apart, by the noise that softens them.</summary>
    private static readonly Vector3 ShadowLampPlace = new(-0.6f, 0.6f, -0.6f);
    private const int SharedShadowsMost = 24;
    private const double SharedShadowsMean = 0.5;
    /// <summary>A red light behind the head, in nits, at an exposure that shows it near white; the box of the probe that sees it on
    /// its far wall; and how near, in pixels, its mirror image must be to where the box puts it: a texel of a face of the
    /// probe is a pixel and a half of an eye.</summary>
    private const float PatchNits = 200, PatchEv100 = 7, PatchSide = 1, MirrorRoughness = 0.02f, ProbePixelTolerance = 2;
    private static readonly Vector3 PatchPlace = new(0.4f, 0.3f, 2.5f), ProbeHalf = new(3, 3, 2.5f);
    /// <summary>The passes that make the sky a second eye reads from its owner.</summary>
    private static readonly string[] OwnersSkyPasses =
        ["sky transmittance", "sky multiple scattering", "sky view", "cloud noise", "sky environment", "sky environment mips", "sky environment filter"];
    /// <summary>An unlit mid-grey wall behind the red box, linear, which an eye encoded twice would show far lighter, and
    /// a point on it away from the box.</summary>
    private const float WallGrey = 0.2f, WallSide = 4;
    private static readonly Vector3 WallPlace = new(0, 0, -2), WallPoint = new(0.6f, 0.6f, -2);
    /// <summary>The least and the most a mid-tone shows as in eight-bit sRGB.</summary>
    private const int LeastMidTone = 30, MostMidTone = 225;
    /// <summary>The sun's way: down and away from the eyes, so it lights the box from above and in front.</summary>
    private static readonly Quaternion SunTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 4);
    /// <summary>The camera's steps sideways while the eyes are drawn with and without depth of field, motion blur and a lens, how
    /// far each goes, the focus nearer than the box, and how far apart the two may show any channel.</summary>
    private const int MovingFrames = 8;
    private const float MovingStep = 0.05f, NearFocus = 0.3f;
    private const int EffectTolerance = 1;
    /// <summary>A lens that blurs what is out of focus by pixels even through an eye's wide field of view, the default's
    /// blurring the box by less than a tenth of one: a wide aperture and a film ten times a full frame's height.</summary>
    private const float WideAperture = 1, LargeFilm = 0.24f;
    /// <summary>The least share of the headset's size the VR preset draws at.</summary>
    private const float LeastVrScale = 0.7f;

    /// <summary>The pixel, from the top left, where <paramref name="point"/> lands for an eye at <paramref name="eye"/>
    /// looking down −z through <paramref name="lens"/>.</summary>
    public static Vector2 Expected(Vector3 point, Vector3 eye, FieldOfView3D lens)
    {
        var tanX = (point.X - eye.X) / (eye.Z - point.Z);
        var tanY = (point.Y - eye.Y) / (eye.Z - point.Z);
        var (tanLeft, tanRight, tanUp, tanDown) = (MathF.Tan(lens.Left), MathF.Tan(lens.Right), MathF.Tan(lens.Up), MathF.Tan(lens.Down));
        return new Vector2((tanX - tanLeft) / (tanRight - tanLeft) * EyeSide, (tanUp - tanY) / (tanUp - tanDown) * EyeSide);
    }

    /// <summary>The mean of the centres of the red pixels of an eight-bit RGBA picture <paramref name="width"/> pixels
    /// across and <paramref name="height"/> down, square where no height is given; not a number where none is red.</summary>
    public static Vector2 RedMiddle(byte[] rgba, uint width, uint? height = null)
    {
        var (sum, count) = (Vector2.Zero, 0);
        for (var y = 0; y < (height ?? width); y++)
            for (var x = 0; x < width; x++)
            {
                var at = (y * (int)width + x) * 4;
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

    /// <summary>TheMirrorKeepsItsShape: the left eye's place in the window is the largest rectangle of its shape centred
    /// there, and empty where the window or the eye has no area.</summary>
    public static void TheMirrorKeepsItsShape(Action<bool, string> check)
    {
        ReadOnlySpan<(uint Width, uint Height, uint EyeWidth, uint EyeHeight, Viewport Wanted)> cases =
        [
            (256, 192, 160, 160, new Viewport(32, 0, 192, 192)),
            (100, 400, 160, 200, new Viewport(0, 137.5f, 100, 125)),
            (0, 0, 160, 160, default),
            (256, 192, 0, 0, default),
        ];
        foreach (var (width, height, eyeWidth, eyeHeight, wanted) in cases)
        {
            var place = SceneRenderer3D.MirrorPlace(width, height, eyeWidth, eyeHeight);
            var apart = MathF.Max(MathF.Max(MathF.Abs(place.X - wanted.X), MathF.Abs(place.Y - wanted.Y)),
                                  MathF.Max(MathF.Abs(place.Width - wanted.Width), MathF.Abs(place.Height - wanted.Height)));
            check(Limit.AtMost(apart, MirrorPlaceTolerance),
                  $"a {eyeWidth} by {eyeHeight} eye in a {width} by {height} window is shown at ({place.X}, {place.Y}), {place.Width} by {place.Height}, not ({wanted.X}, {wanted.Y}), {wanted.Width} by {wanted.Height}");
        }
    }

    /// <summary>TheVrPresetHoldsTheFloor: the preset both eyes start from in a headset draws at seven tenths of its size
    /// or more, with soft shadows, and leaves the screen's light and reflections out.</summary>
    public static void TheVrPresetHoldsTheFloor(Action<bool, string> check)
    {
        var vr = QualityPreset3D.Vr;
        check(Limit.AtLeast(vr.RenderScale, LeastVrScale) && vr.ShadowFilter == ShadowFilter3D.Soft && !vr.ScreenLight && !vr.ScreenReflections,
              $"the VR preset draws at {vr.RenderScale} of the headset's size, its shadows {vr.ShadowFilter}, the screen's light {vr.ScreenLight} and reflections {vr.ScreenReflections}");
    }

    /// <param name="only">The one part to run, by its name; all of them where none is given.</param>
    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check, string? only = null)
    {
        Action<GraphicsDevice, GameFiles, GeometryPath3D, Action<bool, string>>[] parts =
            [ViewInBothEyes, EachEyeSeesFromItsOwnPlace, TheEyesAgree, TheEyesShareTheSky, TheEyesShareTheFog, TheEyesShareTheShadows, TheEyesShowTheProbes, XrScreenLight.ScreenLight, StereoLeavesOutFocusAndBlur, TheEyesAreUpscaled, TheMirrorShowsTheLeftEye, Headset];
        foreach (var part in parts.Where(part => only is null || part.Method.Name.Equals(only, StringComparison.OrdinalIgnoreCase)))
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
        using var stage = RedBox(graphics, files, path);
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
            using var stage = LitBox(graphics, files, path);
            if (metered) stage.Camera.Get<Exposure3D>().Value = new Exposure3D { Metering = Metering3D.Average, Local = false, AdaptToBright = 4, AdaptToDark = 4 };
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
            if (metered) continue;
            // The eye's sRGB image holds what the monitor's eight-bit picture of the same view shows, encoded once.
            var monitor = Monitor(stage, EyeSide, EyeSide, AgreeingFrames);
            var middle = ((int)EyeSide / 2 * (int)EyeSide + (int)EyeSide / 2) * 4;
            apart = 0;
            for (var channel = 0; channel < 3; channel++) apart = Math.Max(apart, Math.Abs(left[leftIndex + channel] - monitor[middle + channel]));
            check(Limit.AtMost(apart, ColourTolerance),
                  $"{path}: the left eye shows the lit box as the monitor does: ({left[leftIndex]}, {left[leftIndex + 1]}, {left[leftIndex + 2]}) and ({monitor[middle]}, {monitor[middle + 1]}, {monitor[middle + 2]})");
        }
    }

    /// <summary>TheEyesShareTheSky: under a clear sky the second eye reads its owner's sky lookups, environment and atlas,
    /// runs none of the passes that make them and keeps only its aerial perspective apart, and both eyes show the lit box
    /// and the sky alike.</summary>
    private static void TheEyesShareTheSky(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = LitBox(graphics, files, path, sky: true);
        using var eyes = new Eyes(graphics.Device);
        // The sky is made in the first frame, and rests for as long as nothing in it changes.
        Draw(stage, eyes, 1, out _, out _);
        var madeAtFirst = stage.Renderer.PassesOn.Contains("sky view");
        var made = (stage.Renderer.SecondEye?.PassesOn ?? []).Intersect(OwnersSkyPasses).ToList();
        Draw(stage, eyes, AgreeingFrames, out _, out _);
        var (sky, second) = (stage.Renderer.Sky, stage.Renderer.SecondEye?.Sky);
        check(second is not null && second.SkyViewLut == sky.SkyViewLut && second.TransmittanceLut == sky.TransmittanceLut && second.Atlas == sky.Atlas
              && second.Block.AerialTop != sky.Block.AerialTop,
              $"{path}: the second eye reads its owner's sky, its aerial perspective in a row of its own: {second?.Block.AerialTop} and {sky.Block.AerialTop}");
        var secondOn = stage.Renderer.SecondEye?.PassesOn.ToList() ?? [];
        made.AddRange(secondOn.Intersect(OwnersSkyPasses));
        check(madeAtFirst && secondOn.Contains("aerial perspective") && made.Count == 0,
              $"{path}: the second eye makes its aerial perspective but none of the sky its owner makes: {string.Join(", ", made)}");
        var (left, right) = (eyes.Read(eyes.Left), eyes.Read(eyes.Right));
        foreach (var (what, point) in (ReadOnlySpan<(string, Vector3)>)[("lit box", GreyPlace), ("sky", SkyPoint)])
        {
            var (leftAt, rightAt) = (Expected(point, LeftPlace, LeftLens), Expected(point, RightPlace, RightLens));
            var (inLeft, inRight) = (Pictures.At(left, EyeSide, ((int)leftAt.X, (int)leftAt.Y)), Pictures.At(right, EyeSide, ((int)rightAt.X, (int)rightAt.Y)));
            var apart = Math.Max(Math.Abs(inLeft.R - inRight.R), Math.Max(Math.Abs(inLeft.G - inRight.G), Math.Abs(inLeft.B - inRight.B)));
            check(inLeft.B is >= LeastMidTone and <= MostMidTone && Limit.AtMost(apart, ColourTolerance),
                  $"{path}: under the sky the eyes show the {what} alike: {inLeft} and {inRight}");
        }
    }

    /// <summary>TheEyesShareTheFog: in a box of fog lit by a sun whose shadow the grey box casts through it, with a small
    /// thick puff near the eyes before a far wall and a shadowed lamp only the right eye sees, the second eye integrates
    /// its owner's cells along its own view and works out none; the cells both eyes read are wider than an eye's own and
    /// as fine, worked out to their end, and shadowed from the lamp; the eyes show the lit box through the fog alike; and
    /// each eye, the puff where that eye sees it, shows the fog as it does from cells of its own, within
    /// <see cref="SharedFogMost"/> and <see cref="SharedFogMean"/>.</summary>
    private static void TheEyesShareTheFog(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var (ownLeft, ownRight, ownCells) = FoggyEyes(graphics, files, path, shared: false, out _, out var ownViews);
        var (left, right, cells) = FoggyEyes(graphics, files, path, shared: true, out var passes, out var views);
        var (ownersOn, secondOn) = passes;
        var run = secondOn.Intersect(FogCellPasses).ToList();
        check(ownersOn.Contains("fog cells") && ownersOn.Contains("fog integration") && secondOn.Contains("fog integration") && secondOn.Contains("fog") && run.Count == 0,
              $"{path}: the second eye integrates its owner's cells along its own view and works out none: {string.Join(", ", run)}");
        check(cells.Across > ownCells.Across && cells.Down == ownCells.Down && !ownersOn.Contains("fog reach"),
              $"{path}: the grid both eyes read is wider than an eye's own and as fine, worked out to its end: {cells} cells, an eye's own {ownCells}");
        check(views > ownViews, $"{path}: the cells both eyes read are shadowed from a lamp only the right eye sees: {views} shadow views, {ownViews} for the left eye's own");
        var (leftAt, rightAt) = (Expected(GreyPlace, LeftPlace, LeftLens), Expected(GreyPlace, RightPlace, RightLens));
        var (inLeft, inRight) = (Pictures.At(left, EyeSide, ((int)leftAt.X, (int)leftAt.Y)), Pictures.At(right, EyeSide, ((int)rightAt.X, (int)rightAt.Y)));
        var apart = Math.Max(Math.Abs(inLeft.R - inRight.R), Math.Max(Math.Abs(inLeft.G - inRight.G), Math.Abs(inLeft.B - inRight.B)));
        check(inLeft.G is >= LeastMidTone and <= MostMidTone && Limit.AtMost(apart, ColourTolerance),
              $"{path}: through the fog the eyes show the lit box alike: {inLeft} and {inRight}");
        foreach (var (eye, shared, own) in (ReadOnlySpan<(string, byte[], byte[])>)[("left", left, ownLeft), ("right", right, ownRight)])
        {
            var (most, mean) = Apart(shared, own);
            check(Limit.AtMost(most, SharedFogMost) && Limit.AtMost(mean, SharedFogMean),
                  $"{path}: the {eye} eye shows the fog through the grid both read as through its own: {most} apart at the most, {mean:F3} on the mean");
        }
    }

    /// <summary>How far apart two pictures' colours are, at the most and on the mean.</summary>
    private static (int Most, double Mean) Apart(byte[] picture, byte[] other)
    {
        var (most, sum) = (0, 0L);
        for (var at = 0; at < picture.Length; at++)
        {
            if (at % 4 == 3) continue;
            var difference = Math.Abs(picture[at] - other[at]);
            (most, sum) = (Math.Max(most, difference), sum + difference);
        }
        return (most, sum / (picture.Length * 0.75));
    }

    /// <summary>TheEyesShareTheShadows: a grey box, just moved, casting a sun's and a lamp's shadows on a wall, beside a lamp
    /// only the right eye sees: the second eye draws no shadow and lights with its owner's; each eye shows the picture it
    /// does from shadows of its own, within <see cref="SharedShadowsMost"/> and <see cref="SharedShadowsMean"/>, and shows
    /// it again when it has gone back to its owner's.</summary>
    private static void TheEyesShareTheShadows(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lighting.Lit(graphics, files, path, out _, FrameSeconds);
        stage.Camera.Get<Transform3D>().Value.Position = Vector3.Zero;
        var grey = Lighting.Matte(stage, "grey", new Vector4(Grey, Grey, Grey, 1));
        var box = stage.Place(stage.Mesh("grey box", Mesh3D.Box(new Vector3(GreySide), grey)), GreyPlace);
        stage.Place(stage.Mesh("near wall", Mesh3D.Box(new Vector3(WallSide, WallSide, BoxThickness), grey)), WallPlace);
        stage.World.Spawn(new Transform3D { Rotation = SunTurn }, new DirectionalLight3D { Illuminance = SunLux }, new Shadow3D());
        stage.World.Spawn(Transform3D.At(ShadowLampPlace), new PointLight3D { Intensity = SunLux, Range = WallSide }, new Shadow3D());
        stage.World.Spawn(Transform3D.At(StripLampPlace), new PointLight3D { Intensity = SunLux, Range = StripLampRange }, new Shadow3D());
        using var eyes = new Eyes(graphics.Device);
        (byte[] Left, byte[] Right) Seen(bool shared)
        {
            stage.Renderer.ShareShadows = shared;
            Draw(stage, eyes, FogFrames, out _, out _);
            return (eyes.Read(eyes.Left), eyes.Read(eyes.Right));
        }
        Draw(stage, eyes, FogFrames, out _, out _);
        box.Get<Transform3D>().Value.Position = GreyPlace + new Vector3(MovingStep, 0, 0);
        var first = Seen(true);
        var drawn = stage.Renderer.SecondEye?.PassesOn.Where(pass => pass.Contains("shadow")).ToList() ?? [];
        var (views, secondViews) = (stage.Renderer.ShadowViews, stage.Renderer.SecondEye?.ShadowViews);
        check(views > 0 && !drawn.Contains("shadows") && !drawn.Contains("still shadows") && secondViews == 0,
              $"{path}: the second eye draws no shadow of its own: {string.Join(", ", drawn)}; {views} views and {secondViews}");
        var own = Seen(false);
        check(stage.Renderer.ShadowViews < views && stage.Renderer.SecondEye?.ShadowViews > 0,
              $"{path}: each eye plans what it sees when it draws its own: {stage.Renderer.ShadowViews} and {stage.Renderer.SecondEye?.ShadowViews} views, {views} for both");
        var again = Seen(true);
        foreach (var (eye, what, shared, alone) in (ReadOnlySpan<(string, string, byte[], byte[])>)[
                     ("left", "", first.Left, own.Left), ("right", "", first.Right, own.Right), ("left", " again", again.Left, own.Left), ("right", " again", again.Right, own.Right)])
        {
            var (most, mean) = Apart(shared, alone);
            check(Limit.AtMost(most, SharedShadowsMost) && Limit.AtMost(mean, SharedShadowsMean),
                  $"{path}: the {eye} eye shows the shadows both read{what} as it does its own: {most} apart at the most, {mean:F3} on the mean");
        }
    }

    /// <summary>Both eyes' pictures of the grey box in a box of fog after <see cref="FogFrames"/> frames, their fog
    /// integrated from the owner's cells and lit as its shadows say where <paramref name="shared"/>, each its own where not; the
    /// owner's cells, the passes the owner and the second eye ran last, and the owner's shadow views.</summary>
    private static (byte[] Left, byte[] Right, (uint Across, uint Down) Cells) FoggyEyes(GraphicsDevice graphics, GameFiles files, GeometryPath3D path,
        bool shared, out (List<string> Owner, List<string> Second) passes, out int shadowViews)
    {
        using var stage = Lighting.Lit(graphics, files, path, out _, FrameSeconds);
        stage.Renderer.ShareFogGrid = stage.Renderer.ShareShadows = shared;
        stage.Camera.Get<Transform3D>().Value.Position = Vector3.Zero;
        var grey = Lighting.Matte(stage, "grey", new Vector4(Grey, Grey, Grey, 1));
        stage.Place(stage.Mesh("grey box", Mesh3D.Box(new Vector3(GreySide), grey)), GreyPlace);
        stage.World.Spawn(new Transform3D { Rotation = SunTurn }, new DirectionalLight3D { Illuminance = SunLux }, new Shadow3D());
        stage.Place(stage.Mesh("far wall", Mesh3D.Box(FarWallSize, grey)), FarWallPlace);
        stage.World.Spawn(Transform3D.At(FogMiddle), new FogVolume3D { Size = new Vector3(FogSide), Density = FogDensity });
        stage.World.Spawn(Transform3D.At(PuffPlace), new FogVolume3D { Size = new Vector3(PuffSide), Density = PuffDensity });
        stage.World.Spawn(Transform3D.At(StripLampPlace), new PointLight3D { Range = StripLampRange }, new Shadow3D());
        using var eyes = new Eyes(graphics.Device);
        Draw(stage, eyes, FogFrames, out _, out _);
        passes = (stage.Renderer.PassesOn.ToList(), stage.Renderer.SecondEye?.PassesOn.ToList() ?? []);
        shadowViews = stage.Renderer.ShadowViews;
        return (eyes.Read(eyes.Left), eyes.Read(eyes.Right), stage.Renderer.Fog.WorkedCells);
    }

    /// <summary>The matte grey box lit by the sun from above and in front, before a camera at the origin exposed as set;
    /// under a clear sky whose sun it is where <paramref name="sky"/>.</summary>
    private static Stage LitBox(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, bool sky = false)
    {
        var stage = Lighting.Lit(graphics, files, path, out _, FrameSeconds);
        stage.Camera.Get<Transform3D>().Value.Position = Vector3.Zero;
        var grey = Lighting.Matte(stage, "grey", new Vector4(Grey, Grey, Grey, 1));
        stage.Place(stage.Mesh("grey box", Mesh3D.Box(new Vector3(GreySide), grey)), GreyPlace);
        stage.World.Spawn(new Transform3D { Rotation = SunTurn },
            new DirectionalLight3D { Illuminance = SunLux, Body = sky ? CelestialBody3D.Sun : CelestialBody3D.None });
        if (sky) stage.World.Spawn(Sky3D.Clear);
        return stage;
    }

    /// <summary>TheEyesShowTheProbes: a mirror wall ahead shows each eye the red light behind the head where a reflection
    /// probe's box puts it for that eye's own place, as bright in both; with the shadows shared, when the second eye lights
    /// with its owner's lamps and probes, and not, when it gathers them itself; from a probe captured once and from one drawn
    /// again each frame. Without a probe the wall shows none of it.</summary>
    private static void TheEyesShowTheProbes(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var (update, shared) in (ReadOnlySpan<(ProbeUpdate3D?, bool)>)[(null, true), (ProbeUpdate3D.Once, true), (ProbeUpdate3D.Once, false), (ProbeUpdate3D.Realtime, true)])
        {
            using var stage = Lighting.Lit(graphics, files, path, out _, FrameSeconds);
            stage.Camera.Get<Transform3D>().Value.Position = Vector3.Zero;
            stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(PatchEv100);
            stage.Renderer.ShareShadows = shared;
            var metal = stage.Resources.Add("mirror", new Material { Name = "mirror", Color = Vector4.One, Metallic = 1, Roughness = MirrorRoughness });
            var glow = stage.Resources.Add("glow", new Material { Name = "glow", Color = new Vector4(0, 0, 0, 1), Emission = new Vector3(PatchNits, 0, 0), Specular = 0, Roughness = 1 });
            stage.Place(stage.Mesh("mirror wall", Mesh3D.Box(new Vector3(WallSide, WallSide, BoxThickness), metal)), WallPlace);
            stage.Place(stage.Mesh("patch", Mesh3D.Box(new Vector3(PatchSide, PatchSide, BoxThickness), glow)), PatchPlace);
            if (update is { } given) stage.World.Spawn(Transform3D.At(Vector3.Zero), new ReflectionProbe3D { Extents = ProbeHalf, Update = given, BlendDistance = 0 });
            using var eyes = new Eyes(graphics.Device);
            Draw(stage, eyes, AgreeingFrames, out _, out _);
            if (!shared)
            {
                // Another size takes the place of what both eyes read, while they are drawn.
                (stage.Renderer.ReflectionProbeSize, stage.Renderer.MostReflectionProbes) = (128, 20);
                Draw(stage, eyes, AgreeingFrames, out _, out _);
            }
            var (left, right) = (eyes.Read(eyes.Left), eyes.Read(eyes.Right));
            var (leftAt, rightAt) = (RedMiddle(left, EyeSide), RedMiddle(right, EyeSide));
            var what = $"{path}, a probe captured {update?.ToString() ?? "never"}, shadows {(shared ? "shared" : "of each eye")}";
            if (update is null)
            {
                check(float.IsNaN(leftAt.X) && float.IsNaN(rightAt.X), $"{what}: the mirror shows no patch: {leftAt} and {rightAt}");
                continue;
            }
            var mirrored = PatchPlace with { Z = 2 * WallPlace.Z - PatchPlace.Z };
            var (leftWanted, rightWanted) = (Expected(mirrored, LeftPlace, LeftLens), Expected(mirrored, RightPlace, RightLens));
            check(Limit.AtMost(Vector2.Distance(leftAt, leftWanted), ProbePixelTolerance), $"{what}: the mirror shows the left eye the patch at {leftAt}, not {leftWanted}");
            check(Limit.AtMost(Vector2.Distance(rightAt, rightWanted), ProbePixelTolerance), $"{what}: and the right eye at {rightAt}, not {rightWanted}");
            var (inLeft, inRight) = (Pictures.At(left, EyeSide, ((int)leftWanted.X, (int)leftWanted.Y)), Pictures.At(right, EyeSide, ((int)rightWanted.X, (int)rightWanted.Y)));
            check(Limit.AtMost(Math.Abs(inLeft.R - inRight.R), ColourTolerance), $"{what}: as bright in both: {inLeft} and {inRight}");
        }
    }

    /// <summary>StereoLeavesOutFocusAndBlur: the lit box seen by a camera stepping sideways shows in each eye as it does
    /// without a focus nearer than the box and motion blur on the camera, which a headset's eyes leave out.</summary>
    private static void StereoLeavesOutFocusAndBlur(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var (plainLeft, plainRight) = Moving(graphics, files, path, effects: false);
        var (effectLeft, effectRight) = Moving(graphics, files, path, effects: true);
        foreach (var (eye, plain, effected) in (ReadOnlySpan<(string, byte[], byte[])>)[("left", plainLeft, effectLeft), ("right", plainRight, effectRight)])
        {
            var (apart, at) = (0, 0);
            for (var channel = 0; channel < plain.Length; channel++)
            {
                var difference = Math.Abs(plain[channel] - effected[channel]);
                if (difference > apart) (apart, at) = (difference, channel);
            }
            var (across, down) = (at / 4 % (int)EyeSide, at / 4 / (int)EyeSide);
            check(Limit.AtMost(apart, EffectTolerance),
                  $"{path}: the {eye} eye shows the moving box without depth of field, motion blur or a lens: {apart} apart at ({across}, {down}), channel {at % 4}");
        }
    }

    /// <summary>TheEyesAreUpscaled: under the VR preset both eyes of a camera that leaves its jitter off are drawn at the
    /// preset's share of the eye's size and upscaled, while the same camera on the monitor is drawn at its full size.</summary>
    private static void TheEyesAreUpscaled(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        // Lit, as a debug view is drawn at the picture's size.
        using var stage = LitBox(graphics, files, path);
        stage.Camera.Get<Camera3D>().Value.Jitter = false;
        stage.Renderer.Use(QualityPreset3D.Vr);
        stage.Renderer.Antialiasing = Antialiasing3D.Temporal;
        using var eyes = new Eyes(graphics.Device);
        Draw(stage, eyes, 1, out _, out _);
        var side = (uint)MathF.Round(EyeSide * QualityPreset3D.Vr.RenderScale);
        var (left, right) = (stage.Renderer.DrawnSize, stage.Renderer.SecondEye?.DrawnSize);
        check(left == (side, side) && right == (side, side),
              $"{path}: an unjittered camera's {EyeSide} pixel eyes are drawn at {left} and {right}, the VR preset's {side}, and upscaled");
        Monitor(stage, EyeSide, EyeSide, 1);
        check(stage.Renderer.DrawnSize == (EyeSide, EyeSide), $"{path}: on the monitor the same camera is drawn at its full size: {stage.Renderer.DrawnSize}");
    }

    /// <summary>Both eyes' pictures of the lit box after the camera stepped sideways <see cref="MovingFrames"/> times, on a
    /// fresh stage, with a near focus, motion blur and a lens on the camera where <paramref name="effects"/> asks.</summary>
    private static (byte[] Left, byte[] Right) Moving(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, bool effects)
    {
        using var stage = LitBox(graphics, files, path);
        // The lens alike on both stages, its shutter open the whole frame: under a fixed exposure only the depth of
        // field and the motion blur read it.
        stage.Camera.Get<Camera3D>().Value.Aperture = WideAperture;
        stage.Camera.Get<Camera3D>().Value.Shutter = FrameSeconds;
        if (effects)
        {
            stage.Camera.Add(new DepthOfField3D { FocusDistance = NearFocus, SensorHeight = LargeFilm });
            stage.Camera.Add(new MotionBlur3D());
            stage.Camera.Add(new Lens3D { Vignette = 1, FilmGrain = 1, ChromaticAberration = 0.1f, Distortion = 0.5f, Sharpen = 1, Flare = 1 });
        }
        using var eyes = new Eyes(graphics.Device);
        for (var frame = 0; frame < MovingFrames; frame++)
        {
            stage.Camera.Get<Transform3D>().Value.Position = new Vector3(frame * MovingStep, 0, 0);
            Draw(stage, eyes, 1, out _, out _);
        }
        return (eyes.Read(eyes.Left), eyes.Read(eyes.Right));
    }

    /// <summary>The stage's world drawn <paramref name="frames"/> times as the monitor shows it, into an eight-bit picture
    /// <paramref name="width"/> by <paramref name="height"/>, read back.</summary>
    internal static byte[] Monitor(Stage stage, uint width, uint height, int frames)
    {
        var device = stage.Graphics.Device;
        var window = device.CreateTexture(new TextureDesc
        {
            Width = width, Height = height, Format = Format.Rgba8Unorm, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "monitor");
        try
        {
            var target = new RenderTarget(default, window, width, height, Color4.Black);
            for (var frame = 0; frame < frames; frame++)
            {
                stage.Step();
                stage.Renderer.Render(stage.Graphics, target);
            }
            var rgba = new byte[width * height * 4];
            device.ReadTexture(window, rgba);
            return rgba;
        }
        finally
        {
            device.Destroy(window);
        }
    }

    /// <summary>TheMirrorShowsTheLeftEye: while mirroring, the window shows the left eye last drawn, toned at the size the
    /// window shows it, the window's height, and centred between black bars, a mid-grey wall in the colour the eye shows
    /// it; without, the world as before, from the camera's own place.</summary>
    private static void TheMirrorShowsTheLeftEye(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = RedBox(graphics, files, path);
        var wall = stage.Resources.Add("wall", new Material { Name = "wall", Color = new Vector4(WallGrey, WallGrey, WallGrey, 1), Unlit = true });
        stage.Place(stage.Mesh("wall", Mesh3D.Box(new Vector3(WallSide, WallSide, BoxThickness), wall)), WallPlace);
        using var eyes = new Eyes(graphics.Device);
        var window = graphics.Device.CreateTexture(new TextureDesc
        {
            Width = WindowWidth, Height = WindowHeight, Format = Format.Rgba8Unorm, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "mirroring window");
        try
        {
            var target = new RenderTarget(default, window, WindowWidth, WindowHeight, Color4.Black);
            var rgba = new byte[WindowWidth * WindowHeight * 4];
            // As the plugin's frames go: the window, then the eyes, then the window again.
            stage.Renderer.Mirroring = true;
            stage.Renderer.Render(graphics, target);
            Draw(stage, eyes, 1, out _, out _);
            stage.Renderer.Render(graphics, target);
            graphics.Device.ReadTexture(window, rgba);
            var picture = graphics.Device.InfoOf(stage.Renderer.MirrorPicture);
            check(picture.Width == WindowHeight && picture.Height == WindowHeight,
                  $"{path}: the mirror is toned at the size the window shows it, {WindowHeight} square, not {picture.Width} by {picture.Height}");
            var scale = (float)WindowHeight / EyeSide;
            var mirrored = Expected(RedPlace, LeftPlace, LeftLens) * scale + new Vector2((WindowWidth - EyeSide * scale) / 2, 0);
            var seen = RedMiddle(rgba, WindowWidth, WindowHeight);
            check(Limit.AtMost(Vector2.Distance(seen, mirrored), MirrorTolerance), $"{path}: the window mirrors the left eye, the box at {seen}, not {mirrored}");
            var bar = Pictures.At(rgba, WindowWidth, BarPixel);
            check(bar == (0, 0, 0), $"{path}: beside it the window is black: {bar}");
            var eyeAt = Expected(WallPoint, LeftPlace, LeftLens);
            var windowAt = eyeAt * scale + new Vector2((WindowWidth - EyeSide * scale) / 2, 0);
            var inEye = Pictures.At(eyes.Read(eyes.Left), EyeSide, ((int)eyeAt.X, (int)eyeAt.Y));
            var inWindow = Pictures.At(rgba, WindowWidth, ((int)windowAt.X, (int)windowAt.Y));
            var colourApart = Math.Max(Math.Abs(inEye.R - inWindow.R), Math.Max(Math.Abs(inEye.G - inWindow.G), Math.Abs(inEye.B - inWindow.B)));
            check(inEye.G is >= LeastMidTone and <= MostMidTone && Limit.AtMost(colourApart, ColourTolerance),
                  $"{path}: and shows the wall in the eye's colour: {inWindow} and {inEye}");

            stage.Renderer.Mirroring = false;
            stage.Renderer.Render(graphics, target);
            graphics.Device.ReadTexture(window, rgba);
            var view = CameraView3D.From(stage.Lens, stage.Camera.Get<Transform3D>().Value, WindowWidth, WindowHeight, 0);
            var clip = Vector4.Transform(new Vector4(RedPlace, 1), view.PlainViewProjection);
            var own = new Vector2((clip.X / clip.W + 1) / 2 * WindowWidth, (1 - clip.Y / clip.W) / 2 * WindowHeight);
            seen = RedMiddle(rgba, WindowWidth, WindowHeight);
            check(Limit.AtMost(Vector2.Distance(seen, own), MirrorTolerance), $"{path}: without mirroring the window shows the world from the camera, the box at {seen}, not {own}");
        }
        finally
        {
            graphics.Device.Destroy(window);
        }
    }

    /// <summary>The red box through the simulated headset, which each part opens on the device and lets go of before
    /// its runtime: nothing drawn until the headset is visible, each eye's picture where it should be in the image the
    /// runtime shows, the eyes' depth in the layer and none without the extension, a lost session letting go of its
    /// images before their swapchains, a steady headset frame taking no memory, the GPU's time over the frame read, and what
    /// the lenses hide left unshaded and black (<see cref="XrLens"/>).</summary>
    public static void Headset(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        NothingIsDrawnUntilVisible(graphics, files, path, check);
        TheHeadsetShowsTheEyes(graphics, files, path, check);
        DepthReachesTheLayer(graphics, files, path, check);
        WithoutTheDepthExtensionTheLayerHasNoDepth(graphics, files, path, check);
        ALostSessionLetsGoInOrder(graphics, files, path, check);
        ASteadyXrFrameAllocatesNothing(graphics, files, path, check);
        TheFrameIsTimed(graphics, files, path, check);
        XrLens.Run(graphics, files, path, check);
    }

    private static void NothingIsDrawnUntilVisible(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var run = HeadsetRun.Open(graphics, files, path, check);
        // The first frame begins the session the runtime readied, which the simulated runtime shows at once; then the
        // headset is taken off, and the frames before it is shown again are the ones weighed.
        run.Frame();
        run.Simulated.Hide();
        var (drawing, before) = (false, run.Simulated.EndFrameCalls);
        for (var frame = 0; frame < HiddenFrames; frame++) drawing |= run.Frame();
        var (ended, layers) = (run.Simulated.EndFrameCalls - before, run.Simulated.LastFrame.LayerCount);
        check(!drawing && ended == HiddenFrames && layers == 0, $"{path}: nothing is drawn while the headset is not visible, yet every frame ends: {drawing}, {ended} ended, {layers} layers");
        run.Simulated.Show();
        check(run.Frame(), $"{path}: and the eyes are drawn once it is");
    }

    private static void TheHeadsetShowsTheEyes(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var run = HeadsetRun.Open(graphics, files, path, check);
        run.Frame();
        run.Simulated.Show();
        run.Simulated.Focus();
        var drawing = true;
        for (var frame = 0; frame < ShownFrames; frame++) drawing &= run.Frame();
        check(drawing && run.Headset.State == SessionState.Focused, $"{path}: the focused headset draws every frame: {drawing}, {run.Headset.State}");
        var rgba = new byte[EyeSide * EyeSide * 4];
        foreach (var (eye, place, lens) in (ReadOnlySpan<(int, Vector3, FieldOfView3D)>)[(XrHeadset.Left, LeftPlace, LeftLens), (XrHeadset.Right, RightPlace, RightLens)])
        {
            graphics.Device.ReadTexture(run.Headset.Eye(eye).Color, rgba);
            var (seen, wanted) = (RedMiddle(rgba, EyeSide), Expected(RedPlace, place, lens));
            check(Limit.AtMost(Vector2.Distance(seen, wanted), PixelTolerance), $"{path}: eye {eye} shows the box in the headset's image at {seen}, not {wanted}");
        }
    }

    private static void DepthReachesTheLayer(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var run = HeadsetRun.Open(graphics, files, path, check);
        run.Frame();
        var drawing = run.Frame();
        var frame = run.Simulated.LastFrame;
        check(drawing && frame.LayerCount == 1 && frame.Layers[0].ViewCount == XrHeadset.EyeCount,
              $"{path}: a drawn frame shows one layer of both eyes: {drawing}, {frame.LayerCount} layers");
        var views = frame.Layers[0].Views;
        foreach (var (eye, place, lens) in (ReadOnlySpan<(int, Vector3, Fovf)>)[(XrHeadset.Left, LeftPlace, RhiSwapchainImages.TestHeadset.LeftFov),
                                                                                  (XrHeadset.Right, RightPlace, RhiSwapchainImages.TestHeadset.RightFov)])
        {
            var view = views[eye];
            check(view is { DepthPresent: true, MinDepth: 0, MaxDepth: 1, NearZ: Far, FarZ: Near },
                  $"{path}: eye {eye} hands over its depth, reversed between the camera's planes: {view.DepthPresent}, {view.MinDepth}..{view.MaxDepth}, {view.NearZ}, {view.FarZ}");
            check(Limit.AtMost(Vector3.Distance(view.Pose.Position, place), PlaceTolerance), $"{path}: eye {eye} is shown from {view.Pose.Position}, not {place}");
            check(view.Fov.AngleLeft == lens.AngleLeft && view.Fov.AngleRight == lens.AngleRight && view.Fov.AngleUp == lens.AngleUp && view.Fov.AngleDown == lens.AngleDown,
                  $"{path}: eye {eye} is shown through the headset's field of view");
        }
    }

    private static void WithoutTheDepthExtensionTheLayerHasNoDepth(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var run = HeadsetRun.Open(graphics, files, path, check, depth: false);
        check(!run.Headset.HasDepth, $"{path}: a runtime without the depth extension gives the eyes no depth images");
        run.Frame();
        var drawing = run.Frame();
        var frame = run.Simulated.LastFrame;
        check(drawing && frame.LayerCount == 1 && !frame.Layers[0].Views[XrHeadset.Left].DepthPresent && !frame.Layers[0].Views[XrHeadset.Right].DepthPresent,
              $"{path}: and its drawn layer hands over none: {drawing}, {frame.LayerCount} layers");
    }

    private static void ALostSessionLetsGoInOrder(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var run = HeadsetRun.Open(graphics, files, path, check);
        var headset = run.Headset;
        run.Images.LiveWrappers = () => headset.LiveWrappers;
        run.Frame();
        headset.BeginFrame();
        var drawing = headset.IsDrawing;
        run.Simulated.Lose();
        Exception? thrown = null;
        try
        {
            run.Finish(drawing);
        }
        catch (Exception failure)
        {
            thrown = failure;
        }
        check(drawing && thrown is null, $"{path}: a session lost mid-frame is drawn and ended without a throw: {drawing}, {thrown?.Message}");
        headset.BeginFrame();
        check(headset is { IsLost: true, IsDrawing: false }, $"{path}: the next frame finds the headset lost");
        headset.Dispose();
        var destroyed = run.Simulated.Destroyed;
        // Each kind together, whatever its count: a colour and a depth for each eye, then the hands' trackers and the hands' and the head's spaces.
        string[] order = ["xrDestroySwapchain", "xrDestroyHandTrackerEXT", "xrDestroySpace", "xrDestroySession", "xrDestroyAction", "xrDestroyActionSet", "xrDestroyInstance"];
        var kinds = destroyed.Where((call, at) => at == 0 || call != destroyed[at - 1]);
        check(kinds.SequenceEqual(order) && destroyed.Count(call => call == order[0]) == 2 * XrHeadset.EyeCount,
              $"{path}: the swapchains go before the spaces, the session, the actions and the instance: {string.Join(", ", destroyed)}");
        check(run.Images.MostWrappersAtDestroy == 0, $"{path}: and the wrapped images before their swapchains: {run.Images.MostWrappersAtDestroy} were alive");
    }

    private static void ASteadyXrFrameAllocatesNothing(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var run = HeadsetRun.Open(graphics, files, path, check);
        var headset = run.Headset;
        var drawing = true;
        run.Frame();
        for (var frame = 0; frame < WarmFrames; frame++) drawing &= run.Frame();
        check(drawing, $"{path}: the headset draws the frames before the steady ones");
        // The renderer's own frame is left out: only the headset's calls are weighed.
        var drawn = 0;
        var (begun, ended, worstFrame, worst) = (0L, 0L, 0, 0L);
        for (var frame = 0; frame < SteadyFrames; frame++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            headset.BeginFrame();
            drawn += headset.IsDrawing ? 1 : 0;
            var between = GC.GetAllocatedBytesForCurrentThread();
            headset.EndFrame(drawn: true, Near, Far);
            var after = GC.GetAllocatedBytesForCurrentThread();
            begun += between - before;
            ended += after - between;
            if (after - before > worst) (worst, worstFrame) = (after - before, frame);
        }
        var allocated = begun + ended;
        check(drawn == SteadyFrames && allocated == 0, $"{path}: a steady headset frame takes no memory: {begun} bytes beginning and {ended} ending {drawn} drawn frames, {worst} of them in frame {worstFrame}");
    }

    /// <summary>TheFrameIsTimed: the GPU's time over the frame is read through the headset, and holds both eyes' own.</summary>
    private static void TheFrameIsTimed(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var run = HeadsetRun.Open(graphics, files, path, check);
        var drawing = true;
        run.Frame();
        for (var frame = 0; frame < ShownFrames; frame++) drawing &= run.Frame();
        // The frame's times are read without waiting: reading an image waits for the GPU, so the next frame finds them.
        var rgba = new byte[EyeSide * EyeSide * 4];
        graphics.Device.ReadTexture(run.Headset.Eye(XrHeadset.Left).Color, rgba);
        drawing &= run.Frame();
        var timing = run.Headset.Timing;
        check(drawing && timing.FramesTimed > 0 && timing.MedianFrameMilliseconds > 0, $"{path}: the GPU's time over the frame is read through the headset: {timing}");
        // A frame drawn and waited for, read here: from the left eye's first pass to the right eye's last.
        run.Headset.BeginFrame();
        drawing = run.Headset.IsDrawing;
        run.Finish(drawing, timed: false);
        graphics.Device.ReadTexture(run.Headset.Eye(XrHeadset.Right).Color, rgba);
        var read = run.Stage.Renderer.TryReadStereoMilliseconds(out var whole, out var eyes);
        check(drawing && read && eyes > 0 && whole >= eyes, $"{path}: the frame's time holds both eyes' own: {whole:0.000} ms over the frame, {eyes:0.000} ms over the eyes");
    }

    /// <summary>A mirror's camera that sees a red box in one frame and a green one in the next, its picture on a sprite: the
    /// two eyes see the same in every frame, and the camera draws with the renderer's own settings. One not active keeps its
    /// last picture.</summary>
    private static void ViewInBothEyes(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const uint Side = 64;
        const float SpriteSide = 0.4f, ViewZ = 60, BoxSide = 40;
        const int Frames = 6, SmallAtlas = 1024;
        using var stage = new Stage(graphics, files, path);
        stage.Camera.Get<Transform3D>().Value.Position = Vector3.Zero;
        stage.Scene.DebugView = DebugView3D.None;
        // A light of one shown as one, and the mirror as the camera.
        var exposure = Exposure3D.At(MathF.Log2(1 / 1.2f));
        stage.Camera.Add(exposure);
        stage.Renderer.TemporalAntialiasing = false;
        stage.Renderer.ShadowAtlasSize = SmallAtlas;
        foreach (var (name, colour, z) in ((string, Vector4, float)[])[("red", new(1, 0, 0, 1), ViewZ - BoxSide), ("green", new(0, 1, 0, 1), ViewZ + BoxSide)])
        {
            var paint = stage.Resources.Add(name, new Material { Name = name, Color = colour, Unlit = true });
            stage.Place(stage.Mesh(name, Mesh3D.Box(new Vector3(BoxSide, BoxSide, 1), paint)), new Vector3(0, 0, z));
        }
        var behind = stage.World.Spawn(Transform3D.At(0, 0, ViewZ), new Camera3D(), RenderView3D.Of(Side, Side), exposure);
        stage.World.Spawn(Transform3D.At(0, 0, RedPlace.Z), new Sprite3D { PixelSize = SpriteSide / Side }, new ViewTexture { View = behind.Id });
        using var eyes = new Eyes(graphics.Device);
        Draw(stage, eyes, 2, out _, out _);

        // How much redder than green a picture is, over all of it.
        int Redder(in StereoEye3D eye)
        {
            var (rgba, sum) = (eyes.Read(eye), 0);
            for (var at = 0; at < rgba.Length; at += 4) sum += rgba[at] - rgba[at + 1];
            return sum;
        }
        var (alike, reds) = (0, 0);
        for (var frame = 0; frame < Frames; frame++)
        {
            behind.Get<Transform3D>().Value.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, (frame + 1) % 2 * MathF.PI);
            Draw(stage, eyes, 1, out _, out _);
            var (left, right) = (Redder(eyes.Left), Redder(eyes.Right));
            if (left != 0 && Math.Sign(left) == Math.Sign(right)) alike++;
            if (left > 0) reds++;
        }
        check(alike == Frames && reds == Frames / 2, $"{path}: both eyes see the same of a mirror's picture in {alike} of {Frames} frames, red in {reds}");
        check(stage.Renderer.Views!.All(view => view.ShadowAtlasSize == SmallAtlas), $"{path}: a mirror is drawn with the settings the game gave the renderer");

        behind.Get<RenderView3D>().Value.Enabled = false;
        Draw(stage, eyes, 1, out _, out _);
        check(graphics.Views.TryGet(behind, out _) && Redder(eyes.Left) != 0, $"{path}: a view that is not active keeps its last picture");
    }

    /// <summary>The unlit red box before a camera at the origin.</summary>
    private static Stage RedBox(GraphicsDevice graphics, GameFiles files, GeometryPath3D path)
    {
        var stage = new Stage(graphics, files, path);
        stage.Camera.Get<Transform3D>().Value.Position = Vector3.Zero;
        var red = stage.Resources.Add("red", new Material { Name = "red", Color = new Vector4(1, 0, 0, 1), Unlit = true });
        stage.Place(stage.Mesh("red box", Mesh3D.Box(new Vector3(BoxSide, BoxSide, BoxThickness), red)), RedPlace);
        return stage;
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
    /// <see cref="Side"/> square, <see cref="EyeSide"/> unless said.</summary>
    internal sealed class Eyes : IDisposable
    {
        private readonly Device _device;

        public Eyes(Device device, uint side = EyeSide)
        {
            _device = device;
            Side = side;
            Left = Make(LeftPlace, LeftLens, "left");
            Right = Make(RightPlace, RightLens, "right");
        }

        public uint Side { get; }
        public StereoEye3D Left { get; }
        public StereoEye3D Right { get; }

        public byte[] Read(in StereoEye3D eye)
        {
            var rgba = new byte[Side * Side * 4];
            _device.ReadTexture(eye.Color, rgba);
            return rgba;
        }

        private StereoEye3D Make(Vector3 place, FieldOfView3D lens, string name) => new()
        {
            Position = place, Rotation = Quaternion.Identity, Lens = lens, Width = Side, Height = Side,
            Color = Image(Format.Rgba8UnormSrgb, $"{name} eye"), Depth = Image(Format.Depth32Float, $"{name} eye's depth"),
        };

        private Texture Image(Format format, string label) => _device.CreateTexture(new TextureDesc
        {
            Width = Side, Height = Side, Format = format, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: label);

        public void Dispose()
        {
            foreach (var texture in (ReadOnlySpan<Texture>)[Left.Color, Left.Depth, Right.Color, Right.Depth]) _device.Destroy(texture);
        }
    }

    /// <summary>The red box's stage with a simulated headset opened on its device, the head at the origin; the headset
    /// is let go of first, then its runtime, then the stage.</summary>
    internal sealed class HeadsetRun : IDisposable
    {
        private HeadsetRun(Stage stage, RhiSwapchainImages images, SimulatedRuntime simulated)
        {
            Stage = stage;
            Images = images;
            Simulated = simulated;
        }

        public Stage Stage { get; }
        public RhiSwapchainImages Images { get; }
        public SimulatedRuntime Simulated { get; }
        public XrHeadset Headset { get; private set; } = null!;

        /// <summary>Opens the headset, without the depth extension unless <paramref name="depth"/> and without the
        /// visibility mask's unless <paramref name="mask"/>; a check fails where it does not open.</summary>
        public static HeadsetRun Open(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check, bool depth = true,
                                      bool mask = true)
        {
            var images = new RhiSwapchainImages(graphics.Device);
            var run = new HeadsetRun(RedBox(graphics, files, path), images,
                                     new SimulatedRuntime(RhiSwapchainImages.TestHeadset, images) { Head = new Posef { Orientation = Quaternion.Identity } });
            if (!depth) run.Simulated.Extensions.Remove(XrExtensions.Depth);
            if (!mask) run.Simulated.Extensions.Remove(XrExtensions.VisibilityMask);
            var headset = XrHeadset.TryOpen(graphics, run.Simulated.Runtime, new XrSettings(), out var why, out _, sameCard: false);
            if (headset is null) run.Dispose();
            check(headset is not null, $"{path}: the simulated headset opens on the device: {why}");
            run.Headset = headset!;
            return run;
        }

        /// <summary>One frame as the plugin runs it; whether the headset drew it.</summary>
        public bool Frame()
        {
            Headset.BeginFrame();
            var drawing = Headset.IsDrawing;
            Finish(drawing);
            return drawing;
        }

        /// <summary>The rest of a frame begun: the world stepped, the eyes drawn where <paramref name="drawing"/>, the
        /// frame ended, and timed where its eyes were drawn and <paramref name="timed"/>.</summary>
        public void Finish(bool drawing, bool timed = true)
        {
            Stage.Step();
            var (near, far) = (0f, 0f);
            var drawn = drawing && Stage.Renderer.RenderEyes(Stage.Graphics, Headset.Eye(XrHeadset.Left), Headset.Eye(XrHeadset.Right), out near, out far);
            Headset.EndFrame(drawn, near, far);
            if (drawn && timed) Headset.TimeFrame(Stage.Renderer);
        }

        public void Dispose()
        {
            try
            {
                Headset?.Dispose();
                Simulated.Dispose();
            }
            finally
            {
                Stage.Dispose();
            }
        }
    }
}
