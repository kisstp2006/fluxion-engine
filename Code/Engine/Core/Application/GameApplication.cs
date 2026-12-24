// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Commands;
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Assets;
using Fluxion.Core.Configuration;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Threading;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Platform;

namespace Fluxion.Core.Application;

/// <summary>How a game is started. What is null is as the project file says, and what is set goes over it.</summary>
public sealed class GameApplicationOptions
{
    /// <summary>The window's title; null is the project's name.</summary>
    public string? Title { get; set; }
    /// <summary>The window's size in the system's units; null is the project's (<see cref="DisplaySettings"/>).</summary>
    public uint? Width { get; set; }
    public uint? Height { get; set; }
    public bool? Resizable { get; set; }
    /// <summary><see cref="Backend.None"/> runs without a window system and without a window: for tests and
    /// servers.</summary>
    public Backend Backend { get; set; } = Backend.Auto;
    /// <summary>Every frame counts as exactly this many seconds, whatever the clock says; null reads the clock.</summary>
    public float? FixedFrameSeconds { get; set; }
    /// <summary>The project's folder, which <c>res://</c> paths are from; null is the working directory.</summary>
    public string? ProjectRoot { get; set; }
    /// <summary>Where <c>user://</c> is; null is the project's <see cref="ApplicationSettings.UserFolder"/>, or a folder named
    /// after <see cref="Title"/>, in the system's folder for programs' data. A test gives its own; so may a game kept on a stick, with its saves beside it.</summary>
    public string? UserRoot { get; set; }
    /// <summary>Where <c>program://</c> is; null is the running program's own folder.</summary>
    public string? ProgramRoot { get; set; }
    /// <summary>Ends <see cref="GameApplication.Run"/> after this many frames; null runs until the game quits.</summary>
    public int? FrameLimit { get; set; }
    /// <summary>The GPU interface to draw with: Direct3D 11 or 12, Vulkan, OpenGL 3.3 core or OpenGL ES 3.0 (the window is made with that context; the 3D renderer needs compute and does not run on them); Auto picks. None, with no window, draws
    /// nothing and still runs every layer: for benches. Where a window cannot be drawn into with it, the others are tried, and the
    /// log says so; a capture is made with it or not at all.</summary>
    public Fluxion.Rhi.Backend GraphicsBackend { get; set; } = Fluxion.Rhi.Backend.Auto;
    /// <summary>Where the last frame is saved as a PNG when the game ends. The frames are drawn into a texture rather
    /// than the window, and with no window on the CPU, so a capture is the same picture on any machine.</summary>
    public string? CapturePath { get; set; }
    /// <summary>Requests a software device for a capture without a window. Set false for a hardware measurement.</summary>
    public bool SoftwareCapture { get; set; } = true;
    /// <summary>Plugins on besides those the project file turns on, by their folders.</summary>
    public IReadOnlyList<string> Plugins { get; set; } = [];
    /// <summary>Whether the game has a console window with its log; null leaves it to the saved setting and to how
    /// the game was built. See <see cref="Diagnostics.ConsoleWindow"/>.</summary>
    public bool? ShowConsole { get; set; }
    /// <summary>Where a report of what each frame cost is written when the game ends; null keeps none. See
    /// <see cref="FrameStats"/>.</summary>
    public string? StatsPath { get; set; }
    /// <summary>Whether the log is written to a file in <c>user://logs</c>, one a run (<see cref="Diagnostics.FileLogWriter"/>);
    /// null writes it for a game in a window that runs until the player quits.</summary>
    public bool? LogToFile { get; set; }
    /// <summary>Whether frames wait for the screen this run, over the saved <c>renderer.vsync</c>; null leaves it.</summary>
    public bool? VerticalSync { get; set; }
    /// <summary>The scene the game starts in instead of the project's main one: <c>res://levels/two.json</c>, or its id,
    /// <c>uid://…</c>. Null is the project's.</summary>
    public string? MainScene { get; set; }
    /// <summary>A folder laid over the project's: a file in it is read instead of the project's of the same path, and one
    /// the project has not is there too. What an editor plays unsaved changes from; null for none.</summary>
    public string? OverlayRoot { get; set; }
    /// <summary>Whether another program plays the game and reads what it says: each log entry is then one line of JSON on
    /// the output (<see cref="Diagnostics.JsonLogWriter"/>), a line on the input is a command for the
    /// <see cref="GameApplication.Console"/>, and an error ends the game without waiting to be read in its window.</summary>
    public bool Supervised { get; set; }
    /// <summary>A second way to be supervised, for a program that joins a game it did not start, as an editor joins one begun
    /// from an IDE: it hears the log over this stream and sends its commands there, as with <see cref="Supervised"/>, and the console stays
    /// as it is. A program that reads slowly or not at all does not slow the game, and one that goes leaves it playing. The stream is
    /// read and written at once, and closed with the game.</summary>
    public Stream? Supervisor { get; set; }
    /// <summary>Where the player is to begin instead of where the game says; null as it says.</summary>
    public StartPlace? StartPlace { get; set; }

    /// <summary>Raised as an application is about to take its options: where a development tool changes what a game starts with, as
    /// <see cref="GameApplication.Opened"/> is where one joins it. <see cref="ProjectRoot"/> is already found. Not raised for a guest
    /// in another program.</summary>
    public static event Action<GameApplicationOptions>? Starting;

    internal void RaiseStarting() => Starting?.Invoke(this);
    /// <summary>What another program draws its window with, where the game is a guest in that program, as in an editor that
    /// shows its scenes. The game then has no window and no layer in the program's frame, makes its pictures on the same GPU
    /// beside it, and leaves alone what belongs to the whole program: the settings, the console window and the log's file.
    /// Whoever gives it disposes it, after the game.</summary>
    public GraphicsDevice? Host { get; set; }
    /// <summary>Takes in words what is wrong with the plugins the project turns on, which are then left out while the rest
    /// start. Null, as a game has it: nothing starts, and all of it is thrown.</summary>
    public ICollection<string>? PluginProblems { get; set; }

    /// <summary>The options a game is started with, as its command line changes <paramref name="defaults"/>:
    /// <c>--headless</c> runs with no window, <c>--frames N</c> ends after N frames, <c>--capture FILE.png</c> saves the
    /// last and counts every frame as one fixed step, <c>--size WxH</c>, <c>--width</c>, <c>--height</c> and <c>--backend d3d11|d3d12|vulkan|gl|gles</c> say what to draw, <c>--project FOLDER</c> and
    /// <c>--user FOLDER</c> say where <c>res://</c> and <c>user://</c> are, <c>--console on|off</c> whether it has a console
    /// window, <c>--log on|off</c> whether its log goes to a file, <c>--vsync on|off</c> whether frames wait for the screen, <c>--stats FILE.json</c> where a report of what
    /// each frame cost goes, and <c>--plugin NAME</c>, which may be given again, turns a plugin on besides the project's. <c>--scene PATH</c> starts in that scene, <c>--overlay FOLDER</c> lays a
    /// folder over the project's, <c>--at X,Y[,Z[,TURN]]</c> says where the player is to begin, and <c>--supervised</c> speaks JSON with the program that started it.
    /// Anything else is the game's own.</summary>
    public static GameApplicationOptions FromArguments(ReadOnlySpan<string> arguments, GameApplicationOptions? defaults = null)
    {
        var options = defaults ?? new GameApplicationOptions();
        for (var at = 0; at < arguments.Length; at++)
        {
            var next = at + 1 < arguments.Length ? arguments[at + 1] : null;
            switch (arguments[at])
            {
                case "--headless":
                    options.Backend = Backend.None;
                    break;
                case "--frames" when int.TryParse(next, out var frames) && frames >= 0:
                    options.FrameLimit = frames;
                    at++;
                    break;
                case "--project" when next is not null:
                    options.ProjectRoot = Path.GetFullPath(next);
                    at++;
                    break;
                case "--user" when next is not null:
                    options.UserRoot = Path.GetFullPath(next);
                    at++;
                    break;
                case "--capture" when next is not null:
                    options.CapturePath = Path.GetFullPath(next);
                    at++;
                    break;
                case "--width" when uint.TryParse(next, out var wide) && wide > 0:
                    options.Width = wide;
                    at++;
                    break;
                case "--height" when uint.TryParse(next, out var high) && high > 0:
                    options.Height = high;
                    at++;
                    break;
                case "--size" when next?.Split('x') is [var across, var down] && uint.TryParse(across, out var width) && uint.TryParse(down, out var height):
                    (options.Width, options.Height) = (width, height);
                    at++;
                    break;
                case "--console" when next is "on" or "off":
                    options.ShowConsole = next == "on";
                    at++;
                    break;
                case "--log" when next is "on" or "off":
                    options.LogToFile = next == "on";
                    at++;
                    break;
                case "--vsync" when next is "on" or "off":
                    options.VerticalSync = next == "on";
                    at++;
                    break;
                case "--stats" when next is not null:
                    options.StatsPath = Path.GetFullPath(next);
                    at++;
                    break;
                case "--scene" when next is not null:
                    options.MainScene = next;
                    at++;
                    break;
                case "--overlay" when next is not null:
                    options.OverlayRoot = Path.GetFullPath(next);
                    at++;
                    break;
                case "--at" when Application.StartPlace.TryParse(next, out var place):
                    options.StartPlace = place;
                    at++;
                    break;
                case "--supervised":
                    options.Supervised = true;
                    break;
                case "--plugin" when next is not null:
                    options.Plugins = [.. options.Plugins, next];
                    at++;
                    break;
                case "--backend" when next is not null && Enum.TryParse<Fluxion.Rhi.Backend>(next, ignoreCase: true, out var backend):
                    options.GraphicsBackend = backend;
                    at++;
                    break;
            }
        }
        // A capture is the same picture every run: each frame one fixed step, and two seconds of them unless told.
        if (options.CapturePath is not null)
        {
            options.FixedFrameSeconds ??= Time.FrameTime.DefaultFixedDelta;
            options.FrameLimit ??= CaptureFrames;
        }
        return options;
    }

    /// <summary>How many frames a capture runs when <c>--frames</c> does not say: two seconds.</summary>
    public const int CaptureFrames = 120;

    /// <summary>Where the project is when no option says: the working folder when it holds the project file, else the
    /// folder a build of the game wrote into it (<c>FluxionProjectRoot</c>), else the program's own folder when it holds
    /// one, as an exported game's does, else the working folder.</summary>
    internal static string FindProjectRoot()
    {
        var working = Environment.CurrentDirectory;
        if (File.Exists(Path.Combine(working, ProjectFile.FileName))) return working;
        foreach (var metadata in System.Reflection.Assembly.GetEntryAssembly()?.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false) ?? [])
            if (metadata is System.Reflection.AssemblyMetadataAttribute { Key: ProjectRootKey, Value: { Length: > 0 } built }
                && File.Exists(Path.Combine(built, ProjectFile.FileName)))
                return Path.GetFullPath(built);
        return File.Exists(Path.Combine(AppContext.BaseDirectory, ProjectFile.FileName)) ? AppContext.BaseDirectory : working;
    }

    /// <summary>The key a game's build writes its project's folder under, as assembly metadata.</summary>
    public const string ProjectRootKey = "FluxionProjectRoot";
}

/// <summary>A game in a window: the platform and its window, the input fed from its events, and the
/// <see cref="GameState"/> whose world runs each frame. <see cref="Run"/> runs frames until the window is closed or
/// <see cref="RequestQuit"/> is called; <see cref="RunFrame"/> runs one, for a host with its own loop.</summary>
/// <summary>Hears a platform event as it comes; true keeps it from the game's input, as a tool window typed into does.</summary>
public delegate bool PlatformEventHandler(in Event happened);

public class GameApplication : IDisposable
{
    private bool _disposed;

    public GameApplication(GameApplicationOptions? options = null)
    {
        options ??= new GameApplicationOptions();
        IsGuest = options.Host is not null;
        options.ProjectRoot ??= GameApplicationOptions.FindProjectRoot();
        if (!IsGuest) options.RaiseStarting();
        FixedFrameSeconds = options.FixedFrameSeconds;
        Console.Add(new ConsoleCommand("quit", "Ends the game after this frame", (_, _) => RequestQuit()));
        Console.Add(new ConsoleCommand("game.pause", "Holds the game still, its own pause menu too, until it is told off: game.pause on|off", (_, words) => IsHeld = words is not ["off"]));
        Console.Add(new ConsoleCommand("game.frame", "Runs one frame of a game held still, a fixed step long", (_, _) => _runsOne = IsHeld));
        _frameLimit = options.FrameLimit;
        var root = options.ProjectRoot;
        using var project = ReadProject(root, out var unreadable);
        var settings = project.Settings<ApplicationSettings>();
        var display = project.Settings<DisplaySettings>();
        var title = options.Title ?? (settings.Name.Length > 0 ? settings.Name : UntitledGame);
        QuitOnClose = settings.QuitOnClose;
        MainScene = options.MainScene ?? project.MainScene;
        StartPlace = options.StartPlace;
        InputActions = project.Settings<InputSettings>().Actions;
        project.Settings<TouchSettings>().ApplyTo(Input);
        if (!IsGuest)
        {
            FramePacer.MaxFramesPerSecond.SetDefault(settings.MaxFps);
            GraphicsDevice.VerticalSync.SetDefault(display.VsyncMode != VsyncMode.Disabled);
        }
        Files = new GameFiles(root, options.UserRoot ?? GameFiles.DefaultUserRoot(settings.UserFolder.Length > 0 ? settings.UserFolder : title), options.ProgramRoot, overlayRoot: options.OverlayRoot);
        Resources = new ResourceManager(Files);
        _capturePath = options.CapturePath;
        if (options.StatsPath is not null) _stats = new FrameStats(options.StatsPath, _frameLimit ?? StatsFramesExpected);
        _supervised = options.Supervised || options.Supervisor is not null;
        // The plugins start last, so their services find the window and the GPU.
        try
        {
            WorkInTurns.MayPause();
            if (options.Supervised) Supervise();
            if (options.Supervisor is { } supervisor) Log.AddWriter(_supervisor = new SupervisorLink(supervisor, _commands.Enqueue, SupervisorGone));
            SettingsProblems = IsGuest ? [] : [.. CVars.LoadFrom(Files), .. Input.Actions.Player.LoadFrom(Files)];
            // Before the settings are noted as loaded, so this run's choice is not saved as the player's.
            if (options.VerticalSync is { } waits) GraphicsDevice.VerticalSync.Value = waits;
            _settingsAsLoaded = CVars.Save();
            _bindingsAsLoaded = Input.Actions.Player.Write();
            if (!IsGuest) ConsoleWindow.Start(options.ShowConsole);
            if (options.LogToFile ?? (options.Backend != Backend.None && !IsGuest && _frameLimit is null && _capturePath is null)) StartLogFile();
            Log.AddWriter(_forwarder = new ConsoleLogForwarder(Console));
            Log.AddWriter(Errors);
            Log.Info($"Fluxion {EngineVersion} on {RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}");
            if (SettingsProblems.Count > 0)
                using (Log.Group("Settings"))
                    foreach (var problem in SettingsProblems) Log.Warning(problem);
            Context = Context.Create(IsGuest ? Backend.None : options.Backend);
            var rendering = project.Settings<RenderingSettings>();
            var backend = options.GraphicsBackend == Fluxion.Rhi.Backend.Auto ? rendering.Backend : options.GraphicsBackend;
            var (width, height) = (options.Width ?? display.WindowSize.Width, options.Height ?? display.WindowSize.Height);
            if (Context.Backend != Backend.None)
            {
                var asked = new WindowOptions
                {
                    Title = title, Width = width, Height = height, Resizable = options.Resizable ?? display.Resizable,
                    Decorated = !display.Borderless, Maximized = display.Mode == WindowMode.Maximized, Visible = false,
                };
                using (Log.Group("Graphics device")) (Window, Graphics) = OpenWindow(asked, backend, options.CapturePath is not null);
                ShowWindow(Window.Value, Graphics, settings, display);
            }
            else if (options.Host is { } host) Graphics = GraphicsDevice.Beside(host, width, height);
            // With no window, the null interface runs every layer and draws nothing.
            else if (backend == Fluxion.Rhi.Backend.None) Graphics = GraphicsDevice.Offscreen(width, height, backend: Fluxion.Rhi.Backend.None);
            else if (options.CapturePath is not null)
                Graphics = GraphicsDevice.Offscreen(width, height, software: options.SoftwareCapture,
                    backend: backend == Fluxion.Rhi.Backend.Auto ? Fluxion.Rhi.Backend.D3D11 : backend);
            if (Graphics is not null)
            {
                Graphics.Stretch = display.Stretch;
                Graphics.ClearColor = rendering.ClearColor;
                Graphics.WaitingMode = display.VsyncMode switch
                {
                    VsyncMode.Adaptive => Fluxion.Rhi.PresentMode.Adaptive, VsyncMode.Mailbox => Fluxion.Rhi.PresentMode.Mailbox, _ => Fluxion.Rhi.PresentMode.Enabled,
                };
                Log.Info($"Rendering with {Graphics.Device.Backend} on {Graphics.Device.Info.Renderer}.");
                _diagnostics = new DiagnosticsLayer(Graphics, Errors, () => Console.Shown);
                Graphics.AddLayer(_diagnostics);
            }
            unreadable?.Throw();
            WorkInTurns.MayPause();
            using (Log.Group("Plugins"))
            {
                Plugins.Start(project, this, EngineVersion, options.Plugins, options.PluginProblems);
                foreach (var plugin in Plugins.Enabled) Log.Dev($"{plugin.Name} {plugin.Version}");
            }
        }
        catch (Exception failure)
        {
            Stopped(failure);
            Plugins.Dispose();
            Resources.Dispose();
            _diagnostics?.Dispose();
            Graphics?.Dispose();
            Window?.Destroy();
            Context?.Dispose();
            Files.Dispose();
            _pacer.Dispose();
            StopLogging();
            throw;
        }
        Opened?.Invoke(this);
    }

    /// <summary>A world of the game's to be looked at and not played, as an editor shows a scene: the plugins that are on
    /// have put their modules and systems in it as in a state's, and it has a clock and an input of its own.
    /// <see cref="GameWorld.Look"/> is its frame. Whoever makes it disposes it, before the application.
    /// <code>
    /// using var world = application.MakeStillWorld();
    /// Scene.Load(world, text, new SceneLoadOptions { Files = application.Files, Resources = application.Resources, WithoutCode = true, Problems = problems });
    /// world.Look();
    /// </code></summary>
    public GameWorld MakeStillWorld()
    {
        var world = new GameWorld(new FrameTime(0));
        Plugins.AddSystemsTo(world);
        return world;
    }

    /// <summary>What a game is called when neither its program nor its project says.</summary>
    private const string UntitledGame = "fluxion";

    /// <summary>The project of a folder. One that cannot be read counts as none until there is a window to say so in.</summary>
    private static ProjectFile ReadProject(string root, out System.Runtime.ExceptionServices.ExceptionDispatchInfo? unreadable)
    {
        unreadable = null;
        try
        {
            return ProjectFile.ReadFolder(root);
        }
        catch (Exception failure) when (failure is FormatException or IOException or UnauthorizedAccessException)
        {
            unreadable = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure);
            return ProjectFile.Empty;
        }
    }

    /// <summary>A window made ready while it is hidden, and shown.</summary>
    private void ShowWindow(Window window, GraphicsDevice graphics, ApplicationSettings settings, DisplaySettings display)
    {
        Try("The window is not placed as the project asks", () => GameWindow.Place(Context, window, display));
        if (settings.Icon.Length > 0) Try("The window has no icon", () => window.SetIcon(GameWindow.IconOf(ReadPicture(settings.Icon))));
        if (display.MouseCursor.Length > 0) Try("The mouse has no cursor of the game's", () => ShowCursor(ReadPicture(display.MouseCursor), display.MouseCursorHotspot));
        if (display.KeepScreenOn) Try("The screen may go dark while the game runs", () => Context.KeepAwake = true);
        Fluxion.Image.DecodedImage? splash = null;
        if (settings.SplashImage.Length > 0) Try("The window opens with no picture", () => splash = ReadPicture(settings.SplashImage));
        graphics.DrawSplash(settings.SplashColor, splash);
        window.Show();
        Try("The window does not open as the project asks", () => GameWindow.Enter(Context, window, display));
        var (width, height) = window.FramebufferSize;
        if ((width, height) == (graphics.WholeWidth, graphics.WholeHeight) || window.IsIconified) return;
        graphics.Resize(width, height);
        graphics.DrawSplash(settings.SplashColor, splash);
    }

    /// <summary>Does what a game can run without; the log says what went wrong.</summary>
    private static void Try(string otherwise, Action ask)
    {
        try
        {
            ask();
        }
        catch (Exception failure) when (failure is PlatformException or IOException or UnauthorizedAccessException or Fluxion.Image.ImageException or ArgumentException)
        {
            Log.Warning($"{otherwise}: {failure.Message}");
        }
    }

    private Fluxion.Image.DecodedImage ReadPicture(string path) => Fluxion.Image.Image.Decode(Files.ReadBytes(path));

    /// <summary>Gives the window a picture, of any size and shape; none is the program's own again.</summary>
    public void SetIcon(AssetId picture)
    {
        if (Window is not { } window) return;
        if (picture.IsNone) window.SetIcon();
        else window.SetIcon(GameWindow.IconOf(ReadPicture(picture.ToString())));
    }

    /// <summary>Gives the mouse pointer a picture, 256 pixels a side at most, that points with its pixel
    /// <paramref name="hotspot"/>; none is the system's arrow again.</summary>
    public void SetMouseCursor(AssetId picture, Vector2 hotspot = default) => ShowCursor(picture.IsNone ? null : ReadPicture(picture.ToString()), hotspot);

    private PixelImage? _cursor;

    private void ShowCursor(Fluxion.Image.DecodedImage? picture, Vector2 hotspot)
    {
        _cursor = picture is null ? null : new PixelImage(picture.Pixels, (uint)picture.Width, (uint)picture.Height, (uint)hotspot.X, (uint)hotspot.Y);
        Window?.SetCursorImage(_cursor);
    }

    /// <summary>The shape an interface gives the pointer over what is under it. Its arrow is the game's own cursor, where it
    /// has one.</summary>
    public void SetMouseCursor(CursorShape shape)
    {
        if (Window is not { } window) return;
        if (_cursor is not null) window.SetCursorImage(shape == CursorShape.Arrow ? _cursor : null);
        window.CursorShape = shape;
    }

    /// <summary>What a window is drawn into with where the one asked for cannot be had, in turn.</summary>
    private static readonly Fluxion.Rhi.Backend[] OtherBackends =
        [Fluxion.Rhi.Backend.D3D12, Fluxion.Rhi.Backend.Vulkan, Fluxion.Rhi.Backend.D3D11, Fluxion.Rhi.Backend.Gl];

    /// <summary>The window, still hidden, and what draws into it: with the backend asked for, or the first of the others that
    /// opens. Each has a window of its own, as an OpenGL one is made with its context.</summary>
    private (Window, GraphicsDevice) OpenWindow(WindowOptions options, Fluxion.Rhi.Backend asked, bool capture)
    {
        var onlyAsked = capture || asked == Fluxion.Rhi.Backend.None;
        Exception? first = null;
        foreach (var backend in onlyAsked ? [asked] : OtherBackends.Prepend(asked).Distinct())
        {
            Window? window = null;
            try
            {
                var drawsThroughGl = GlContext.IsGlBackend(backend);
                options.Gl = drawsThroughGl ? GlContext.ConfigFor(backend) : null;
                window = Context.CreateWindow(options);
                var made = window.Value;
                var (width, height) = made.FramebufferSize;
                return (made, drawsThroughGl
                    ? GraphicsDevice.ForGlWindow(made, width, height, backend, capture)
                    : GraphicsDevice.ForWindow((nint)made.NativeHandle, width, height, backend, capture));
            }
            catch (Exception failure)
            {
                window?.Destroy();
                if (onlyAsked) throw;
                first ??= failure;
                Log.SeriousWarning($"The window cannot be drawn into with {backend}: {failure.Message}");
            }
        }
        throw new InvalidOperationException("Nothing this computer has can draw into the game's window: the log says why of each.", first);
    }

    private void StartLogFile()
    {
        try
        {
            Log.AddWriter(_logFile = new FileLogWriter(Path.Combine(Files.UserRoot, LogFolder)));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"The log is not written to a file: {failure.Message}");
        }
    }

    private void StopLogging()
    {
        StopSupervisor();
        Log.RemoveWriter(Errors);
        if (_forwarder is not null) Log.RemoveWriter(_forwarder);
        if (_logFile is null) return;
        Log.RemoveWriter(_logFile);
        _logFile.Dispose();
    }

    private void StopSupervisor()
    {
        if (_supervisor is null) return;
        Log.RemoveWriter(_supervisor);
        _supervisor.Dispose();
    }

    /// <summary>Where in the player's folder the runs' logs are.</summary>
    private const string LogFolder = "logs";
    private FileLogWriter? _logFile;

    /// <summary>The file this run's log goes to; null where it goes to none.</summary>
    public string? LogPath => _logFile?.FilePath;

    /// <summary>Every application as it is opened: where a development tool joins the game it runs, as
    /// <c>fluxion run</c> does for hot reload.</summary>
    public static event Action<GameApplication>? Opened;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(Fluxion.Core.Scripting.CodeReload.Why)]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(Fluxion.Core.Scripting.CodeReload.Why)]
    internal static void SwapOpened(Fluxion.Core.Scripting.CodeReload reload) => Opened = reload.Remake(Opened);

    /// <summary>At the start of each frame, before anything of it runs: where code is swapped between frames.</summary>
    public event Action? FrameStarting;

    /// <summary>After the frame is drawn, every frame, minimised too: where what draws beside the window ends its frame.</summary>
    public event Action? FrameDrawn;

    private readonly DiagnosticsLayer? _diagnostics;
    private readonly ConsoleLogForwarder? _forwarder;

    /// <summary>The errors the log says, shown in the window while the developer console is closed.</summary>
    public ErrorDisplay Errors { get; } = new();

    /// <summary>The error that stopped the game: said in the log, and, when no console will still show it once the
    /// game is gone, shown in the window on black until the player closes it. A run that ends by itself (a set number
    /// of frames, a capture) only says it.</summary>
    private void Stopped(Exception failure)
    {
        Log.Error($"The game stopped: {failure}");
        // The program may be gone in a moment, before a thread has told it.
        StopSupervisor();
        if (_supervised || Window is not { } window || Graphics is not { } graphics || _diagnostics is null || _frameLimit is not null || _capturePath is not null
            || ConsoleWindow.OutlivesGame)
            return;
        const int WaitMilliseconds = 100;
        _diagnostics.Fatal = failure;
        try
        {
            for (var open = true; open;)
            {
                Context.PumpWait(WaitMilliseconds);
                while (Context.Poll(out var happened))
                {
                    if (happened.Window != window.Id && happened.Window != 0) continue;
                    if (happened.Kind == EventKind.FramebufferResize) graphics.Resize(happened.Size.Width, happened.Size.Height);
                    else if (happened.Kind == EventKind.Close || happened.Kind == EventKind.Key && happened.Key.Key == Key.Escape) open = false;
                }
                if (window.IsIconified != true) graphics.DrawOnly(_diagnostics);
            }
        }
        catch (Exception drawing)
        {
            Log.Error($"The error could not be shown in the window: {drawing.Message}");
        }
    }

    /// <summary>The settings file as it was read, or as no file would have it: written back at the end only when a
    /// setting changed, so a run that changed none leaves the player's folder alone.</summary>
    private readonly string _settingsAsLoaded;
    /// <summary>The player's inputs in the same way.</summary>
    private readonly string _bindingsAsLoaded;

    /// <summary>The game's files: <c>res://</c>, <c>user://</c>, <c>program://</c> and <c>uid://</c>.</summary>
    public GameFiles Files { get; }
    /// <summary>The loaded resources, made each frame as their background loads come in.</summary>
    public ResourceManager Resources { get; }
    /// <summary>What takes in a scene opened in the background before it opens (<see cref="GameState.LoadSceneAsync"/>): the
    /// renderers add themselves.</summary>
    public List<Scenes.ISceneReadier> SceneReadiers { get; } = [];

    private readonly List<ScenePreload> _preloads = [];

    /// <summary>Gets the files of a scene ready while the one there is plays on, whatever state plays, so that it opens
    /// without a wait:
    /// <code>
    /// _next = Application.Preload("res://levels/two.scene");   // as the player nears the door
    /// if (_next.Finished) LoadScene("res://levels/two.scene"); // as it opens
    /// _next.LetGo();                                           // open, it holds its files itself
    /// </code>
    /// The files stay loaded until <see cref="ScenePreload.LetGo"/>.</summary>
    public ScenePreload Preload(string path)
    {
        var preload = new ScenePreload(this, path);
        if (!preload.Finished) _preloads.Add(preload);
        return preload;
    }

    private void UpdatePreloads()
    {
        if (_preloads.Count == 0) return;
        var each = Scenes.SceneLoading.ReadyingTime / _preloads.Count;
        foreach (var preload in _preloads) preload.Update(SceneReadiers, each);
        _preloads.RemoveAll(static preload => preload.Finished);
    }
    /// <summary>The plugins the project turns on, their services and the settings sections.</summary>
    public PluginManager Plugins { get; } = new();

    /// <summary>A section of the project's settings, of the engine, the game or a plugin that is on:
    /// <c>Settings&lt;ApplicationSettings&gt;().Version</c> is the game's version.</summary>
    public T Settings<T>() where T : class => Plugins.Settings<T>();

    /// <summary>The project's own actions, under those a state adds.</summary>
    internal IReadOnlyList<InputActionDefinition> InputActions { get; }

    /// <summary>The engine's version, which a plugin's <c>MinimumEngine</c> is held against.</summary>
    public const string EngineVersion = "1.0.0-alpha";
    /// <summary>The values in the player's files of settings and inputs that could not be taken, each said in words.</summary>
    public IReadOnlyList<string> SettingsProblems { get; }

    /// <summary>The connection to the window system.</summary>
    public Context Context { get; }
    /// <summary>Whether another program runs it, whose graphics it shares: see <see cref="GameApplicationOptions.Host"/>.</summary>
    public bool IsGuest { get; }
    /// <summary>Null without a window system.</summary>
    public Window? Window { get; }
    public InputManager Input { get; } = new();
    /// <summary>The commands the game is driven by while it runs, and every setting.</summary>
    public CommandConsole Console { get; } = new();
    public float? FixedFrameSeconds { get; }
    public GameState? State { get; private set; }
    public bool QuitRequested { get; private set; }

    /// <summary>Whether the window's close button ends the game: as the project says, until it is set.</summary>
    public bool QuitOnClose { get; set; }

    /// <summary>The player closed the window: where a game that does not <see cref="QuitOnClose"/> asks whether to save
    /// before it calls <see cref="RequestQuit"/>.</summary>
    public event Action? CloseRequested;

    /// <summary>Ends <see cref="Run"/> after this frame.</summary>
    public void RequestQuit() => QuitRequested = true;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(Fluxion.Core.Scripting.CodeReload.Why)]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(Fluxion.Core.Scripting.CodeReload.Why)]
    internal void SwapCode(Fluxion.Core.Scripting.CodeReload reload)
    {
        Plugins.SwapCode(reload);
        FrameStarting = reload.Remake(FrameStarting);
        FrameDrawn = reload.Remake(FrameDrawn);
        CloseRequested = reload.Remake(CloseRequested);
        Console.SwapCode(reload);
        Resources.SwapCode(reload);
        if (State is not { } state) return;
        var world = state.WorldIfActive;
        if (reload.IsPrevious(state.GetType()))
        {
            if (reload.Remake(state) is GameState made) State = made;
            else reload.Lose($"{state.GetType().Name}, the game state, is not in the newer code: it runs on as it was");
        }
        if (world is not null) world.State = State;
        world?.SwapCode(reload);
        if (world is not null) Plugins.AddMissingSystemsTo(world);
    }

    /// <summary>Moves to <paramref name="state"/>: the one before lets go of its world first. Null leaves the
    /// application with nothing running. Asked for by the running state's world - a script of its, a system - it waits
    /// for the end of the frame, which still draws that world; the last one asked for is moved to.</summary>
    public void SetState(GameState? state)
    {
        if (State is { Updating: true })
        {
            (_next, _moves) = (state, true);
            return;
        }
        (_next, _moves) = (null, false);
        var previous = State;
        State = null;
        previous?.Deactivate();
        if (state == null) return;
        state.Activate(this);
        State = state;
    }

    /// <summary>The state to move to at the end of the frame, and whether to.</summary>
    private GameState? _next;
    private bool _moves;

    /// <summary>Runs frames until the game ends, from the project's main scene when no state was set. An error that stops it is said in the log and shown in the window
    /// before it is thrown on.</summary>
    public void Run()
    {
        try
        {
            if (State is null && MainScene is not null) SetState(new MainSceneState());
            for (var frame = 0; (_frameLimit is not { } limit || frame < limit) && RunFrame(); frame++) { }
        }
        catch (Exception failure)
        {
            Stopped(failure);
            throw;
        }
        if (_capturePath is not null) Graphics?.SaveCapture(_capturePath);
    }

    /// <summary>The log told as JSON, and the lines of the input taken as commands of the next frame.</summary>
    private void Supervise()
    {
        ConsoleWindow.Rebind();
        Log.TellAsJson();
        new Thread(() =>
        {
            using var input = new StreamReader(System.Console.OpenStandardInput());
            while (input.ReadLine() is { } line) _commands.Enqueue(line);
        }) { IsBackground = true, Name = "commands from the input" }.Start();
    }

    /// <summary>The game plays on, and not held still by a program that can no longer let it go.</summary>
    private void SupervisorGone()
    {
        _commands.Enqueue("game.pause off");
        Log.Info("The program that joined the game is gone: the game plays on alone.");
    }

    private readonly bool _supervised;
    private readonly SupervisorLink? _supervisor;
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _commands = new();
    private readonly int? _frameLimit;
    private readonly string? _capturePath;
    private readonly FrameStats? _stats;
    /// <summary>The frames a report is first made room for when the run is not of a set number: a minute.</summary>
    private const int StatsFramesExpected = 60 * 60;
    private const double MillisecondsPerSecond = 1000;

    /// <summary>The GPU the frames are drawn with, in the layers added to it; null with no window and no capture.</summary>
    public GraphicsDevice? Graphics { get; private set; }

    private readonly List<PlatformEventHandler> _listeners = [];

    /// <summary>Hears every platform event before the input does: what a tool's interface listens to.</summary>
    public void AddEventListener(PlatformEventHandler listener) => _listeners.Add(listener);

    public bool RemoveEventListener(PlatformEventHandler listener) => _listeners.Remove(listener);

    /// <summary>How long the last frame took, from its start to the start of the next, in seconds.</summary>
    public double LastFrameSeconds { get; private set; }

    /// <summary>How many frames have run.</summary>
    public long FrameCount { get; private set; }

    private long _frameStarted;
    private readonly FramePacer _pacer = new();
    private long _frameDue;
    private const int MinimizedWaitMilliseconds = 100;

    /// <summary>The state does not run, whatever it is, and the last picture stays: how the program that plays the game pauses
    /// it. A game that pauses itself uses <see cref="GameWorld.Paused"/>.</summary>
    public bool IsHeld
    {
        get;
        set
        {
            // The time it was held is not a frame.
            if (field && !value) State?.WorldIfActive?.Time.Restart();
            field = value;
        }
    }

    private bool _runsOne;

    /// <summary>The scene the game starts in, as the project file names it; null when it names none.</summary>
    public string? MainScene { get; }

    /// <summary>Where a developer wants the player to begin; null as the game says. See <see cref="Fluxion.Core.Application.StartPlace"/>.</summary>
    public StartPlace? StartPlace { get; }

    /// <summary>One frame: the window's events into the input, then the state's world. False once the application
    /// should end.</summary>
    public bool RunFrame()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (_frameStarted != 0) LastFrameSeconds = System.Diagnostics.Stopwatch.GetElapsedTime(_frameStarted, now).TotalSeconds;
        _frameStarted = now;
        FrameCount++;
        FrameStarting?.Invoke();
        while (_commands.TryDequeue(out var command)) Console.Execute(command);
        Input.BeginFrame();
        // A minimised game wakes for the window's events, or a few times a second to carry on; one paced elsewhere
        // keeps that pace.
        if (Window?.IsIconified == true && Graphics?.PacedElsewhere != true) Context.PumpWait(MinimizedWaitMilliseconds);
        else Context.Pump();
        FitPointer();
        while (Context.Poll(out var happened))
        {
            PlaceOnFlatLayers(ref happened);
            HandleEvent(happened);
        }
        while (_sent.TryDequeue(out var sent)) HandleEvent(sent);
        Input.Gamepads.Read(Context.Gamepads);
        if (QuitRequested) return false;
        Resources.Update();
        UpdatePreloads();
        var systemsStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        Plugins.Update();
        if (!IsHeld) State?.Update();
        else if (_runsOne)
        {
            _runsOne = false;
            State?.WorldIfActive?.Time.StepOnce();
            State?.Update();
        }
        var drawStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        // A minimised window is not drawn into, though a headset still shows the flat layers.
        var windowShown = Window?.IsIconified != true;
        if (Graphics is not null && (windowShown || Graphics.Flat is not null)) Graphics.DrawFrame(windowShown);
        FrameDrawn?.Invoke();
        // Once nothing draws the world that is left.
        if (_moves) SetState(_next);
        if (_stats is not null)
        {
            var worked = System.Diagnostics.Stopwatch.GetTimestamp();
            _stats.Add(new FrameStats.Frame((float)(LastFrameSeconds * MillisecondsPerSecond), Milliseconds(now, worked),
                Milliseconds(systemsStarted, drawStarted), Milliseconds(drawStarted, worked)));
        }
        // A run of a set number of frames, or a capture, goes as fast as it can, and one paced elsewhere at that pace.
        // Each frame is due a frame after the last was due, not after it ended, so the timer's lateness does not add
        // up; one that fell behind starts the count again.
        if (FramePacer.FrameTicks is > 0 and var least && _frameLimit is null && _capturePath is null && Graphics?.PacedElsewhere != true)
        {
            _frameDue = Math.Max(_frameDue + least, now);
            _pacer.WaitUntil(_frameDue);
        }
        return !QuitRequested;
    }

    private static float Milliseconds(long from, long to) =>
        (float)System.Diagnostics.Stopwatch.GetElapsedTime(from, to).TotalMilliseconds;

    private readonly Queue<Event> _sent = new();

    /// <summary>Hears an event as though the platform had told it, after the platform's own of this frame, or of the next
    /// where this one's were heard: how a headset's controllers move the pointer. Its window is 0, and its position is on
    /// the whole of what is shown (<see cref="GraphicsDevice.WholeWidth"/>).</summary>
    public void Send(in Event happened) => _sent.Enqueue(happened);

    /// <summary>Tells the input where in the window the game is, which its pointer is placed in.</summary>
    private void FitPointer()
    {
        if (Graphics is not { } graphics) return;
        Input.AreaOrigin = new Vector2(graphics.Area.Shown.X, graphics.Area.Shown.Y);
        Input.AreaRatio = graphics.Area.Ratio;
    }

    /// <summary>Moves a pointer event from where the window shows the flat layers to where the game draws them, which differ
    /// only while a headset shows them on a screen of their own.</summary>
    private void PlaceOnFlatLayers(ref Event happened)
    {
        if (Graphics is not { Flat: not null } graphics) return;
        void Place(ref double x, ref double y)
        {
            var placed = graphics.FromWindow(new Vector2((float)x, (float)y));
            (x, y) = (placed.X, placed.Y);
        }
        switch (happened.Kind)
        {
            case EventKind.Cursor:
                ref var cursor = ref happened.Cursor;
                var (fromX, fromY) = (cursor.X - cursor.Dx, cursor.Y - cursor.Dy);
                Place(ref cursor.X, ref cursor.Y);
                Place(ref fromX, ref fromY);
                (cursor.Dx, cursor.Dy) = (cursor.X - fromX, cursor.Y - fromY);
                break;
            case EventKind.MouseButton:
                Place(ref happened.Button.X, ref happened.Button.Y);
                break;
            case EventKind.Touch:
                Place(ref happened.Touch.X, ref happened.Touch.Y);
                break;
            case EventKind.Drop:
                Place(ref happened.Paths.X, ref happened.Paths.Y);
                break;
        }
    }

    /// <summary>One platform event: a close ends the application where it is to (<see cref="QuitOnClose"/>), and the rest of this window's, and the process's
    /// own, go to the input.</summary>
    protected virtual void HandleEvent(in Event happened)
    {
        const uint ProcessWide = 0;
        if (happened.Window != ProcessWide && happened.Window != Window?.Id) return;
        if (happened.Kind == EventKind.FramebufferResize)
        {
            Graphics?.Resize(happened.Size.Width, happened.Size.Height);
            FitPointer();
        }
        var taken = false;
        foreach (var listener in _listeners) taken |= listener(happened);
        if (taken)
        {
            // The game does not hear the movement, but its pointer is still where the player sees it.
            if (happened.Kind == EventKind.Cursor) Input.Mouse.Follow(happened.Cursor);
            return;
        }
        if (happened.Kind == EventKind.Close)
        {
            CloseRequested?.Invoke();
            if (QuitOnClose) RequestQuit();
            return;
        }
        Input.Apply(happened);
    }

    public void Dispose()
    {
        if (_disposed) return;
        try
        {
            _stats?.Finish(Graphics?.Device.Backend.ToString().ToLowerInvariant() ?? "none");
            SetState(null);
        }
        finally
        {
            _disposed = true;
            // What draws goes before what it draws with: the plugins' services and the resources, then the GPU, then the window.
            try
            {
                Plugins.Dispose();
                Resources.Dispose();
                _diagnostics?.Dispose();
                Graphics?.Dispose();
            }
            finally
            {
                StopLogging();
                _pacer.Dispose();
                Window?.Destroy();
                Context.Dispose();
                try
                {
                    if (!IsGuest && CVars.Save() != _settingsAsLoaded) CVars.SaveTo(Files);
                    if (!IsGuest && Input.Actions.Player.Write() != _bindingsAsLoaded) Input.Actions.Player.SaveTo(Files);
                }
                finally
                {
                    Files.Dispose();
                }
            }
            GC.SuppressFinalize(this);
        }
    }
}
