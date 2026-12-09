// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Commands;
using Fluxion.Core.Configuration;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Platform;

namespace Fluxion.Core.Application;

public sealed class GameApplicationOptions
{
    public string Title { get; set; } = "fluxion";
    /// <summary>In the system's units.</summary>
    public uint Width { get; set; } = 1280;
    public uint Height { get; set; } = 720;
    public bool Resizable { get; set; } = true;
    /// <summary><see cref="Backend.None"/> runs without a window system and without a window: for tests and
    /// servers.</summary>
    public Backend Backend { get; set; } = Backend.Auto;
    /// <summary>Every frame counts as exactly this many seconds, whatever the clock says; null reads the clock.</summary>
    public float? FixedFrameSeconds { get; set; }
    /// <summary>The project's folder, which <c>res://</c> paths are from; null is the working directory.</summary>
    public string? ProjectRoot { get; set; }
    /// <summary>Where <c>user://</c> is; null is a folder named after <see cref="Title"/> in the system's folder for
    /// programs' data. A test gives its own; so may a game kept on a stick, with its saves beside it.</summary>
    public string? UserRoot { get; set; }
    /// <summary>Where <c>program://</c> is; null is the running program's own folder.</summary>
    public string? ProgramRoot { get; set; }
    /// <summary>Ends <see cref="GameApplication.Run"/> after this many frames; null runs until the game quits.</summary>
    public int? FrameLimit { get; set; }
    /// <summary>The GPU interface to draw with: Direct3D 11 or 12, Vulkan, OpenGL; Auto picks.</summary>
    public Fluxion.Rhi.Backend GraphicsBackend { get; set; } = Fluxion.Rhi.Backend.Auto;
    /// <summary>Where the last frame is saved as a PNG when the game ends. The frames are drawn into a texture rather
    /// than the window, and with no window on the CPU, so a capture is the same picture on any machine.</summary>
    public string? CapturePath { get; set; }
    /// <summary>Plugins on besides those the project file turns on, by their folders.</summary>
    public IReadOnlyList<string> Plugins { get; set; } = [];

    /// <summary>The options a game is started with, as its command line changes <paramref name="defaults"/>:
    /// <c>--headless</c> runs with no window, <c>--frames N</c> ends after N frames, <c>--capture FILE.png</c> saves the
    /// last, <c>--size WxH</c> and <c>--backend d3d11|d3d12|vulkan|gl</c> say what to draw, <c>--project FOLDER</c> and
    /// <c>--user FOLDER</c> say where <c>res://</c> and <c>user://</c> are. Anything else is the game's own.</summary>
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
                case "--size" when next?.Split('x') is [var wide, var high] && uint.TryParse(wide, out var width) && uint.TryParse(high, out var height):
                    (options.Width, options.Height) = (width, height);
                    at++;
                    break;
                case "--backend" when next is not null && Enum.TryParse<Fluxion.Rhi.Backend>(next, ignoreCase: true, out var backend):
                    options.GraphicsBackend = backend;
                    at++;
                    break;
            }
        }
        return options;
    }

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
        FixedFrameSeconds = options.FixedFrameSeconds;
        Console.Add(new ConsoleCommand("quit", "Ends the game after this frame", (_, _) => RequestQuit()));
        _frameLimit = options.FrameLimit;
        Files = new GameFiles(options.ProjectRoot ?? GameApplicationOptions.FindProjectRoot(),
            options.UserRoot ?? GameFiles.DefaultUserRoot(options.Title), options.ProgramRoot);
        Resources = new ResourceManager(Files);
        _capturePath = options.CapturePath;
        // The plugins start last, so their services find the window and the GPU.
        try
        {
            SettingsProblems = CVars.LoadFrom(Files);
            _settingsAsLoaded = CVars.Save();
            Context = Context.Create(options.Backend);
            if (Context.Backend != Backend.None)
            {
                Window = Context.CreateWindow(new WindowOptions
                {
                    Title = options.Title, Width = options.Width, Height = options.Height, Resizable = options.Resizable,
                });
                var window = Window.Value;
                var (width, height) = window.FramebufferSize;
                Graphics = GraphicsDevice.ForWindow((nint)window.NativeHandle, width, height, options.GraphicsBackend, capture: options.CapturePath is not null);
            }
            else if (options.CapturePath is not null) Graphics = GraphicsDevice.Offscreen(options.Width, options.Height);
            using var project = ProjectFile.Read(Files);
            MainScene = project.MainScene;
            Plugins.Start(project, this, EngineVersion, options.Plugins);
        }
        catch
        {
            Plugins.Dispose();
            Resources.Dispose();
            Graphics?.Dispose();
            Window?.Destroy();
            Context?.Dispose();
            Files.Dispose();
            throw;
        }
    }

    /// <summary>The settings file as it was read, or as no file would have it: written back at the end only when a
    /// setting changed, so a run that changed none leaves the player's folder alone.</summary>
    private readonly string _settingsAsLoaded;

    /// <summary>The game's files: <c>res://</c>, <c>user://</c>, <c>program://</c> and <c>uid://</c>.</summary>
    public GameFiles Files { get; }
    /// <summary>The loaded resources, made each frame as their background loads come in.</summary>
    public ResourceManager Resources { get; }
    /// <summary>The plugins the project turns on, their services and the settings sections.</summary>
    public PluginManager Plugins { get; } = new();

    /// <summary>The engine's version, which a plugin's <c>MinimumEngine</c> is held against.</summary>
    public const string EngineVersion = "0.5.10";
    /// <summary>The values in the player's settings file that were not their settings', each said in words.</summary>
    public IReadOnlyList<string> SettingsProblems { get; }

    /// <summary>The connection to the window system.</summary>
    public Context Context { get; }
    /// <summary>Null without a window system.</summary>
    public Window? Window { get; }
    public InputManager Input { get; } = new();
    /// <summary>The commands the game is driven by while it runs, and every setting.</summary>
    public CommandConsole Console { get; } = new();
    public float? FixedFrameSeconds { get; }
    public GameState? State { get; private set; }
    public bool QuitRequested { get; private set; }

    /// <summary>Ends <see cref="Run"/> after this frame.</summary>
    public void RequestQuit() => QuitRequested = true;

    /// <summary>Moves to <paramref name="state"/>: the one before lets go of its world first. Null leaves the
    /// application with nothing running.</summary>
    public void SetState(GameState? state)
    {
        var previous = State;
        State = null;
        previous?.Deactivate();
        if (state == null) return;
        state.Activate(this);
        State = state;
    }

    public void Run()
    {
        for (var frame = 0; (_frameLimit is not { } limit || frame < limit) && RunFrame(); frame++) { }
        if (_capturePath is not null) Graphics?.SaveCapture(_capturePath);
    }

    private readonly int? _frameLimit;
    private readonly string? _capturePath;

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

    /// <summary>The scene the game starts in, as the project file names it; null when it names none.</summary>
    public string? MainScene { get; private set; }

    /// <summary>One frame: the window's events into the input, then the state's world. False once the application
    /// should end.</summary>
    public bool RunFrame()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (_frameStarted != 0) LastFrameSeconds = System.Diagnostics.Stopwatch.GetElapsedTime(_frameStarted, now).TotalSeconds;
        _frameStarted = now;
        FrameCount++;
        Input.BeginFrame();
        Context.Pump();
        while (Context.Poll(out var happened)) HandleEvent(happened);
        Input.Pads.Read(Context.Gamepads);
        if (QuitRequested) return false;
        Resources.Update();
        Plugins.Update();
        State?.Update();
        if (Graphics is not null && Window?.IsIconified != true) Graphics.DrawFrame();
        return !QuitRequested;
    }

    /// <summary>One platform event: a close ends the application, and the rest of this window's, and the process's
    /// own, go to the input.</summary>
    protected virtual void HandleEvent(in Event happened)
    {
        const uint ProcessWide = 0;
        if (happened.Window != ProcessWide && happened.Window != Window?.Id) return;
        if (happened.Kind == EventKind.FramebufferResize) Graphics?.Resize(happened.Size.Width, happened.Size.Height);
        var taken = false;
        foreach (var listener in _listeners) taken |= listener(happened);
        if (taken) return;
        if (happened.Kind == EventKind.Close)
        {
            RequestQuit();
            return;
        }
        Input.Apply(happened);
    }

    public void Dispose()
    {
        if (_disposed) return;
        try
        {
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
                Graphics?.Dispose();
            }
            finally
            {
                Window?.Destroy();
                Context.Dispose();
                try
                {
                    if (CVars.Save() != _settingsAsLoaded) CVars.SaveTo(Files);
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
