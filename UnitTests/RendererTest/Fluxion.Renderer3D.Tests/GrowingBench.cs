// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>What the renderer's growing stores cost: making one alone, and the frames of a world that keeps growing.</summary>
static class GrowingBench
{
    private const int Times = 5, Megabyte = 1 << 20;

    /// <summary>The distance field's atlases as deep as they come: how long the device takes to make both, to be handed the
    /// copy of a pair half as deep, and the frame after to be drawn.</summary>
    public static void Stores(GraphicsDevice graphics, GameFiles files)
    {
        var device = graphics.Device;
        using var stage = new Stage(graphics, files, GeometryPath3D.Compute);
        stage.Place(stage.Mesh("box", Mesh3D.Box(Vector3.One, stage.Colour("white", Vector4.One))), Vector3.Zero);
        stage.Draw(30);
        var still = Median(Enumerable.Range(0, 30).Select(_ => Frame(stage)));
        Console.WriteLine($"{device.Backend}: a still frame takes {still:0.00} ms");
        foreach (var depth in (uint[])[128, 256, 512, 1024, 2048])
        {
            var (making, writing, frames) = (new List<double>(), new List<double>(), new List<double>());
            for (var time = 0; time < Times; time++)
            {
                var started = Stopwatch.GetTimestamp();
                var distances = device.CreateTexture(Volume(depth, Format.R16Float));
                var surfaces = device.CreateTexture(Volume(depth, Format.Rgba8Unorm));
                making.Add(Since(started));
                started = Stopwatch.GetTimestamp();
                device.WriteTexture(distances, new byte[128 * 128 * 128 * 2], new TextureRegion(0, 0, 0, 0, 128, 128, 128));
                device.WriteTexture(surfaces, new byte[128 * 128 * 128 * 4], new TextureRegion(0, 0, 0, 0, 128, 128, 128));
                writing.Add(Since(started));
                frames.Add(Frame(stage));
                device.Destroy(distances);
                device.Destroy(surfaces);
                stage.Draw(5);
            }
            Console.WriteLine($"  {depth} deep, {depth * 384 / 1024} MB: made in {Told(making)}, a field of 128 a side written in {Told(writing)}, the frame after {Told(frames)}");
        }
        foreach (var megabytes in (uint[])[16, 64, 144, 288])
        {
            var (making, writing, frames) = (new List<double>(), new List<double>(), new List<double>());
            var bytes = new byte[megabytes * Megabyte];
            for (var time = 0; time < Times; time++)
            {
                var started = Stopwatch.GetTimestamp();
                var buffer = device.CreateBuffer(BufferKind.Vertex, megabytes * Megabyte, false, "bench", BufferUsage.Storage);
                making.Add(Since(started));
                started = Stopwatch.GetTimestamp();
                device.UpdateBuffer<byte>(buffer, 0, bytes);
                writing.Add(Since(started));
                frames.Add(Frame(stage));
                device.Destroy(buffer);
                stage.Draw(5);
            }
            Console.WriteLine($"  a buffer of {megabytes} MB: made in {Told(making)}, sent whole in {Told(writing)}, the frame after {Told(frames)}");
        }
    }

    /// <summary>The same stores made on another thread while frames are drawn: how long until they are there, and the frames meanwhile and
    /// after they are let go.</summary>
    public static void Beside(GraphicsDevice graphics, GameFiles files)
    {
        var device = graphics.Device;
        using var stage = new Stage(graphics, files, GeometryPath3D.Compute);
        stage.Place(stage.Mesh("box", Mesh3D.Box(Vector3.One, stage.Colour("white", Vector4.One))), Vector3.Zero);
        stage.Draw(30);
        foreach (var depth in (uint[])[512, 1024, 2048])
        {
            var control = new List<double>();
            var (making, longest, letting) = (new List<double>(), new List<double>(), new List<double>());
            for (var time = 0; time < Times; time++)
            {
                var idle = 0.0;
                for (var frame = 0; frame < 20; frame++) idle = Math.Max(idle, Frame(stage));
                control.Add(idle);
                var started = Stopwatch.GetTimestamp();
                var distances = device.BeginTexture(Volume(depth, Format.R16Float), scheduler: Fluxion.Core.Threading.BackgroundWork.Awaited);
                var surfaces = device.BeginTexture(Volume(depth, Format.Rgba8Unorm), scheduler: Fluxion.Core.Threading.BackgroundWork.Awaited);
                var most = 0.0;
                while (!distances.IsReady || !surfaces.IsReady) most = Math.Max(most, Frame(stage));
                making.Add(Since(started));
                var (first, second) = (distances.Finish(), surfaces.Finish());
                for (var after = 0; after < 3; after++) most = Math.Max(most, Frame(stage));
                longest.Add(most);
                device.Destroy(first);
                device.Destroy(second);
                most = 0;
                for (var after = 0; after < 6; after++) most = Math.Max(most, Frame(stage));
                letting.Add(most);
            }
            Console.WriteLine($"  {depth} deep beside the frames: there after {Told(making)}, the longest frame {Told(longest)}, and once let go {Told(letting)}; the longest of 20 without {Told(control)}");
        }
    }

    /// <summary>A world a new mesh with a field of its own comes to each frame, until every store has grown several times: its
    /// frames, each the fastest of so many turns, so that what else the computer does is left out, beside those of the same world
    /// once nothing more comes.</summary>
    public static void World(GraphicsDevice graphics, GameFiles files)
    {
        const int Meshes = 480, Row = 24, StillFrames = 120, Frames = 900;
        SceneRenderer3D.Repeatable = false;
        var shapes = new Mesh3D[Meshes];
        Parallel.For(0, Meshes, at =>
        {
            shapes[at] = Mesh3D.Torus(1 + at * 0.002f, 0.4f, 160, 60);
            _ = shapes[at].Meshlets;
        });
        var fastest = Enumerable.Repeat(double.MaxValue, Frames).ToArray();
        var still = Enumerable.Repeat(double.MaxValue, StillFrames).ToArray();
        for (var turn = 0; turn < Times; turn++)
        {
            using var stage = new Stage(graphics, files, GeometryPath3D.Compute);
            var meshes = Enumerable.Range(0, Meshes).Select(at => stage.Mesh($"mesh {at}", shapes[at])).ToArray();
            stage.World.Spawn(new DirectionalLight3D());
            stage.Place(meshes[0], Vector3.Zero);
            stage.Draw(60);
            for (var at = 1; at < Frames; at++)
            {
                if (at < Meshes) stage.Place(meshes[at], new Vector3(at % Row * 3 - Row * 1.5f, -4, -at / Row * 3));
                fastest[at] = Math.Min(fastest[at], Frame(stage));
            }
            for (var at = 0; at < StillFrames; at++) still[at] = Math.Min(still[at], Frame(stage));
        }
        var usual = Median(still);
        var long8 = Enumerable.Range(1, Frames - 1).Where(at => fastest[at] > usual + 8).ToArray();
        Console.WriteLine($"{graphics.Device.Backend}: {Meshes} meshes come: median frame {Median(fastest[1..Meshes]):0.0} ms, longest "
            + $"{string.Join(" ", Enumerable.Range(1, Frames - 1).OrderByDescending(at => fastest[at]).Take(10).Select(at => $"{fastest[at]:0.0}@{at}"))}; {long8.Length} frames over 8 ms beyond the still world's {usual:0.0} (its longest {still.Max():0.0})");
    }

    /// <summary>The distance fields of so many meshes, made already, put into the atlases while the world is drawn: the frames until
    /// all are in, beside those after; every other turn into atlases that had room for all from the start, for what the growing alone costs.</summary>
    public static void Fields(GraphicsDevice graphics, GameFiles files)
    {
        const int Meshes = 480, Row = 24, Turns = 6, Room = 1280, StillFrames = 100;
        SceneRenderer3D.Repeatable = false;
        // Each turn's are others, so that none is there from the turn before; the arrays of a field are let go once it is written.
        for (var turn = 0; turn < Turns; turn++)
        {
            using var stage = new Stage(graphics, files, GeometryPath3D.Compute);
            stage.World.Spawn(new DirectionalLight3D());
            stage.World.Spawn(new GlobalIllumination3D());
            var white = stage.Colour("white", Vector4.One);
            stage.Place(stage.Mesh("floor", Mesh3D.Box(new Vector3(80, 0.2f, 80), white)), new Vector3(0, -5, -30));
            stage.Draw(10);
            var fields = stage.Renderer.Gi!.Fields;
            fields.HoldMade = true;
            for (var at = 0; at < Meshes; at++)
                stage.Place(stage.Mesh($"mesh {at}", Mesh3D.Box(new Vector3(1, 1 + at * 0.001f, 1), white)), new Vector3(at % Row * 3 - Row * 1.5f, -4, -at / Row * 3));
            do stage.Draw(5);
            while (fields.BeingMade > 0 || stage.Renderer.Gi.Fields.Waiting > 0);
            var hasRoom = turn % 2 == 1;
            if (hasRoom)
            {
                fields.Atlases.Grow(Room);
                fields.TakeDeeperNow();
                stage.Draw();
            }
            fields.HoldMade = false;
            var growing = new List<double>();
            var (making, filling, writing) = (new List<double>(), new List<double>(), new List<double>());
            while (fields.Pending > 0)
            {
                var atlases = fields.Atlases;
                var phase = atlases.Coming == 0 ? writing : atlases.IsFilling ? filling : making;
                phase.Add(Frame(stage));
                growing.Add(phase[^1]);
            }
            for (var after = 0; after < 5; after++) growing.Add(Frame(stage));
            while (fields.Waiting > 0) stage.Draw();
            Console.WriteLine($"  while fields are written {Told(writing)}, deeper atlases made {Told(making)}, filled {Told(filling)}");
            var still = Enumerable.Range(0, StillFrames).Select(_ => Frame(stage)).ToList();
            var usual = Median(still);
            Console.WriteLine($"{graphics.Device.Backend}: {fields.MadeCount} fields into atlases {fields.AtlasVoxels / (256 * 256)} {(hasRoom ? "from the start " : "")}deep in {growing.Count} frames, median {Median(growing):0.0} ms, longest "
                + $"{string.Join(" ", growing.OrderDescending().Take(6).Select(time => $"{time:0.0}"))}; {growing.Count(time => time > usual + 8)} over 8 ms beyond the still world's {usual:0.0} ({still.Count(time => time > usual + 8)} of its {StillFrames}, its longest {still.Max():0.0})");
        }
    }

    /// <summary>What filling deeper atlases takes the graphics card, a frame's part at a time and waited for.</summary>
    public static void Filling(GraphicsDevice graphics)
    {
        var device = graphics.Device;
        var linear = device.CreateSampler(Samplers3D.LinearOfFirst);
        using var atlases = new FieldAtlases3D(device, new ShaderLibrary3D(device), linear, 1024);
        atlases.Grow(1280);
        var parts = new List<double>();
        void Wait() => device.Wait(device.SubmitTo(Queue.Graphics, new CommandList(capacity: 1)));
        while (!atlases.IsFilling) atlases.Step(1024, now: false);
        while (true)
        {
            Wait();
            var started = Stopwatch.GetTimestamp();
            var whole = atlases.Step(1024, now: false);
            if (whole) break;
            Wait();
            parts.Add(Since(started));
        }
        Console.WriteLine($"{device.Backend}: a frame's part of the deeper atlases copied and waited for in {Told(parts)}, {parts.Count} parts");
        device.Destroy(linear);
    }

    private static TextureDesc Volume(uint depth, Format format) => new()
    {
        Dimension = Dimension.D3, Width = 256, Height = 256, DepthOrLayers = depth, MipLevels = 1, Format = format, Usage = Usage.Sampled | Usage.Storage,
    };

    /// <summary>The milliseconds of a frame drawn and waited for by none.</summary>
    private static double Frame(Stage stage)
    {
        var started = Stopwatch.GetTimestamp();
        stage.Step();
        stage.Graphics.DrawOnly(stage.Renderer);
        return Since(started);
    }

    private static double Since(long started) => Stopwatch.GetElapsedTime(started).TotalMilliseconds;

    private static double Median(IEnumerable<double> times)
    {
        var sorted = times.Order().ToArray();
        return sorted[sorted.Length / 2];
    }

    private static string Told(List<double> times) => times.Count == 0 ? "none" : $"{times.Min():0.0} (median {Median(times):0.0}, most {times.Max():0.0}) ms";
}
