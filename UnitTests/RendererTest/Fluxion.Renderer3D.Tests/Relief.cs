// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>A flat floor with a pit in its height picture: what is deep looks as a floor that lies there, the pit's sides hide what is behind them
/// and keep a light and the light from everywhere off its floor; with no depth, and from too far to see any, all is as without it.</summary>
sealed class Relief(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string name, Action<Material> shade, Action<bool, string> check)
{
    /// <summary>The floor is so wide, its pit from minus to plus <see cref="PitHalf"/> in x, and so deep.</summary>
    private const float Across = 4, PitHalf = 1, Deep = 0.3f;
    private const float Lux = 100_000;
    private const int Texels = 256, Frames = 2;
    /// <summary>How far two lights that are to be the same may be apart, as a share of a white floor's.</summary>
    private const float Alike = 0.03f;
    private static readonly Vector3 FromAbove = new(0, 4, 1), FromTheLeft = new(-2, 2, 0);

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var (name, shade) in (ReadOnlySpan<(string, Action<Material>)>)[("a standard surface", _ => { }),
                                                                                  ("an OpenPBR surface", material => material.OpenPbr = new OpenPbrSurface { SpecularWeight = 0 })])
        {
            var relief = new Relief(graphics, files, path, name, shade, check);
            relief.LooksAsDeep();
            relief.SidesHide();
            relief.SidesShade();
            relief.LeftAsItWas();
        }
    }

    /// <summary>What a floor is drawn with, and from where; every picture by its columns, as light as is said for a place in x.</summary>
    private sealed record Floor(Vector3 From)
    {
        public Func<float, float>? Height { get; init; }
        public Func<float, float>? Colour { get; init; }
        public float Depth { get; init; } = Deep;
        public float Lowered { get; init; }
        /// <summary>The way the sun shines; without one the light comes from everywhere.</summary>
        public Vector3? Sun { get; init; }
    }

    private static float Pit(float x) => MathF.Abs(x) < PitHalf ? 0 : 1;

    private static Handle<Picture> Columns(Stage stage, string name, Func<float, float> light, bool numbers)
    {
        var texels = new byte[Texels * Texels * 4];
        for (var index = 0; index < Texels * Texels; index++)
        {
            var x = ((index % Texels + 0.5f) / Texels - 0.5f) * Across;
            texels.AsSpan(index * 4, 3).Fill((byte)MathF.Round(light(x) * byte.MaxValue));
            texels[index * 4 + 3] = byte.MaxValue;
        }
        return stage.Resources.Add(name, Picture.FromRgba(Texels, Texels, texels, linear: numbers));
    }

    private (byte[] Picture, float[] Lights) Draw(Floor floor, params ReadOnlySpan<Vector3> points)
    {
        using var stage = Lighting.Lit(graphics, files, path, out var environment);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(floor.From) with { Rotation = DarkAndBright.Facing(-floor.From) };
        // A white floor is so light in the picture that nothing of it is past white.
        const float white = 0.8f, ambient = 1000;
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2((floor.Sun is null ? ambient : Lux / MathF.PI) / (white * 1.2f)));
        if (floor.Sun is { } way) Shadows.Sun(stage, Lux, way);
        else environment.Get<Environment3D>().Value.AmbientIntensity = ambient;
        var material = new Material { Color = Vector4.One, Specular = 0, Roughness = 1, ReliefDepth = floor.Depth };
        if (floor.Colour is { } colour) material.Picture = Columns(stage, "colour", colour, numbers: false);
        if (floor.Height is { } height) material.HeightPicture = Columns(stage, "height", height, numbers: true);
        shade(material);
        stage.Place(stage.Mesh("floor", Mesh3D.Plane(Across, stage.Resources.Add("floor", material))), new Vector3(0, -floor.Lowered, 0));
        var picture = stage.Draw(Frames);
        var lights = new float[points.Length];
        for (var index = 0; index < points.Length; index++) lights[index] = Shadows.At(stage, picture, points[index]);
        return (picture, lights);
    }

    private static float Apart(float[] one, float[] other) => one.Zip(other, (left, right) => MathF.Abs(left - right)).Max();

    private void LooksAsDeep()
    {
        ReadOnlySpan<Vector3> points = [new(-0.9f, 0, 0), new(-0.5f, 0, 0.4f), new(0, 0, 0), new(0.4f, 0, -0.5f), new(0.9f, 0, 0)];
        var flat = new Floor(FromTheLeft) { Colour = x => 0.5f + 0.4f * MathF.Sin(x * 4), Sun = -Vector3.UnitY };
        var there = Draw(flat with { Lowered = Deep }, points).Lights;
        check(Limit.AtMost(Apart(Draw(flat with { Height = _ => 0 }, points).Lights, there), Alike), $"{name}: where the height picture is black it looks as a floor so deep does");
        check(Limit.AtLeast(Apart(Draw(flat, points).Lights, there), Alike * 3), $"{name}: which is not how the floor looks without one");
    }

    private void SidesHide()
    {
        // What is high is white, the pit grey and black along its edges. The eye goes on to the right half as far as down at the left edge, and farther at the
        // right one: there it meets the floor past the black, and here the pit's white side.
        const float edge = Deep / 2;
        ReadOnlySpan<Vector3> points = [new(-PitHalf + edge / 2, 0, 0), new(0, 0, 0), new(PitHalf - edge / 2, 0, 0)];
        var floor = new Floor(FromTheLeft) { Colour = x => MathF.Abs(x) < PitHalf - edge ? 0.5f : Pit(x), Sun = -Vector3.UnitY };
        var (without, with) = (Draw(floor, points).Lights, Draw(floor with { Height = Pit }, points).Lights);
        check(Limit.AtMost(without[0], Alike) && Limit.AtLeast(with[0], Alike * 3), $"{name}: behind a pit's near edge its floor is seen farther on");
        check(Limit.AtMost(without[2], Alike) && Limit.AtLeast(with[2], Alike * 3), $"{name}: before its far edge its side is seen");
    }

    private void SidesShade()
    {
        // The sun goes as far to the right as down: the left side's shadow is as long as the pit is deep.
        ReadOnlySpan<Vector3> points = [new(-PitHalf + Deep / 2, 0, 0), new(0, 0, 0), new(PitHalf - Deep / 2, 0, 0), new(-PitHalf * 1.4f, 0, 0)];
        var floor = new Floor(FromAbove) { Sun = Vector3.Normalize(new Vector3(1, -1, 0)) };
        var (without, with) = (Draw(floor, points).Lights, Draw(floor with { Height = Pit }, points).Lights);
        check(Limit.AtMost(with[0], without[0] * 0.1f), $"{name}: a pit's side keeps the sun off its floor beside it");
        check(Limit.AtMost(Apart(with[1..], without[1..]), Alike), $"{name}: and the sun lights what it does not hide as before");
        var around = new Floor(FromAbove);
        (without, with) = (Draw(around, points).Lights, Draw(around with { Height = Pit }, points).Lights);
        check(Limit.AtMost(with[0], without[0] * 0.9f) && Limit.AtMost(with[2], without[2] * 0.9f), $"{name}: less of the light from everywhere gets to a pit's corners");
        check(Limit.AtMost(MathF.Max(MathF.Abs(with[1] - without[1]), MathF.Abs(with[3] - without[3])), Alike), $"{name}: and as much as before to its middle and to what is high");
    }

    private void LeftAsItWas()
    {
        static int MostApart(byte[] one, byte[] other) => one.Zip(other, (left, right) => Math.Abs(left - right)).Max();
        var floor = new Floor(FromTheLeft) { Colour = Pit, Sun = -Vector3.UnitY };
        var without = Draw(floor).Picture;
        check(Limit.AtMost(MostApart(Draw(floor with { Height = Pit, Depth = 0 }).Picture, without), 0), $"{name}: a height picture of no depth changes nothing");
        var far = floor with { From = FromTheLeft * 10, Depth = 0.01f };
        check(Limit.AtMost(MostApart(Draw(far with { Height = Pit }).Picture, Draw(far).Picture), 1), $"{name}: a relief too far to be seen has faded");
    }
}
