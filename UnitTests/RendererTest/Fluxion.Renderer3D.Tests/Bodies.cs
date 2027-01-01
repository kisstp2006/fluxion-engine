// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The light from everywhere that figures keep from what is round them: on a floor beside bodies of a few capsules, against the share of
/// the floor's view that rays say they cover; none on the figure itself, and the same on a toon floor.</summary>
static class Bodies
{
    private const float AmbientNits = 100;
    /// <summary>How far the light on the floor may be from what the rays say, of all its light.</summary>
    private const float Tolerance = 0.07f;
    /// <summary>So many rays a side of the square that the half sphere is taken from.</summary>
    private const int Rays = 96;
    private const float FloorSize = 30;

    private static readonly (string Name, BodyPart3D[] Parts)[] Figures =
    [
        ("a ball on the floor", [new(new Vector3(0, 0.3f, 0), new Vector3(0, 0.3f, 0), 0.3f)]),
        ("a post", [new(new Vector3(0, 0.12f, 0), new Vector3(0, 1.6f, 0), 0.12f)]),
        ("a log", [new(new Vector3(-0.6f, 0.2f, 0), new Vector3(0.6f, 0.2f, 0), 0.2f)]),
        ("a slanting pole that goes through the floor", [new(new Vector3(-0.5f, -0.4f, 0), new Vector3(0.6f, 0.9f, 0), 0.1f)]),
        ("somebody standing",
        [
            new(new Vector3(0, 1.0f, 0), new Vector3(0, 1.3f, 0), 0.16f), new(new Vector3(0, 1.62f, 0), new Vector3(0, 1.66f, 0), 0.11f),
            new(new Vector3(-0.1f, 0.06f, 0), new Vector3(-0.1f, 0.85f, 0), 0.07f), new(new Vector3(0.1f, 0.06f, 0), new Vector3(0.1f, 0.85f, 0), 0.07f),
            new(new Vector3(-0.25f, 0.8f, 0), new Vector3(-0.22f, 1.3f, 0), 0.05f), new(new Vector3(0.25f, 0.8f, 0), new Vector3(0.22f, 1.3f, 0), 0.05f),
        ]),
    ];

    private static readonly Vector3[] Beside = [new(0, 0, 0.35f), new(0.45f, 0, 0.3f), new(0, 0, 0.7f), new(-0.9f, 0, 0.3f), new(0.3f, 0, 1.1f)];

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        OnFloor(graphics, files, path, check);
        OnItself(graphics, files, path, check);
    }

    private static Stage Around(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, out Entity environment)
    {
        var stage = Lighting.Lit(graphics, files, path, out environment);
        environment.Get<Environment3D>().Value.AmbientIntensity = AmbientNits;
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(AmbientNits / 1.2f) + 0.5f);
        // From nearly straight above, so that nothing that stands there is in the way.
        stage.Camera.Get<Transform3D>().Value = new Transform3D { Position = new Vector3(0, 5, 0.01f), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2), Scale = Vector3.One };
        return stage;
    }

    private static void OnFloor(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var isToon in (bool[])[false, true])
        {
            using var stage = Around(graphics, files, path, out _);
            var grey = new Material { Name = "floor", Color = new Vector4(0.5f, 0.5f, 0.5f, 1), Specular = 0, Roughness = 1, Shading = isToon ? Shading3D.Toon : Shading3D.Standard };
            stage.Place(stage.Mesh("floor", Mesh3D.Plane(FloorSize, stage.Resources.Add("floor", grey))), Vector3.Zero);
            var bodies = stage.World.ModuleOrAdd<Bodies3D>();
            var open = stage.Draw(4);
            foreach (var (name, parts) in Figures)
            {
                bodies.Begin();
                bodies.Add(parts);
                var shaded = stage.Draw(4);
                var (farthest, said) = (0f, "");
                foreach (var place in Beside)
                {
                    if (parts.Any(part => Distance(place, part) < 0)) continue;
                    var at = stage.PixelOf(place);
                    var light = Lighting.Around(shaded, graphics.Width, at, half: 1) / Lighting.Around(open, graphics.Width, at, half: 1);
                    var expected = 1 - Covered(place, Vector3.UnitY, parts);
                    farthest = MathF.Max(farthest, MathF.Abs(light - expected));
                    said += $" {light:0.00} for {expected:0.00},";
                }
                Console.WriteLine($"  {path}: {name}{(isToon ? " on a toon floor" : "")}:{said.TrimEnd(',')} of the light left");
                check(Limit.AtMost(farthest, Tolerance), $"{path}: {name} keeps as much light from {(isToon ? "a toon" : "the")} floor as rays say ({farthest:0.000} off at most)");
            }
            bodies.Begin();
            check(Pictures.Differing(stage.Draw(4), open) == 0, $"{path}: with nobody there the floor is as it was");
        }
    }

    /// <summary>A ball that is its own body: as light as without, and the floor by it is not.</summary>
    private static void OnItself(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Radius = 0.5f;
        using var stage = Around(graphics, files, path, out _);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 0, 3);
        stage.Place(stage.Mesh("ball", Mesh3D.Sphere(Radius, material: Lighting.Matte(stage, "ball", new Vector4(0.5f, 0.5f, 0.5f, 1)))), Vector3.Zero);
        var before = stage.Draw(4);
        var bodies = stage.World.ModuleOrAdd<Bodies3D>();
        bodies.Begin();
        bodies.Add([new BodyPart3D(new Vector3(0, -0.05f, 0), new Vector3(0, 0.05f, 0), Radius * 0.95f), new BodyPart3D(new Vector3(0, 0.45f, 0), new Vector3(0, 0.8f, 0), 0.2f)]);
        var after = stage.Draw(4);
        var darkest = 1f;
        foreach (var place in (Vector3[])[new(0, 0, Radius), new(0.3f, 0, 0.4f), new(-0.25f, 0.25f, 0.35f), new(0, -0.3f, 0.4f)])
        {
            var at = stage.PixelOf(place);
            darkest = MathF.Min(darkest, Lighting.Around(after, graphics.Width, at) / Lighting.Around(before, graphics.Width, at));
        }
        check(Limit.AtLeast(darkest, 0.98f), $"{path}: a figure's capsules do not shade the figure itself ({darkest:0.000} of its light left)");
    }

    /// <summary>How far a place is from a part's side.</summary>
    private static float Distance(Vector3 place, in BodyPart3D part)
    {
        var along = part.To - part.From;
        var share = along.LengthSquared() > 0 ? Math.Clamp(Vector3.Dot(place - part.From, along) / along.LengthSquared(), 0, 1) : 0;
        return Vector3.Distance(place, part.From + along * share) - part.Radius;
    }

    /// <summary>The share of the light from everywhere on a surface that parts keep from it: of rays as dense as the cosine, those that meet one.</summary>
    private static float Covered(Vector3 place, Vector3 normal, BodyPart3D[] parts)
    {
        var side = Vector3.Normalize(Vector3.Cross(normal, MathF.Abs(normal.X) < 0.5f ? Vector3.UnitX : Vector3.UnitZ));
        var other = Vector3.Cross(normal, side);
        var met = 0;
        for (var row = 0; row < Rays; row++)
            for (var column = 0; column < Rays; column++)
            {
                var (sine, turn) = (MathF.Sqrt((row + 0.5f) / Rays), MathF.Tau * (column + 0.5f) / Rays);
                var way = side * (sine * MathF.Cos(turn)) + other * (sine * MathF.Sin(turn)) + normal * MathF.Sqrt(1 - sine * sine);
                if (parts.Any(part => Meets(place, way, part))) met++;
            }
        return met / (float)(Rays * Rays);
    }

    /// <summary>Whether a ray meets a part: walked by how far the part is, which no step goes past.</summary>
    private static bool Meets(Vector3 place, Vector3 way, in BodyPart3D part)
    {
        const float Near = 0.002f, Far = 6;
        for (var gone = 0f; gone < Far;)
        {
            var far = Distance(place + way * gone, part);
            if (far < Near) return true;
            gone += far;
        }
        return false;
    }
}
