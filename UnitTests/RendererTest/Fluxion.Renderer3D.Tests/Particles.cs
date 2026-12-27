// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>Flat things in the 3D world: particles moved on the GPU as their cycle on the CPU says (each place started
/// at its share of the cycle and aged since, thrown as gravity pulls it, a one-shot ended and said so, bursts let go of
/// in their ring); drawn added, sorted among glass, faded before what is behind them, lit by a lamp and shadowed from
/// it, dimmed by the fog, and in daylight; sprites, cut sprites writing depth, and labels.</summary>
static class Particles
{
    private const float FrameSeconds = 1f / 60;
    private const int Block = 2;
    private const uint Places = 64;
    /// <summary>How far a particle's age may be from its share of the cycle, in seconds.</summary>
    private const float AgeTolerance = 0.002f;
    private const float Gravity = 9.8f;
    /// <summary>The longest step a particle is moved by, in seconds: what the integration's error grows with.</summary>
    private const float LongestStep = 1f / 30;
    private static readonly Quaternion FacingCamera = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
    internal static readonly Vector3 WallColour = new(0.5f, 0.5f, 0.5f);

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        Action<GraphicsDevice, GameFiles, GeometryPath3D, Action<bool, string>>[] parts =
            [Cycle, Paused, Thrown, Bounded, OneShot, Bursts, Added, SortedAmongGlass, Soft, LitAndShadowed, Fogged, Daylight, Sprites, OutOfView, LinesCloseTogether, OneSided, CutSprite, Labels, DebugLines];
        foreach (var part in parts)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            part(graphics, files, path, check);
            Console.WriteLine($"  {path}, {part.Method.Name}: {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s");
        }
    }

    /// <summary>A stage lit by nothing, its light read as it is, its clock moved on a sixtieth of a second a frame.</summary>
    internal static Stage Dark(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, out Entity environment)
    {
        var stage = Lighting.Lit(graphics, files, path, out environment, frameSeconds: FrameSeconds);
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(1 / 1.2f));
        stage.Renderer.Output = Output3D.ScRgb;
        stage.Renderer.PaperWhite = 80;
        stage.Renderer.Peak = 1_000_000;
        stage.Renderer.TemporalAntialiasing = false;
        return stage;
    }

    internal static float[] Draw(Stage stage, int frames = 2)
    {
        var graphics = stage.Graphics;
        var target = graphics.Device.CreateTexture(new TextureDesc
        {
            Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "particles test");
        try
        {
            return stage.DrawInto(target, frames);
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    /// <summary>An emitter of <paramref name="settings"/> at <paramref name="at"/>.</summary>
    private static Entity Emitter(Stage stage, Vector3 at, Particles3D settings) => stage.World.Spawn(Transform3D.At(at.X, at.Y, at.Z), settings);

    /// <summary>Particles that stay where they start, of one colour all their life, every one started at once.</summary>
    private static Particles3D Still(Vector4 colour, SpriteBlend blend, uint amount, Vector3 extents, float size = 0.2f) => new()
    {
        Amount = amount, Lifetime = 10, Preprocess = 10, EmissionShape = EmissionShape3D.Box, EmissionExtents = extents, MinSpeed = 0, MaxSpeed = 0,
        Gravity = Vector3.Zero, Size = size, Color = new Color(colour.X, colour.Y, colour.Z, colour.W), ColorEnd = Color.White, Blend = blend,
        Unshaded = true, Seed = 7,
    };

    private static Particles3DWorld Cycles(Stage stage) => stage.World.ModuleOrAdd<Particles3DWorld>();

    private static Fluxion.Renderer3D.ParticleRenderer3D.Particle[] Read(Stage stage, Entity emitter) => stage.Renderer.ParticleRenderer.Read(emitter.Id);

    private static int AliveIn(Fluxion.Renderer3D.ParticleRenderer3D.Particle[] particles) => particles.Count(particle => particle.Alive);

    internal static Handle<Material> Unlit(Stage stage, string name, Vector3 colour, float opacity = 1) =>
        stage.Resources.Add(name, new Material
        {
            Name = name, Color = new Vector4(colour, opacity), Unlit = true, AlphaMode = opacity < 1 ? AlphaMode3D.Blend : AlphaMode3D.Opaque,
        });

    internal static Entity Quad(Stage stage, string name, Handle<Material> material, Vector3 at, float size = 2) =>
        stage.Place(stage.Mesh(name, Mesh3D.Plane(size, material)), at, FacingCamera);

    internal static Entity Wall(Stage stage, Vector3 colour, float z = -1) => Quad(stage, "wall", Unlit(stage, "wall", colour), new Vector3(0, 0, z), 20);

    private static Vector3 Around(float[] picture, uint width, (int X, int Y) at, int half = Block)
    {
        var (sum, count) = (Vector3.Zero, 0);
        for (var y = at.Y - half; y <= at.Y + half; y++)
            for (var x = at.X - half; x <= at.X + half; x++, count++)
            {
                var index = (y * (int)width + x) * 4;
                sum += new Vector3(picture[index], picture[index + 1], picture[index + 2]);
            }
        return sum / count;
    }

    internal static Vector3 Middle(Stage stage, float[] picture, Vector3 at) => Around(picture, stage.Graphics.Width, stage.PixelOf(at));

    /// <summary>All the light in the picture.</summary>
    private static Vector3 Total(float[] picture)
    {
        var sum = Vector3.Zero;
        for (var at = 0; at < picture.Length; at += 4) sum += new Vector3(picture[at], picture[at + 1], picture[at + 2]);
        return sum;
    }

    internal static string Said(Vector3 colour) => $"({colour.X:0.###}, {colour.Y:0.###}, {colour.Z:0.###})";

    private static void Finite(float[] picture, string what, Action<bool, string> check) => check(Lighting.Finite(picture), $"{what}: no NaN and nothing infinite");

    // --- The cycle on the GPU ---------------------------------------------------------

    /// <summary>Places started at their share of a second's cycle and not moving: after a second and a half, every place
    /// has a particle, aged since its latest start. (Where a start falls on the frame's end, its place waits for the next
    /// frame with none: the time is one no start falls on.)</summary>
    private static void Cycle(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Frames = 92;
        using var stage = Dark(graphics, files, path, out _);
        var emitter = Emitter(stage, Vector3.Zero, new Particles3D
        {
            Amount = Places, Lifetime = 1, MinSpeed = 0, MaxSpeed = 0, Gravity = Vector3.Zero, Randomness = 0, Seed = 3,
        });
        Draw(stage, Frames);
        var particles = Read(stage, emitter);
        // The first frame begins the cycle; each after moves it on a frame.
        var now = (Frames - 1) * (double)FrameSeconds;
        var worst = 0.0;
        for (var place = 0; place < Places; place++)
        {
            var expected = (now - (double)place / Places) % 1;
            worst = Math.Max(worst, Math.Abs(particles[place].Place.W - expected));
        }
        var dead = string.Join(", ", Enumerable.Range(0, (int)Places).Where(place => !particles[place].Alive).Take(4)
            .Select(place => $"{place} aged {particles[place].Place.W:0.####} of {particles[place].Velocity.W:0.####}"));
        check(AliveIn(particles) == Places, $"{path}: every place has its particle a cycle and a half in ({AliveIn(particles)} of {Places}; dead: {dead})");
        check(Limit.AtMost(worst, AgeTolerance), $"{path}: each place's particle is as old as its share of the cycle says");
    }

    /// <summary>In a paused world particles stand where they are, but for those of an emitter that says it runs: a pause menu's.</summary>
    private static void Paused(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Before = 20, While = 30;
        using var stage = Dark(graphics, files, path, out _);
        var settings = new Particles3D { Amount = 1, Lifetime = 10, MinSpeed = 1, MaxSpeed = 1, Gravity = Vector3.Zero, Randomness = 0, Seed = 3 };
        var (standing, running) = (Emitter(stage, new Vector3(-1, 0, 0), settings), Emitter(stage, new Vector3(1, 0, 0), settings));
        running.Add(new Processing { Mode = ProcessingMode.Always });
        Draw(stage, Before);
        float AgeOf(Entity emitter) => Read(stage, emitter)[0].Place.W;
        var (stood, ran) = (AgeOf(standing), AgeOf(running));
        stage.World.Paused = true;
        Draw(stage, While);
        check(stood > 0 && Limit.AtMost(MathF.Abs(AgeOf(standing) - stood), AgeTolerance), $"{path}: a particle stands still in a paused world ({stood:0.###} s old, then {AgeOf(standing):0.###})");
        check(Limit.AtMost(MathF.Abs(AgeOf(running) - ran - While * FrameSeconds), AgeTolerance), $"{path}: and goes on where its emitter says so ({ran:0.###} s old, then {AgeOf(running):0.###})");
    }

    /// <summary>Particles thrown up at 4 m/s under gravity: each as high as its age says, within the steps' error.</summary>
    private static void Thrown(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Speed = 4;
        using var stage = Dark(graphics, files, path, out _);
        var emitter = Emitter(stage, Vector3.Zero, new Particles3D
        {
            Amount = Places, Lifetime = 1, MinSpeed = Speed, MaxSpeed = Speed, Spread = 0, Direction = Vector3.UnitY, Randomness = 0, Seed = 5,
        });
        Draw(stage, 75);
        var (worst, sideways) = (0f, 0f);
        foreach (var particle in Read(stage, emitter))
        {
            if (!particle.Alive) continue;
            var age = particle.Place.W;
            var expected = Speed * age - Gravity / 2 * age * age;
            var allowed = Gravity / 2 * age * LongestStep + 0.01f;
            worst = MathF.Max(worst, MathF.Abs(particle.Place.Y - expected) / allowed);
            sideways = MathF.Max(sideways, MathF.Abs(particle.Place.X) + MathF.Abs(particle.Place.Z));
        }
        check(Limit.AtMost(worst, 1), $"{path}: particles thrown up fall as gravity says, within their steps' error (worst {worst:0.##} of it)");
        check(Limit.AtMost(sideways, 0.001), $"{path}: particles thrown straight up stay over the emitter");
    }

    /// <summary>Emitters of every kind flown about: none of their particles is ever outside the box their settings say, and
    /// what they left in view is drawn once they are out of it, until it is gone.</summary>
    private static void Bounded(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Kinds = 20, Moves = 12, FramesAMove = 8;
        using var stage = Dark(graphics, files, path, out _);
        var random = new Random(11);
        float Any(float most) => (random.NextSingle() * 2 - 1) * most;
        Vector3 Way(float most) => new(Any(most), Any(most), Any(most));
        var emitters = new Entity[Kinds];
        for (var kind = 0; kind < Kinds; kind++)
        {
            emitters[kind] = Emitter(stage, Vector3.Zero, new Particles3D
            {
                Amount = 200, Lifetime = 0.2f + random.NextSingle(), LocalCoords = kind % 4 == 3, Seed = (uint)kind + 1, Explosiveness = random.NextSingle(),
                EmissionShape = (EmissionShape3D)(kind % 5), EmissionRadius = random.NextSingle(), EmissionExtents = Way(1), Direction = Way(1), Spread = random.NextSingle() * 3,
                MinSpeed = Any(3), MaxSpeed = Any(3), Gravity = Way(10), MinLinearAccel = Any(5), MaxLinearAccel = Any(5), MinRadialAccel = Any(5), MaxRadialAccel = Any(5),
                MinTangentialAccel = Any(5), MaxTangentialAccel = Any(5), MaxDamping = random.NextSingle(), Size = 0,
            });
            emitters[kind].Get<Transform3D>().Value.Scale = Way(2);
        }
        var (outside, alive) = (0, 0);
        for (var move = 0; move < Moves; move++)
        {
            foreach (var emitter in emitters) emitter.Get<Transform3D>().Value.Position = Way(4);
            Draw(stage, FramesAMove);
            for (var kind = 0; kind < Kinds; kind++)
            {
                var ((low, high), _) = stage.Renderer.ParticleRenderer.SeenOf(emitters[kind].Id);
                var placed = emitters[kind].Get<Transform3D>().Value;
                foreach (var particle in Read(stage, emitters[kind]))
                {
                    if (!particle.Alive) continue;
                    alive++;
                    var place = new Vector3(particle.Place.X, particle.Place.Y, particle.Place.Z);
                    if (kind % 4 == 3) place = Vector3.Transform(place, placed.Matrix);
                    var error = new Vector3(1e-3f);
                    if (Vector3.Min(place + error, low) != low || Vector3.Max(place - error, high) != high) outside++;
                }
            }
        }
        check(alive > Kinds * Moves * 50 && outside == 0, $"{path}: no particle leaves the box its emitter's settings say ({outside} of {alive})");
        foreach (var emitter in emitters) emitter.Despawn();

        var trail = Emitter(stage, Vector3.Zero, Still(new Vector4(1, 0, 0, 1), SpriteBlend.Additive, 64, Vector3.Zero) with { Lifetime = 0.5f, Preprocess = 0.5f });
        bool Drawn() => stage.Renderer.ParticleRenderer.SeenOf(trail.Id).Drawn;
        Draw(stage);
        var before = Drawn();
        trail.Get<Transform3D>().Value.Position = new Vector3(1000, 0, 0);
        var left = Middle(stage, Draw(stage), Vector3.Zero);
        check(before && Drawn() && Limit.Above(left.X, 0.5), $"{path}: what an emitter left in view is drawn after it is gone {Said(left)}");
        Draw(stage, 90);
        check(!Drawn(), $"{path}: and not once none of it is alive");
        trail.Get<Transform3D>().Value.Position = Vector3.Zero;
        var back = Middle(stage, Draw(stage, 40), Vector3.Zero);
        check(Drawn() && Limit.Above(back.X, 0.5), $"{path}: an emitter that comes back into view is drawn again {Said(back)}");
    }

    /// <summary>A one-shot: its places started once, all gone a lifetime after the last, and the emitter turned off.</summary>
    private static void OneShot(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path, out _);
        var emitter = Emitter(stage, Vector3.Zero, new Particles3D
        {
            Amount = 32, Lifetime = 0.5f, Explosiveness = 0.5f, OneShot = true, MinSpeed = 0, MaxSpeed = 0, Gravity = Vector3.Zero, Randomness = 0,
            Seed = 9,
        });
        // Its starts spread over the first quarter second; at 0.4 s every place has started and none has lived out its life.
        Draw(stage, 25);
        var midway = AliveIn(Read(stage, emitter));
        check(midway == 32, $"{path}: a one-shot's places all live once all have started ({midway} of 32)");
        Draw(stage, 40);
        var after = AliveIn(Read(stage, emitter));
        check(after == 0, $"{path}: a one-shot's particles are all gone a lifetime after its last started ({after} left)");
        check(!emitter.Get<Particles3D>().Value.Emitting, $"{path}: a one-shot turns itself off once it has ended");
    }

    /// <summary>Bursts let go of in their ring: as many as asked, the ring's oldest given up when it wraps, and the ring
    /// grown to fit a burst larger than it.</summary>
    private static void Bursts(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path, out _);
        var emitter = Emitter(stage, Vector3.Zero, new Particles3D
        {
            Emitting = false, Amount = 8, Lifetime = 5, MinSpeed = 1, MaxSpeed = 1, Gravity = Vector3.Zero, Seed = 11,
        });
        Cycles(stage).Burst(emitter, 100);
        Draw(stage);
        check(AliveIn(Read(stage, emitter)) == 100, $"{path}: a burst of 100 lets go of 100 ({AliveIn(Read(stage, emitter))})");
        Cycles(stage).Burst(emitter, 50);
        Draw(stage);
        check(AliveIn(Read(stage, emitter)) == 128, $"{path}: 50 more wrap the ring of 128, giving up its oldest ({AliveIn(Read(stage, emitter))})");
        Cycles(stage).Burst(emitter, 300);
        Draw(stage);
        check(AliveIn(Read(stage, emitter)) == 300, $"{path}: a burst of 300 grows the ring to fit it ({AliveIn(Read(stage, emitter))})");
    }

    // --- Drawn ---------------------------------------------------------------------

    /// <summary>Sparks added over the dark: light where they are, none away from them.</summary>
    private static void Added(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path, out _);
        Emitter(stage, Vector3.Zero, Still(new Vector4(1, 0.5f, 0.2f, 1), SpriteBlend.Additive, 2000, new Vector3(0.5f, 0.5f, 0.1f), 0.1f));
        var picture = Draw(stage);
        Finite(picture, $"{path}, sparks added", check);
        var middle = Middle(stage, picture, Vector3.Zero);
        var away = Middle(stage, picture, new Vector3(1.5f, 1.5f, 0));
        check(Limit.Above(middle.X, 0.5) && Limit.Above(middle.X, middle.Z * 2), $"{path}: sparks add their colour where they are {Said(middle)}");
        check(Limit.AtMost(away.X, 0.001), $"{path}: and nothing away from them {Said(away)}");
    }

    /// <summary>A red cloud behind, then in front of, a blue sheet that hides most of what is behind it: drawn among the
    /// sorted surfaces by how far away it is.</summary>
    private static void SortedAmongGlass(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var behind in (ReadOnlySpan<bool>)[true, false])
        {
            using var stage = Dark(graphics, files, path, out _);
            Wall(stage, WallColour);
            Quad(stage, "sheet", Unlit(stage, "blue", new Vector3(0, 0, 1), 0.7f), Vector3.Zero, 3);
            Emitter(stage, new Vector3(0, 0, behind ? -0.5f : 0.5f), Still(new Vector4(1, 0, 0, 1), SpriteBlend.Alpha, 4000, new Vector3(0.4f, 0.4f, 0.05f), 0.3f));
            var picture = Draw(stage);
            var middle = Middle(stage, picture, Vector3.Zero);
            var where = behind ? "behind" : "in front of";
            check(behind ? Limit.Above(middle.Z, middle.X) : Limit.Above(middle.X, middle.Z * 4),
                $"{path}: a cloud {where} a sheet of glass is drawn {where} it {Said(middle)}");
        }
    }

    /// <summary>A particle a hand in front of a wall: faded out as it nears the wall where its soft distance is longer.
    /// (One, so that what shows through it is not hidden again by the many behind it, and solid, so that it hides the
    /// wall whole where it is hard.)</summary>
    private static void Soft(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var seen = new Vector3[2];
        foreach (var soft in (ReadOnlySpan<bool>)[false, true])
        {
            using var stage = Dark(graphics, files, path, out _);
            Wall(stage, WallColour);
            var settings = Still(new Vector4(1, 0, 0, 1), SpriteBlend.Alpha, 1, Vector3.Zero, 1);
            settings.Preprocess = 1;
            settings.Picture = stage.Resources.Add("white", Picture.Solid(255, 255, 255));
            settings.SoftDistance = soft ? 0.5f : 0;
            Emitter(stage, new Vector3(0, 0, -0.95f), settings);
            var picture = Draw(stage);
            seen[soft ? 1 : 0] = Middle(stage, picture, new Vector3(0, 0, -0.95f));
        }
        check(Limit.Below(seen[0].Y, 0.1) && Limit.Above(seen[1].Y, 0.3),
            $"{path}: a particle a hand before a wall hides it where it is hard {Said(seen[0])}, and fades out before it where it is soft {Said(seen[1])}");
    }

    /// <summary>A grey cloud lit by a lamp beside it: lit where the lamp reaches it, dark with no lamp, and darker with a
    /// wall between the lamp and it.</summary>
    private static void LitAndShadowed(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var seen = new Vector3[3];
        foreach (var way in (ReadOnlySpan<int>)[0, 1, 2])
        {
            using var stage = Dark(graphics, files, path, out _);
            var settings = Still(new Vector4(0.5f, 0.5f, 0.5f, 1), SpriteBlend.Alpha, 3000, new Vector3(0.4f, 0.4f, 0.1f), 0.3f);
            settings.Unshaded = false;
            Emitter(stage, Vector3.Zero, settings);
            if (way > 0)
            {
                var lamp = stage.World.Spawn(Transform3D.At(1.5f, 0, 0), new PointLight3D { Intensity = 20, Unit = LightUnit3D.Candela, Range = 10 });
                lamp.Add(new Shadow3D());
            }
            if (way == 2)
                stage.Place(stage.Mesh("blocker", Mesh3D.Plane(2, Lighting.Matte(stage, "black", new Vector4(0.05f, 0.05f, 0.05f, 1), doubleSided: true))),
                    new Vector3(1, 0, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2));
            var picture = Draw(stage, 4);
            Finite(picture, $"{path}, a lit cloud {way}", check);
            seen[way] = Middle(stage, picture, Vector3.Zero);
        }
        check(Limit.AtMost(seen[0].Y, 0.001), $"{path}: a lit cloud with no light is dark {Said(seen[0])}");
        check(Limit.Above(seen[1].Y, 0.05), $"{path}: a lamp lights the cloud beside it {Said(seen[1])}");
        check(Limit.Below(seen[2].Y, seen[1].Y * 0.25), $"{path}: a wall between the lamp and the cloud shadows it {Said(seen[2])} against {Said(seen[1])}");
    }

    /// <summary>Sparks seen through thick fog: dimmer than in clear air.</summary>
    private static void Fogged(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var seen = new Vector3[2];
        foreach (var foggy in (ReadOnlySpan<bool>)[false, true])
        {
            using var stage = Dark(graphics, files, path, out var environment);
            if (foggy)
            {
                ref var settings = ref environment.Get<Environment3D>().Value;
                (settings.Fog, settings.FogColor, settings.FogDensity) = (true, Color.Black, 0.4f);
            }
            Emitter(stage, Vector3.Zero, Still(new Vector4(1, 1, 1, 1), SpriteBlend.Additive, 2000, new Vector3(0.5f, 0.5f, 0.1f), 0.1f));
            var picture = Draw(stage, 4);
            Finite(picture, $"{path}, sparks in fog {foggy}", check);
            seen[foggy ? 1 : 0] = Total(picture);
        }
        // Five metres of fog let through e^(-2), the sparks' light only, the fog's own black. (All the picture's light,
        // for the sparks are a few pixels each and the middle's few pixels may hold any of them.)
        check(Limit.Below(seen[1].Y, seen[0].Y * 0.3) && Limit.Above(seen[1].Y, seen[0].Y * 0.05),
            $"{path}: sparks five metres into thick fog are dimmed by it {Said(seen[1])} against {Said(seen[0])}");
    }

    /// <summary>A lit cloud in full sun, exposed for it: no number goes wrong, and it is lit as a pale thing in sunlight.</summary>
    private static void Daylight(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lighting.Lit(graphics, files, path, out _, frameSeconds: FrameSeconds);
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(15);
        stage.Renderer.Output = Output3D.ScRgb;
        stage.Renderer.TemporalAntialiasing = false;
        stage.World.Spawn(new Transform3D { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 3) }, new DirectionalLight3D());
        var settings = Still(new Vector4(0.8f, 0.8f, 0.8f, 1), SpriteBlend.Alpha, 3000, new Vector3(0.4f, 0.4f, 0.1f), 0.3f);
        settings.Unshaded = false;
        Emitter(stage, Vector3.Zero, settings);
        var picture = Draw(stage, 4);
        Finite(picture, $"{path}, a cloud in the sun", check);
        var middle = Middle(stage, picture, Vector3.Zero);
        check(Limit.Above(middle.Y, 0.05) && Limit.Below(middle.Y, 20), $"{path}: a cloud in the sun is lit, not blown out {Said(middle)}");
    }

    // --- Sprites and labels ----------------------------------------------------------

    /// <summary>A red sprite a metre across facing the camera, and one turning about its up seen from above: each its
    /// colour where it is, the wall around it.</summary>
    private static void Sprites(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path, out _);
        Wall(stage, WallColour, -3);
        var red = stage.Resources.Add("red", Picture.Solid(255, 0, 0));
        stage.World.Spawn(Transform3D.At(-1, 0, 0), new Sprite3D { Picture = red, PixelSize = 1, Billboard = Billboard3D.Enabled });
        stage.World.Spawn(Transform3D.At(1, 0, 0), new Sprite3D { Picture = red, PixelSize = 1, Billboard = Billboard3D.YOnly });
        var picture = Draw(stage);
        foreach (var x in (ReadOnlySpan<float>)[-1, 1])
        {
            var middle = Middle(stage, picture, new Vector3(x, 0, 0));
            check(Limit.AtMost(Vector3.Distance(middle, new Vector3(1, 0, 0)), 0.02), $"{path}: a red sprite shows red where it is {Said(middle)}");
        }
        var beside = Middle(stage, picture, new Vector3(0, 0, 0));
        check(Limit.AtMost(Vector3.Distance(beside, WallColour), 0.02), $"{path}: and the wall between the sprites {Said(beside)}");
    }

    /// <summary>Quads turned at random round a camera are left out only where all their corners are past one edge of the
    /// view; and a sprite that comes into view shows in its first frame there, drawn as was made ready
    /// before, a label that goes out of it is not drawn.</summary>
    private static void OutOfView(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Quads = 4000, Seed = 3;
        using var stage = Dark(graphics, files, path, out _);
        var random = new Random(Seed);
        Vector3 Any(float reach) => new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 2 * reach;
        var seen = Matrix4x4.CreateLookAt(new Vector3(1, 2, 3), Vector3.Zero, Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(1, 1.6f, 0.1f, 20);
        var planes = new Vector4[CameraView3D.FrustumPlanes];
        CameraView3D.Planes(seen, planes);
        var (left, wrong) = (0, 0);
        Span<Vector4> corners = stackalloc Vector4[4];
        for (var at = 0; at < Quads; at++)
        {
            var quad = new BillboardRenderer3D.Corners(Any(12), Any(3), Any(3));
            for (var corner = 0; corner < corners.Length; corner++)
                corners[corner] = Vector4.Transform(new Vector4(quad.Corner + quad.Across * (corner % 2) + quad.Rise * (corner / 2), 1), seen);
            var (allLeft, allRight, allBelow, allAbove, allNear, allFar) = (true, true, true, true, true, true);
            foreach (var corner in corners)
            {
                allLeft &= corner.X < -corner.W;
                allRight &= corner.X > corner.W;
                allBelow &= corner.Y < -corner.W;
                allAbove &= corner.Y > corner.W;
                allNear &= corner.Z < 0;
                allFar &= corner.Z > corner.W;
            }
            var outside = allLeft || allRight || allBelow || allAbove || allNear || allFar;
            if (BillboardRenderer3D.OutOfView(planes, quad)) left++;
            if (BillboardRenderer3D.OutOfView(planes, quad) != outside) wrong++;
        }
        check(wrong == 0 && left > Quads / 4 && left < Quads, $"{path}: only what is past one edge of the view is left out ({left} of {Quads}, {wrong} wrongly)");

        Wall(stage, WallColour, -3);
        const float Beside = 100;
        var red = stage.Resources.Add("red", Picture.Solid(255, 0, 0));
        var sprite = stage.World.Spawn(Transform3D.At(Beside, 0, 0), new Sprite3D { Picture = red, PixelSize = 1, AlphaCut = 0.5f });
        var label = stage.World.Spawn(Transform3D.At(0, 0, 0), new Text3D { Size = 64, PixelSize = 0.01f });
        label.SetText("Hello");
        stage.World.Spawn(Transform3D.At(Beside, 0, 0), new Text3D { NoDepthTest = true }).SetText("Beside");
        Draw(stage);
        check(stage.Renderer.FlatDrawn == 1, $"{path}: the sprite beside the view is not drawn, the label in it is ({stage.Renderer.FlatDrawn} drawn)");
        const int Kinds = 3;
        check(stage.Renderer.FlatPipelines == Kinds, $"{path}: and what each of the {Kinds} kinds is drawn with is made before it is seen ({stage.Renderer.FlatPipelines} made)");
        (sprite.Get<Transform3D>().Value.Position.X, label.Get<Transform3D>().Value.Position.X) = (0, Beside);
        var middle = Middle(stage, Draw(stage, 1), Vector3.Zero);
        check(stage.Renderer.FlatDrawn == 1 && Limit.AtMost(Vector3.Distance(middle, new Vector3(1, 0, 0)), 0.02), $"{path}: and is there in its first frame in view {Said(middle)}");
    }

    /// <summary>A label whose lines stand closer together than its letters are high, moved up out of the view, is drawn
    /// until the last of its letters is out.</summary>
    private static void LinesCloseTogether(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Halvings = 16;
        using var stage = Dark(graphics, files, path, out _);
        var label = stage.World.Spawn(new Transform3D(), new Text3D { Size = 64, PixelSize = 0.01f, PivotY = 0, LineSpacing = 0.6f });
        label.SetText("gypsy\ngypsy");
        float[] DrawnAt(float height)
        {
            label.Get<Transform3D>().Value = Transform3D.At(0, height, 0);
            return Draw(stage, 1);
        }
        var (within, past) = (0f, 100f);
        DrawnAt(past);
        check(stage.Renderer.FlatDrawn == 0, $"{path}: a label far over the view is not drawn");
        for (var halving = 0; halving < Halvings; halving++)
        {
            var middle = (within + past) / 2;
            DrawnAt(middle);
            if (stage.Renderer.FlatDrawn > 0) within = middle;
            else past = middle;
        }
        var picture = DrawnAt(within);
        var bright = 0;
        for (var green = 1; green < picture.Length; green += 4)
            if (picture[green] > 0.1f) bright++;
        check(stage.Renderer.FlatDrawn == 1 && bright == 0, $"{path}: a label of close lines is drawn until its last letter is out of the view, at {within:0.000} ({bright} bright pixels just before)");
    }

    /// <summary>One-sided sprites: one that faces the camera shows, one that faces away does not, nor does one the camera is
    /// in the plane of or behind; a double-sided one shows from behind.</summary>
    private static void OneSided(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path, out _);
        Wall(stage, WallColour, -3);
        var red = stage.Resources.Add("red", Picture.Solid(255, 0, 0));
        var away = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        stage.World.Spawn(Transform3D.At(-1.2f, 0, 0), new Sprite3D { Picture = red, PixelSize = 1, DoubleSided = false });
        stage.World.Spawn(Transform3D.At(0, 0, 0) with { Rotation = away }, new Sprite3D { Picture = red, PixelSize = 1, DoubleSided = false });
        stage.World.Spawn(Transform3D.At(1.2f, 0, 0) with { Rotation = away }, new Sprite3D { Picture = red, PixelSize = 1 });
        var picture = Draw(stage);
        foreach (var (x, wanted, what) in ((float, Vector3, string)[])[(-1.2f, Vector3.UnitX, "facing the camera shows"), (0, WallColour, "facing away does not"), (1.2f, Vector3.UnitX, "drawn on both sides shows from behind")])
        {
            var middle = Middle(stage, picture, new Vector3(x, 0, 0));
            check(Limit.AtMost(Vector3.Distance(middle, wanted), 0.02), $"{path}: a sprite {what} {Said(middle)}");
        }
    }

    /// <summary>A sprite whose picture is green on its left and clear on its right, cut at half its alpha, before a red
    /// sheet behind it: green on its left, the sheet over the wall on its right, and the sheet never over the green: the
    /// cut sprite wrote its depth.</summary>
    private static void CutSprite(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path, out _);
        Wall(stage, WallColour, -3);
        Quad(stage, "sheet", Unlit(stage, "red", new Vector3(1, 0, 0), 0.5f), new Vector3(0, 0, -0.5f), 3);
        var halves = stage.Resources.Add("halves", Picture.FromRgba(2, 1, [0, 255, 0, 255, 0, 0, 0, 0], PictureSampling.Nearest));
        stage.World.Spawn(Transform3D.At(0, 0, 0), new Sprite3D { Picture = halves, PixelSize = 1, AlphaCut = 0.5f });
        var picture = Draw(stage);
        var left = Middle(stage, picture, new Vector3(-0.5f, 0, 0));
        var right = Middle(stage, picture, new Vector3(0.5f, 0, 0));
        check(Limit.AtMost(Vector3.Distance(left, new Vector3(0, 1, 0)), 0.02), $"{path}: a cut sprite is whole where its alpha passes the cut, nothing behind over it {Said(left)}");
        var sheetOverWall = new Vector3(1, 0, 0) * 0.5f + WallColour * 0.5f;
        check(Limit.AtMost(Vector3.Distance(right, sheetOverWall), 0.03), $"{path}: and not drawn where it does not {Said(right)}");
    }

    /// <summary>A white label: bright letters inside its box, nothing outside it.</summary>
    private static void Labels(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path, out _);
        var label = stage.World.Spawn(Transform3D.At(0, 0, 0), new Text3D { Size = 64, PixelSize = 0.01f });
        label.SetText("Hello");
        var picture = Draw(stage);
        Finite(picture, $"{path}, a label", check);
        var (inside, outside) = (0, 0);
        var (left, top) = stage.PixelOf(new Vector3(-1.2f, 0.6f, 0));
        var (right, bottom) = stage.PixelOf(new Vector3(1.2f, -0.6f, 0));
        for (var y = 0; y < stage.Graphics.Height; y++)
            for (var x = 0; x < stage.Graphics.Width; x++)
            {
                if (picture[(y * (int)stage.Graphics.Width + x) * 4 + 1] < 0.5f) continue;
                if (x >= left && x <= right && y >= top && y <= bottom) inside++;
                else outside++;
            }
        check(Limit.Above(inside, 200), $"{path}: a label's letters are drawn ({inside} bright pixels)");
        check(outside == 0, $"{path}: and nothing outside its box ({outside} bright pixels)");
    }

    /// <summary>Debug lines drawn over the world through its camera and its depth at the picture's size: one before a
    /// wall shows whole, one behind it is hidden, and one behind it drawn in x-ray shows faded over it; and one running
    /// from before the wall to behind the eye shows where it is before the eye, cut where it passes the eye.</summary>
    private static void DebugLines(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float LineWidth = 9;
        using var stage = Dark(graphics, files, path, out _);
        Wall(stage, WallColour);
        var canvas = new Fluxion.DebugDraw.Canvas();
        var pen = canvas.Pen().With(width: LineWidth);
        var (before, behind, seen) = (new Vector3(0, 0.6f, 0), new Vector3(0, 0, -2), new Vector3(0, -0.6f, -2));
        pen.Line(before - Vector3.UnitX, before + Vector3.UnitX, Fluxion.DebugDraw.Color.Rgba(1, 0, 0, 1));
        pen.Line(behind - Vector3.UnitX, behind + Vector3.UnitX, Fluxion.DebugDraw.Color.Rgba(0, 1, 0, 1));
        pen.With(depth: Fluxion.DebugDraw.Depth.XRay).Line(seen - Vector3.UnitX, seen + Vector3.UnitX, Fluxion.DebugDraw.Color.Rgba(0, 0, 1, 1));
        var (pastFrom, pastTo) = (new Vector3(-1.2f, -0.3f, 0), new Vector3(-1.2f, -0.3f, 8));
        pen.Line(pastFrom, pastTo, Fluxion.DebugDraw.Color.Rgba(1, 1, 0, 1));
        var device = graphics.Device;
        var target = device.CreateTexture(new TextureDesc
        {
            Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "debug lines test");
        graphics.WorldDepthWanted = true;
        try
        {
            stage.World.Time.Tick();
            stage.Renderer.Render(graphics, new RenderTarget(default, target, graphics.Width, graphics.Height, Color4.Black));
            check(graphics.World3D is { Depth.IsNone: false }, $"{path}: the world's depth is there for the layers over it");
            var view = graphics.World3D!.Value;
            using var lines = new Fluxion.DebugDraw.Renderer(device,
                new Fluxion.DebugDraw.RendererOptions(Format.Rgba16Float, view.DepthFormat, view.ReversedDepth));
            var clip = Fluxion.DebugDraw.ClipSpace.D3D with { ReverseZ = view.ReversedDepth };
            lines.Draw(canvas, new Fluxion.DebugDraw.Target(target, default, view.Depth), new Fluxion.DebugDraw.View(view.ViewProjection, graphics.Width, graphics.Height, clip));
            var picture = new float[graphics.Width * graphics.Height * 4];
            stage.Renderer.ReadLinear(target, picture);
            var (shown, hidden, faded) = (Middle(stage, picture, before), Middle(stage, picture, behind), Middle(stage, picture, seen));
            check(Limit.AtMost(Vector3.Distance(shown, new Vector3(1, 0, 0)), 0.02), $"{path}: a debug line before a wall shows whole {Said(shown)}");
            check(Limit.AtMost(Vector3.Distance(hidden, WallColour), 0.02), $"{path}: and one behind it is hidden {Said(hidden)}");
            check(Limit.Above(faded.Z, faded.X + 0.1) && Limit.Above(faded.X, 0.1), $"{path}: and one behind it in x-ray shows faded over it {Said(faded)}");
            var past = Middle(stage, picture, pastFrom + new Vector3(0, 0, 1));
            check(Limit.Above(past.X, 0.9) && Limit.Above(past.Y, 0.9) && Limit.Below(past.Z, 0.1),
                  $"{path}: and one running behind the eye shows where it is before it {Said(past)}");
        }
        finally
        {
            graphics.WorldDepthWanted = false;
            device.Destroy(target);
        }
    }
}
