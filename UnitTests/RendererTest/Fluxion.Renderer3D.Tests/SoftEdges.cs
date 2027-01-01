// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>Cut-outs with soft edges: as much of a sheet is drawn as its alpha says, each pixel whole or not at all; thin blades far away are as much of the
/// picture as near, and none where the edges are hard; near by an edge is no wider than a few pixels, and what is as see-through all over stays so; and the shadow lets as much light by.</summary>
static class SoftEdges
{
    private const float Off = 0.05f;
    private const int Red = 0, Green = 1, Blue = 2;

    /// <summary>A quarter of it is there, wherever its picture says what.</summary>
    private const string ByShader = """
        fragment {
            ALPHA = 0.25;
        }
        """;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        AsMuchAsItsAlpha(graphics, files, path, check);
        AsMuchFarAway(graphics, files, path, check);
        NoWiderNearBy(graphics, files, path, check);
        ShadowsAsLight(graphics, files, path, check);
    }

    private static Stage Before(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, float distance)
    {
        var stage = Lighting.Lit(graphics, files, path, out _);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 0, distance);
        return stage;
    }

    /// <summary>A red sheet of its own light, cut out by a picture whose every column has the alpha said for its place from nought to one.</summary>
    private static Material Sheet(Stage stage, int texels, Func<float, float> alpha, bool soft)
    {
        var picture = new byte[texels * texels * 4];
        for (var index = 0; index < texels * texels; index++)
        {
            picture.AsSpan(index * 4, 3).Fill(byte.MaxValue);
            picture[index * 4 + 3] = (byte)MathF.Round(alpha((index % texels + 0.5f) / texels) * byte.MaxValue);
        }
        return new Material
        {
            Name = "sheet", Unlit = true, Color = new(1, 0, 0, 1), AlphaMode = AlphaMode3D.Mask, SoftEdges = soft,
            Picture = stage.Resources.Add("alpha", Picture.FromRgba(texels, texels, picture)),
        };
    }

    private static void Hang(Stage stage, Material material, float size) => SurfaceShaders.Quad(stage, "sheet", stage.Resources.Add("sheet", material), Vector3.Zero, size);

    private static float Seen(Stage stage, byte[] picture, int half) => Lighting.Around(picture, stage.Graphics.Width, stage.PixelOf(Vector3.Zero), half, Red);

    private static void AsMuchAsItsAlpha(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        (string Name, float Share, Action<Stage, Material> Change)[] sheets =
        [
            ("a third of a sheet", 1 / 3f, (_, _) => { }),
            ("half of it at its cutoff", 0.5f, (_, material) => material.AlphaCutoff = 1 / 3f),
            ("as much as its surface shader says", 0.25f, (stage, material) => material.Surface = stage.Resources.Add("thin", SurfaceShader3D.Read("thin", ByShader))),
        ];
        foreach (var (name, share, change) in sheets)
        {
            const int half = 24;
            using var stage = Before(graphics, files, path, 2);
            var material = Sheet(stage, 64, _ => 1 / 3f, soft: true);
            change(stage, material);
            Hang(stage, material, 8);
            var blue = stage.Resources.Add("blue", new Material { Name = "blue", Unlit = true, Color = new(0, 0, 1, 1) });
            SurfaceShaders.Quad(stage, "behind", blue, new Vector3(0, 0, -1), 12);
            var picture = stage.Draw(2);
            check(Limit.AtMost(MathF.Abs(Seen(stage, picture, half) - share), Off), $"soft edges: {name} is drawn");
            var (middle, neither) = (stage.PixelOf(Vector3.Zero), 0);
            for (var y = middle.Y - half; y <= middle.Y + half; y++)
                for (var x = middle.X - half; x <= middle.X + half; x++)
                {
                    float Of(int channel) => Lighting.Around(picture, stage.Graphics.Width, (x, y), 0, channel);
                    var (isSheet, isBehind) = (Of(Red) > 1 - Off && Of(Blue) < Off, Of(Blue) > 1 - Off && Of(Red) < Off);
                    if (Of(Green) > Off || isSheet == isBehind) neither++;
                }
            check(Limit.AtMost(neither, 0), $"soft edges: {name}, and each of its pixels shows either it or what is behind it");
        }
    }

    private static void AsMuchFarAway(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        // Blades a quarter as wide as they are apart.
        const float blade = 0.25f;
        float Seen(bool soft)
        {
            using var stage = Before(graphics, files, path, 24);
            Hang(stage, Sheet(stage, 1024, across => across * 128 % 1 < blade ? 1 : 0, soft), 12);
            return SoftEdges.Seen(stage, stage.Draw(2), 24);
        }
        check(Limit.AtMost(Seen(soft: false), Off), "hard edges: blades thinner than a pixel are gone");
        check(Limit.AtMost(MathF.Abs(Seen(soft: true) - blade), Off), "soft edges: as much of them is there as near by");
    }

    private static void NoWiderNearBy(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int beside = 4;
        using var stage = Before(graphics, files, path, 1);
        // Sixteen texels across two metres, each many pixels wide.
        Hang(stage, Sheet(stage, 16, across => across < 0.5f ? 0 : 1, soft: true), 2);
        var picture = stage.Draw(2);
        var (x, y) = stage.PixelOf(Vector3.Zero);
        check(Limit.AtMost(Lighting.Around(picture, stage.Graphics.Width, (x - beside * 2, y), beside, Red), 0.001) &&
              Limit.AtLeast(Lighting.Around(picture, stage.Graphics.Width, (x + beside * 2, y), beside, Red), 1 - Off), "soft edges: a few pixels beside an edge near by all is there or nothing");
    }

    private static void ShadowsAsLight(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float lux = 100_000, share = 1 / 3f;
        float Lit(bool hung)
        {
            using var stage = Shadows.Lit(graphics, files, path, new Vector3(0, 3, 4), Vector3.Zero, lux / MathF.PI);
            stage.Place(stage.Mesh("floor", Mesh3D.Plane(20, Lighting.Matte(stage, "white", Vector4.One))), Vector3.Zero);
            if (hung) stage.Place(stage.Mesh("sheet", Mesh3D.Plane(4, stage.Resources.Add("sheet", Sheet(stage, 64, _ => share, soft: true)))), new Vector3(0, 6, 0));
            Shadows.Sun(stage, lux, -Vector3.UnitY).Add(new Shadow3D());
            return Lighting.Around(stage.Draw(2), stage.Graphics.Width, stage.PixelOf(Vector3.Zero), 16);
        }
        check(Limit.AtMost(MathF.Abs(Lit(hung: true) / Lit(hung: false) - (1 - share)), Off * 2), "soft edges: a sheet's shadow lets by as much light as the sheet does");
    }
}
