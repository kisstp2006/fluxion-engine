// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

/// <summary>The light from everywhere where things move: inside a lift as it goes up and down its shaft, and before
/// a figure that lunges at a shaking flashlight. What moves goes round the same way over and over, so the pictures of
/// two rounds differ by the noise alone, and the pictures of many rounds averaged differ from the place drawn standing
/// still, and settled, by how far the light lags.</summary>
static partial class GiScenarios
{
    /// <summary>The frames of a round (the probes' cascades and halves take turns over six, which goes into it), the
    /// rounds before the pictures are kept, the rounds kept, and the frames of a round looked at.</summary>
    private const int RoundFrames = 66, RoundsBefore = 3, RoundsKept = 4;
    private static readonly int[] FramesLookedAt = [7, 25, 40, 58];
    /// <summary>The most the pictures of two rounds may differ, and the most a picture's light may be from the settled
    /// one's: in a lift, whose walls sweep through the probes, and before what lunges.</summary>
    private const float MostLiftNoise = 0.008f, MostLiftLag = 0.025f, MostLungeNoise = 0.008f, MostLungeLag = 0.03f;
    private static readonly Vector3 LiftSize = new(2.4f, 2.5f, 2.4f);
    private const float ScreenGamma = 2.2f;
    private const float LiftSpeed = 6, LiftWall = 0.1f;

    private static void Moving(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var what = $"{graphics.Device.Backend} {path}";
        foreach (var framesASecond in (ReadOnlySpan<int>)[80, 15])
            if (!Skipped($"lift {framesASecond}"))
                InRounds($"{what}, inside a lift at {framesASecond} frames a second", $"lift-{framesASecond}", () => Lift(graphics, files, path, framesASecond),
                    folder, check, MostLiftNoise, MostLiftLag);
        if (!Skipped("lunge"))
            InRounds($"{what}, what lunges at a shaking flashlight", "lunge", () => Lunge(graphics, files, path), folder, check, MostLungeNoise, MostLungeLag);
    }

    /// <summary>A place and what puts everything in it where it is at a frame of the round.</summary>
    private sealed record Round(Stage Stage, Action<int> Put);

    private static void InRounds(string what, string file, Func<Round> build, string folder, Action<bool, string> check, float mostNoise, float mostLag)
    {
        var pictures = FramesLookedAt.Select(_ => new List<float[]>()).ToArray();
        var round = build();
        using (round.Stage)
        {
            using var target = new Target(round.Stage);
            round.Put(0);
            GlobalIllumination.AwaitFields(round.Stage);
            target.Draw(Settling);
            for (var frame = 0; frame < RoundFrames * (RoundsBefore + RoundsKept); frame++)
            {
                round.Put(frame % RoundFrames);
                var picture = Seen(target.Draw(1));
                var looked = Array.IndexOf(FramesLookedAt, frame % RoundFrames);
                if (looked >= 0 && frame >= RoundFrames * RoundsBefore) pictures[looked].Add(picture);
            }
        }
        var (noise, lag) = (0f, 0f);
        var still = build();
        using (still.Stage)
        {
            using var target = new Target(still.Stage);
            for (var looked = 0; looked < FramesLookedAt.Length; looked++)
            {
                still.Put(FramesLookedAt[looked]);
                GlobalIllumination.AwaitFields(still.Stage);
                target.Draw(Settling);
                var kept = pictures[looked];
                var settled = Mean(Enumerable.Range(0, RoundsKept).Select(_ => Seen(target.Draw(RoundsBefore))).ToList());
                for (var one = 1; one < kept.Count; one++) noise += Change(kept[one], kept[one - 1]) / (kept.Count - 1) / FramesLookedAt.Length;
                lag += Change(Mean(kept), settled) / FramesLookedAt.Length;
                if (looked > 0) continue;
                GlobalIllumination.Save(Unseen(kept[0]), still.Stage.Graphics.Width, still.Stage.Graphics.Height, Path.Combine(folder, "gi", file + ".png"), white: 1);
                GlobalIllumination.Save(Unseen(settled), still.Stage.Graphics.Width, still.Stage.Graphics.Height, Path.Combine(folder, "gi", file + "-settled.png"), white: 1);
            }
        }
        check(Limit.AtMost(noise, mostNoise), $"{what}: the same frame of two rounds is the same but for {noise:P1} of its light");
        check(Limit.AtMost(lag, mostLag), $"{what}: its light is {lag:P1} from what it settles to standing still");
    }

    /// <summary>A picture as a screen shows it, no brighter than its white and as even to the eye as its numbers are: a
    /// dark corner's noise counts as it is seen, beside the lamp's own light.</summary>
    private static float[] Seen(float[] picture)
    {
        for (var at = 0; at < picture.Length; at++) picture[at] = MathF.Pow(Math.Clamp(picture[at], 0, 1), 1 / ScreenGamma);
        return picture;
    }

    private static float[] Unseen(float[] seen) => [.. seen.Select(value => MathF.Pow(value, ScreenGamma))];

    private static float[] Mean(List<float[]> pictures)
    {
        var mean = new float[pictures[0].Length];
        foreach (var picture in pictures)
            for (var at = 0; at < mean.Length; at++) mean[at] += picture[at] / pictures.Count;
        return mean;
    }

    /// <summary>A closed lift lit by a lamp under its ceiling, one of its walls red, in a dark shaft: the camera stands
    /// in it. It goes up for half a round and down for the other.</summary>
    private static Round Lift(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, int framesASecond)
    {
        const float Ev100 = 5, LampLumens = 800, ShaftHalf = 1.6f, ShaftHigh = 40;
        var stage = Lighting.Lit(graphics, files, path, out var environment, 1f / framesASecond);
        environment.Get<Environment3D>().Value.AmbientIntensity = 0;
        stage.World.Spawn(new GlobalIllumination3D());
        var grey = Lighting.Matte(stage, "grey", new Vector4(WallColour, 1));
        var red = Lighting.Matte(stage, "red", new Vector4(0.7f, 0.08f, 0.05f, 1));
        foreach (var side in (ReadOnlySpan<float>)[-1, 1])
        {
            stage.Place(stage.Mesh("shaft side", Mesh3D.Box(new Vector3(Wall, ShaftHigh, ShaftHalf * 2), grey)), new Vector3(side * (ShaftHalf + Wall / 2), 0, 0));
            stage.Place(stage.Mesh("shaft end", Mesh3D.Box(new Vector3(ShaftHalf * 2, ShaftHigh, Wall), grey)), new Vector3(0, 0, side * (ShaftHalf + Wall / 2)));
        }
        var half = LiftSize / 2;
        (string Name, Vector3 At, Vector3 Size, bool Red)[] walls =
        [
            ("floor", new(0, -LiftWall / 2, 0), new(LiftSize.X, LiftWall, LiftSize.Z), false),
            ("ceiling", new(0, LiftSize.Y + LiftWall / 2, 0), new(LiftSize.X, LiftWall, LiftSize.Z), false),
            ("left", new(-half.X, half.Y, 0), new(LiftWall, LiftSize.Y, LiftSize.Z), true),
            ("right", new(half.X, half.Y, 0), new(LiftWall, LiftSize.Y, LiftSize.Z), false),
            ("back", new(0, half.Y, -half.Z), new(LiftSize.X, LiftSize.Y, LiftWall), false),
            ("front", new(0, half.Y, half.Z), new(LiftSize.X, LiftSize.Y, LiftWall), false),
        ];
        var parts = walls.Select(wall => (Entity: stage.Place(stage.Mesh(wall.Name, Mesh3D.Box(wall.Size, wall.Red ? red : grey)), wall.At), wall.At)).ToList();
        // What the lift is to the light from everywhere; its parts are placed one by one below.
        parts.Add((stage.World.Spawn(Transform3D.At(0, 0, 0), new MovingRoom3D { Middle = new Vector3(0, half.Y, 0), Extents = half }), Vector3.Zero));
        var lampAt = new Vector3(0, LiftSize.Y - 0.3f, 0);
        parts.Add((stage.World.Spawn(Transform3D.At(lampAt), new PointLight3D { Intensity = LampLumens, Radius = 0.05f, Range = 10 }, new Shadow3D()), lampAt));
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(Ev100);
        stage.Camera.Get<Camera3D>().Value.Near = 0.05f;
        stage.Renderer.Output = Output3D.ScRgb;
        void Put(int frame)
        {
            // The same way up and down whatever the frames a second, so that the pictures compare.
            var gone = Math.Min(frame, RoundFrames - frame) * LiftSpeed / framesASecond;
            var up = new Vector3(0, gone, 0);
            foreach (var (entity, at) in parts) entity.Get<Transform3D>().Value.Position = at + up;
            Look(stage, new Vector3(0.7f, 1.6f, 0.9f) + up, new Vector3(-0.6f, 1, -1.2f) + up);
        }
        return new Round(stage, Put);
    }

    /// <summary>A dark room, and in it a pale figure the distance field leaves out, as it does what is bent, coming at a
    /// shaking camera whose flashlight follows it.</summary>
    private static Round Lunge(GraphicsDevice graphics, GameFiles files, GeometryPath3D path)
    {
        const float Ev100 = 5, FlashlightLumens = 600, Shake = 0.06f;
        var stage = Lighting.Lit(graphics, files, path, out var environment, 1 / 60f);
        environment.Get<Environment3D>().Value.AmbientIntensity = 0;
        stage.World.Spawn(new GlobalIllumination3D());
        var looks = new Dictionary<Vector3, Handle<Material>>();
        foreach (var slab in HouseSlabs(shutters: true))
        {
            if (!looks.TryGetValue(slab.Colour, out var look)) looks[slab.Colour] = look = Lighting.Matte(stage, $"matte {looks.Count}", new Vector4(slab.Colour, 1));
            stage.Place(stage.Mesh(slab.Name, Mesh3D.Box(slab.High - slab.Low, look)), (slab.Low + slab.High) / 2);
        }
        var pale = Lighting.Matte(stage, "pale", new Vector4(0.8f, 0.7f, 0.75f, 1));
        (Entity Entity, Vector3 At)[] figure =
        [
            (stage.Place(stage.Mesh("body", Mesh3D.Box(new Vector3(0.6f, 0.9f, 0.4f), pale)), Vector3.Zero), new(0, 1.1f, 0)),
            (stage.Place(stage.Mesh("head", Mesh3D.Sphere(0.25f, material: pale)), Vector3.Zero), new(0, 1.8f, 0.05f)),
            (stage.Place(stage.Mesh("arm", Mesh3D.Box(new Vector3(0.15f, 0.15f, 0.8f), pale)), Vector3.Zero), new(0.45f, 1.4f, 0.4f)),
        ];
        foreach (var (entity, _) in figure) entity.Get<MeshInstance3D>().Value.GiMode = GiMode3D.Off;
        var lamp = stage.World.Spawn(Transform3D.At(0, 0, 0), SpotLight3D.Of(FlashlightLumens, 0.5f), new Shadow3D());
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(Ev100);
        stage.Camera.Get<Camera3D>().Value.Near = 0.05f;
        stage.Renderer.Output = Output3D.ScRgb;
        void Put(int frame)
        {
            var turn = MathF.Tau * frame / RoundFrames;
            var near = 0.5f - 0.5f * MathF.Cos(turn);
            var place = new Vector3(0, 0, float.Lerp(-3, 1.4f, near));
            foreach (var (entity, at) in figure) entity.Get<Transform3D>().Value.Position = place + at;
            var shaken = new Vector3(MathF.Sin(turn * 9), MathF.Sin(turn * 11), 0) * Shake;
            var eye = new Vector3(0.2f, 1.6f, 3) + shaken;
            Look(stage, eye, place + new Vector3(0, 1.5f, 0) + shaken);
            lamp.Get<Transform3D>().Value = Transform3D.At(eye + new Vector3(0.25f, -0.2f, 0)) with { Rotation = DarkAndBright.Facing(place + new Vector3(0, 1.5f, 0) - eye) };
        }
        return new Round(stage, Put);
    }
}
