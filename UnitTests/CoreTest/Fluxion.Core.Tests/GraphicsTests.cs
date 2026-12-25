// SPDX-License-Identifier: MIT OR Apache-2.0
// The GPU with no window: frames drawn on the CPU into a texture, layers in
// their order, the first clearing, and the last frame saved as a PNG; and
// Direct3D 11's compiled shaders and a driver's pipelines kept on disk and
// read from there.
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

internal static partial class Program
{
    private sealed class Recorder(string name, int order, List<string> drawn) : RenderLayer
    {
        public override int Order => order;

        public override void Render(GraphicsDevice graphics, in RenderTarget target)
        {
            drawn.Add(name + (target.Clear is null ? "" : " cleared"));
            var list = new CommandList();
            list.BeginPass(target.Pass());
            list.EndPass();
            graphics.Device.Submit(list);
        }
    }

    private static void GraphicsCaptured()
    {
        var capture = Path.Combine(NewFolder("capture"), "frame.png");
        var options = new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, CapturePath = capture, FrameLimit = 2, Width = 64, Height = 32, UserRoot = TestUserFolder,
            ProjectRoot = NewFolder("capture-project"),
        };
        var drawn = new List<string>();
        using (var application = new GameApplication(options))
        {
            var graphics = application.Graphics!;
            Check(graphics.Capturing && graphics.Width == 64 && graphics.Height == 32, "a device with no window draws into a texture of the size asked");
            graphics.ClearColor = new Color4(1, 0, 0, 1);
            graphics.AddLayer(new Recorder("tools", RenderOrder.Tools, drawn));
            graphics.AddLayer(new Recorder("world", RenderOrder.World, drawn));
            application.Run();
            Check(drawn.SequenceEqual(["world cleared", "tools", "world cleared", "tools"]) && application.FrameCount == 2, "layers in their order, the first clearing: " + string.Join(", ", drawn));
        }
        var picture = Fluxion.Image.Image.DecodeFile(capture);
        Check(picture.Width == 64 && picture.Height == 32 && picture.Pixels[0] == 255 && picture.Pixels[1] == 0 && picture.Pixels[3] == 255, "the last frame saved as a PNG");
    }

    /// <summary>A window asked to be drawn into with what this computer has not is drawn into with what it has, and a game
    /// in a window leaves its log in the player's folder.</summary>
    private static void OtherBackendsTried()
    {
        var user = NewFolder("fallback-user");
        GameApplicationOptions Asked(Fluxion.Rhi.Backend backend) => new()
        {
            GraphicsBackend = backend, Width = 64, Height = 64, UserRoot = user, ProjectRoot = NewFolder("fallback-project"), LogToFile = true, ShowConsole = false,
        };
        string log;
        using (var application = new GameApplication(Asked(Fluxion.Rhi.Backend.WebGl)))
        {
            log = application.LogPath!;
            Check(application.Window is not null && application.Graphics!.Device.Backend is not (Fluxion.Rhi.Backend.WebGl or Fluxion.Rhi.Backend.None), "another backend draws into the window");
            application.RunFrame();
        }
        var said = File.ReadAllText(log);
        Check(log.StartsWith(Path.Combine(user, "logs"), StringComparison.Ordinal) && said.Contains("Serious warning: The window cannot be drawn into with WebGl") && said.Contains("Rendering with "),
              "and the run's log file says so: " + said);
        for (var day = 1; day <= FileLogWriter.RunsKept; day++) File.WriteAllText(Path.Combine(user, "logs", $"2020-01-0{day} 12-00-00.log"), "");
        using (var next = new FileLogWriter(Path.Combine(user, "logs")))
            Check(next.FilePath != log && File.Exists(log) && Directory.GetFiles(Path.Combine(user, "logs")).Length == FileLogWriter.RunsKept
                  && !File.Exists(Path.Combine(user, "logs", "2020-01-02 12-00-00.log")), "the last few runs' are kept, the oldest gone");
        var refused = false;
        try
        {
            new GameApplication(new GameApplicationOptions
            {
                GraphicsBackend = Fluxion.Rhi.Backend.WebGl, CapturePath = Path.Combine(user, "none.png"), FrameLimit = 1, UserRoot = user, ProjectRoot = NewFolder("fallback-project"),
            }).Dispose();
        }
        catch (Exception failure) when (failure is not InvalidOperationException { InnerException: not null })
        {
            refused = true;
        }
        Check(refused, "a capture is made with the one asked for or not at all");
    }

    /// <summary>The flat layers drawn into a picture of their own, as for a headset, and shown in the window in its shape.</summary>
    private static void FlatLayersApart()
    {
        using var application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, CapturePath = Path.Combine(NewFolder("flat"), "frame.png"), FrameLimit = 0, Width = 64, Height = 64,
            UserRoot = TestUserFolder, ProjectRoot = NewFolder("flat-project"),
        });
        var graphics = application.Graphics!;
        var drawn = new List<string>();
        graphics.ClearColor = new Color4(0, 1, 0, 1);
        graphics.AddLayer(new Recorder("interface", RenderOrder.Interface, drawn));
        application.RunFrame();
        Check(graphics.Flat is null && graphics.FromWindow(new Vector2(10, 20)) == new Vector2(10, 20), "the flat layers are the window's");

        var flat = graphics.DrawFlatApart(128, 64);
        Check((graphics.Width, graphics.Height) == (128, 64) && graphics.DrawFlatApart(128, 64) == flat, "apart, the game's size is the picture's, kept while the size is");
        Check(flat.PlaceIn(64, 64) == new Viewport(0, 16, 64, 32), $"in the window it keeps its shape, in the middle: {flat.PlaceIn(64, 64)}");
        Check(graphics.FromWindow(new Vector2(32, 32)) == new Vector2(64, 32) && graphics.FromWindow(new Vector2(0, 16)) == Vector2.Zero,
              "a place in the window is found on the picture");
        flat.Opaque = true;
        application.RunFrame();
        var window = graphics.ReadPixels();
        byte Green(int x, int y) => window[(y * 64 + x) * 4 + 1];
        Check(Green(32, 32) == 255 && Green(32, 4) == 0 && Green(32, 60) == 0, $"it is shown between two bars: {Green(32, 32)}, {Green(32, 4)}");

        application.Send(new Event { Kind = EventKind.Cursor, Cursor = new CursorData { X = 100, Y = 40 } });
        application.Send(new Event { Kind = EventKind.MouseButton, Button = new ButtonData { Button = MouseButton.Left, Action = KeyAction.Press, X = 100, Y = 40 } });
        application.RunFrame();
        Check(application.Input.Mouse.Position == new Vector2(100, 40) && application.Input.Mouse.JustPressed(MouseButton.Left),
              $"a sent event is heard where it says on the picture: {application.Input.Mouse.Position}");

        graphics.DrawFlatInWindow();
        application.RunFrame();
        Check(graphics.Flat is null && (graphics.Width, graphics.Height) == (64, 64) && graphics.ReadPixels()[1] == 255, "and back in the window they fill it");
    }

    private static string ComputeHlsl(string file)
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream(file) ?? throw new FileNotFoundException(file);
        using var reader = new StreamReader(stream);
        var compiled = ShaderCompiler.Compile(reader.ReadToEnd(), new ShaderOptions { Targets = ShaderTargets.Hlsl50 });
        Check(compiled.Ok, $"{file} compiles: {compiled.Log}");
        return compiled[ShaderTarget.Hlsl50].Text(ShaderStage.Compute)!;
    }

    /// <summary>The word a compute shader writes, run once on the device.</summary>
    private static uint WordWritten(Device device, string hlsl)
    {
        var shader = device.CreateShader(new ShaderSources { HlslCompute = hlsl, Label = "a written word" });
        var pipeline = device.CreateComputePipeline(shader, "a written word");
        device.Destroy(shader);
        var buffer = device.CreateBuffer(BufferKind.Storage, sizeof(uint), usage: BufferUsage.Storage);
        var list = new CommandList();
        list.Barrier(buffer, Access.Storage);
        list.SetPipeline(pipeline);
        list.SetStorageBuffer(0, buffer);
        list.Dispatch(1);
        list.Barrier(buffer, Access.Read);
        device.Submit(list);
        Span<uint> word = [0];
        device.ReadBuffer(buffer, 0, word);
        device.Destroy(buffer);
        device.Destroy(pipeline);
        return word[0];
    }

    /// <summary>The one file the folder has that it did not have before.</summary>
    private static string NewFile(string folder, IReadOnlyCollection<string> before) => Directory.GetFiles(folder).Except(before).Single();

    private static void ShadersKeptOnDisk()
    {
        var folder = NewFolder("shader-cache");
        var kept = ShaderCache.Folder;
        ShaderCache.Folder = folder;
        try
        {
            using var graphics = GraphicsDevice.Offscreen(4, 4);
            var device = graphics.Device;
            string one = ComputeHlsl("write-one.fxs"), two = ComputeHlsl("write-two.fxs");
            var before = Directory.GetFiles(folder);
            Check(WordWritten(device, one) == 1, "a shader compiled for Direct3D 11 runs");
            var oneFile = NewFile(folder, before);
            var oneBytes = File.ReadAllBytes(oneFile);
            Check(WordWritten(device, two) == 2, "another shader runs as its own");
            var twoFile = NewFile(folder, [.. before, oneFile]);
            ShaderCache.Forget();
            File.Copy(twoFile, oneFile, overwrite: true);
            Check(WordWritten(device, one) == 2, "a shader kept on disk is read from there, not compiled again");
            ShaderCache.Forget();
            File.WriteAllBytes(oneFile, oneBytes[..(oneBytes.Length / 2)]);
            Check(WordWritten(device, one) == 1 && File.ReadAllBytes(oneFile).SequenceEqual(oneBytes),
                  "what is not a whole shader on disk is compiled again and put in its place");
            Check(Directory.GetFiles(folder, "*.part").Length == 0, "no file is left half written");
        }
        finally
        {
            ShaderCache.Folder = kept;
        }
    }

    /// <summary>What a driver keeps (its pipelines), as fluxion-rhi stores it through the hooks: on disk, and read back
    /// from there once the process has let go of it.</summary>
    private static unsafe void PipelinesKeptOnDisk()
    {
        var folder = NewFolder("pipeline-cache");
        var kept = ShaderCache.Folder;
        ShaderCache.Folder = folder;
        try
        {
            // The hooks are a fx_rhi_shader_cache: context, load, release, store.
            var hooks = (nint*)ShaderCache.Hooks;
            var load = (delegate* unmanaged<nint, byte*, nint*, nuint*, byte>)hooks[1];
            var release = (delegate* unmanaged<nint, nint, void>)hooks[2];
            var store = (delegate* unmanaged<nint, byte*, byte*, nuint, void>)hooks[3];
            var key = stackalloc byte[32];
            for (var at = 0; at < 32; at++) key[at] = (byte)(0xA0 + at);
            var pipelines = "FXVKPC01, then what a driver keeps of its pipelines"u8.ToArray();
            fixed (byte* bytes = pipelines) store(0, key, bytes, (nuint)pipelines.Length);
            Check(Directory.GetFiles(folder) is [var file] && File.ReadAllBytes(file).SequenceEqual(pipelines), "a driver's pipelines go to disk");
            ShaderCache.Forget();
            nint found;
            nuint size;
            Check(load(0, key, &found, &size) == 1 && new ReadOnlySpan<byte>((void*)found, (int)size).SequenceEqual(pipelines),
                  "and are read back from there");
            release(0, found);

            // As many as a renderer has: the file itself is the memory, and newer ones take its place while it is held.
            const int Many = 3 << 20;
            byte[] first = new byte[Many], second = new byte[Many + 1];
            (first[Many - 1], second[Many]) = (1, 2);
            fixed (byte* bytes = first) store(0, key, bytes, Many);
            Check(load(0, key, &found, &size) == 1 && new ReadOnlySpan<byte>((void*)found, (int)size).SequenceEqual(first), "many are on disk before they are asked for again");
            fixed (byte* bytes = second) store(0, key, bytes, Many + 1);
            nint newer;
            Check(load(0, key, &newer, &size) == 1 && new ReadOnlySpan<byte>((void*)newer, (int)size).SequenceEqual(second), "newer ones are kept while the older are held");
            Check(new ReadOnlySpan<byte>((void*)found, Many).SequenceEqual(first), "which stay as they were");
            Check(Directory.GetFiles(folder).Length == 1, "and no other file is left: " + string.Join(", ", Directory.GetFiles(folder)));
            release(0, found);
            release(0, newer);
            var most = ShaderCache.MostKeptPipelines;
            ShaderCache.MostKeptPipelines = Many;
            Check(load(0, key, &found, &size) == 0, "a file that has grown too large is not used");
            ShaderCache.MostKeptPipelines = most;
            fixed (byte* bytes = pipelines) store(0, key, bytes, (nuint)pipelines.Length);
            Check(load(0, key, &found, &size) == 1 && (int)size == pipelines.Length && Directory.GetFiles(folder) is [var last] && new FileInfo(last).Length == pipelines.Length,
                  "and what is begun anew takes its place");
            release(0, found);
        }
        finally
        {
            ShaderCache.Folder = kept;
        }
    }

    private static void KeptOnDisk()
    {
        var folder = NewFolder("disk-cache");
        var cache = new DiskCache(folder);
        byte[] key = [1, 2, 3], kept = [4, 5, 6, 7];
        Check(cache.Read(key) is null, "nothing is kept under a new key");
        cache.Write(key, kept);
        Check(cache.Read(key)!.SequenceEqual(kept) && new DiskCache(folder).Read(key)!.SequenceEqual(kept), "what is kept is read back, by another too");
        Check(cache.Read<object>(key, file => { file.ReadExactly(new byte[5]); return file; }) is null, "a file that ends too early is none");
        cache.Write(key, file => file.Write([9]));
        Check(cache.Read(key) is [9] && Directory.GetFiles(folder).Length == 1, "and is replaced whole, with nothing left beside it");
        cache.Folder = null;
        cache.Write(key, kept);
        Check(cache.Read(key) is null, "with no folder nothing is kept");
    }

    /// <summary>A game told a folder for what is kept between runs, and one that says where its memory is as it ends.</summary>
    private static void KeptWhereToldAndMemorySaid()
    {
        var folder = NewFolder("kept-where-told");
        var (kept, report) = (Path.Combine(folder, "kept"), Path.Combine(folder, "stats.json"));
        var shared = DiskCache.Shared("Things");
        var usual = DiskCache.Root;
        var options = GameApplicationOptions.FromArguments(["--headless", "--frames", "2", "--project", folder, "--cache", kept, "--stats", report]);
        options.UserRoot = TestUserFolder;
        try
        {
            using var application = new GameApplication(options);
            Check(options.CacheRoot == kept && shared.Folder == Path.Combine(kept, "Things"), "what is kept between runs is in the folder the game was given, for who asked before too");
            application.MemoryHolders.Add(new MemoryHolding());
            application.SetState(new Playing());
            application.Run();
            var memory = application.MemoryNow();
            Check(memory.OnComputer is [{ Holder: "much", Count: 2, Bytes: MemoryHolding.Much }, { Holder: "little", Count: 1, Bytes: 5 }] && memory.ProcessBytes > 0 && memory.ManagedBytes > 0,
                  "whoever holds memory says it, who has the most first, and who has nothing is left out");
            var lines = memory.Lines().ToList();
            Check(lines.Contains("      3.0 MB  much (2)") && lines.Contains("      0.0 MB  smaller ones (1)"), $"and it reads well: {string.Join(" | ", lines)}");
        }
        finally
        {
            DiskCache.Root = usual;
        }
        using var stats = System.Text.Json.JsonDocument.Parse(File.ReadAllText(report));
        Check(stats.RootElement.GetProperty("memory").GetProperty("on_computer")[0].GetProperty("holder").GetString() == "much", "a report of the frames says it too");
    }

    private sealed class MemoryHolding : IMemoryHolder
    {
        public const long Much = 3 << 20;

        public void AddTo(MemoryReport report)
        {
            report.Add("little", 1, 5);
            report.Add("none", 0, 0);
            report.Add("much", 2, Much);
        }
    }

    private static void UnusedShadersTrimmed()
    {
        var folder = NewFolder("shader-cache-trimmed");
        var now = DateTime.UtcNow;
        string Written(string name, TimeSpan ago)
        {
            var path = Path.Combine(folder, name);
            File.WriteAllBytes(path, [0]);
            File.SetLastWriteTimeUtc(path, now - ago);
            return path;
        }
        var unused = Written("00.bin", TimeSpan.FromDays(40));
        var used = Written("01.bin", TimeSpan.FromDays(2));
        var halfWritten = Written("02.bin.1.1.part", TimeSpan.FromDays(2));
        var other = Written("notes.txt", TimeSpan.FromDays(40));
        DiskCache.Trim(folder);
        Check(!File.Exists(unused) && File.Exists(used), "a shader no run has read for a month is deleted, one read lately kept");
        Check(!File.Exists(halfWritten) && File.Exists(other), "a file left half written is deleted, and nothing but the cache's own");
    }
}
