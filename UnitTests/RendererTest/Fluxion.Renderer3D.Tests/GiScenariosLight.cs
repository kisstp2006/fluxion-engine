// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

static partial class GiScenarios
{
    /// <summary>How far the light from everywhere may be from Cycles', cell by cell: on average, and at worst.</summary>
    private const float CyclesMean = 0.25f, CyclesWorst = 0.75f;
    /// <summary>The moon's light and the night sky's, as shares of the sun's and the day sky's.</summary>
    private const float Moonlight = 2.5e-6f;
    private const float LeakNits = 0.5f;
    /// <summary>The frames a late field is kept out: past the 30 the probes wait for it.</summary>
    private const int LateFrames = 60;
    /// <summary>The most frames a door opened or shut, or a lamp moved, may take to settle, and how near it must come.</summary>
    private const int MostSettleFrames = 90;
    private const float Settled = 0.1f;
    /// <summary>How many times as long as the others the house the carried lamp is held against settles.</summary>
    private const int SteadyLonger = 4;

    private static void Light(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var fieldOfView = MathF.PI / 3;
        // The units: an open floor under a sky of one radiance is that radiance times its colour.
        AgainstCycles(graphics, files, path, folder, check, new Room("open ground under a sky of 1000 nits",
            [new Slab("ground", new(-40, -0.2f, -40), new(40, 0, 40), new(0.5f))], [], 1000, new(0, 3, 6), new(0, 0, -2), fieldOfView), indirect: false);
        AgainstCycles(graphics, files, path, folder, check, CornellBox(), indirect: true);
        AgainstCycles(graphics, files, path, folder, check, GlowingRoom(), indirect: false);
        AgainstCycles(graphics, files, path, folder, check, GlowingArch(), indirect: false);
        AgainstCycles(graphics, files, path, folder, check, GlowingRing(), indirect: false);
        var house = HouseSlabs();
        var corner = new Vector3(-Width / 2, 1, -Depth / 2);
        // The sky through a window: its light comes past the window's edges, and off the ground outside.
        AgainstCycles(graphics, files, path, folder, check, new Room("the house lit by the sky through its window",
            house, [], SkyNits, new(-1.5f, 1.6f, 3.5f), corner, fieldOfView), indirect: false);
        // Light only from what glows: the window glazed with a pane as bright as the sky.
        Slab[] glazed = [.. house, new Slab("glowing pane", new(Width / 2 - 0.02f, WindowLow, -WindowHalf), new(Width / 2 + Wall, WindowHigh, WindowHalf), Vector3.Zero, new(SkyNits))];
        AgainstCycles(graphics, files, path, folder, check, new Room("the house lit by a glowing pane in its window",
            glazed, [], 0, new(-1.5f, 1.6f, 3.5f), corner, fieldOfView), indirect: false);
        AgainstCycles(graphics, files, path, folder, check, new Room("the house lit by the sun through its window",
            house, [Sun(SunLux)], SkyNits, new(-1.5f, 1.6f, 3.5f), corner, fieldOfView), indirect: false);
        AgainstCycles(graphics, files, path, folder, check, new Room("the house at night lit by one lamp",
            house, [new Lamp("POINT", new(-1.5f, 2.2f, -2), Vector3.UnitY, 1000, Width: 0.05f)], 0, new(1.5f, 1.6f, 3.5f), corner, fieldOfView), indirect: false);
        // The moonlit house is the sunlit one dimmed: its light from everywhere must not be lost to the atlas's halves.
        AgainstCycles(graphics, files, path, folder, check, new Room("the house lit by the moon through its window",
            house, [Sun(SunLux * Moonlight)], SkyNits * Moonlight, new(-1.5f, 1.6f, 3.5f), corner, fieldOfView), indirect: false, exposure: 1 / Moonlight);
        if (!Skipped("shuttered")) Shuttered(graphics, files, path, folder, check);
        if (!Skipped("shuttered")) Shuttered(graphics, files, path, folder, check, late: true);
        if (!Skipped("door")) Door(graphics, files, path, folder, check);
        if (!Skipped("lamp carried")) MovingLamp(graphics, files, path, folder, check);
        if (!Skipped("strip switched")) SwitchedStrip(graphics, files, path, check);
        if (!Skipped("day ends")) DayEnds(graphics, files, path, check);
        if (!Skipped("lamps out")) LampsOut(graphics, files, path, check);
    }

    /// <summary>A room whose lamps all go out is dark in the next picture, whatever the probes kept of them, as bright as before in the picture
    /// they are lit again in, and half as bright in the one they are dimmed to half in; and what little shines on in the dark is soon all there is.</summary>
    private static void LampsOut(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Ev100 = 4;
        const float Dark = 0.002f, Same = 0.03f, Nearly = 0.08f;
        const int Soon = 16;
        foreach (var (shinesOn, little) in ((string, float)[])[("nothing", Dark), ("a faint light from everywhere", 0.005f), ("a small glowing thing", 0.04f)])
        {
            using var stage = Lighting.Lit(graphics, files, path, out var environment);
            ref var around = ref environment.Get<Environment3D>().Value;
            (around.AmbientIntensity, around.Fog, around.FogDensity) = (shinesOn == "a faint light from everywhere" ? 0.05f : 0, true, 0.01f);
            stage.World.Spawn(new GlobalIllumination3D());
            foreach (var slab in Hall()) stage.Place(stage.Mesh(slab.Name, Mesh3D.Box(slab.High - slab.Low, Lighting.Matte(stage, slab.Name, new Vector4(slab.Colour, 1)))), (slab.Low + slab.High) / 2);
            var red = stage.Resources.Add("red", new Material { Color = new Vector4(0.8f, 0.1f, 0.08f, 1), Roughness = 0.4f, Subsurface = 0.6f });
            stage.Place(stage.Mesh("face", Mesh3D.Sphere(0.35f, 64, 32, red)), new Vector3(0, 1.5f, 2.6f));
            if (shinesOn == "a small glowing thing")
                stage.Place(stage.Mesh("eye", Mesh3D.Sphere(0.03f, 16, 8, stage.Resources.Add("eye", new Material { Emission = new Vector3(20) }))), new Vector3(0.6f, 1.6f, 2.6f));
            var spot = stage.World.Spawn(Transform3D.At(1, 2.6f, 4) with { Rotation = DarkAndBright.Facing(new Vector3(-1, -1.1f, -1.4f)) }, new SpotLight3D { Range = 10, Angle = 0.5f }, new Shadow3D());
            var lamp = stage.World.Spawn(Transform3D.At(-1.5f, 2.5f, 0), new PointLight3D { Range = 12 }, new Shadow3D());
            stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(Ev100);
            stage.Renderer.Output = Output3D.ScRgb;
            Look(stage, new Vector3(0, 1.6f, 4), new Vector3(0, 1.45f, 0));
            using var target = new Target(stage);

            float[] Lit(float share, int frames = 1)
            {
                (spot.Get<SpotLight3D>().Value.Intensity, lamp.Get<PointLight3D>().Value.Intensity) = (4000 * share, 1000 * share);
                return Nits(target.Draw(frames), Ev100);
            }

            GlobalIllumination.AwaitFields(stage);
            var night = shinesOn == "nothing" ? 0 : Lit(0, Settling).Average();
            var lit = Lit(1, Settling);
            Console.WriteLine($"  lamps out but for {shinesOn}: {lit.Average():F2} nits, {lit.Max():F0} at the most, and {night:F4} without the lamps");
            if (shinesOn == "nothing")
            {
                var half = Lit(0.5f).Average() / lit.Average();
                check(MathF.Abs(half - 0.5f) < Same * 0.5f, $"lamps dimmed to half leave half the light in the next picture ({half:P1})");
                var again = Lit(1).Average() / lit.Average();
                check(MathF.Abs(again - 1) < Same, $"and all of it once they are as bright as before ({again:P1})");
                var dark = Lit(0).Max() / lit.Max();
                check(dark < Dark, $"lamps that went out leave the next picture dark ({dark:P2} of the brightest is left)");
                // The screen's own light is of the picture before, which was dark.
                again = Lit(1).Average() / lit.Average();
                check(MathF.Abs(again - 1) < Nearly, $"and lit again the next is nearly as bright as ever ({again:P1})");
            }
            var left = new List<string>();
            var tooMuch = 0f;
            for (var frame = 1; frame <= 64; frame++)
            {
                var more = (Lit(0).Average() - night) / lit.Average();
                if (BitOperations.IsPow2(frame) || frame == Soon) left.Add($"{frame}: {more:P2}");
                if (frame >= Soon) tooMuch = MathF.Max(tooMuch, MathF.Abs(more));
            }
            Console.WriteLine($"  what is left of the lamps' light after so many pictures: {string.Join(", ", left)}");
            check(tooMuch < little, $"the lamps out but for {shinesOn}, no more than that is seen {Soon} pictures later ({tooMuch:P2} of the light)");
        }
    }

    /// <summary>Rooms whose light is found by following paths, against Cycles', which finds it the same way: lit by a lamp
    /// with a size, by what glows, and by the sun and the sky through a window.</summary>
    public static void Traced(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        const int Paths = 256;
        const float MostApart = 0.03f;
        var (width, height) = (graphics.Width, graphics.Height);
        var sunlit = new Room("the house lit by the sun through its window", HouseSlabs(), [Sun(SunLux)], SkyNits, new(-1.5f, 1.6f, 3.5f), new(-Width / 2, 1, -Depth / 2), MathF.PI / 3);
        foreach (var room in (Room[])[CornellBox(), GlowingRoom(), sunlit])
        {
            var name = Name(room.Name);
            if (Theirs(room, room.Bounces, width, height, folder, $"cycles-{name}") is not { } theirs)
            {
                Console.WriteLine($"  no Blender at {Cycles.Blender}, the paths are not compared with Cycles");
                return;
            }
            var ours = Ours(graphics, files, path, room, false, folder, $"paths-{name}", 1, out _, out _, Paths);
            var (mean, worst, ourLight, theirLight) = Cells(ours, theirs, width, height, room.Sky);
            check(Lighting.Finite(ours) && Limit.AtMost(mean, MostApart),
                $"{path}, {room.Name}: paths find Cycles' light within {MostApart:P0} a cell on average ({mean:P1}, {worst:P1} at worst; {ourLight:0.##} nits to {theirLight:0.##})");
        }
    }

    /// <summary>A Cornell box three metres across, open toward the camera, lit by a square under its ceiling.</summary>
    private static Room CornellBox()
    {
        var (white, red, green) = (new Vector3(0.73f), new Vector3(0.63f, 0.065f, 0.05f), new Vector3(0.14f, 0.45f, 0.091f));
        return new Room("a Cornell box", [
            new("floor", new(-1.6f, -0.1f, -1.6f), new(1.6f, 0, 1.5f), white),
            new("ceiling", new(-1.6f, 3, -1.6f), new(1.6f, 3.1f, 1.5f), white),
            new("back", new(-1.6f, 0, -1.6f), new(1.6f, 3, -1.5f), white),
            new("left", new(-1.6f, 0, -1.5f), new(-1.5f, 3, 1.5f), red),
            new("right", new(1.5f, 0, -1.5f), new(1.6f, 3, 1.5f), green),
            new("tall block", new(-0.9f, 0, -0.9f), new(-0.1f, 1.8f, -0.1f), white),
            new("short block", new(0.1f, 0, 0), new(0.9f, 0.9f, 0.8f), white),
        ], [new Lamp("AREA", new(0, 2.98f, 0), -Vector3.UnitY, 1000, Width: 0.8f, Height: 0.8f)], 0, new(0, 1.5f, 5.5f), new(0, 1.5f, 0), MathF.PI / 6, 0.5f);
    }

    /// <summary>A closed room lit only by a panel in its ceiling that glows.</summary>
    private static Room GlowingRoom()
    {
        var white = new Vector3(0.7f);
        return new Room("a closed room lit only by a glowing panel", [
            new("floor", new(-2.2f, -0.2f, -2.7f), new(2.2f, 0, 2.7f), white),
            new("ceiling", new(-2.2f, 3, -2.7f), new(2.2f, 3.2f, 2.7f), white),
            new("back", new(-2.2f, 0, -2.7f), new(2.2f, 3, -2.5f), white),
            new("front", new(-2.2f, 0, 2.5f), new(2.2f, 3, 2.7f), white),
            new("left", new(-2.2f, 0, -2.5f), new(-2, 3, 2.5f), white),
            new("right", new(2, 0, -2.5f), new(2.2f, 3, 2.5f), white),
            new("panel", new(-0.5f, 2.95f, -0.5f), new(0.5f, 3, 0.5f), new(0.7f), new(2000)),
        ], [], 0, new(0.5f, 1.5f, 2.2f), new(-0.5f, 0.8f, -2.5f), MathF.PI / 3);
    }

    /// <summary>A hall lit only by a thin arch that glows, as a stage's row of bulbs does: two posts and a beam, two centimetres
    /// thick.</summary>
    private static Room GlowingArch()
    {
        const float Thick = 0.02f, Half = 1.6f, High = 2.4f;
        var glow = new Vector3(6000);
        return new Room("a closed hall lit only by a thin glowing arch", [
            .. Hall(),
            new("left post", new(-Half, 0, -2), new(-Half + Thick, High, -2 + Thick), Vector3.Zero, glow),
            new("right post", new(Half - Thick, 0, -2), new(Half, High, -2 + Thick), Vector3.Zero, glow),
            new("beam", new(-Half, High, -2), new(Half, High + Thick, -2 + Thick), Vector3.Zero, glow),
        ], [], 0, new(1, 1.6f, 4.2f), new(-0.5f, 1.2f, -4), MathF.PI / 3);
    }

    /// <summary>A thin strip that glows, the only light of a hall, switched off and on again: the hall goes dark, and is lit as it
    /// was.</summary>
    private static void SwitchedStrip(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Ev100 = 4, MostLeft = 0.02f;
        using var stage = Lighting.Lit(graphics, files, path, out var environment);
        environment.Get<Environment3D>().Value.AmbientIntensity = 0;
        stage.World.Spawn(new GlobalIllumination3D());
        foreach (var slab in Hall()) stage.Place(stage.Mesh(slab.Name, Mesh3D.Box(slab.High - slab.Low, Lighting.Matte(stage, slab.Name, new Vector4(slab.Colour, 1)))), (slab.Low + slab.High) / 2);
        var glowing = Glowing(stage, "strip", new Vector3(4000));
        stage.Place(stage.Mesh("strip", Mesh3D.Box(new Vector3(2, 0.03f, 0.03f), glowing)), new Vector3(0, 2.6f, 4.8f));
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(Ev100);
        stage.Renderer.Output = Output3D.ScRgb;
        // The strip itself is behind the camera: what is seen is what it lights.
        Look(stage, new Vector3(0, 1.6f, 4), new Vector3(0, 1, -4));
        using var target = new Target(stage);
        GlobalIllumination.AwaitFields(stage);
        target.Draw(Settling * SteadyLonger);
        var lit = target.Draw(1);
        var what = $"{graphics.Device.Backend} {path}, a thin glowing strip";
        void Switch(Vector3 nits)
        {
            var material = stage.Resources.Get(glowing)!;
            material.Emission = nits;
            material.Changed();
        }
        Switch(Vector3.Zero);
        var dark = target.Draw(MostSettleFrames);
        var left = dark.Zip(lit).Where((_, at) => at % 4 != 3).Sum(pair => pair.First) / lit.Where((_, at) => at % 4 != 3).Sum();
        check(Limit.AtMost(left, MostLeft), $"{what} switched off: its hall is dark within {MostSettleFrames} frames ({left:P1} of its light left)");
        Switch(new Vector3(4000));
        var again = Change(target.Draw(MostSettleFrames), lit);
        check(Limit.AtMost(again, Settled), $"{what} switched on again: its hall is lit within {MostSettleFrames} frames as it was ({again:P1} off)");
    }

    /// <summary>A hall lit only by a low ring that glows round the foot of a block, as those of the tanks do.</summary>
    private static Room GlowingRing()
    {
        const float Thick = 0.03f, Tall = 0.1f, Half = 0.7f;
        var glow = new Vector3(4000);
        return new Room("a closed hall lit only by a low glowing ring", [
            .. Hall(),
            new("tank", new(-Half, 0, -1.5f - Half), new(Half, 2, -1.5f + Half), new(0.3f)),
            new("ring left", new(-Half - Thick, 0, -1.5f - Half), new(-Half, Tall, -1.5f + Half), Vector3.Zero, glow),
            new("ring right", new(Half, 0, -1.5f - Half), new(Half + Thick, Tall, -1.5f + Half), Vector3.Zero, glow),
            new("ring back", new(-Half, 0, -1.5f - Half - Thick), new(Half, Tall, -1.5f - Half), Vector3.Zero, glow),
            new("ring front", new(-Half, 0, -1.5f + Half), new(Half, Tall, -1.5f + Half + Thick), Vector3.Zero, glow),
        ], [], 0, new(1.5f, 1.6f, 4.2f), new(-0.5f, 0.8f, -4), MathF.PI / 3);
    }

    /// <summary>A closed hall eight metres by ten, its walls alike but for a red one.</summary>
    private static Slab[] Hall()
    {
        var grey = new Vector3(0.6f);
        return [
            new("floor", new(-4.2f, -0.2f, -5.2f), new(4.2f, 0, 5.2f), grey),
            new("ceiling", new(-4.2f, 3.5f, -5.2f), new(4.2f, 3.7f, 5.2f), grey),
            new("back", new(-4.2f, 0, -5.2f), new(4.2f, 3.5f, -5), grey),
            new("front", new(-4.2f, 0, 5), new(4.2f, 3.5f, 5.2f), grey),
            new("left", new(-4.2f, 0, -5), new(-4, 3.5f, 5), new(0.6f, 0.1f, 0.08f)),
            new("right", new(4, 0, -5), new(4.2f, 3.5f, 5), grey),
        ];
    }

    /// <summary>The room drawn by both and compared: all their light, or the light from everywhere alone (what is left
    /// of each without the light straight from the lights).</summary>
    private static void AgainstCycles(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, Room room,
        bool indirect, float exposure = 1)
    {
        if (Skipped(room.Name)) return;
        var (width, height) = (graphics.Width, graphics.Height);
        var name = Name(room.Name);
        var what = $"{graphics.Device.Backend} {path}, {room.Name}";
        var theirs = Theirs(room, room.Bounces, width, height, folder, $"cycles-{name}");
        if (theirs is null)
        {
            Console.WriteLine($"  {what}: no Blender at {Cycles.Blender}, not compared with Cycles");
            return;
        }
        var ours = Ours(graphics, files, path, room, true, folder, $"ours-{name}", exposure, out var flicker, out var sparks);
        check(Lighting.Finite(ours), $"{what}: no NaN and nothing infinite");
        check(Limit.AtMost(sparks, MostSparks * graphics.Width * graphics.Height), $"{what}: no lone bright pixels ({sparks})");
        check(Limit.AtMost(flicker, MostFlicker), $"{what}: holds still from frame to frame ({flicker:P2} of its light changes)");
        if (indirect)
        {
            var theirDirect = Theirs(room, 0, width, height, folder, $"cycles-{name}-direct")!;
            var ourDirect = Ours(graphics, files, path, room, false, folder, $"ours-{name}-direct", exposure, out _, out _);
            var direct = Cells(ourDirect, theirDirect, width, height);
            Console.WriteLine($"  {what}: the light straight from the lights is within {direct.Mean:P0} of Cycles' a cell on average, {direct.Worst:P0} at worst");
            (ours, theirs) = (Minus(ours, ourDirect), Minus(theirs, theirDirect));
        }
        var (mean, worst, ourLight, theirLight) = Cells(ours, theirs, width, height, indirect ? -1 : room.Sky);
        if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "ratio")
            for (var row = 0; row < CellsDown; row++)
            {
                var line = new System.Text.StringBuilder("   ");
                for (var column = 0; column < CellsAcross; column++)
                {
                    var (mine, other) = (0.0, 0.0);
                    for (var y = row * (int)height / CellsDown; y < (row + 1) * (int)height / CellsDown; y++)
                        for (var x = column * (int)width / CellsAcross; x < (column + 1) * (int)width / CellsAcross; x++)
                        {
                            mine += GlobalIllumination.Luminance(ours, (y * (int)width + x) * 4);
                            other += GlobalIllumination.Luminance(theirs, (y * (int)width + x) * 4);
                        }
                    line.Append($" {mine / Math.Max(other, 1e-12):0.00}");
                }
                Console.WriteLine(line);
            }
        if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "ratio")
        {
            // Ours over Cycles' a pixel, half of white where they agree, white where ours is twice as bright.
            var ratio = new float[ours.Length];
            for (var at = 0; at < ours.Length; at += 4)
            {
                var share = Math.Clamp(GlobalIllumination.Luminance(ours, at) / MathF.Max(GlobalIllumination.Luminance(theirs, at), 1e-9f), 0, 2) / 2;
                (ratio[at], ratio[at + 1], ratio[at + 2], ratio[at + 3]) = (share, share, share, 1);
            }
            ratio[0] = 1;
            GlobalIllumination.Save(ratio, width, height, Path.Combine(folder, "gi", $"ratio-{name}.png"));
        }
        var light = indirect ? "light from everywhere" : "light";
        check(Limit.AtMost(mean, CyclesMean) && Limit.AtMost(worst, CyclesWorst),
            $"{what}: its {light} is within {mean:P0} of Cycles' a cell on average, {worst:P0} at worst ({ourLight:G3} nits on average against {theirLight:G3})");
    }

    /// <summary>The house with its window shuttered and its door shut, in the sun: no light gets in. Where
    /// <paramref name="late"/>, its field comes only after the probes stopped waiting for it and saw the sun through
    /// walls not yet in it, as on a machine too busy to make it quickly: once it is whole they forget what they
    /// saw.</summary>
    private static void Shuttered(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, bool late = false)
    {
        const float Ev100 = 4;
        var house = Build(graphics, files, path, Ev100, shutters: true);
        using var stage = house.Stage;
        Look(stage, new Vector3(2, 1.6f, 3.5f), new Vector3(-Width / 2, 0.5f, -Depth / 2));
        var what = $"{graphics.Device.Backend} {path}, the shuttered house in the sun{(late ? ", its field late" : "")}";
        if (late && stage.Renderer.Gi is null) stage.Draw();
        if (late && stage.Renderer.Gi is { } gi)
        {
            gi.Fields.HoldMade = true;
            stage.Draw(LateFrames);
            gi.Fields.HoldMade = false;
        }
        var nits = Nits(Inspect(stage, what, folder, late ? "shuttered-late" : "shuttered", check), Ev100);
        var brightest = Percentile(nits, 0.99f);
        check(Limit.Below(nits.Average(), LeakNits) && Limit.Below(brightest, LeakNits * 4), $"{what}: no light leaks in ({nits.Average():F3} nits on average, {brightest:F3} at the brightest edges)");
    }

    /// <summary>The door opened and shut again: the light through it comes within so many frames, and is gone as soon
    /// after, as near as the house drawn with it so from the start.</summary>
    private static void Door(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        const float Ev100 = 10;
        var from = new Vector3(1.5f, 1.6f, -1);
        var at = new Vector3(-Width / 2, 0.8f, Depth / 2 - 1);
        var open = new Vector3(0, 30, 0);
        float Steady(bool opened)
        {
            var steady = Build(graphics, files, path, Ev100);
            using var stage = steady.Stage;
            if (opened) steady.Door.Get<Transform3D>().Value.Position += open;
            Look(stage, from, at);
            using var target = new Target(stage);
            GlobalIllumination.AwaitFields(stage);
            target.Draw(Settling);
            return Nits(target.Draw(1), Ev100).Average();
        }
        var (shut, opened) = (Steady(false), Steady(true));
        var house = Build(graphics, files, path, Ev100);
        using var stage = house.Stage;
        Look(stage, from, at);
        using var target = new Target(stage);
        GlobalIllumination.AwaitFields(stage);
        target.Draw(Settling);
        var what = $"{graphics.Device.Backend} {path}, the door";
        int Until(float goal)
        {
            for (var frame = 1; frame <= MostSettleFrames * 2; frame++)
                if (MathF.Abs(Nits(target.Draw(1), Ev100).Average() - goal) <= Settled * MathF.Abs(opened - shut)) return frame;
            return int.MaxValue;
        }
        house.Door.Get<Transform3D>().Value.Position += open;
        var opening = Until(opened);
        check(Limit.AtMost(opening, MostSettleFrames), $"{what} opened: the light through it comes within {opening} frames ({shut:F2} nits shut, {opened:F2} open)");
        house.Door.Get<Transform3D>().Value.Position -= open;
        var shutting = Until(shut);
        check(Limit.AtMost(shutting, MostSettleFrames), $"{what} shut again: its light is gone within {shutting} frames");
    }

    /// <summary>The house with a lamp in it, by day; the sun sets and the sky goes dark within a second or two, as where hours are made to fly. What the
    /// probes kept is thousands of times as bright as what comes after it, and must not shine on.</summary>
    private static void DayEnds(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Ev100 = 3;
        const int Setting = 60, MostFrames = 2 * MostSettleFrames;
        House AtNight() => Build(graphics, files, path, Ev100, sun: false, sky: SkyNits * Moonlight, lamps: [new Lamp("POINT", new(-1.5f, 2.2f, -2), Vector3.UnitY, 1000, Width: 0.05f)]);
        var (from, at) = (new Vector3(1.5f, 1.6f, 3.5f), new Vector3(-Width / 2, 1, -Depth / 2));
        float night;
        using (var stage = AtNight().Stage)
        {
            Look(stage, from, at);
            using var steady = new Target(stage);
            GlobalIllumination.AwaitFields(stage);
            steady.Draw(Settling);
            night = Nits(steady.Draw(1), Ev100).Average();
        }
        var house = AtNight();
        using var day = house.Stage;
        Look(day, from, at);
        using var target = new Target(day);
        GlobalIllumination.AwaitFields(day);
        void Shine(float share)
        {
            house.Sun.Get<DirectionalLight3D>().Value.Illuminance = SunLux * share;
            foreach (var chunk in day.World.Entities.Query<Environment3D>()) chunk.Column<Environment3D>(0)[0].AmbientIntensity = SkyNits * MathF.Max(share, Moonlight);
        }
        Shine(1);
        target.Draw(Settling);
        for (var frame = 1; frame <= Setting; frame++)
        {
            Shine(1 - frame / (float)Setting);
            target.Draw(1);
        }
        var (taken, left) = (0, float.MaxValue);
        while (taken < MostFrames * 4 && MathF.Abs(left - night) > Settled * night)
        {
            left = Nits(target.Draw(1), Ev100).Average();
            taken++;
        }
        check(Limit.AtMost(taken, MostFrames), $"{graphics.Device.Backend} {path}, the day ends: its light is gone from the house within {taken} frames ({left:F2} nits then, {night:F2} at night)");
    }

    /// <summary>A lamp carried across the dark house and put down: its light follows it, and none is left where it was.</summary>
    private static void MovingLamp(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        const float Ev100 = 3;
        const int Carried = 60;
        var (start, end) = (new Vector3(-2, 1.5f, -3), new Vector3(2, 1.5f, 3));
        var (from, at) = (new Vector3(0, 1.6f, 4), new Vector3(0, 1, -4));
        Lamp Lamp(Vector3 place) => new("POINT", place, Vector3.UnitY, 1000, Width: 0.05f);
        float[] settled;
        {
            var steady = Build(graphics, files, path, Ev100, sun: false, sky: 0, lamps: [Lamp(end)]);
            using var stage = steady.Stage;
            Look(stage, from, at);
            using var target = new Target(stage);
            GlobalIllumination.AwaitFields(stage);
            // The light bounced round a dark house still creeps up for hundreds of frames, a few hundredths all told.
            target.Draw(Settling * SteadyLonger);
            settled = target.Draw(1);
        }
        var house = Build(graphics, files, path, Ev100, sun: false, sky: 0);
        using (var stage = house.Stage)
        {
            var lamp = Light(stage, Lamp(start));
            Look(stage, from, at);
            using var target = new Target(stage);
            GlobalIllumination.AwaitFields(stage);
            target.Draw(Settling);
            var what = $"{graphics.Device.Backend} {path}, a lamp carried across the dark house";
            var finite = true;
            for (var frame = 1; frame <= Carried; frame++)
            {
                lamp.Get<Transform3D>().Value.Position = Vector3.Lerp(start, end, frame / (float)Carried);
                finite &= Lighting.Finite(target.Draw(1));
            }
            check(finite, $"{what}: no NaN and nothing infinite while it moves");
            var last = target.Draw(1);
            var frames = 1;
            for (; frames < MostSettleFrames * 2 && Change(last, settled) > Settled; frames++) last = target.Draw(1);
            var left = Change(last, settled);
            check(Limit.AtMost(left, Settled) && Limit.AtMost(frames, MostSettleFrames), $"{what} and put down: within {frames} frames its light is as if it had always been there ({left:P1} off)");
            var (sparks, share) = Sparks(last, (int)graphics.Width, (int)graphics.Height);
            check(Limit.AtMost(share, MostSparks), $"{what}: no lone bright pixels ({sparks})");
        }
    }

    private static float[] Nits(float[] picture, float ev100)
    {
        var nits = new float[picture.Length / 4];
        for (var at = 0; at < nits.Length; at++) nits[at] = GlobalIllumination.Luminance(picture, at * 4) * 1.2f * MathF.Pow(2, ev100);
        return nits;
    }

    private static float Percentile(float[] values, float share)
    {
        var sorted = values.Where(float.IsFinite).Order().ToArray();
        return sorted.Length == 0 ? float.NaN : sorted[(int)(share * (sorted.Length - 1))];
    }
}
