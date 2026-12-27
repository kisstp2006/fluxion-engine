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
using Fluxion.Core.Project;
using Fluxion.Core.Scenes;
using Fluxion.Platform;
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

    /// <summary>A pointer the game locks is held by its window, and free again while the game is held still and once it is
    /// unlocked. A cursor mode set on the window itself is left alone.</summary>
    private static void PointerLocked()
    {
        using var application = new GameApplication(new GameApplicationOptions
        {
            GraphicsBackend = Fluxion.Rhi.Backend.None, Width = 64, Height = 32, UserRoot = TestUserFolder, ProjectRoot = NewFolder("pointer-project"),
        });
        if (application.Window is not { } window) return;
        void Expect(CursorMode mode, string what)
        {
            application.RunFrame();
            Check(window.CursorMode == mode, what);
        }
        Expect(CursorMode.Normal, "a pointer is free at first");
        application.Input.Mouse.Locked = true;
        Expect(CursorMode.Disabled, "a locked pointer is held by the window");
        application.IsHeld = true;
        Expect(CursorMode.Normal, "a game held still lets go of the pointer");
        application.IsHeld = false;
        Expect(CursorMode.Disabled, "a game that goes on holds it again");
        application.Input.Mouse.Locked = false;
        Expect(CursorMode.Normal, "an unlocked pointer is free");
        window.CursorMode = CursorMode.Hidden;
        Expect(CursorMode.Hidden, "a mode the game set on its window stays");
    }

    /// <summary>Two pictures by turns, for who shows a game's frames.</summary>
    private sealed class Shown(GraphicsDevice graphics, uint width, uint height) : IFrameTaker, IDisposable
    {
        private readonly Texture[] _pictures = [graphics.CreatePicture(width, height, "shown"), graphics.CreatePicture(width, height, "shown")];
        public int Frames, Asked;
        public bool IsFull, Waits;
        public Texture Last => _pictures[(Frames + 1) % 2];

        public Texture Next()
        {
            Asked++;
            return IsFull ? default : _pictures[Frames % 2];
        }

        public void Take(bool waits) => (Frames, Waits) = (Frames + 1, waits);

        public byte[] Pixels()
        {
            var pixels = new byte[width * height * 4];
            graphics.Device.ReadTexture(Last, pixels);
            return pixels;
        }

        public void Dispose()
        {
            foreach (var picture in _pictures) graphics.Device.Destroy(picture);
        }
    }

    /// <summary>A game whose frames another program shows draws them into the pictures that one gives it, in their size, and none while there is
    /// none; then into its own again.</summary>
    private static void FramesShownElsewhere()
    {
        using var application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, CapturePath = Path.Combine(NewFolder("elsewhere"), "frame.png"), FrameLimit = 0, Width = 64, Height = 32,
            UserRoot = TestUserFolder, ProjectRoot = NewFolder("elsewhere-project"),
        });
        var (graphics, drawn, sizes) = (application.Graphics!, new List<string>(), new List<(uint, uint)>());
        graphics.ClearColor = new Color4(1, 0, 0, 1);
        graphics.AddLayer(new Recorder("world", RenderOrder.World, drawn));
        application.AddEventListener((in Event happened) =>
        {
            if (happened.Kind == EventKind.FramebufferResize) sizes.Add((happened.Size.Width, happened.Size.Height));
            return false;
        });
        application.RunFrame();
        using var small = new Shown(graphics, 48, 40);
        application.ShowElsewhere(new Elsewhere { Width = 48, Height = 40, Scale = 2 }, small);
        application.RunFrame();
        application.RunFrame();
        Check(small is { Frames: 2, Asked: 2, Waits: true } && graphics is { Width: 48, Height: 40, WaitsForScreen: true } && sizes.SequenceEqual([(48u, 40u)]), "each frame goes into a picture of who shows it, and the game is told their size once");
        Check(small.Pixels() is [255, 0, 0, 255, ..] && drawn.Count == 3 && application.ShownElsewhere is { Scale: 2 }, "the whole frame is in it, the first layer clearing it");
        Check(!application.Input.Focused, "it has the keys only when it is told so");
        small.IsFull = true;
        application.RunFrame();
        Check(small is { Frames: 2, Asked: 3 } && drawn.Count == 3, "a frame that has no picture to go into is not drawn");
        small.IsFull = false;
        graphics.PacedElsewhere = true;
        application.RunFrame();
        Check(small is { Frames: 3, Waits: false }, "one paced by something else waits for nobody");
        graphics.PacedElsewhere = false;

        application.ShowElsewhere(new Elsewhere { Width = 48, Height = 40, Focused = true }, small);
        application.SendFromElsewhere(new Event { Kind = EventKind.Key, Key = new() { Key = Key.A, VirtualKey = Key.A, Action = KeyAction.Press } });
        application.SendFromElsewhere(new Event { Kind = EventKind.Cursor, Cursor = new() { X = 12, Y = 8, Dx = 1 } });
        application.RunFrame();
        Check(application.Input.Focused && application.Input.Keyboard.IsDown(Key.A) && application.Input.Mouse.Position == new Vector2(12, 8) && sizes.Count == 1, "what is done to the picture is heard as done to the window");
        application.ShowElsewhere(new Elsewhere { Width = 48, Height = 40 }, small);
        application.RunFrame();
        Check(!application.Input.Focused && !application.Input.Keyboard.IsDown(Key.A), "keys that go elsewhere are let go of");

        application.ShowItself();
        graphics.Resize(24, 16);
        application.RunFrame();
        Check(application.ShownElsewhere is null && small.Frames == 5 && graphics.ReadPixels().Length == 24 * 16 * 4, "a game that shows itself again draws into its own, of its size");
    }

    /// <summary>A window kept off the screen from the start is there for the game, and comes up as the game asked for it.</summary>
    private static void WindowUnseen()
    {
        using var application = new GameApplication(new GameApplicationOptions
        {
            Width = 96, Height = 64, UserRoot = TestUserFolder, ProjectRoot = NewFolder("unseen-project"), StartsUnseen = true, LogToFile = false, ShowConsole = false, Card = 1,
        });
        if (application.Window is not { } window || application.Graphics is not { } graphics) return;
        application.RunFrame();
        Check(application.ShownElsewhere is not null && window.Elsewhere is not null && graphics is { Width: > 0 } && graphics.Width == window.FramebufferSize.Width, "a window that starts unseen has its size");
        application.Input.Mouse.Locked = true;
        using (var there = new Shown(graphics, 80, 50))
        {
            application.ShowElsewhere(new Elsewhere { Width = 80, Height = 50, Scale = 1, Focused = true }, there);
            application.RunFrame();
            application.RunFrame();
            Check(there.Frames == 2 && window.FramebufferSize == (80, 50) && window.IsFocused && application.Input.Focused, "its frames go to who shows them");
            Check(window.CursorMode == CursorMode.Disabled, "what it asks of the pointer can be asked for");
            application.Input.Mouse.Locked = false;
            application.RunFrame();
            application.ShowItself();
        }
        application.RunFrame();
        var (width, height) = window.FramebufferSize;
        Check(window.Elsewhere is null && application.ShownElsewhere is null && (width, height) != (80, 50) && (graphics.Width, graphics.Height) == (width, height), "and it comes up in its own size");
    }

    /// <summary>A game is drawn with what its plugins draw best with, unless the project or the program names something else.</summary>
    private static void PluginsSayWhatDrawsBest()
    {
        const string SaysDirect3D12 = "Unused";
        Fluxion.Rhi.Backend Taken(string[] plugins, string project = "{}", Fluxion.Rhi.Backend asked = Fluxion.Rhi.Backend.Auto)
        {
            var root = NewFolder("drawn-best");
            File.WriteAllText(Path.Combine(root, "project.fluxion"), project);
            using var application = new GameApplication(new GameApplicationOptions
            {
                Backend = Fluxion.Platform.Backend.None, GraphicsBackend = asked, CapturePath = Path.Combine(root, "none.png"), Width = 16, Height = 16,
                UserRoot = TestUserFolder, ProjectRoot = root, Plugins = plugins,
            });
            return application.Graphics!.Device.Backend;
        }
        Check(Taken([]) == Fluxion.Rhi.Backend.D3D11, "a game without such a plugin is drawn with Direct3D 11");
        Check(Taken([SaysDirect3D12]) == Fluxion.Rhi.Backend.D3D12, "one with a plugin that draws best with Direct3D 12 is drawn with that");
        Check(Taken([], """{ "plugins": { "enabled": ["Unused"] } }""") == Fluxion.Rhi.Backend.D3D12, "also where the project turns it on");
        Check(Taken([SaysDirect3D12], """{ "rendering": { "backend": "d3d11" } }""") == Fluxion.Rhi.Backend.D3D11, "what the project names goes before it");
        Check(Taken([SaysDirect3D12], asked: Fluxion.Rhi.Backend.D3D11) == Fluxion.Rhi.Backend.D3D11, "and what the program was asked for");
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
        CheckDeviceSaidInItsGroup(said);
        var pictured = Asked(Fluxion.Rhi.Backend.None);
        pictured.CapturePath = Path.Combine(user, "one.png");
        using (var application = new GameApplication(pictured)) log = application.LogPath!;
        CheckDeviceSaidInItsGroup(File.ReadAllText(log));
        const int RunsKept = 3;
        for (var day = 1; day <= RunsKept; day++) File.WriteAllText(Path.Combine(user, "logs", $"2020-01-0{day} 12-00-00.log"), "");
        using (var next = new FileLogWriter(Path.Combine(user, "logs"), RunsKept))
            Check(next.FilePath != log && File.Exists(log) && Directory.GetFiles(Path.Combine(user, "logs")).Length == RunsKept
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

    private sealed class ToolWindow(List<string> drawn) : RenderLayer
    {
        public bool Open;
        public override bool WritesTarget => false;
        public override bool MovesOnItsOwn => Open;
        public override void Render(GraphicsDevice graphics, in RenderTarget target) => drawn.Add("tool");
    }

    /// <summary>A game held still is drawn until its picture has come to rest, and again once something may have changed it.</summary>
    private static void HeldStill()
    {
        using var application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, CapturePath = Path.Combine(NewFolder("held"), "frame.png"), FrameLimit = 0, Width = 64, Height = 64,
            UserRoot = TestUserFolder, ProjectRoot = NewFolder("held-project"),
        });
        application.SetState(new LevelState([]));
        var graphics = application.Graphics!;
        var drawn = new List<string>();
        var tool = new ToolWindow(drawn);
        graphics.AddLayer(tool);
        int DrawnIn(int frames)
        {
            drawn.Clear();
            for (var frame = 0; frame < frames; frame++) application.RunFrame();
            return drawn.Count;
        }
        Check(DrawnIn(200) == 200, "a game that runs is drawn each frame");
        application.IsHeld = true;
        var untilRest = DrawnIn(1000);
        Check(untilRest is > 60 and < 300 && DrawnIn(100) == 0, $"one held still until it has come to rest: {untilRest} frames");
        application.Console.Execute("game.frame");
        Check(DrawnIn(1000) >= untilRest && DrawnIn(100) == 0, "again after a step");
        application.Send(new Event { Kind = EventKind.Cursor, Cursor = new CursorData { X = 10, Y = 10 } });
        Check(DrawnIn(100) == 0, "not for a pointer that passes over it");
        application.Send(new Event { Kind = EventKind.FramebufferResize, Size = new SizeData { Width = 32, Height = 48 } });
        Check(DrawnIn(1000) >= untilRest && graphics.Width == 32 && DrawnIn(100) == 0, "but for another size");
        tool.Open = true;
        Check(DrawnIn(100) == 100, "with a tool's window open all the while");
        tool.Open = false;
        graphics.PacedElsewhere = true;
        Check(DrawnIn(100) == 100, "and in a headset, as the head moves");
        graphics.PacedElsewhere = false;
        application.IsHeld = false;
        Check(DrawnIn(10) == 10, "and it goes on as before");
    }

    /// <summary>The line that says what draws the game stands between the marks that open and close its group in the log.</summary>
    private static void CheckDeviceSaidInItsGroup(string log)
    {
        var (opens, says, closes) = (log.IndexOf("+++++ Graphics device +++++"), log.IndexOf("Rendering with "), log.IndexOf("----- Graphics device -----"));
        Check(opens >= 0 && opens < says && says < closes, "what draws the game is said within its group: " + log);
    }

    /// <summary>Counts what its window hears, each of which wakes a game that waits: a pointer that passes over it, too.</summary>
    private sealed class WokenGame(GameApplicationOptions options) : GameApplication(options)
    {
        public int Heard { get; set; }

        protected override void HandleEvent(in Event happened)
        {
            Heard++;
            base.HandleEvent(happened);
        }
    }

    /// <summary>How often a minimised game runs, and one held still in its window.</summary>
    private static void PaceOutOfSight()
    {
        const int FewFrames = 15;
        var project = NewFolder("minimized-project");
        File.WriteAllText(Path.Combine(project, ProjectFile.FileName), """{ "application": { "runs_minimized": true }, "loading": { "resource_milliseconds": 3, "scene_milliseconds": 5, "layer_milliseconds": 1, "layers_read_at_once": 9 } }""");
        using var application = new WokenGame(new GameApplicationOptions { Width = 64, Height = 64, UserRoot = NewFolder("minimized-user"), ProjectRoot = project, LogToFile = false, ShowConsole = false });
        var level = new LevelState([]);
        application.SetState(level);
        var layers = level.World.ModuleOrAdd<SceneLayers>();
        Check((application.Resources.FinishBudget.TotalMilliseconds, application.SceneReadyingTime.TotalMilliseconds, layers.MakingTime.TotalMilliseconds, layers.ReadAtOnce) == (3, 5, 1, 9),
              "loading takes as much of a frame as the project says");
        // Those that nothing woke it for.
        int FramesInHalfASecond()
        {
            var frames = 0;
            application.Heard = 0;
            for (var watch = System.Diagnostics.Stopwatch.StartNew(); watch.ElapsedMilliseconds < 500; frames++) application.RunFrame();
            return Math.Max(frames - application.Heard, 0);
        }
        // What else the computer does wakes it now and then, which only adds frames.
        // Windows that other programs open beside it wake it up: it is asked again until it was left alone for so long.
        int AtRest()
        {
            const int Tries = 12;
            var fewest = int.MaxValue;
            for (var time = 0; time < Tries && fewest >= FewFrames; time++) fewest = Math.Min(fewest, FramesInHalfASecond());
            return fewest;
        }
        application.IsHeld = true;
        for (var settling = 0; settling < 300; settling++) application.RunFrame();
        var held = AtRest();
        application.IsHeld = false;
        application.Window!.Value.Iconify();
        for (var frame = 0; frame < 5; frame++) application.RunFrame();
        var runsOn = FramesInHalfASecond();
        application.RunsMinimized = false;
        var rests = AtRest();
        Check(application.Window!.Value.IsIconified && held < FewFrames && rests < FewFrames && runsOn > 2 * Math.Max(held, rests) && runsOn < 60, $"in half a second {held} frames held still, {rests} minimised, and {runsOn} where it runs on");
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

    /// <summary>What an export made ahead is found beside the program where the player's computer has nothing, and what a game that
    /// makes it uses is copied.</summary>
    private static void MadeAheadIsFoundAndCopied()
    {
        var folder = NewFolder("made-ahead");
        var (usual, usualMade) = (DiskCache.Root, DiskCache.MadeRoot);
        byte[] shipped = [1], own = [2], pipeline = [3], newer = [4];
        try
        {
            (DiskCache.Root, DiskCache.MadeRoot) = (Path.Combine(folder, "author"), Path.Combine(folder, "none"));
            var things = DiskCache.Shared("Things", static path => new FileInfo(path).Length > 1);
            var alone = new DiskCache(Path.Combine(folder, "alone"));
            things.Write(shipped, [7, 7]);
            DiskCache.CopyUsedTo = Path.Combine(folder, "made");
            alone.Write(own, [6, 6]);
            things.Write(pipeline, [5]);
            Check(things.Read(shipped) is [7, 7] && !Directory.Exists(Path.Combine(folder, "made", "alone")) && Directory.GetFiles(Path.Combine(folder, "made", "Things")).Length == 1,
                  "what was read is copied, but not what is of use here alone, nor a cache with a folder of its own");
            DiskCache.CopyUsedTo = null;

            (DiskCache.Root, DiskCache.MadeRoot) = (Path.Combine(folder, "player"), Path.Combine(folder, "made"));
            var before = Directory.GetFiles(Path.Combine(folder, "made", "Things")).Select(File.GetLastWriteTimeUtc).ToArray();
            Check(things.Read(shipped) is [7, 7] && things.Read(own) is null && !Directory.Exists(Path.Combine(folder, "player"))
                  && Directory.GetFiles(Path.Combine(folder, "made", "Things")).Select(File.GetLastWriteTimeUtc).SequenceEqual(before), "a player's computer reads it beside the program, and leaves it as it is");
            things.Write(shipped, [8, 8]);
            things.Write(newer, [9, 9]);
            Check(things.Read(shipped) is [8, 8] && Directory.GetFiles(Path.Combine(folder, "made", "Things")).Length == 1, "and what it made itself goes before");
        }
        finally
        {
            (DiskCache.Root, DiskCache.MadeRoot, DiskCache.CopyUsedTo) = (usual, usualMade, null);
        }
    }

    /// <summary>A game run for an export draws each of its scenes and plays none of it.</summary>
    private static void ScenesDrawnForAnExport()
    {
        var folder = NewFolder("made-by-the-game");
        File.WriteAllText(Path.Combine(folder, "project.fluxion"), """{ "fluxion_project": 2, "application": { "name": "Made", "main_scene": "res://second.scene" } }""");
        foreach (var scene in (string[])["first", "second"])
            File.WriteAllText(Path.Combine(folder, scene + ".scene"), $$"""{ "fluxion_scene": 3, "entities": [ { "name": "{{scene}}" } ] }""");
        File.WriteAllText(Path.Combine(folder, "notes.json"), "{}");
        var options = GameApplicationOptions.FromArguments(["--make-ahead", Path.Combine(folder, "made"), "--project", folder]);
        (options.UserRoot, options.GraphicsBackend) = (TestUserFolder, Fluxion.Rhi.Backend.None);
        try
        {
            using var application = new GameApplication(options);
            foreach (var asset in (string[])["first.scene", "second.scene", "notes.json"]) application.Files.Assets.EnsureId("res://" + asset);
            var drawn = new ScenesDrawn(application);
            application.SceneReadiers.Add(drawn);
            application.SetState(new Playing());
            Check(application.State is null, "the state a game begins with is passed over");
            application.Run();
            Check(drawn.Names.SequenceEqual(["second", "first"]) && Directory.Exists(options.MakeAheadFolder), $"each scene is drawn once, the main one first: {string.Join(", ", drawn.Names)}");
        }
        finally
        {
            DiskCache.CopyUsedTo = null;
        }
    }

    private sealed class ScenesDrawn(GameApplication application) : ISceneReadier
    {
        public List<string> Names { get; } = [];
        public float Ready(SceneContents scene, TimeSpan time) => 1;
        public void MakeAhead() => Names.Add(application.State!.World.FindByName("first").IsAlive ? "first" : application.State.World.FindByName("second").IsAlive ? "second" : "none");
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
