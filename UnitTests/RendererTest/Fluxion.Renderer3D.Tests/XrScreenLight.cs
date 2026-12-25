// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

/// <summary>What the screen shows of the light from everywhere, for a headset's two eyes: a glowing box in a mirror floor where
/// each eye's own place puts it, as bright in both and still from frame to frame; the box's light on a floor beside it; neither
/// where the game leaves them out; and beside what the lens hides as without a hidden area.</summary>
static class XrScreenLight
{
    /// <summary>The eyes' side, and the frames their reflections gather over.</summary>
    private const uint Side = 320;
    private const int Frames = 32;
    /// <summary>The floor's height below the eyes, and a glowing red box above it, before the eyes, in metres.</summary>
    private const float FloorHeight = -0.5f, FloorSide = 6, FloorThickness = 0.02f, BoxSide = 0.3f, BoxNits = 200, BoxEv100 = 7;
    private static readonly Vector3 FloorPlace = new(0, FloorHeight - FloorThickness / 2, -2), BoxPlace = new(0.1f, 0.05f, -1.6f);
    private const float MirrorRoughness = 0.02f, MatteGrey = 0.5f;
    /// <summary>How near its place the reflected box's middle is, in pixels of an eye; how far apart in eight-bit sRGB the eyes
    /// show it; and how much a still picture changes from a frame to the next on the mean.</summary>
    private const float PlaceTolerance = 2.5f;
    private const int BrightnessTolerance = 8, LeastBright = 200;
    private const double StillMean = 0.45;
    /// <summary>A point of the floor under the box, which its light falls on, and how much redder in eight-bit sRGB the screen's
    /// light makes it at the least.</summary>
    private static readonly Vector3 LitPoint = new(0.1f, FloorHeight, -1.4f);
    private const int LeastLit = 3;
    /// <summary>How far apart in eight-bit sRGB the pixels an eye sees are on the mean with and without the area its lens hides:
    /// what the hidden part would have shown is found in the world's distance field.</summary>
    private const double HiddenMean = 0.6;
    private const int HiddenFar = 4;
    /// <summary>A tall glowing panel standing on the floor, and how far the head looks down and leans to have its top in a corner of
    /// the picture, in radians.</summary>
    private static readonly Vector3 PanelSize = new(0.5f, 1.9f, 0.02f), PanelPlace = new(0, 0.55f, -3);
    private const float PanelPitch = 0.65f, PanelRoll = MathF.PI / 4;
    private static readonly string[] ScreenPasses = ["GI light from nearby", "GI screen reflections"];

    public static void ScreenLight(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        EachEyeSeesItsReflections(graphics, files, path, check);
        TheLightNearbyFallsInBothEyes(graphics, files, path, check);
        TheLensHidesNoReflection(graphics, files, path, check);
    }

    private static void EachEyeSeesItsReflections(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Room(graphics, files, path, mirror: true, out _);
        using var eyes = new Xr.Eyes(graphics.Device, Side);
        Settle(stage, eyes);
        var (left, right) = (eyes.Read(eyes.Left), eyes.Read(eyes.Right));
        Save(left, "eye-left-reflections");
        Save(right, "eye-right-reflections");
        var mirrored = BoxPlace with { Y = 2 * FloorHeight - BoxPlace.Y };
        Span<int> bright = stackalloc int[2];
        foreach (var (at, name, picture, place, lens) in (ReadOnlySpan<(int, string, byte[], Vector3, FieldOfView3D)>)[
                     (0, "left", left, Xr.LeftPlace, Xr.LeftLens), (1, "right", right, Xr.RightPlace, Xr.RightLens)])
        {
            var wanted = Expected(mirrored, place, lens);
            var seen = RedMiddle(picture, (int)Expected(new Vector3(BoxPlace.X, FloorHeight, BoxPlace.Z), place, lens).Y);
            check(Limit.AtMost(Vector2.Distance(seen, wanted), PlaceTolerance), $"{path}: the mirror floor shows the {name} eye the box at {seen}, not {wanted}");
            bright[at] = Pictures.At(picture, Side, ((int)wanted.X, (int)wanted.Y)).R;
        }
        check(Limit.AtLeast(bright[0], LeastBright) && Limit.AtMost(Math.Abs(bright[0] - bright[1]), BrightnessTolerance), $"{path}: as bright in both: {bright[0]} and {bright[1]}");
        Draw(stage, eyes, 1);
        var (leftApart, rightApart) = (Mean(left, eyes.Read(eyes.Left)), Mean(right, eyes.Read(eyes.Right)));
        check(Limit.AtMost(leftApart, StillMean) && Limit.AtMost(rightApart, StillMean), $"{path}: and still from a frame to the next: {leftApart:F3} and {rightApart:F3} apart on the mean");

        stage.Renderer.Use(QualityPreset3D.Vr);
        Draw(stage, eyes, Frames);
        check(ScreenPassesOn(stage) == (0, 0) && NoReflection(eyes), $"{path}: the preset for headsets leaves the screen's light and reflections out: {ScreenPassesOn(stage)} passes on");
        stage.Renderer.Use(QualityPreset3D.Vr with { ScreenLight = true, ScreenReflections = true });
        Draw(stage, eyes, Frames);
        check(ScreenPassesOn(stage) == (ScreenPasses.Length, ScreenPasses.Length) && !NoReflection(eyes), $"{path}: and a game that asks for them has them in both eyes: {ScreenPassesOn(stage)} passes on");
    }

    /// <summary>Whether neither eye shows the box's red in the floor.</summary>
    private static bool NoReflection(Xr.Eyes eyes)
    {
        var floor = new Vector3(BoxPlace.X, FloorHeight, BoxPlace.Z);
        return float.IsNaN(RedMiddle(eyes.Read(eyes.Left), (int)Expected(floor, Xr.LeftPlace, Xr.LeftLens).Y).X)
            && float.IsNaN(RedMiddle(eyes.Read(eyes.Right), (int)Expected(floor, Xr.RightPlace, Xr.RightLens).Y).X);
    }

    /// <summary>How many of the screen's passes of the light from everywhere each eye ran last.</summary>
    private static (int Left, int Right) ScreenPassesOn(Stage stage) =>
        (stage.Renderer.PassesOn.Intersect(ScreenPasses).Count(), stage.Renderer.SecondEye!.PassesOn.Intersect(ScreenPasses).Count());

    private static void TheLightNearbyFallsInBothEyes(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Room(graphics, files, path, mirror: false, out var everywhere);
        using var eyes = new Xr.Eyes(graphics.Device, Side);
        (int Left, int Right) Reds(bool screen)
        {
            everywhere.Get<GlobalIllumination3D>().Value.ScreenSpace = screen;
            Settle(stage, eyes);
            var (left, right) = (Expected(LitPoint, Xr.LeftPlace, Xr.LeftLens), Expected(LitPoint, Xr.RightPlace, Xr.RightLens));
            return (Pictures.At(eyes.Read(eyes.Left), Side, ((int)left.X, (int)left.Y)).R, Pictures.At(eyes.Read(eyes.Right), Side, ((int)right.X, (int)right.Y)).R);
        }
        var (without, with) = (Reds(false), Reds(true));
        Save(eyes.Read(eyes.Left), "eye-left-nearby");
        Save(eyes.Read(eyes.Right), "eye-right-nearby");
        check(Limit.AtLeast(with.Left - without.Left, LeastLit) && Limit.AtLeast(with.Right - without.Right, LeastLit) && Limit.AtMost(Math.Abs(with.Left - with.Right), BrightnessTolerance),
              $"{path}: the glowing box's light falls on the floor by it in both eyes alike: {with}, {without} without the screen's light");
    }

    private static void TheLensHidesNoReflection(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Room(graphics, files, path, mirror: true, out _);
        using var eyes = new Xr.Eyes(graphics.Device, Side);
        // A tall panel standing in the picture's upper corner, so that the lens hides the top of it that the floor still shows.
        stage.Place(stage.Mesh("glowing panel", Mesh3D.Box(PanelSize, Glow(stage, "panel glow"))), PanelPlace);
        stage.Camera.Get<Transform3D>().Value.Rotation = Quaternion.CreateFromYawPitchRoll(0, -PanelPitch, PanelRoll);
        Settle(stage, eyes);
        var (left, right) = (eyes.Read(eyes.Left), eyes.Read(eyes.Right));
        Draw(stage, eyes, Frames, hidden: true);
        foreach (var (name, plain, eye, lens) in (ReadOnlySpan<(string, byte[], StereoEye3D, FieldOfView3D)>)[("left", left, eyes.Left, Xr.LeftLens), ("right", right, eyes.Right, Xr.RightLens)])
        {
            var picture = eyes.Read(eye);
            Save(plain, $"eye-{name}-whole");
            Save(picture, $"eye-{name}-hidden");
            var apart = XrLens.SeenApart(picture, plain, lens, Side);
            check(Limit.AtMost(apart.Mean, HiddenMean) && Limit.AtMost(apart.Far, HiddenFar), $"{path}: the {name} eye's reflections beside what its lens hides are as without: {apart.Mean:F3} apart on the mean, {apart.Far} pixels far");
        }
    }

    /// <summary>A floor, a mirror or matte, and the glowing box above it, in the light from everywhere, the camera at the origin.</summary>
    private static Stage Room(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, bool mirror, out Entity everywhere)
    {
        var stage = Lighting.Lit(graphics, files, path, out _);
        stage.Camera.Get<Transform3D>().Value.Position = Vector3.Zero;
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(BoxEv100);
        everywhere = stage.World.Spawn(new GlobalIllumination3D());
        var floor = mirror
            ? stage.Resources.Add("mirror", new Material { Name = "mirror", Color = Vector4.One, Metallic = 1, Roughness = MirrorRoughness })
            : Lighting.Matte(stage, "floor", new Vector4(MatteGrey, MatteGrey, MatteGrey, 1));
        var glow = Glow(stage, "glow");
        stage.Place(stage.Mesh("floor", Mesh3D.Box(new Vector3(FloorSide, FloorThickness, FloorSide), floor)), FloorPlace);
        stage.Place(stage.Mesh("glowing box", Mesh3D.Box(new Vector3(BoxSide), glow)), BoxPlace);
        return stage;
    }

    private static Handle<Material> Glow(Stage stage, string name) =>
        stage.Resources.Add(name, new Material { Name = name, Color = new Vector4(0, 0, 0, 1), Emission = new Vector3(BoxNits, 0, 0), Specular = 0, Roughness = 1 });

    private static void Settle(Stage stage, Xr.Eyes eyes)
    {
        GlobalIllumination.AwaitFields(stage, () => Draw(stage, eyes, 1));
        Draw(stage, eyes, Frames);
    }

    private static void Draw(Stage stage, Xr.Eyes eyes, int frames, bool hidden = false)
    {
        var (left, right) = hidden ? (XrLens.Area(Xr.LeftLens), XrLens.Area(Xr.RightLens)) : (null, null);
        for (var frame = 0; frame < frames; frame++)
        {
            stage.Step();
            stage.Renderer.RenderEyes(stage.Graphics, eyes.Left with { Hidden = left }, eyes.Right with { Hidden = right }, out _, out _);
        }
    }

    private static Vector2 Expected(Vector3 point, Vector3 eye, FieldOfView3D lens) => Xr.Expected(point, eye, lens) * Side / Xr.EyeSide;

    /// <summary>The middle of what is red in the rows of a picture from <paramref name="firstRow"/> down.</summary>
    private static Vector2 RedMiddle(byte[] picture, int firstRow) =>
        Xr.RedMiddle(picture[(firstRow * (int)Side * 4)..], Side, Side - (uint)firstRow) + new Vector2(0, firstRow);

    private static double Mean(byte[] picture, byte[] other) => picture.Zip(other, (one, two) => (double)Math.Abs(one - two)).Average();

    private static void Save(byte[] picture, string name)
    {
        if (Environment.GetEnvironmentVariable("FLUXION_TEST_PICTURES") is { Length: > 0 } folder)
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), Fluxion.Image.Image.EncodePng(picture, (int)Side, (int)Side));
    }
}
