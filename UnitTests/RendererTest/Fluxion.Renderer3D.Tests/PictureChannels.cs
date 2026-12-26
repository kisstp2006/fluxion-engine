// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The pictures one number of a material is read from: whichever channel it is said to be in, the surface looks as with a grey
/// picture of that number, by the renderer and by the followed paths.</summary>
static class PictureChannels
{
    /// <summary>What each channel of the picture has.</summary>
    private static readonly byte[] Values = [40, 105, 170, 235];
    /// <summary>The share of the picture's brightest that two pictures of the same number may be apart, and that those of different numbers are; and how
    /// much of the second the first may be.</summary>
    private const float MostApart = 0.005f, LeastApart = 0.001f, MostShare = 0.5f;
    /// <summary>Where single pixels may differ, as those of followed paths do, squares of so many are measured, each averaged.</summary>
    private const int Square = 16;

    /// <summary>A number's picture: the material that shows it, and how it is given a picture and a channel of it.</summary>
    /// <param name="IsTraced">Whether followed paths show it too.</param>
    /// <param name="BySquares">Whether single pixels may differ: those of an edge, and of what is drawn otherwise each frame.</param>
    private sealed record Numbered(string Name, Action<Material> Shown, Action<Material, Handle<Picture>> Give, Action<Material, PictureChannel> Read, bool IsTraced = false, bool BySquares = false);

    private static readonly Numbered[] All =
    [
        new("metallic", material => (material.Metallic, material.Color) = (1, new Vector4(0.2f, 0.2f, 0.2f, 1)), (material, picture) => material.MetallicPicture = picture, (material, channel) => material.MetallicChannel = channel, IsTraced: true),
        new("roughness", material => material.Roughness = 1, (material, picture) => material.RoughnessPicture = picture, (material, channel) => material.RoughnessChannel = channel, IsTraced: true),
        new("occlusion", _ => { }, (material, picture) => material.OcclusionPicture = picture, (material, channel) => material.OcclusionChannel = channel),
        new("specular", material => material.Color = Vector4.UnitW, (material, picture) => material.SpecularPicture = picture, (material, channel) => material.SpecularChannel = channel),
        new("clear coat", material => (material.Color, material.Roughness, material.Clearcoat) = (Vector4.UnitW, 1, 1), (material, picture) => material.ClearcoatPicture = picture,
            (material, channel) => material.ClearcoatChannel = channel),
        new("clear coat's roughness", material => (material.Color, material.Roughness, material.Clearcoat, material.ClearcoatRoughness) = (Vector4.UnitW, 1, 1, 1),
            (material, picture) => material.ClearcoatRoughnessPicture = picture, (material, channel) => material.ClearcoatRoughnessChannel = channel),
        new("sheen's roughness", material => (material.Color, material.SheenColor, material.SheenRoughness) = (Vector4.UnitW, Vector3.One, 1), (material, picture) => material.SheenRoughnessPicture = picture,
            (material, channel) => material.SheenRoughnessChannel = channel),
        new("transmission", material => material.Transmission = 1, (material, picture) => material.TransmissionPicture = picture, (material, channel) => material.TransmissionChannel = channel),
        new("thickness", material => (material.Transmission, material.Thickness, material.AttenuationColor, material.AttenuationDistance) = (1, 1, new Vector3(0.1f, 0.5f, 0.9f), 0.5f),
            (material, picture) => material.ThicknessPicture = picture, (material, channel) => material.ThicknessChannel = channel),
        new("iridescence", material => (material.Color, material.Iridescence, material.IridescenceIor) = (Vector4.UnitW, 1, 2), (material, picture) => material.IridescencePicture = picture, (material, channel) => material.IridescenceChannel = channel),
        new("film's thickness", material => (material.Color, material.Iridescence, material.IridescenceIor) = (Vector4.UnitW, 1, 2), (material, picture) => material.IridescenceThicknessPicture = picture,
            (material, channel) => material.IridescenceThicknessChannel = channel),
        new("subsurface", material => (material.Subsurface, material.SubsurfaceRadius) = (1, new Vector3(0.3f)), (material, picture) => material.SubsurfacePicture = picture,
            (material, channel) => material.SubsurfaceChannel = channel, BySquares: true),
        new("diffuse transmission", material => (material.DiffuseTransmission, material.DiffuseTransmissionColor) = (1, new Vector3(1, 0.2f, 0.1f)), (material, picture) => material.DiffuseTransmissionPicture = picture,
            (material, channel) => material.DiffuseTransmissionChannel = channel),
        new("toon shading's shift", material => material.Toon = new ToonSurface { ShadingShift = -1, ShadingShiftPictureScale = 2, ShadingToony = 0 }, (material, picture) => material.Toon!.ShadingShiftPicture = picture,
            (material, channel) => material.Toon!.ShadingShiftChannel = channel),
        new("outline's width", material => material.Toon = new ToonSurface { OutlineWidthMode = OutlineWidth3D.World, OutlineWidth = 0.4f, OutlineColor = Vector3.UnitX, OutlineLightingMix = 0 },
            (material, picture) => material.Toon!.OutlineWidthPicture = picture, (material, channel) => material.Toon!.OutlineWidthChannel = channel, BySquares: true),
        new("face's shadow", material => material.Toon = new ToonSurface { Part = ToonPart3D.Face, FaceShadowSoftness = 0.8f }, (material, picture) => material.Toon!.FaceShadowPicture = picture,
            (material, channel) => material.Toon!.FaceShadowChannel = channel),
    ];

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var numbered in All)
        {
            Read(graphics, files, path, numbered, traced: false, check);
            if (numbered.IsTraced) Read(graphics, files, path, numbered, traced: true, check);
        }
        Moved(graphics, files, path, check);
    }

    private static Handle<Picture> PictureOf(Stage stage, string name, ReadOnlySpan<byte> values) =>
        stage.Resources.Add(name, Picture.FromRgba(1, 1, [values[0], values[1], values[2], values[3]], PictureSampling.Nearest, linear: true));

    private static Stage Lit(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, out Texture target, float? frameSeconds = null)
    {
        const float Nits = 100;
        var stage = PictureEffects.Linear(graphics, files, path, out var environment, out target, frameSeconds);
        PictureEffects.Expose(stage, Nits, 1);
        environment.Get<Environment3D>().Value.AmbientIntensity = Nits;
        foreach (var at in (Vector3[])[new(2, 2, 4), new(-2, 0, -2)]) stage.World.Spawn(Transform3D.At(at), new PointLight3D { Intensity = 10_000, Range = 50 });
        // What is behind it, for what lets light through.
        stage.Place(stage.Mesh("behind", Mesh3D.Box(new Vector3(0.5f), PictureEffects.Glowing(stage, "behind", Nits * 5))), new Vector3(0, 0, -3));
        return stage;
    }

    private static void Read(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Numbered numbered, bool traced, Action<bool, string> check)
    {
        using var stage = Lit(graphics, files, path, out var target);
        // Paths are gathered again from when the picture is there on, a frame or more after the change: until each picture has all of its own, which
        // go the same ways for the same number.
        const int Samples = 32, UntilItIsThere = 8;
        var frames = traced ? Samples + UntilItIsThere : 2;
        if (traced) stage.Camera.Add(new PathTracing3D { Samples = Samples, Bounces = 2, PathsAFrame = int.MaxValue });
        var bySquares = traced || numbered.BySquares;
        var coloured = PictureOf(stage, "coloured", Values);
        var handle = stage.Resources.Add("ball", new Material { Name = "ball", Roughness = 0.4f });
        var material = stage.Resources.Get(handle)!;
        numbered.Shown(material);
        var ball = stage.Mesh("ball", Mesh3D.Sphere(1, 48, 24, handle));
        if (material.Toon is { Part: ToonPart3D.Face }) Toon.Character(stage, ball, Vector3.Zero);
        else stage.Place(ball, Vector3.Zero);
        float[] Seen(Handle<Picture> picture, PictureChannel channel)
        {
            numbered.Give(material, picture);
            numbered.Read(material, channel);
            material.Changed();
            var drawn = stage.DrawInto(target, frames);
            return bySquares ? Squares(drawn, (int)graphics.Width) : drawn;
        }
        var before = Array.Empty<float>();
        foreach (var channel in Enum.GetValues<PictureChannel>())
        {
            var value = Values[(int)channel];
            var asked = Seen(coloured, channel);
            var grey = Seen(PictureOf(stage, $"grey {value}", [value, value, value, value]), PictureChannel.Red);
            var apart = Apart(asked, grey);
            var changed = before.Length == 0 ? 1 : Apart(asked, before);
            check(Limit.AtMost(apart, MathF.Min(MostApart, changed * MostShare)) && Limit.AtLeast(changed, LeastApart),
                $"{path}: a material's {numbered.Name} read from {channel}{(traced ? " by paths" : "")} is as from a grey picture ({apart:0.####} apart, and {changed:0.####} from the channel before)");
            before = asked;
        }
        graphics.Device.Destroy(target);
    }

    private static float[] Squares(float[] picture, int width)
    {
        var across = width / Square;
        var squares = new float[across * (picture.Length / 4 / width / Square)];
        for (var at = 0; at < squares.Length; at++)
        {
            for (var y = 0; y < Square; y++)
                for (var x = 0; x < Square; x++)
                {
                    var pixel = ((at / across * Square + y) * width + at % across * Square + x) * 4;
                    squares[at] += picture[pixel] + picture[pixel + 1] + picture[pixel + 2];
                }
            squares[at] /= Square * Square;
        }
        return squares;
    }

    /// <summary>The most two pictures are apart in a pixel, of the brightest there is.</summary>
    private static float Apart(float[] one, float[] other)
    {
        var (most, brightest) = (0f, 0f);
        for (var at = 0; at < one.Length; at++)
        {
            most = MathF.Max(most, MathF.Abs(one[at] - other[at]));
            brightest = MathF.Max(brightest, MathF.Abs(one[at]));
        }
        return most / brightest;
    }

    /// <summary>How far a toon's pictures move is read from the channel that is said: a sheet beside one whose mask is grey moves with it.</summary>
    private static void Moved(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Side = 64, Frames = 4;
        const float Beside = 1.1f;
        using var stage = Lit(graphics, files, path, out var target, frameSeconds: 1);
        // Bright in the middle and dark at both ends, for no edge to be where it goes round.
        var texels = new byte[Side * Side * 4];
        for (var at = 0; at < texels.Length; at++) texels[at] = at % 4 == 3 ? byte.MaxValue : (byte)(byte.MaxValue - Math.Abs(at / 4 % Side - Side / 2) * 7);
        var ramp = stage.Resources.Add("ramp", Picture.FromRgba(Side, Side, texels, PictureSampling.Nearest));
        Entity Sheet(string name, float x, Handle<Picture> mask, PictureChannel channel)
        {
            var toon = new ToonSurface { UvAnimationMaskPicture = mask, UvAnimationMaskChannel = channel, UvAnimationScrollXSpeed = 1 };
            return SurfaceShaders.Quad(stage, name, stage.Resources.Add(name, new Material { Emission = new Vector3(100), EmissionPicture = ramp, Color = Vector4.UnitW, Toon = toon }), new Vector3(x, 0, 0), 2);
        }
        var before = Array.Empty<float>();
        foreach (var channel in Enum.GetValues<PictureChannel>())
        {
            var value = Values[(int)channel];
            Entity[] sheets = [Sheet($"said {channel}", -Beside, PictureOf(stage, $"mask {channel}", Values), channel),
                Sheet($"grey {channel}", Beside, PictureOf(stage, $"grey mask {channel}", [value, value, value, value]), PictureChannel.Red)];
            var (said, grey) = (new float[Frames], new float[Frames]);
            for (var frame = 0; frame < Frames; frame++)
            {
                var picture = stage.DrawInto(target);
                (said[frame], grey[frame]) = (SurfaceShaders.Around(stage, picture, new Vector3(-Beside, 0, 0)).Y, SurfaceShaders.Around(stage, picture, new Vector3(Beside, 0, 0)).Y);
            }
            var brightest = grey.Max();
            var (apart, moved) = (Apart(said, grey), Apart(grey, [.. Enumerable.Repeat(grey[0], Frames)]));
            check(Limit.AtMost(apart, 0.15f) && Limit.AtLeast(moved, 0.3f) && (before.Length == 0 || Limit.AtLeast(Apart(grey, before), 0.3f)),
                $"{path}: how far a toon's pictures move read from {channel} is as from a grey mask ({string.Join(" ", said.Select(light => $"{light / brightest:0.##}"))}, {string.Join(" ", grey.Select(light => $"{light / brightest:0.##}"))})");
            before = grey;
            foreach (var sheet in sheets) sheet.Despawn();
        }
        graphics.Device.Destroy(target);
    }
}
