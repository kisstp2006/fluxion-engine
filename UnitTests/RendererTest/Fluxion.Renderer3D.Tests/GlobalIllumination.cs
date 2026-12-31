// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The light from everywhere, in a closed room: a lamp's light passed about the walls reaches a ceiling no
/// light shines on, as much as the walls give back; and a sun outside, with a bright ambient light that stood in for
/// the sky until now, leaves the room dark, whether its walls are as thick as a house's or have no thickness at all.</summary>
static class GlobalIllumination
{
    /// <summary>The room's inside, in metres, and how much of the light its walls give back.</summary>
    private const float RoomWidth = 6, RoomHeight = 3, RoomDepth = 9, Reflectance = 0.6f, WallThickness = 0.2f;
    private const float SpotLumens = 2000, SpotAngle = 0.5f, SpotBlend = 0.2f;
    /// <summary>How far the ceiling may be from what is reckoned for it, as a share.</summary>
    private const float LampTolerance = 0.3f;
    /// <summary>The most a closed room under the sun may show of it, in nits on average: an ambient-lit room shows about
    /// 96, the walls outside some 19000.</summary>
    private const float LeakNits = 0.5f;
    private const float SunLux = 100_000, SkyNits = 8000;
    /// <summary>Frames for the probes to settle.</summary>
    private const int Settling = 160;
    private const float ScRgbWhite = 80, Ev100 = 4;
    /// <summary>The lightmap's texels a metre, and the most frames a bake may take.</summary>
    private const float LightmapTexels = 8;
    private const int MostBakeFrames = 4000;
    /// <summary>The normal map's lean (its sine), the glowing panel's nits, and how much the floor's light must differ
    /// between the leans, as a share of the unleaned.</summary>
    private const float LeanSine = 0.6f, PanelNits = 400, LeanContrast = 0.15f;
    /// <summary>The ball's radius, its lightmap's texels a metre, the ambient light, how far in from its outline its
    /// pixels are taken, and how much larger its steps may be lightmapped, as a factor and over that.</summary>
    private const float BallRadius = 0.5f, BallTexels = 48, BallAmbient = 100, BallInside = 0.8f, SeamGrowth = 1.5f, SeamFloor = 0.005f;
    /// <summary>Where the side wall is seen from and toward; the heights whose rows of pixels it is read along, from how
    /// far along to how far, and how near the floor and the ceiling; and the most its light's change from a pixel to the
    /// next may differ from the change before, as a share of the light.</summary>
    private static readonly Vector3 BandsEye = new(0, 1.5f, 3.5f), BandsAt = new(RoomWidth / 2, 1.25f, -1);
    private static readonly float[] BandHeights = [0.75f, 1.25f, 1.75f, 2.25f];
    private const float BandsFrom = -3.5f, BandsTo = 2, BandsLow = 0.3f, BandStep = 0.015f;
    /// <summary>The longest the meshes' fields may take to be made.</summary>
    private const double MostFieldSeconds = 120;
    /// <summary>The floor the idle probes are found over, its side and thickness, and the boxes' side; how far a point
    /// is lifted off its surface before its probes are found, and how far from every surface a probe is taken to be no
    /// surface's, both in spacings.</summary>
    private const float IdleFloor = 8, IdleFloorThickness = 0.2f, IdleBox = 0.5f, Lift = 0.15f, FarFromSurfaces = 2.5f;
    /// <summary>One turn in how many a probe nothing reads is lit (gi-probe-wake.fxs); the frames watched, in which the
    /// nearest cascade has three times that many turns and the next that many; and fewer than how many of the nearest
    /// cascade's probes over the floor are lit at every turn (557 when this was set).</summary>
    private const int RefreshTurns = 8, TurnsWatched = 3 * RefreshTurns, MostAwake = 600;
    /// <summary>The least share of the probes far from every surface that nothing wakes: a ray that skims the floor's edge until
    /// it is out of steps ends in the open, and reads the eight probes there, which are lit for a few turns more.</summary>
    private const float LeastIdle = 0.98f;
    /// <summary>Where the eye is over the floor; where a box rests on it; where one left out of the GI hangs in the air,
    /// and where one is set down in the air later.</summary>
    private static readonly Vector3 IdleEye = new(0.5f, 1.5f, 0.5f), RestingAt = new(-3, IdleBox / 2, 3), HeldAt = new(-2.5f, 3.5f, -2.5f),
        WokenAt = new(2.5f, 3.5f, 2.5f), MovedTo = new(2.5f, 3.5f, -1.5f);

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        Lamp(graphics, files, path, folder, check);
        Bands(graphics, files, path, folder, check);
        Sunlit(graphics, files, path, folder, check, Environment.GetEnvironmentVariable("FLUXION_GI_WALL") is { } wall ? float.Parse(wall, System.Globalization.CultureInfo.InvariantCulture) : WallThickness);
        Sunlit(graphics, files, path, folder, check, 0);
        Building(graphics, files, path, folder, check);
        ManyLamps(graphics, files, path, folder, check);
        SunlitMirrors(graphics, files, path, folder, check);
        IdleProbes(graphics, files, path, check);
        SidesOfAWall(graphics, files, path, check);
        CornerUnderARoof(graphics, files, path, folder, check);
        Paces(graphics, files, path, check);
    }

    /// <summary>However many frames are drawn a second, the probes are lit no more than sixty times in it, and a room follows its lamp as fast: half a
    /// second after it was switched on the ceiling is as bright at 240 frames a second as at 60.</summary>
    private static void Paces(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Usual = 60, Fast = 240;
        const float Watched = 0.5f, Tolerance = 0.03f;
        (float Light, int Turns) After(int framesASecond)
        {
            using var stage = Room(graphics, files, path, true, 0, WallThickness, frameSeconds: 1f / framesASecond);
            var ceiling = new Vector3(0, RoomHeight, -1);
            stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(Ev100);
            Look(stage, new Vector3(0, 1.2f, 4), ceiling);
            AwaitFields(stage);
            var target = graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled },
                label: "a room that follows its lamp");
            // What tests hold to the last bit takes every turn; a game's frames do not.
            var wasRepeatable = SceneRenderer3D.Repeatable;
            SceneRenderer3D.Repeatable = false;
            try
            {
                stage.World.Spawn(Transform3D.At(0, RoomHeight - 0.1f, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) },
                    new SpotLight3D { Intensity = SpotLumens, Angle = SpotAngle, Blend = SpotBlend, Range = 20, Radius = 0.05f });
                var turns = 0;
                for (var frame = 0; frame < framesASecond * Watched; frame++)
                {
                    stage.DrawInto(target);
                    turns += stage.Renderer.Gi!.Probes.TakesTurn ? 1 : 0;
                }
                return (NitsAt(stage, ceiling, stage.DrawInto(target)), turns);
            }
            finally
            {
                SceneRenderer3D.Repeatable = wasRepeatable;
                graphics.Device.Destroy(target);
            }
        }
        var (usual, fast) = (After(Usual), After(Fast));
        var what = $"{graphics.Device.Backend} {path}, a lamp switched on {Watched} s ago";
        check(Math.Abs(usual.Turns - Usual * Watched) <= 1 && Math.Abs(fast.Turns - Usual * Watched) <= 1, $"{what}: the probes are lit {fast.Turns} times at {Fast} frames a second, {usual.Turns} at {Usual}");
        check(usual.Light > 0 && Limit.Below(MathF.Abs(fast.Light / usual.Light - 1), Tolerance), $"{what}: the ceiling is at {fast.Light:0.000} nits at {Fast} frames a second, {usual.Light:0.000} at {Usual}");
    }

    /// <summary>The lamp of the closed room as twenty-four lamps that share its light: the ceiling, lit by what the room passes on alone, takes
    /// as much of it as the share of the lamps the probes' rays are let see where they end.</summary>
    private static void ManyLamps(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        const int Lamps = 24, Usual = 16, All = 64;
        const float Apart = 0.02f, Tolerance = 0.1f;
        float Ceiling(int bounced)
        {
            using var stage = Room(graphics, files, path, true, 0, WallThickness);
            foreach (var chunk in stage.World.Entities.Query<GlobalIllumination3D>()) chunk.Column<GlobalIllumination3D>(0)[0].BounceLights = bounced;
            for (var lamp = 0; lamp < Lamps; lamp++)
                stage.World.Spawn(Transform3D.At((lamp - Lamps / 2) * Apart, RoomHeight - 0.1f, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) },
                    new SpotLight3D { Intensity = SpotLumens / Lamps, Angle = SpotAngle, Blend = SpotBlend, Range = 20, Radius = 0.05f });
            var ceiling = new Vector3(0, RoomHeight, -1);
            Look(stage, new Vector3(0, 1.2f, 4), ceiling);
            return Measure(stage, ceiling, out _, folder, $"gi-lamps-{bounced}");
        }
        var (usual, all) = (Ceiling(Usual), Ceiling(All));
        Console.WriteLine($"  {graphics.Device.Backend} {path}, a ceiling under {Lamps} lamps: {usual:0.000} nits with {Usual} of them bounced, {all:0.000} with all");
        check(Limit.Below(MathF.Abs(usual / all - (float)Usual / Lamps), Tolerance), $"{graphics.Device.Backend} {path}: {Usual} of {Lamps} lamps bounced give {usual / all:P0} of the light");
    }

    /// <summary>The closed room as a corner of a building of forty metres, and of one of a hundred, all of it one mesh, under the sun: the usual field
    /// of the first keeps the light out, in centimetres as in metres; in the second a voxel is thicker than its walls, and it does when asked finer.</summary>
    private static void Building(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        const float Post = 1;
        const float Centimetre = 0.01f;
        ReadOnlySpan<(float Length, float Detail, float Unit)> buildings = [(40, 1, 1), (100, 1, 1), (100, Mesh3D.MostFieldDetail, 1), (40, 1, Centimetre)];
        Span<float> leaked = stackalloc float[buildings.Length];
        for (var each = 0; each < leaked.Length; each++)
        {
            using var stage = Lighting.Lit(graphics, files, path, out var environment);
            environment.Get<Environment3D>().Value.AmbientIntensity = SkyNits;
            stage.World.Spawn(new GlobalIllumination3D());
            var look = Lighting.Matte(stage, "walls", new Vector4(Reflectance, Reflectance, Reflectance, 1), doubleSided: true);
            var (across, deep) = (RoomWidth + 2 * WallThickness, RoomDepth + 2 * WallThickness);
            var (flat, side) = (Mesh3D.Box(new Vector3(across, WallThickness, deep), look), Mesh3D.Box(new Vector3(WallThickness, RoomHeight, deep), look));
            var (end, post) = (Mesh3D.Box(new Vector3(RoomWidth, RoomHeight, WallThickness), look), Mesh3D.Box(new Vector3(Post), look));
            var building = Mesh3D.Joined(
                (flat, Transform3D.At(0, -WallThickness / 2, 0)), (flat, Transform3D.At(0, RoomHeight + WallThickness / 2, 0)),
                (side, Transform3D.At(-(RoomWidth + WallThickness) / 2, RoomHeight / 2, 0)), (side, Transform3D.At((RoomWidth + WallThickness) / 2, RoomHeight / 2, 0)),
                (end, Transform3D.At(0, RoomHeight / 2, -(RoomDepth + WallThickness) / 2)), (end, Transform3D.At(0, RoomHeight / 2, (RoomDepth + WallThickness) / 2)),
                (post, Transform3D.At(buildings[each].Length - (across + Post) / 2, Post / 2, 0)));
            var unit = buildings[each].Unit;
            if (unit != 1) building = Mesh3D.Joined((building, new Transform3D { Rotation = Quaternion.Identity, Scale = new Vector3(1 / unit) }));
            building.DistanceFieldDetail = buildings[each].Detail;
            stage.Place(stage.Mesh("building", building), Vector3.Zero, scale: new Vector3(unit));
            stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(Ev100);
            stage.Renderer.Output = Output3D.ScRgb;
            stage.World.Spawn(Transform3D.At(0, 10, 0) with { Rotation = DarkAndBright.Facing(new Vector3(0.3f, -0.8f, -0.4f)) }, new DirectionalLight3D { Illuminance = SunLux }, new Shadow3D());
            Look(stage, new Vector3(0, 1.2f, 4), new Vector3(0, 1, -2));
            Measure(stage, new Vector3(0, 1, -RoomDepth / 2), out var picture, folder, $"gi-building-{each}");
            leaked[each] = Mean(stage, picture);
        }
        Console.WriteLine($"  {graphics.Device.Backend} {path}, a room in a building of one mesh: {leaked[0]:0.000} nits leak in at {buildings[0].Length} m, {leaked[1]:0.000} at {buildings[1].Length} m, there {leaked[2]:0.000} with a field asked {buildings[2].Detail} times as fine; {leaked[3]:0.000} at {buildings[3].Length} m made in centimetres");
        check(Limit.Below(leaked[0], LeakNits) && Limit.Below(leaked[2], LeakNits) && Limit.Below(leaked[3], LeakNits),
            $"{graphics.Device.Backend} {path}, a room in a building of one mesh under the sun: {leaked[0]:0.000} nits leak in at {buildings[0].Length} m, {leaked[2]:0.000} at {buildings[2].Length} m with a field asked finer, {leaked[3]:0.000} at {buildings[3].Length} m made in centimetres");
    }

    /// <summary>Probes no surface reads are lit only to keep their light. Over a floor in the open, every probe of the
    /// nearest cascade is lit at its first turn; then those a point of the floor reads are lit at every turn, those far
    /// from every surface, but the few a ray ends beside, one turn in <see cref="RefreshTurns"/>, and fewer than <see cref="MostAwake"/> at every turn;
    /// those round a box left out of the GI, which the distance field does not hold, are lit at every turn as its
    /// surfaces read them; and a box set down in the air, or moved through it, has the probes round it lit at every turn
    /// of their cascade from the first once the field holds it there, and those round where it was one in eight again.</summary>
    private static void IdleProbes(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lighting.Lit(graphics, files, path, out _);
        stage.World.Spawn(new GlobalIllumination3D());
        var grey = Lighting.Matte(stage, "grey", new Vector4(Reflectance, Reflectance, Reflectance, 1));
        stage.Place(stage.Mesh("floor", Mesh3D.Box(new Vector3(IdleFloor, IdleFloorThickness, IdleFloor), grey)), new Vector3(0, -IdleFloorThickness / 2, 0));
        var box = stage.Mesh("box", Mesh3D.Box(new Vector3(IdleBox), grey));
        stage.Place(box, RestingAt);
        stage.Place(box, HeldAt).Get<MeshInstance3D>().Value.GiMode = GiMode3D.Off;
        Look(stage, IdleEye, new Vector3(0, 0, -IdleFloor));
        AwaitFields(stage);
        stage.Draw();
        var what = $"{graphics.Device.Backend} {path}, probes over a floor in the open";
        var nearest = stage.Renderer.Gi!.Probes.CascadePlace(0);
        var (spacing, first) = (nearest.W, Vector3.Round(new Vector3(nearest.X, nearest.Y, nearest.Z) / nearest.W));
        var window = Enumerable.Range(0, ProbeGi3D.PerCascade)
            .Select(index => first + new Vector3(index % ProbeGi3D.Across, index / ProbeGi3D.Across % ProbeGi3D.Up, index / (ProbeGi3D.Across * ProbeGi3D.Up))).ToArray();
        check(window.All(place => HasBeenLit(stage, 0, place)), $"{what}: every probe of the nearest cascade is lit at its first turn");
        var half = new Vector3(IdleBox / 2);
        (Vector3 Low, Vector3 High)[] surfaces =
        [
            (new Vector3(-IdleFloor / 2, -IdleFloorThickness, -IdleFloor / 2), new Vector3(IdleFloor / 2, 0, IdleFloor / 2)),
            (RestingAt - half, RestingAt + half), (HeldAt - half, HeldAt + half),
        ];
        var turns = Turns(stage);
        var (read, readAwake, far, farRefreshed, awake) = (0, 0, 0, 0, 0);
        foreach (var place in window)
        {
            var isAwake = Awake(turns, 0, place);
            awake += isAwake ? 1 : 0;
            // A point of the floor's top, lifted off it, within a spacing of the probe along each axis.
            var reach = IdleFloor / 2 / spacing + 1;
            if (MathF.Abs(place.X) < reach && MathF.Abs(place.Z) < reach && MathF.Abs(place.Y - Lift) < 1) (read, readAwake) = (read + 1, readAwake + (isAwake ? 1 : 0));
            if (surfaces.All(surface => Distance(place * spacing, surface.Low, surface.High) > FarFromSurfaces * spacing))
                (far, farRefreshed) = (far + 1, farRefreshed + (Refreshed(turns, 0, place) ? 1 : 0));
        }
        check(read > 0 && readAwake == read, $"{what}: every probe a point of the floor reads is lit at every turn ({readAwake} of {read})");
        check(far > 0 && Limit.AtLeast(farRefreshed, far * LeastIdle),
              $"{what}: the probes farther than {FarFromSurfaces} spacings from every surface are lit one turn in {RefreshTurns}, to keep their light ({farRefreshed} of {far})");
        check(Limit.Below(awake, MostAwake), $"{what}: fewer than {MostAwake} of the nearest cascade's probes are lit at every turn ({awake})");
        check(Round(HeldAt, spacing).All(place => Awake(turns, 0, place)), $"{what}: the probes round a box left out of the GI are lit at every turn");
        check(Round(WokenAt, spacing).All(place => Refreshed(turns, 0, place)), $"{what}: the probes round where a box will be set down are lit one turn in {RefreshTurns}");
        // A new instance has the whole field composed again, and the probes wait for it: they are lit again in the frame
        // it is whole.
        var woken = stage.Place(box, WokenAt);
        AwaitFields(stage);
        turns = Wakes(WokenAt, "a box set down in the air");
        check(Round(MovedTo, spacing).All(place => Refreshed(turns, 0, place)), $"{what}: the probes round where it will be moved are lit one turn in {RefreshTurns}");
        // A moved one has only the field round where it was and where it is composed again, the same frame.
        woken.Get<Transform3D>().Value = Transform3D.At(MovedTo);
        Wakes(MovedTo, "the box moved");
        // Rays that met it there in a coarse field the frame before it moved have the probes round it lit a turn more.
        turns = Turns(stage);
        check(Round(WokenAt, spacing).All(place => Refreshed(turns, 0, place)), $"{what}: the probes round where it was are lit one turn in {RefreshTurns} again");

        // From the next frame, the nearest cascade's probes round the box are lit at every turn, and the next cascade's.
        (int[][] Lit, int[] Of) Wakes(Vector3 at, string which)
        {
            var watched = Turns(stage);
            check(Round(at, spacing).All(place => Awake(watched, 0, place)), $"{what}: {which} has the nearest cascade's probes round it lit at every turn");
            check(Round(at, spacing * 2).All(place => Awake(watched, 1, place)), $"{what}: {which} has the next cascade's lit at every turn of theirs");
            return watched;
        }
    }

    /// <summary>A probe standing in a room's wall over its ceiling's edge has a way out about as short down into the room as out behind the wall,
    /// and few of its rays find the room: it goes out on the side of the eye, which is in the room, at whatever turn it is lit first.
    /// From behind the wall it would tell of another place, and leave the room's surfaces without its light for as long as it stands there.</summary>
    public static void SidesOfAWall(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        // The probes stand at whole metres: how far to the side and below them the room's edge is, and how far behind them the wall ends.
        const float Aside = 0.1f, Below = 0.2f, Behind = 0.3f;
        const float Large = 2.5f, Length = 6;
        // Each start is lit by the ways of another turn, and once more from where it was pushed.
        const int Starts = 32, FramesAStart = 3, ProbesEachWay = 2;
        using var stage = Lighting.Lit(graphics, files, path, out _);
        stage.World.Spawn(new GlobalIllumination3D());
        var grey = Lighting.Matte(stage, "grey", new Vector4(Reflectance, Reflectance, Reflectance, 1));
        void Slab(string name, Vector3 low, Vector3 high) => stage.Place(stage.Mesh(name, Mesh3D.Box(high - low, grey)), (low + high) / 2);
        Slab("wall", new Vector3(-Aside, -Large, -Length / 2), new Vector3(Behind, Large, Length / 2));
        Slab("ceiling", new Vector3(-Large, -Below, -Length / 2), new Vector3(-Aside, Large, Length / 2));
        Look(stage, new Vector3(-2, -0.6f, 5), new Vector3(-1, -1, 0));
        AwaitFields(stage);
        stage.Draw();
        var gi = stage.Renderer.Gi!;
        var states = new float[ProbeGi3D.PerCascade * 8];
        var (stood, behind) = (0, 0);
        for (var start = 0; start < Starts; start++)
        {
            gi.Probes.Forget(gi.Atlas);
            for (var frame = 0; frame < FramesAStart; frame++) stage.Draw();
            stage.Graphics.Device.ReadBuffer(gi.Probes.States, 0, states.AsSpan());
            for (var along = -ProbesEachWay; along <= ProbesEachWay; along++)
            {
                var pushed = states.AsSpan(Slot(new Vector3(0, 0, along)) * 8, 3);
                (stood, behind) = (stood + 1, behind + (pushed[0] < -Aside && pushed[1] < -Below ? 0 : 1));
            }
        }
        check(behind == 0, $"{graphics.Device.Backend} {path}, probes standing in a room's wall: each goes out into the room, where the eye is, at whatever turn it is lit first ({behind} of {stood} did not)");
    }

    /// <summary>The far corners of a closed room whose wall stands at a whole metre, as the probes do: one over the roof is in the wall's own plane, in the sky's
    /// light, and sees past the roof's edge a hand's breadth beside the corner. A wall takes no light from a probe in its plane, on whichever side of it
    /// rounding puts it.</summary>
    public static void CornerUnderARoof(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        // The east wall stands a hair past the probes' plane, so that they are the hair before it.
        const float Hair = 0.0005f, Wall = 0.2f, Ceiling = 2.8f, East = 4 + Hair, South = 3;
        // How far from each other face the wall is looked at, and how closely.
        const float InTheCorner = 0.02f, Lens = 0.05f;
        using var stage = Lighting.Lit(graphics, files, path, out var environment);
        environment.Get<Environment3D>().Value.AmbientIntensity = SkyNits;
        stage.World.Spawn(new GlobalIllumination3D());
        var grey = Lighting.Matte(stage, "grey", new Vector4(Reflectance, Reflectance, Reflectance, 1));
        void Slab(string name, Vector3 low, Vector3 high) => stage.Place(stage.Mesh(name, Mesh3D.Box(high - low, grey)), (low + high) / 2);
        Slab("floor", new Vector3(-East - Wall, -Wall, -South - Wall), new Vector3(East + Wall, 0, South + Wall));
        Slab("roof", new Vector3(-East - Wall, Ceiling, -South - Wall), new Vector3(East + Wall, Ceiling + Wall, South + Wall));
        Slab("east", new Vector3(East, 0, -South), new Vector3(East + Wall, Ceiling, South));
        Slab("west", new Vector3(-East - Wall, 0, -South), new Vector3(-East, Ceiling, South));
        Slab("south", new Vector3(-East - Wall, 0, South), new Vector3(East + Wall, Ceiling, South + Wall));
        Slab("north", new Vector3(-East - Wall, 0, -South - Wall), new Vector3(East + Wall, Ceiling, -South));
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(Ev100);
        stage.Renderer.Output = Output3D.ScRgb;
        stage.Camera.Get<Camera3D>().Value.FieldOfView = Lens;
        // The corners are farther from it than the nearest probes reach.
        var eye = new Vector3(-2.7f, 1.62f, 1.9f);
        foreach (var (side, name) in (ReadOnlySpan<(int, string)>)[(1, "south"), (-1, "north")])
        {
            var corner = new Vector3(East, Ceiling - InTheCorner, side * (South - InTheCorner));
            Look(stage, eye, corner);
            var nits = Measure(stage, corner, out _, folder, $"gi-corner-{name}");
            check(Limit.Below(nits, LeakNits), $"{graphics.Device.Backend} {path}, a closed room's {name} corner under the roof: none of the light over it comes in ({nits:0.000} nits)");
        }
    }

    /// <summary>The eight probes <paramref name="spacing"/> apart round <paramref name="point"/>, in spacings: each
    /// within a spacing of it along every axis, as a surface there reads them.</summary>
    private static Vector3[] Round(Vector3 point, float spacing)
    {
        var low = new Vector3(MathF.Floor(point.X / spacing), MathF.Floor(point.Y / spacing), MathF.Floor(point.Z / spacing));
        return [.. Enumerable.Range(0, 8).Select(corner => low + new Vector3(corner & 1, (corner >> 1) & 1, corner >> 2))];
    }

    private static float Distance(Vector3 point, Vector3 low, Vector3 high) => Vector3.Distance(point, Vector3.Clamp(point, low, high));

    /// <summary>Over the next <see cref="TurnsWatched"/> frames, how many each probe of each cascade was lit in, and how
    /// many turns each cascade had. The probes' updates are not spread, so a turn lights a cascade's probes an update a
    /// slot, in whatever order the frame's list has them: the first cascade's numbered from nought, the second's from
    /// <see cref="ProbeGi3D.PerCascade"/>.</summary>
    private static (int[][] Lit, int[] Of) Turns(Stage stage)
    {
        var probes = stage.Renderer.Gi!.Probes;
        var lit = Enumerable.Range(0, ProbeGi3D.Cascades).Select(_ => new int[ProbeGi3D.PerCascade]).ToArray();
        var of = new int[ProbeGi3D.Cascades];
        var counted = new uint[4];
        var updates = new uint[ProbeGi3D.Updated];
        for (var frame = 0; frame < TurnsWatched; frame++)
        {
            stage.Draw();
            stage.Graphics.Device.ReadBuffer(probes.LitArguments, 0, counted.AsSpan());
            stage.Graphics.Device.ReadBuffer(probes.Listed, 0, updates.AsSpan());
            var (firstLit, secondLit) = probes.LitCascades;
            (of[firstLit], of[secondLit]) = (of[firstLit] + 1, of[secondLit] + 1);
            foreach (var update in updates.AsSpan(0, (int)counted[0]))
                lit[update < ProbeGi3D.PerCascade ? firstLit : secondLit][update % ProbeGi3D.PerCascade]++;
        }
        return (lit, of);
    }

    /// <summary>Whether a cascade's probe at a whole place of the world was lit at every turn its cascade had, or only
    /// one turn in <see cref="RefreshTurns"/>.</summary>
    private static bool Awake((int[][] Lit, int[] Of) turns, int cascade, Vector3 place) => turns.Lit[cascade][Slot(place)] == turns.Of[cascade];
    private static bool Refreshed((int[][] Lit, int[] Of) turns, int cascade, Vector3 place) =>
        turns.Lit[cascade][Slot(place)] == turns.Of[cascade] / RefreshTurns;

    /// <summary>Whether a cascade's probe at a whole place of the world has been lit for it: its state, the fifth to
    /// eighth of its eight words, is that place and the turn it was last lit, nought for never.</summary>
    private static bool HasBeenLit(Stage stage, int cascade, Vector3 place)
    {
        var state = new int[4];
        stage.Graphics.Device.ReadBuffer(stage.Renderer.Gi!.Probes.States, (nuint)(((cascade * ProbeGi3D.PerCascade + Slot(place)) * 8 + 4) * sizeof(int)), state.AsSpan());
        return state[3] != 0 && state[0] == (int)place.X && state[1] == (int)place.Y && state[2] == (int)place.Z;
    }

    /// <summary>The slot a probe at a whole place of the world is kept in, in its cascade.</summary>
    private static int Slot(Vector3 place) =>
        (((int)place.Z & (ProbeGi3D.Deep - 1)) * ProbeGi3D.Up + ((int)place.Y & (ProbeGi3D.Up - 1))) * ProbeGi3D.Across + ((int)place.X & (ProbeGi3D.Across - 1));

    /// <summary>A spot light shines down on the floor; the ceiling has only what the room passes on: what the floor's
    /// lit patch sends it, summed over the patch, and an integrating sphere's share for the bounces after the first.</summary>
    private static void Lamp(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var lamp = new Vector3(0, RoomHeight - 0.1f, 0);
        var ceiling = new Vector3(0, RoomHeight, -1);
        var expected = CeilingNits(lamp, ceiling);
        foreach (var on in (bool[])[false, true])
        {
            if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "explain") continue;
            using var stage = Room(graphics, files, path, on, 0, WallThickness);
            stage.World.Spawn(Transform3D.At(lamp) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) },
                new SpotLight3D { Intensity = SpotLumens, Angle = SpotAngle, Blend = SpotBlend, Range = 20, Radius = 0.05f });
            Look(stage, new Vector3(0, 1.2f, 4), new Vector3(0, RoomHeight, -2));
            // A second camera, a mirror's say, close to the ceiling: all it sees is lit by what the room passes on.
            const uint side = 32;
            var second = stage.World.Spawn(Transform3D.At(ceiling - Vector3.UnitY / 2) with { Rotation = DarkAndBright.Facing(Vector3.UnitY) },
                new Camera3D(), RenderView3D.Of(side, side), Exposure3D.At(MathF.Log2(expected / 1.2f)));
            var measured = Measure(stage, ceiling, out var picture, folder, $"gi-lamp-{(on ? "on" : "off")}");
            var what = $"{graphics.Device.Backend} {path}, a lamp in a closed room, GI {(on ? "on" : "off")}";
            var seen = new byte[side * side * 4];
            check(graphics.Views.TryGet(second, out var view), $"{what}: a second camera draws");
            graphics.Device.ReadTexture(view.Texture, seen);
            var light = seen[(side / 2 * side + side / 2) * 4 + 1];
            check(on ? light > 100 : light < 40, $"{what}: a second camera sees the ceiling as {(on ? "bright" : "dark")} as it is ({light} of 255)");
            check(Lighting.Finite(picture), $"{what}: no NaN and nothing infinite");
            if (on) check(Limit.Below(MathF.Abs(measured / expected - 1), LampTolerance), $"{what}: the ceiling takes the room's light ({measured:0.000} nits, {expected:0.000} reckoned)");
            else
            {
                check(Limit.Below(measured, expected * 0.02f), $"{what}: the ceiling is dark ({measured:0.0000} nits)");
                check(!stage.Renderer.Gi!.Fields.IsWhole, $"{what}: nothing of what the light from everywhere works in was made");
                stage.World.Spawn(new GlobalIllumination3D());
                var late = Measure(stage, ceiling, out _, folder, "gi-lamp-later");
                check(Limit.Below(MathF.Abs(late / expected - 1), LampTolerance), $"{what}, on later: the ceiling takes the room's light ({late:0.000} nits, {expected:0.000} reckoned)");
            }
        }
    }

    /// <summary>The lamp's room lit by its probes alone, its side wall seen aslant, so that the point the probes are read
    /// round is moved toward the viewer along the wall: along rows of its pixels, its light changes from a pixel to the
    /// next as it did from the pixel before, as a smooth light does, with no step where the wall goes from one cell of
    /// the probes into the next.</summary>
    private static void Bands(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        using var stage = Room(graphics, files, path, false, 0, WallThickness);
        stage.World.Spawn(new GlobalIllumination3D { ScreenSpace = false, Reflections = false });
        stage.World.Spawn(Transform3D.At(0, RoomHeight - 0.1f, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) },
            new SpotLight3D { Intensity = SpotLumens, Angle = SpotAngle, Blend = SpotBlend, Range = 20, Radius = 0.05f });
        Look(stage, BandsEye, BandsAt);
        Measure(stage, BandsAt, out var picture, folder, "gi-bands");
        var what = $"{graphics.Device.Backend} {path}, a lamp's room by its probes alone";
        check(Lighting.Finite(picture), $"{what}: no NaN and nothing infinite");
        // Where each pixel's ray meets the side wall's plane.
        var (width, height) = ((int)graphics.Width, (int)graphics.Height);
        Matrix4x4.Invert(CameraView3D.From(stage.Lens, stage.Camera.Get<Transform3D>().Value, graphics.Width, graphics.Height, 0).PlainViewProjection, out var back);
        Vector3 OnWall(int x, int y)
        {
            var far = Vector4.Transform(new Vector4((x + 0.5f) / width * 2 - 1, 1 - (y + 0.5f) / height * 2, 0.5f, 1), back);
            var way = new Vector3(far.X, far.Y, far.Z) / far.W - BandsEye;
            return BandsEye + way * ((RoomWidth / 2 - BandsEye.X) / way.X);
        }
        var (worst, worstAt) = (0f, Vector3.Zero);
        foreach (var up in BandHeights)
        {
            var row = stage.PixelOf(new Vector3(RoomWidth / 2, up, BandsAt.Z)).Y;
            var lights = new List<(float Light, Vector3 At)>();
            for (var x = 0; x < width; x++)
            {
                var at = OnWall(x, row);
                if (at.Z < BandsFrom || at.Z > BandsTo || at.Y < BandsLow || at.Y > RoomHeight - BandsLow) continue;
                lights.Add((Luminance(picture, (row * width + x) * 4), at));
            }
            for (var at = 1; at < lights.Count - 1; at++)
            {
                var bend = MathF.Abs(lights[at + 1].Light + lights[at - 1].Light - 2 * lights[at].Light) / lights[at].Light;
                if (bend > worst) (worst, worstAt) = (bend, lights[at].At);
            }
        }
        check(Limit.Below(worst, BandStep),
              $"{what}: along its side wall the light changes from a pixel to the next as from the pixel before, to within {worst:P1} of it ({worstAt.Z:0.00} m along, {worstAt.Y:0.00} up)");
    }

    /// <summary>The nits of a point of the ceiling over the spot: the spot's candela is its lumens over the whole sphere,
    /// as a point light's (Blender's spot), and its cone softens over the blend.</summary>
    private static float CeilingNits(Vector3 lamp, Vector3 ceiling)
    {
        var candela = SpotLumens / (4 * MathF.PI);
        var outer = MathF.Cos(SpotAngle);
        var softening = (1 - outer) * SpotBlend;
        float Falloff(float cosine)
        {
            var inside = Math.Clamp((cosine - outer) / softening, 0, 1);
            return inside * inside * (3 - 2 * inside);
        }
        // The flux the cone sends, and what the floor's patch sends the point.
        const int Steps = 2000;
        var flux = 0.0;
        for (var step = 0; step < Steps; step++) flux += 2 * Math.PI * Falloff(outer + (1 - outer) * (step + 0.5f) / Steps) * (1 - outer) / Steps;
        flux *= candela;
        const float Cell = 0.02f;
        var first = 0.0;
        for (var x = -RoomWidth / 2 + Cell / 2; x < RoomWidth / 2; x += Cell)
            for (var z = -RoomDepth / 2 + Cell / 2; z < RoomDepth / 2; z += Cell)
            {
                var floor = new Vector3(x, 0, z);
                var down = floor - lamp;
                var cosine = -down.Y / down.Length();
                var lit = candela * Falloff(cosine) * cosine / down.LengthSquared();
                if (lit <= 0) continue;
                var up = ceiling - floor;
                var facing = up.Y / up.Length();
                first += Reflectance * lit / MathF.PI * facing * facing / up.LengthSquared() * Cell * Cell;
            }
        var area = 2 * (RoomWidth * RoomHeight + RoomWidth * RoomDepth + RoomHeight * RoomDepth);
        var later = flux * Reflectance * Reflectance / (area * (1 - Reflectance));
        return (float)(Reflectance / MathF.PI * (first + later));
    }

    /// <summary>A sun outside and an ambient light as bright as a sky: inside, the probes see only the walls. Where
    /// walls with no thickness meet, the sun's shadow lets a little of it through along the edge, GI or not; the GI may
    /// pass that on to the walls beside it, as the brightest edges show, but no more.</summary>
    private static void Sunlit(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, float thickness)
    {
        foreach (var on in (bool[])[false, true])
        {
            if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "explain" && !on) continue;
            using var stage = Room(graphics, files, path, on, SkyNits, thickness);
            stage.World.Spawn(Transform3D.At(0, 10, 0) with { Rotation = DarkAndBright.Facing(new Vector3(0.3f, -0.8f, -0.4f)) }, new DirectionalLight3D { Illuminance = SunLux },
                new Shadow3D());
            Look(stage, new Vector3(0, 1.2f, 4), new Vector3(0, 1, -2));
            var middle = Measure(stage, new Vector3(0, 1, -RoomDepth / 2), out var picture, folder, $"gi-sunlit-{(on ? "on" : "off")}");
            var mean = Mean(stage, picture);
            var what = $"{graphics.Device.Backend} {path}, a closed room {(thickness > 0 ? "" : "with walls of no thickness ")}under the sun, GI {(on ? "on" : "off")}";
            check(Lighting.Finite(picture), $"{what}: no NaN and nothing infinite");
            var edges = Percentile(stage, picture, 0.99f);
            if (on) check(Limit.Below(mean, LeakNits) && Limit.Below(middle, LeakNits) && (thickness == 0 || Limit.Below(edges, LeakNits * 4)),
                $"{what}: no light leaks in ({mean:0.000} nits on average, {middle:0.000} on the far wall, {edges:0.000} at the brightest edges)");
            else Console.WriteLine($"  {what}: {mean:0.0} nits on average with the ambient light alone");
        }
    }

    /// <summary>The room under the sun with a half rough metal floor and skirting, seen from its far end: the rays that
    /// begin in a corner, where the field is no finer than the skirting is thick, bring none of the light outside in.</summary>
    private static void SunlitMirrors(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        const float roughness = 0.4f, height = 0.12f, depth = 0.05f;
        static Handle<Material> Metal(Stage stage) => stage.Resources.Add("half rough metal", new Material { Name = "half rough metal", Color = Vector4.One, Metallic = 1, Roughness = roughness });
        using var stage = Room(graphics, files, path, true, SkyNits, WallThickness, floorLook: Metal);
        stage.World.Spawn(Transform3D.At(0, 10, 0) with { Rotation = DarkAndBright.Facing(new Vector3(0.3f, -0.8f, -0.4f)) }, new DirectionalLight3D { Illuminance = SunLux }, new Shadow3D());
        stage.Place(stage.Mesh("end skirting", Mesh3D.Box(new Vector3(RoomWidth, height, depth), Metal(stage))), new Vector3(0, height / 2, (depth - RoomDepth) / 2));
        stage.Place(stage.Mesh("side skirting", Mesh3D.Box(new Vector3(depth, height, RoomDepth), Metal(stage))), new Vector3((RoomWidth - depth) / 2, height / 2, 0));
        var corner = new Vector3(RoomWidth / 2, 0, -RoomDepth / 2);
        Look(stage, new Vector3(-RoomWidth / 2 + 0.5f, 1.6f, RoomDepth / 2 - 0.5f), corner);
        Measure(stage, corner + new Vector3(-depth, height / 2, depth), out var picture, folder, "gi-sunlit-mirrors");
        var (mean, edges) = (Mean(stage, picture), Percentile(stage, picture, 0.99f));
        check(Limit.Below(mean, LeakNits) && Limit.Below(edges, LeakNits * 4),
            $"{graphics.Device.Backend} {path}, a closed room with a metal floor and skirting under the sun: no light leaks into what they reflect ({mean:0.000} nits on average, {edges:0.000} at the brightest edges)");
    }

    /// <summary>The lamp's room and the sun's, their walls lightmapped: the lightmap baked through the field and the
    /// probes, then read in place of the probes' light from everywhere on the walls. The ceiling over the lamp takes as
    /// much as is reckoned for it, and the sun's room stays dark.</summary>
    public static void Lightmapped(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var lamp = new Vector3(0, RoomHeight - 0.1f, 0);
        var ceiling = new Vector3(0, RoomHeight, -1);
        var expected = CeilingNits(lamp, ceiling);
        using (var stage = Room(graphics, files, path, true, 0, WallThickness, lightmapped: true))
        {
            stage.World.Spawn(Transform3D.At(lamp) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) },
                new SpotLight3D { Intensity = SpotLumens, Angle = SpotAngle, Blend = SpotBlend, Range = 20, Radius = 0.05f });
            Look(stage, new Vector3(0, 1.2f, 4), new Vector3(0, RoomHeight, -2));
            var what = $"{graphics.Device.Backend} {path}, a lamp in a closed lightmapped room";
            var bake = Bake(stage, what);
            check(bake.Done, $"{what}: the bake ends ({bake.Progress:P0} of it)");
            var measured = Measure(stage, ceiling, out var picture, folder, "gi-lamp-lightmap");
            check(Lighting.Finite(picture), $"{what}: no NaN and nothing infinite");
            check(Limit.Below(MathF.Abs(measured / expected - 1), LampTolerance), $"{what}: the ceiling takes the room's light ({measured:0.000} nits, {expected:0.000} reckoned)");
        }
        using (var stage = Room(graphics, files, path, true, SkyNits, WallThickness, lightmapped: true))
        {
            stage.World.Spawn(Transform3D.At(0, 10, 0) with { Rotation = DarkAndBright.Facing(new Vector3(0.3f, -0.8f, -0.4f)) }, new DirectionalLight3D { Illuminance = SunLux },
                new Shadow3D());
            Look(stage, new Vector3(0, 1.2f, 4), new Vector3(0, 1, -2));
            var what = $"{graphics.Device.Backend} {path}, a closed lightmapped room under the sun";
            var bake = Bake(stage, what);
            check(bake.Done, $"{what}: the bake ends ({bake.Progress:P0} of it)");
            var middle = Measure(stage, new Vector3(0, 1, -RoomDepth / 2), out var picture, folder, "gi-sunlit-lightmap");
            var mean = Mean(stage, picture);
            var edges = Percentile(stage, picture, 0.99f);
            check(Lighting.Finite(picture), $"{what}: no NaN and nothing infinite");
            check(Limit.Below(mean, LeakNits) && Limit.Below(middle, LeakNits) && Limit.Below(edges, LeakNits * 4),
                $"{what}: no light leaks in ({mean:0.000} nits on average, {middle:0.000} on the far wall, {edges:0.000} at the brightest edges)");
        }
        Leaning(graphics, files, path, folder, check);
        Seams(graphics, files, path, folder, check);
    }

    /// <summary>A floor lit only by a glowing panel at one side, its normal map leaning its every texel one way along
    /// its pictures' u, the other, or not at all: the lightmap's lean shows the panel's side brighter.</summary>
    private static void Leaning(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var floorPoint = new Vector3(0, 0, -1);
        var lights = new float[3];
        for (var way = -1; way <= 1; way++)
        {
            var lean = way * LeanSine;
            using var stage = Room(graphics, files, path, true, 0, WallThickness, lightmapped: true, floorLook: stage =>
            {
                var normal = stage.Resources.Add($"lean {way}", new Picture(1, 1, Format.Rgba8Unorm,
                    [[(byte)MathF.Round(255 * (0.5f + 0.5f * lean)), 128, (byte)MathF.Round(255 * (0.5f + 0.5f * MathF.Sqrt(1 - lean * lean))), 255]]));
                return stage.Resources.Add($"leaning floor {way}", new Material
                {
                    Name = $"leaning floor {way}", Color = new Vector4(Reflectance, Reflectance, Reflectance, 1), Specular = 0, Roughness = 1, NormalPicture = normal,
                });
            });
            var panel = stage.Resources.Add("panel", new Material { Name = "panel", Color = new Vector4(0, 0, 0, 1), Emission = new Vector3(PanelNits), Specular = 0, Roughness = 1 });
            stage.Place(stage.Mesh("panel", Mesh3D.Box(new Vector3(0.1f, 2, 6), panel).Unwrapped(LightmapTexels)), new Vector3(RoomWidth / 2 - 0.2f, 1.5f, -1));
            Look(stage, new Vector3(0, 1.6f, 3), floorPoint);
            var what = $"{graphics.Device.Backend} {path}, a lightmapped floor by a glowing panel, its normal map leaning {(way < 0 ? "one way" : way > 0 ? "the other" : "nowhere")}";
            Bake(stage, what);
            lights[way + 1] = Measure(stage, floorPoint, out var picture, folder, $"gi-lean-{way + 1}");
            check(Lighting.Finite(picture), $"{what}: no NaN and nothing infinite");
        }
        var (one, none, other) = (lights[0], lights[1], lights[2]);
        var what2 = $"{graphics.Device.Backend} {path}, a lightmapped floor's normal map";
        check(Limit.Above(MathF.Abs(one - other), LeanContrast * none) && Limit.Below(MathF.Min(one, other), none) && Limit.Below(none, MathF.Max(one, other)),
            $"{what2} shows in its light from everywhere ({one:0.000}, {none:0.000} unleaned, {other:0.000} nits)");
    }

    /// <summary>A ball lightmapped in the ambient light, its charts meeting all over it, against the same ball lit by
    /// the probes: its pixels step off the line through their neighbours no more than the probes' do.</summary>
    private static void Seams(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var steps = new float[2];
        for (var lightmapped = 0; lightmapped < 2; lightmapped++)
        {
            using var stage = Lighting.Lit(graphics, files, path, out var environment);
            environment.Get<Environment3D>().Value.AmbientIntensity = BallAmbient;
            stage.World.Spawn(new GlobalIllumination3D { ScreenSpace = false, Reflections = false });
            var grey = Lighting.Matte(stage, "grey", new Vector4(Reflectance, Reflectance, Reflectance, 1));
            Mesh3D Made(Mesh3D mesh) => lightmapped == 1 ? mesh.Unwrapped(BallTexels) : mesh;
            stage.Place(stage.Mesh("ground", Made(Mesh3D.Box(new Vector3(8, 0.2f, 8), grey))), new Vector3(0, -0.1f, 0));
            var ball = new Vector3(0, BallRadius, 0);
            stage.Place(stage.Mesh("ball", Made(Mesh3D.Sphere(BallRadius, 32, 16, grey))), ball);
            stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(Ev100);
            stage.Renderer.Output = Output3D.ScRgb;
            var eye = new Vector3(0, 0.9f, 1.6f);
            Look(stage, eye, ball);
            var what = $"{graphics.Device.Backend} {path}, a ball {(lightmapped == 1 ? "lightmapped" : "lit by the probes")} in the ambient light";
            if (lightmapped == 1) Bake(stage, what);
            Measure(stage, ball, out var picture, folder, $"gi-ball-{(lightmapped == 1 ? "lightmap" : "probes")}");
            check(Lighting.Finite(picture), $"{what}: no NaN and nothing infinite");
            // The ball's pixels well inside its outline, and how far each is off the line through its neighbours.
            var middle = stage.PixelOf(ball);
            var view = Vector3.Normalize(ball - eye);
            var side = Vector3.Normalize(Vector3.Cross(view, Vector3.UnitY));
            var radius = Vector2.Distance(new Vector2(middle.X, middle.Y), new Vector2(stage.PixelOf(ball + side * BallRadius).X, stage.PixelOf(ball + side * BallRadius).Y));
            var width = (int)graphics.Width;
            var found = new List<float>();
            var sum = 0f;
            for (var y = (int)(middle.Y - radius); y <= middle.Y + radius; y++)
                for (var x = (int)(middle.X - radius); x <= middle.X + radius; x++)
                {
                    if (Vector2.Distance(new Vector2(x, y), new Vector2(middle.X, middle.Y)) > radius * BallInside) continue;
                    float At(int across, int down) => Luminance(picture, ((y + down) * width + x + across) * 4);
                    var here = At(0, 0);
                    sum += here;
                    // How far each pixel is off the line through its neighbours: shading leans, a seam steps.
                    found.Add(MathF.Max(MathF.Abs(At(1, 0) + At(-1, 0) - 2 * here), MathF.Abs(At(0, 1) + At(0, -1) - 2 * here)));
                }
            if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "seams")
            {
                var mean = sum / found.Count;
                var shown = new float[picture.Length];
                for (var y = (int)(middle.Y - radius) + 1; y < middle.Y + radius - 1; y++)
                    for (var x = (int)(middle.X - radius) + 1; x < middle.X + radius - 1; x++)
                    {
                        float At(int across, int down) => Luminance(picture, ((y + down) * width + x + across) * 4);
                        var off = MathF.Max(MathF.Abs(At(1, 0) + At(-1, 0) - 2 * At(0, 0)), MathF.Abs(At(0, 1) + At(0, -1) - 2 * At(0, 0))) / mean * 40;
                        shown[(y * width + x) * 4] = shown[(y * width + x) * 4 + 1] = shown[(y * width + x) * 4 + 2] = off;
                        shown[(y * width + x) * 4 + 3] = 1;
                    }
                Save(shown, graphics.Width, graphics.Height, Path.Combine(folder, $"gi-ball-steps-{lightmapped}.png"));
            }
            found.Sort();
            steps[lightmapped] = found.Count == 0 ? float.NaN : found[(int)(found.Count * 0.99f)] / (sum / found.Count);
            Console.WriteLine($"  {what}: its pixels are at most {steps[lightmapped]:P2} of its light off the line through their neighbours ({found.Count} pixels)");
        }
        check(Limit.AtMost(steps[1], MathF.Max(steps[0] * SeamGrowth, steps[0] + SeamFloor)),
            $"{graphics.Device.Backend} {path}, a lightmapped ball shows no seams ({steps[1]:P2} steps against {steps[0]:P2} lit by the probes)");
    }

    /// <summary>Draws until the meshes' distance fields, made apart from the frames, are in the world's field, as a game
    /// would behind its loading screen. While they are made nothing is drawn: the probes' rays turn with each frame, and
    /// a busy computer would otherwise have them at another turn once the field is whole.</summary>
    internal static void AwaitFields(Stage stage, Action? draw = null)
    {
        if (stage.Renderer.Gi is not { } gi) return;
        draw ??= () => stage.Draw();
        draw();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (gi.Active && (gi.Fields.Pending > 0 || gi.Fields.Waiting > 0) && clock.Elapsed.TotalSeconds < MostFieldSeconds)
            if (gi.Fields.BeingMade > 0) Thread.Sleep(1);
            else draw();
        if (gi.Fields.Pending > 0 || gi.Fields.Waiting > 0)
            Console.WriteLine($"  the fields were not done after {clock.Elapsed.TotalSeconds:0} s: {gi.Fields.Pending} meshes' still being made, {gi.Fields.Waiting} bricks waiting");
    }

    /// <summary>Settles the probes, bakes the stage's lightmap and gives the world it.</summary>
    private static LightmapBake3D Bake(Stage stage, string what)
    {
        AwaitFields(stage);
        stage.Draw(Settling);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var bake = stage.Renderer.BakeLightmap(stage.World, new LightmapGI3D { TexelsPerUnit = LightmapTexels, Quality = LightmapGI3D.QualityLevel.High });
        var frames = 0;
        for (; !bake.Done && frames < MostBakeFrames; frames++) stage.Draw();
        Console.WriteLine($"  {what}: baked {bake.Instances} instances, {bake.Texels} texels in a {bake.Result?.Width}x{bake.Result?.Height} lightmap, {bake.Settings.Rays} rays each, in {frames} frames, {clock.Elapsed.TotalSeconds:0.0} s");
        if (bake.Result is { } result)
        {
            // As a file and back, as a game would load it.
            using var file = new MemoryStream();
            result.Write(file);
            var read = Lightmap3D.Read(file.ToArray(), "lightmap");
            stage.World.Spawn(new LightmapGI3D { Data = stage.Resources.Add("lightmap", read) });
        }
        return bake;
    }

    /// <summary>The room, its inside as wide, high and deep as the constants say: from six slabs as thick as
    /// <paramref name="thickness"/>, or from a box's faces with none.</summary>
    private static Stage Room(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, bool on, float ambient, float thickness, bool lightmapped = false,
        Func<Stage, Handle<Material>>? floorLook = null, float? frameSeconds = null)
    {
        Mesh3D Box(Vector3 size, Handle<Material> material) =>
            lightmapped ? Mesh3D.Box(size, material).Unwrapped(LightmapTexels) : Mesh3D.Box(size, material);
        var stage = Lighting.Lit(graphics, files, path, out var environment, frameSeconds);
        environment.Get<Environment3D>().Value.AmbientIntensity = ambient;
        var screen = Environment.GetEnvironmentVariable("FLUXION_GI_SCREEN");
        var strength = Environment.GetEnvironmentVariable("FLUXION_GI_STRENGTH") is { } given ? float.Parse(given, System.Globalization.CultureInfo.InvariantCulture) : 1;
        if (on) stage.World.Spawn(new GlobalIllumination3D { ScreenSpace = screen is null or "light", Reflections = screen is null or "reflections", Intensity = strength, Bounce = Environment.GetEnvironmentVariable("FLUXION_GI_BOUNCE") != "0" });
        var walls = Lighting.Matte(stage, "walls", new Vector4(Reflectance, Reflectance, Reflectance, 1), doubleSided: true);
        if (thickness == 0) stage.Place(stage.Mesh("room", Box(new Vector3(RoomWidth, RoomHeight, RoomDepth), walls)), new Vector3(0, RoomHeight / 2, 0));
        else
        {
            // Floor and ceiling over the walls' ends too, the side walls over the end walls' ends.
            var (across, up, deep) = (RoomWidth + 2 * thickness, RoomHeight, RoomDepth + 2 * thickness);
            var flat = stage.Mesh("floor", Box(new Vector3(across, thickness, deep), walls));
            stage.Place(floorLook is null ? flat : stage.Mesh("own floor", Box(new Vector3(across, thickness, deep), floorLook(stage))), new Vector3(0, -thickness / 2, 0));
            stage.Place(flat, new Vector3(0, RoomHeight + thickness / 2, 0));
            var side = stage.Mesh("side wall", Box(new Vector3(thickness, up, deep), walls));
            stage.Place(side, new Vector3(-(RoomWidth + thickness) / 2, RoomHeight / 2, 0));
            stage.Place(side, new Vector3((RoomWidth + thickness) / 2, RoomHeight / 2, 0));
            var end = stage.Mesh("end wall", Box(new Vector3(RoomWidth, up, thickness), walls));
            stage.Place(end, new Vector3(0, RoomHeight / 2, -(RoomDepth + thickness) / 2));
            stage.Place(end, new Vector3(0, RoomHeight / 2, (RoomDepth + thickness) / 2));
        }
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(Ev100);
        stage.Renderer.Output = Output3D.ScRgb;
        return stage;
    }

    private static void Look(Stage stage, Vector3 from, Vector3 at) =>
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(from) with { Rotation = DarkAndBright.Facing(at - from) };

    /// <summary>The nits around where <paramref name="point"/> lands once the probes settle, and the whole picture.</summary>
    private static float Measure(Stage stage, Vector3 point, out float[] picture, string folder, string name)
    {
        var graphics = stage.Graphics;
        var target = graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled },
            label: "global illumination");
        try
        {
            AwaitFields(stage);
            picture = stage.DrawInto(target, Settling);
            if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "1") Debug(stage);
            if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "explain" && stage.Renderer.Gi!.Active)
            {
                var eye = stage.Camera.Get<Transform3D>().Value.Position;
                // The brightest pixels, found where their rays leave the room's inside.
                var graphicsWidth = (int)graphics.Width;
                var drawn = picture;
                // Past the brightest hundred, which are the cracks where the walls meet and the outside shows through.
                var brightest = Enumerable.Range(0, drawn.Length / 4).OrderByDescending(at => Luminance(drawn, at * 4)).Skip(int.Parse(Environment.GetEnvironmentVariable("FLUXION_GI_SKIP") ?? "100")).Take(400).Where((_, rank) => rank % 100 == 0).ToArray();
                var view = CameraView3D.From(stage.Lens, stage.Camera.Get<Transform3D>().Value, graphics.Width, graphics.Height, 0);
                Matrix4x4.Invert(view.PlainViewProjection, out var back);
                foreach (var at in brightest)
                {
                    var (px, py) = (at % graphicsWidth, at / graphicsWidth);
                    var ndc = new Vector2((px + 0.5f) / graphics.Width * 2 - 1, 1 - (py + 0.5f) / graphics.Height * 2);
                    var far = Vector4.Transform(new Vector4(ndc, 0.5f, 1), back);
                    var way = Vector3.Normalize(new Vector3(far.X, far.Y, far.Z) / far.W - eye);
                    var half = new Vector3(RoomWidth / 2, RoomHeight / 2, RoomDepth / 2);
                    var centre = new Vector3(0, RoomHeight / 2, 0);
                    var (leave, facing) = (float.MaxValue, Vector3.Zero);
                    for (var axis = 0; axis < 3; axis++)
                    {
                        var along = axis == 0 ? way.X : axis == 1 ? way.Y : way.Z;
                        if (MathF.Abs(along) < 1e-6f) continue;
                        var wall = (axis == 0 ? centre.X : axis == 1 ? centre.Y : centre.Z) + MathF.Sign(along) * (axis == 0 ? half.X : axis == 1 ? half.Y : half.Z);
                        var reach = (wall - (axis == 0 ? eye.X : axis == 1 ? eye.Y : eye.Z)) / along;
                        if (reach > 0 && reach < leave) (leave, facing) = (reach, axis == 0 ? new Vector3(-MathF.Sign(along), 0, 0) : axis == 1 ? new Vector3(0, -MathF.Sign(along), 0) : new Vector3(0, 0, -MathF.Sign(along)));
                    }
                    var hit = eye + way * leave;
                    Console.WriteLine($"  bright pixel ({px}, {py}): {Nits(stage, Luminance(picture, at * 4)):0.00} nits at {hit}");
                    for (var cascade = 0; cascade < 2; cascade++) Explain(stage, cascade, hit, facing, eye);
                }
                if (Environment.GetEnvironmentVariable("FLUXION_GI_LOOKUP") is { } lookup)
                {
                    // One lookup said outright: a point, its normal and where it is seen from.
                    var numbers = lookup.Split(',').Select(word => float.Parse(word, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    Console.WriteLine("  lookup:");
                    for (var cascade = 0; cascade < 2; cascade++)
                        Explain(stage, cascade, new Vector3(numbers[0], numbers[1], numbers[2]), new Vector3(numbers[3], numbers[4], numbers[5]), new Vector3(numbers[6], numbers[7], numbers[8]));
                }
            }
            Save(picture, graphics.Width, graphics.Height, Path.Combine(folder, "gi", name + ".png"));
            return NitsAt(stage, point, picture);
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    /// <summary>The nits around where <paramref name="point"/> lands on a picture.</summary>
    private static float NitsAt(Stage stage, Vector3 point, float[] picture)
    {
        var (width, height) = ((int)stage.Graphics.Width, (int)stage.Graphics.Height);
        var (x, y) = stage.PixelOf(point);
        var (sum, count) = (0f, 0);
        for (var near = Math.Max(y - 4, 0); near <= Math.Min(y + 4, height - 1); near++)
            for (var across = Math.Max(x - 4, 0); across <= Math.Min(x + 4, width - 1); across++)
                (sum, count) = (sum + Luminance(picture, (near * width + across) * 4), count + 1);
        return Nits(stage, sum / Math.Max(count, 1));
    }

    /// <summary>The nearest cascade's probes over two frames, said: how many stand in something, how many moved between
    /// the frames, and where the light was stirred. For finding why light flickers.</summary>
    internal static void SayProbeStates(Stage stage, string what)
    {
        var gi = stage.Renderer.Gi!;
        var (before, after) = (new float[ProbeGi3D.Count * 8], new float[ProbeGi3D.Count * 8]);
        stage.Graphics.Device.ReadBuffer(gi.Probes.States, 0, before.AsSpan());
        stage.Draw();
        stage.Graphics.Device.ReadBuffer(gi.Probes.States, 0, after.AsSpan());
        var (inside, shifted) = (0, 0);
        for (var probe = 0; probe < ProbeGi3D.PerCascade; probe++)
        {
            if (after[probe * 8 + 3] < 0) inside++;
            var shift = new Vector3(after[probe * 8] - before[probe * 8], after[probe * 8 + 1] - before[probe * 8 + 1], after[probe * 8 + 2] - before[probe * 8 + 2]);
            if (shift.Length() > 1e-4f) shifted++;
        }
        Console.WriteLine($"  {what}: the nearest cascade's probes: {inside} in something, {shifted} moved between two frames");
        foreach (var (where, keep, sure) in gi.Stir.Stirred)
            Console.WriteLine($"  {what}: stirred from {where.Low} to {where.High}, keeping {keep:0.000}, {sure:P0} sure");
        Console.WriteLine($"  {what}: the fields moved from {gi.Fields.MovedLow} to {gi.Fields.MovedHigh}");
    }

    /// <summary>What the GI holds, said: for finding why a picture is wrong.</summary>
    /// <summary>How the probes of a cascade light a surface at <paramref name="point"/> facing <paramref name="normal"/>
    /// seen from <paramref name="eye"/>, as gi.fxs's gi_cascade_light weighs them, from the probes' buffers.</summary>
    private static void Explain(Stage stage, int cascade, Vector3 point, Vector3 normal, Vector3 eye)
    {
        var gi = stage.Renderer.Gi!;
        var device = stage.Graphics.Device;
        var states = new float[ProbeGi3D.Count * 8];
        device.ReadBuffer(gi.Probes.States, 0, states.AsSpan());
        var irradiance = new float[ProbeGi3D.Count * 36 * 4];
        device.ReadBuffer(gi.Probes.Irradiance, 0, irradiance.AsSpan());
        var moments = new float[ProbeGi3D.Count * 196 * 2];
        device.ReadBuffer(gi.Probes.Moments, 0, moments.AsSpan());
        var atlasWidth = gi.AtlasWidth;
        var atlas = new float[atlasWidth * gi.AtlasHeight * 4];
        stage.Renderer.ReadLinear(gi.Atlas, atlas);
        var place = gi.Probes.CascadePlace(cascade);
        var spacing = place.W;
        var origin = new Vector3(place.X, place.Y, place.Z);
        var view = Vector3.Normalize(eye - point);
        var lifted = point + normal * 0.15f * spacing;
        var biased = lifted + view * 0.6f * spacing;
        var grid = (lifted - origin) / spacing;
        var baseCorner = new Vector3(MathF.Floor(grid.X), MathF.Floor(grid.Y), MathF.Floor(grid.Z));
        var alpha = grid - baseCorner;
        static (int X, int Y) Octahedral(Vector3 way, int side)
        {
            var on = way / (MathF.Abs(way.X) + MathF.Abs(way.Y) + MathF.Abs(way.Z));
            var (u, v) = (on.X, on.Z);
            if (on.Y < 0) (u, v) = ((1 - MathF.Abs(on.Z)) * (u >= 0 ? 1 : -1), (1 - MathF.Abs(on.X)) * (v >= 0 ? 1 : -1));
            return (Math.Clamp((int)((u * 0.5f + 0.5f) * side), 0, side - 1), Math.Clamp((int)((v * 0.5f + 0.5f) * side), 0, side - 1));
        }
        var inGrid = (point - origin) / spacing;
        var room = Vector3.Min(inGrid - new Vector3(0.5f), new Vector3(ProbeGi3D.Across - 1.5f, ProbeGi3D.Up - 1.5f, ProbeGi3D.Deep - 1.5f) - inGrid);
        Console.WriteLine($"  explain cascade {cascade} at {point} facing {normal}: biased {biased}, edge {MathF.Min(room.X, MathF.Min(room.Y, room.Z)):0.00}");
        var (rootSum, weightSum) = (0f, 0f);
        for (var corner = 0; corner < 8; corner++)
        {
            var offset = new Vector3(corner & 1, (corner >> 1) & 1, (corner >> 2) & 1);
            var probeGrid = Vector3.Clamp(baseCorner + offset, Vector3.Zero, new Vector3(ProbeGi3D.Across - 1, ProbeGi3D.Up - 1, ProbeGi3D.Deep - 1));
            var world = (X: (int)MathF.Round(origin.X / spacing + probeGrid.X), Y: (int)MathF.Round(origin.Y / spacing + probeGrid.Y), Z: (int)MathF.Round(origin.Z / spacing + probeGrid.Z));
            var probe = cascade * ProbeGi3D.PerCascade + ((world.Z & 15) * 8 + (world.Y & 7)) * 16 + (world.X & 15);
            var pushed = new Vector3(states[probe * 8], states[probe * 8 + 1], states[probe * 8 + 2]);
            var at = origin + probeGrid * spacing + pushed;
            var share = (offset.X > 0 ? alpha.X : 1 - alpha.X) * (offset.Y > 0 ? alpha.Y : 1 - alpha.Y) * (offset.Z > 0 ? alpha.Z : 1 - alpha.Z);
            var toProbe = at - point;
            var before = Vector3.Dot(toProbe, normal);
            var facing = (before / MathF.Max(toProbe.Length(), 1e-4f) + 1) * 0.5f;
            var weight = (facing * facing + 0.2f) * float.Lerp(0.05f, 1, Math.Clamp(before / (0.1f * spacing), 0, 1));
            var fromProbe = biased - at;
            var far = fromProbe.Length();
            var (mx, my) = Octahedral(fromProbe / MathF.Max(far, 1e-4f), 14);
            var mean = moments[(probe * 196 + my * 14 + mx) * 2];
            var square = moments[(probe * 196 + my * 14 + mx) * 2 + 1];
            var seen = 1f;
            if (far > mean)
            {
                var variance = MathF.Abs(mean * mean - square);
                seen = variance / (variance + (far - mean) * (far - mean));
                seen = seen * seen * seen;
            }
            weight *= MathF.Max(seen, 0.05f);
            weight = weight < 0.2f ? weight * weight * weight * 25 : weight;
            weight *= share;
            var (ix, iy) = Octahedral(normal, 6);
            var light = irradiance.AsSpan((probe * 36 + iy * 6 + ix) * 4, 4);
            rootSum += weight * MathF.Sqrt(MathF.Max(0.2126f * light[0] + 0.7152f * light[1] + 0.0722f * light[2], 0));
            weightSum += weight;
            var block = (X: probe % ProbeGi3D.ProbesPerRow * 8 + 1 + ix, Y: probe / ProbeGi3D.ProbesPerRow * 8 + 1 + iy);
            var published = atlas.AsSpan((block.Y * atlasWidth + block.X) * 4, 4);
            var data = atlas.AsSpan(((ProbeGi3D.IrradianceHeight + ProbeGi3D.VisibilityHeight + probe / ProbeGi3D.DataPerRow) * atlasWidth + probe % ProbeGi3D.DataPerRow) * 4, 4);
            if (corner == 2)
                for (var row = 0; row < 8; row++)
                {
                    var line = new System.Text.StringBuilder("      ");
                    for (var column = 0; column < 8; column++)
                    {
                        var texel = atlas.AsSpan(((probe / ProbeGi3D.ProbesPerRow * 8 + row) * atlasWidth + probe % ProbeGi3D.ProbesPerRow * 8 + column) * 4, 4);
                        line.Append($"{0.2126f * texel[0] + 0.7152f * texel[1] + 0.0722f * texel[2],8:0.000}");
                    }
                    Console.WriteLine(line);
                }
            Console.WriteLine($"      published light {0.2126f * published[0] + 0.7152f * published[1] + 0.0722f * published[2]:0.000}, data {data[0]:0.00} {data[1]:0.00} {data[2]:0.00} {data[3]:0.00}");
            Console.WriteLine($"    corner {corner} probe ({world.X * spacing}, {world.Y * spacing}, {world.Z * spacing}) pushed {pushed} share {share:0.00} facing {facing:0.00} far {far:0.00} mean {mean:0.00} spread {MathF.Sqrt(MathF.Abs(square - mean * mean)):0.00} seen {seen:0.000} weight {weight:0.0000} light {0.2126f * light[0] + 0.7152f * light[1] + 0.0722f * light[2]:0.000} sky {light[3]:0.00}");
        }
        if (Environment.GetEnvironmentVariable("FLUXION_GI_INDOOR") == "1")
        {
            // The brightest probes standing in the room, where they stand and what they hold.
            var found = new List<(float Light, string Line)>();
            for (var gz = 0; gz < ProbeGi3D.Deep; gz++)
                for (var gy = 0; gy < ProbeGi3D.Up; gy++)
                    for (var gx = 0; gx < ProbeGi3D.Across; gx++)
                    {
                        var world = (X: (int)MathF.Round(origin.X / spacing) + gx, Y: (int)MathF.Round(origin.Y / spacing) + gy, Z: (int)MathF.Round(origin.Z / spacing) + gz);
                        var probe = cascade * ProbeGi3D.PerCascade + ((world.Z & 15) * 8 + (world.Y & 7)) * 16 + (world.X & 15);
                        var pushed = new Vector3(states[probe * 8], states[probe * 8 + 1], states[probe * 8 + 2]);
                        var at = new Vector3(world.X, world.Y, world.Z) * spacing + pushed;
                        if (MathF.Abs(at.X) >= RoomWidth / 2 || at.Y <= 0 || at.Y >= RoomHeight || MathF.Abs(at.Z) >= RoomDepth / 2) continue;
                        var sum = 0f;
                        for (var texel = 0; texel < 36; texel++)
                        {
                            var light = irradiance.AsSpan((probe * 36 + texel) * 4, 4);
                            sum += 0.2126f * light[0] + 0.7152f * light[1] + 0.0722f * light[2];
                        }
                        found.Add((sum / 36, $"({world.X * spacing}, {world.Y * spacing}, {world.Z * spacing}) at {at} holds {sum / 36:0.000}"));
                    }
            foreach (var (_, line) in found.OrderByDescending(entry => entry.Light).Take(8)) Console.WriteLine($"    indoor probe {cascade} {line}");
        }
        if (cascade == 0 && Environment.GetEnvironmentVariable("FLUXION_GI_RAYS") is { } chosen)
        {
            // The rays of a probe of the nearest cascade, as the last frame shaded them: x,y,z of its world place.
            var parts = chosen.Split(',').Select(int.Parse).ToArray();
            var slot = ((parts[2] & 15) * 8 + (parts[1] & 7)) * 16 + (parts[0] & 15);
            var rays = new float[ProbeGi3D.Updated * ProbeGi3D.AllRays * 4];
            device.ReadBuffer(gi.Probes.RayResults, 0, rays.AsSpan());
            var line = new System.Text.StringBuilder($"    rays of ({chosen}):");
            for (var ray = 0; ray < ProbeGi3D.Rays; ray++)
            {
                var at = (slot * ProbeGi3D.AllRays + ray) * 4;
                var value = 0.2126f * rays[at] + 0.7152f * rays[at + 1] + 0.0722f * rays[at + 2];
                line.Append($" {ray}:{value:0.00}@{rays[at + 3]:0.00}");
            }
            Console.WriteLine(line);
        }
        var blended = weightSum > 1e-6f ? rootSum / weightSum : 0;
        Console.WriteLine($"    cascade {cascade} light {blended * blended:0.0000} units, {blended * blended * GiRenderer3D.AtlasUnit:0.000} nits, weights {weightSum:0.0000}");
    }

    internal static void Debug(Stage stage)
    {
        var gi = stage.Renderer.Gi!;
        Console.WriteLine($"  gi: active {gi.Active}, fields pending {gi.Fields.Pending}, composed {gi.Fields.Composed}, waiting {gi.Fields.Waiting}, made {gi.Fields.MadeCount}, taken {gi.Fields.TakenCount}");
        if (!gi.Active) return;
        var device = stage.Graphics.Device;
        Console.WriteLine($"  jobs {gi.Fields.JobsTotal}, assigned {gi.Fields.AssignedTotal}, box {gi.Fields.KeptBox(0)}");
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++)
        {
            var distances = stage.Renderer.ReadVolume(gi.Fields.Distances[cascade]);
            var owners = stage.Renderer.ReadVolume(gi.Fields.Owners[cascade]);
            var finite = distances.Where(float.IsFinite).ToArray();
            Console.WriteLine($"  field {cascade}: {distances.Length - finite.Length} not finite, {finite.Min():0.000} to {finite.Max():0.000}, {finite.Count(d => d < 0)} below nought, {owners.Count(o => o >= 0)} owned");
        }
        var mesh = stage.Renderer.ReadVolume(gi.Fields.MeshDistances);
        Console.WriteLine($"  mesh atlas: {mesh.Count(d => d != 0)} not nought, {mesh.Min():0.000} to {mesh.Max():0.000}");
        var instanceWords = new uint[16 * 4];
        device.ReadBuffer(gi.Fields.Instances.Buffer, 0, instanceWords.AsSpan());
        Console.WriteLine($"  field instance 0: {string.Join(" ", instanceWords.Take(16).Select(w => BitConverter.UInt32BitsToSingle(w).ToString("0.###")))} mesh {instanceWords[12]} material {instanceWords[13]}");
        var meshWords = new uint[8];
        device.ReadBuffer(gi.Fields.MeshFields.Buffer, 0, meshWords.AsSpan());
        Console.WriteLine($"  mesh field 0: corner {BitConverter.UInt32BitsToSingle(meshWords[0])} {BitConverter.UInt32BitsToSingle(meshWords[1])} {BitConverter.UInt32BitsToSingle(meshWords[2])} voxel {BitConverter.UInt32BitsToSingle(meshWords[3])}, atlas {meshWords[4]} {meshWords[5]} {meshWords[6]}, size {meshWords[7] & 255} {(meshWords[7] >> 8) & 255} {meshWords[7] >> 16}");
        Console.WriteLine($"  scene count {stage.Renderer.Scene.Count}, instances {gi.Fields.Instances.Count}, mesh fields {gi.Fields.MeshFields.Count}, cpu {gi.Fields.MeshFields[0].Corner} {gi.Fields.MeshFields[0].Size}");
        gi.Probes.TraceOnly = true;
        stage.Draw();
        gi.Probes.TraceOnly = false;
        var ends = new float[ProbeGi3D.Updated * ProbeGi3D.AllRays * 4];
        device.ReadBuffer(gi.Probes.RayResults, 0, ends.AsSpan());
        for (var half = 0; half < 2; half++)
        {
            var kinds = new int[4];
            var (owned, near, nearest) = (0, 0.0, float.MaxValue);
            for (var ray = half * ProbeGi3D.PerCascade * ProbeGi3D.AllRays; ray < (half + 1) * ProbeGi3D.PerCascade * ProbeGi3D.AllRays; ray++)
            {
                if (ray % ProbeGi3D.AllRays >= ProbeGi3D.Rays) continue;
                kinds[Math.Clamp((int)ends[ray * 4 + 3], 0, 3)]++;
                if (ends[ray * 4 + 1] >= 0) owned++;
                if (ends[ray * 4 + 3] is > 0.5f and < 1.5f) near += ends[ray * 4];
                nearest = MathF.Min(nearest, ends[ray * 4]);
            }
            Console.WriteLine($"  traced {(half == 0 ? "nearest cascade" : "other cascade")}: {kinds[0]} missed, {kinds[1]} fronts, {kinds[2]} backs, {kinds[3]} ran out; {owned} owned; mean front {near / Math.Max(kinds[1], 1):0.00} m, nearest {nearest:0.00}");
        }
        Console.WriteLine($"  first rays: {string.Join(" | ", Enumerable.Range(0, 4).Select(ray => $"{ends[ray * 4]:0.00} {ends[ray * 4 + 1]} {ends[ray * 4 + 2]} {ends[ray * 4 + 3]}"))}");
        var states = new float[ProbeGi3D.Count * 8];
        device.ReadBuffer(gi.Probes.States, 0, states.AsSpan());
        var (placed, lit) = (0, 0);
        for (var probe = 0; probe < ProbeGi3D.Count; probe++)
        {
            if (BitConverter.SingleToInt32Bits(states[probe * 8 + 7]) != 0) placed++;
            if (states[probe * 8 + 3] != 0) lit++;
        }
        Console.WriteLine($"  probes: {placed} placed, {lit} lit");
        stage.Draw();
        var rays = new float[ProbeGi3D.Updated * ProbeGi3D.AllRays * 4];
        device.ReadBuffer(gi.Probes.RayResults, 0, rays.AsSpan());
        var (closed, closedLight, closedBrightest, frontLight, fronts) = (0, 0.0, 0f, 0.0, 0);
        for (var probe = 0; probe < ProbeGi3D.PerCascade; probe++)
        {
            var (met, light) = (0, 0.0);
            for (var ray = probe * ProbeGi3D.AllRays; ray < probe * ProbeGi3D.AllRays + ProbeGi3D.Rays; ray++)
            {
                var far = rays[ray * 4 + 3];
                var value = (rays[ray * 4] + rays[ray * 4 + 1] + rays[ray * 4 + 2]) / 3;
                if (far < 65000 && far > 0)
                {
                    met++;
                    frontLight += value;
                    fronts++;
                }
                light += value;
            }
            if (met == ProbeGi3D.Rays)
            {
                for (var ray = probe * ProbeGi3D.AllRays; ray < probe * ProbeGi3D.AllRays + ProbeGi3D.Rays; ray++)
                    closedBrightest = MathF.Max(closedBrightest, (rays[ray * 4] + rays[ray * 4 + 1] + rays[ray * 4 + 2]) / 3);
                closed++;
                closedLight += light / ProbeGi3D.Rays;
            }
        }
        Console.WriteLine($"  shaded: {closed} probes with every ray on a front, their mean ray {closedLight / Math.Max(closed, 1):0.0000} units, brightest {closedBrightest:0.0000}; fronts' mean {frontLight / Math.Max(fronts, 1):0.0000}; lights {gi.HitLightCount}");
        var irradiance = new float[ProbeGi3D.Count * ProbeGi3D.IrradianceTexels * 4];
        device.ReadBuffer(gi.Probes.Irradiance, 0, irradiance.AsSpan());
        foreach (var (cascade, world) in (ReadOnlySpan<(int, (int X, int Y, int Z))>)[(1, (0, 1, -2)), (1, (0, 0, -2)), (1, (0, 1, -3)), (1, (0, 0, -3)), (1, (0, 2, -2)), (1, (1, 1, -2))])
        {
            var slot = ((world.Z & 15) * 8 + (world.Y & 7)) * 16 + (world.X & 15);
            var probe = cascade * ProbeGi3D.PerCascade + slot;
            var (sum, sky) = (0.0, 0.0);
            for (var texel = 0; texel < ProbeGi3D.IrradianceTexels; texel++)
            {
                var at = (probe * ProbeGi3D.IrradianceTexels + texel) * 4;
                sum += (irradiance[at] + irradiance[at + 1] + irradiance[at + 2]) / 3;
                sky += irradiance[at + 3];
            }
            var spacing = 1 << cascade;
            Console.WriteLine($"  probe {cascade} at ({world.X * spacing}, {world.Y * spacing}, {world.Z * spacing}): mean irradiance {sum / ProbeGi3D.IrradianceTexels:0.0000} units, sky {sky / ProbeGi3D.IrradianceTexels:0.00}, pushed {states[probe * 8]:0.00} {states[probe * 8 + 1]:0.00} {states[probe * 8 + 2]:0.00}, for {BitConverter.SingleToInt32Bits(states[probe * 8 + 4])} {BitConverter.SingleToInt32Bits(states[probe * 8 + 5])} {BitConverter.SingleToInt32Bits(states[probe * 8 + 6])}");
        }
        var atlas = new float[gi.AtlasWidth * gi.AtlasHeight * 4];
        stage.Renderer.ReadLinear(gi.Atlas, atlas);
        foreach (var (name, first, last) in (ReadOnlySpan<(string, int, int)>)[("irradiance", 0, 256), ("visibility", 256, 768), ("data", 768, 772)])
        {
            var (nonzero, sum) = (0, 0.0);
            for (var y = first; y < last; y++)
                for (var x = 0; x < gi.AtlasWidth; x++)
                {
                    var at = (y * gi.AtlasWidth + x) * 4;
                    if (atlas[at] != 0 || atlas[at + 1] != 0 || atlas[at + 2] != 0 || atlas[at + 3] != 0) nonzero++;
                    sum += atlas[at] + atlas[at + 1] + atlas[at + 2];
                }
            Console.WriteLine($"  atlas {name}: {nonzero} texels not nought, rgb sum {sum:0.0}");
        }
    }

    private static float Mean(Stage stage, float[] picture)
    {
        var sum = 0.0;
        for (var at = 0; at < picture.Length; at += 4) sum += Luminance(picture, at);
        return Nits(stage, (float)(sum / (picture.Length / 4)));
    }

    /// <summary>The nits a share of the picture's pixels is no brighter than.</summary>
    private static float Percentile(Stage stage, float[] picture, float share)
    {
        var lights = new float[picture.Length / 4];
        for (var at = 0; at < lights.Length; at++) lights[at] = Luminance(picture, at * 4);
        Array.Sort(lights);
        return Nits(stage, lights[Math.Clamp((int)(share * lights.Length), 0, lights.Length - 1)]);
    }

    internal static float Luminance(float[] picture, int at) => 0.2126f * picture[at] + 0.7152f * picture[at + 1] + 0.0722f * picture[at + 2];

    /// <summary>scRGB shows paper white as its nits over 80, and the camera shows 1.2 times two to the EV100 as white.</summary>
    private static float Nits(Stage stage, float value) => value * ScRgbWhite / stage.Renderer.PaperWhite * 1.2f * MathF.Pow(2, Ev100);

    /// <summary>PNG's check of a chunk: the CRC-32 of its type and data.</summary>
    private static uint Crc(ReadOnlySpan<byte> bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in bytes)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }
        return ~crc;
    }

    /// <summary>The picture's 99th percentile of light, shown as white.</summary>
    internal static float White(float[] picture)
    {
        var lights = new float[picture.Length / 4];
        for (var at = 0; at < lights.Length; at++) lights[at] = Luminance(picture, at * 4);
        var sorted = lights.Where(float.IsFinite).Order().ToArray();
        return MathF.Max(sorted.Length > 0 ? sorted[(int)(sorted.Length * 0.99f)] : 1, 1e-6f);
    }

    /// <summary>The picture as a PNG for looking at, <paramref name="white"/> shown as white, or else its 99th
    /// percentile; pictures to be set side by side are given the same.</summary>
    internal static void Save(float[] picture, uint width, uint height, string file, float white = 0)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        if (white <= 0) white = White(picture);
        var rows = new byte[height * (width * 3 + 1)];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                for (var channel = 0; channel < 3; channel++)
                {
                    var value = Math.Clamp(picture[(y * (int)width + x) * 4 + channel] / white, 0, 1);
                    rows[y * (width * 3 + 1) + 1 + x * 3 + channel] = (byte)(Lighting.Encoded(value) * 255 + 0.5f);
                }
        using var stream = File.Create(file);
        stream.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        void Chunk(string kind, ReadOnlySpan<byte> data)
        {
            Span<byte> word = stackalloc byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(word, (uint)data.Length);
            stream.Write(word);
            var typed = new byte[4 + data.Length];
            System.Text.Encoding.ASCII.GetBytes(kind).CopyTo(typed, 0);
            data.CopyTo(typed.AsSpan(4));
            stream.Write(typed);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(word, Crc(typed));
            stream.Write(word);
        }
        var header = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(header, width);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, 2);
        Chunk("IHDR", header);
        using var packed = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true)) zlib.Write(rows);
        Chunk("IDAT", packed.ToArray());
        Chunk("IEND", []);
    }
}
