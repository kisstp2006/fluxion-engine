// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Commands;
using System.Numerics;
using System.Reflection;
using System.Runtime.ExceptionServices;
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

/// <summary>Hears a platform event as it comes; true keeps it from the game's input, as a tool window typed into does.</summary>
public delegate bool PlatformEventHandler(in Event happened);

/// <summary>A game in a window: the platform and its window, the input fed from its events, and the
/// <see cref="GameState"/> whose world runs each frame. <see cref="Run"/> runs frames until the window is closed or
/// <see cref="RequestQuit"/> is called; <see cref="RunFrame"/> runs one, for a host with its own loop.</summary>
public partial class GameApplication : IDisposable
{
    private bool _disposed;

    public GameApplication(GameApplicationOptions? options = null)
    {
        options ??= new GameApplicationOptions();
        IsGuest = options.Host is not null;
        options.ProjectRoot ??= GameApplicationOptions.FindProjectRoot();
        if (!IsGuest) options.RaiseStarting();
        if (options.CacheRoot is { } caches) DiskCache.Root = caches;
        if (options.RemembersCalls is true) EarlierCalls.MakeReady();
        if (options.MakeAheadFolder is { } made)
        {
            _makesAhead = true;
            DiskCache.CopyUsedTo = Directory.CreateDirectory(made).FullName;
        }
        if (options.DescribeFolder is { } described) _describesInto = Directory.CreateDirectory(described).FullName;
        FixedFrameSeconds = options.FixedFrameSeconds;
        Console.Add(new ConsoleCommand("quit", "Ends the game after this frame", (_, _) => RequestQuit()));
        Console.Add(new ConsoleCommand("game.pause", "Holds the game still, its own pause menu too, until it is told off: game.pause on|off", (_, words) => IsHeld = words is not ["off"]));
        Console.Add(new ConsoleCommand("game.frame", "Runs one frame of a game held still, a fixed step long", (_, _) => _runsOne = IsHeld));
        Console.Add(new ConsoleCommand("game.speed", "Runs the game's clock faster or slower: game.speed 0.25; without a number it says how fast it runs", (console, words) => SayOrSetSpeed(console, words)));
        Console.Add(new ConsoleCommand("memory", "Says where the memory is, the computer's and the graphics card's", (console, _) => { foreach (var line in MemoryNow().Lines()) console.Print(line); }));
        (_frameLimit, _standsAfterFirst, IsFilmed) = (options.FrameLimit, options.StartsHeld, options.IsFilmed);
        var root = options.ProjectRoot;
        using var project = ReadProject(root, out var unreadable);
        var settings = project.Settings<ApplicationSettings>();
        var display = project.Settings<DisplaySettings>();
        var loading = project.Settings<LoadingSettings>();
        var title = options.Title ?? (settings.Name.Length > 0 ? settings.Name : UntitledGame);
        (QuitOnClose, RunsMinimized) = (settings.QuitOnClose, settings.RunsMinimized);
        SceneReadyingTime = loading.SceneTime;
        MainScene = options.MainScene ?? project.MainScene;
        (StartPlace, Player) = (options.StartPlace, options.Player);
        var input = project.Settings<InputSettings>();
        InputActions = input.Actions;
        input.ApplyTo(Input);
        project.Settings<TouchSettings>().ApplyTo(Input);
        if (!IsGuest)
        {
            FramePacer.MaxFramesPerSecond.SetDefault(settings.MaxFps);
            GraphicsDevice.VerticalSync.SetDefault(display.VsyncMode != VsyncMode.Disabled);
        }
        var rendering = project.Settings<RenderingSettings>();
        var backend = options.GraphicsBackend == Fluxion.Rhi.Backend.Auto ? rendering.Backend : options.GraphicsBackend;
        if (backend == Fluxion.Rhi.Backend.Auto) backend = PluginManager.GraphicsFor([.. project.EnabledPlugins, .. options.Plugins]);
        var card = rendering.Adapter == Fluxion.Rhi.Adapter.HighPerformance ? options.Card : 0;
        Files = new GameFiles(root, options.UserRoot ?? GameFiles.DefaultUserRoot(settings.UserFolder.Length > 0 ? settings.UserFolder : title), options.ProgramRoot, overlayRoot: options.OverlayRoot);
        Resources = new ResourceManager(Files) { FinishBudget = loading.ResourceTime };
        _capturePath = options.CapturePath;
        if (options.StatsPath is not null)
        {
            _stats = new FrameStats(options.StatsPath, _frameLimit ?? StatsFramesExpected);
            FrameParts.Begin();
        }
        _supervised = options.Supervised || options.Supervisor is not null;
        // The plugins start last, so their services find the window and the GPU.
        try
        {
            if (options.Backend != Backend.None && !IsGuest) Prepared = Prepare(project, options, backend, rendering.Adapter, card);
            WorkInTurns.MayPause();
            if (options.Supervised) Supervise();
            if (options.Supervisor is { } supervisor) Log.AddWriter(_supervisor = new SupervisorLink(supervisor, Hear, SupervisorGone));
            SettingsProblems = IsGuest ? [] : [.. CVars.LoadFrom(Files), .. Input.Actions.Player.LoadFrom(Files)];
            // Before the settings are noted as loaded, so this run's choice is not saved as the player's.
            if (options.VerticalSync is { } waits) GraphicsDevice.VerticalSync.Value = waits;
            _settingsAsLoaded = CVars.Save();
            _bindingsAsLoaded = Input.Actions.Player.Write();
            if (!IsGuest) ConsoleWindow.Start(options.ShowConsole);
            if (_supervisor is { } joined) ConsoleWindow.Echo((level, line) => joined.Write(new LogEntry(level, line, 0)));
            if (options.LogToFile ?? (options.Backend != Backend.None && !IsGuest && _frameLimit is null && _capturePath is null)) StartLogFile(settings.LogsKept);
            Log.AddWriter(_forwarder = new ConsoleLogForwarder(Console));
            Log.AddWriter(Errors);
            Log.Info($"Fluxion {EngineVersion} on {RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}");
            if (SettingsProblems.Count > 0)
                using (Log.Group("Settings"))
                    foreach (var problem in SettingsProblems) Log.Warning(problem);
            Context = Context.Create(IsGuest ? Backend.None : options.Backend);
            var (width, height) = (options.Width ?? display.WindowSize.Width, options.Height ?? display.WindowSize.Height);
            var hasWindow = Context.Backend != Backend.None;
            // With no window, the null interface runs every layer and draws nothing.
            if (hasWindow || options.Host is not null || backend == Fluxion.Rhi.Backend.None || options.CapturePath is not null || _makesAhead || IsFilmed)
            {
                using (Log.Group("Graphics device"))
                {
                    var asked = new WindowOptions
                    {
                        Title = Player > 1 ? $"{title} ({Player})" : title, Width = width, Height = height, Resizable = options.Resizable ?? display.Resizable,
                        Decorated = !display.Borderless, Maximized = display.Mode == WindowMode.Maximized, Visible = false,
                    };
                    if (hasWindow) (Window, Graphics) = OpenWindow(asked, backend, rendering.Adapter, card, options.CapturePath is not null);
                    else if (options.Host is { } host) Graphics = GraphicsDevice.Beside(host, width, height);
                    else Graphics = GraphicsDevice.Offscreen(width, height, software: options.SoftwareCapture && !IsFilmed, backend: backend == Fluxion.Rhi.Backend.Auto ? Fluxion.Rhi.Backend.D3D11 : backend);
                    Log.Info($"Rendering with {Graphics.Device.Backend} on {Graphics.Device.Info.Renderer}.");
                }
                if (Window is { } window) ShowWindow(window, Graphics, settings, display, options.StartsUnseen);
                Graphics.Stretch = display.Stretch;
                Graphics.ClearColor = rendering.ClearColor;
                Graphics.BarColor = display.BarColor;
                Graphics.WaitingMode = display.VsyncMode switch
                {
                    VsyncMode.Adaptive => Fluxion.Rhi.PresentMode.Adaptive, VsyncMode.Mailbox => Fluxion.Rhi.PresentMode.Mailbox, _ => Fluxion.Rhi.PresentMode.Enabled,
                };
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
            Prepared.Dispose();
        }
        catch (Exception failure)
        {
            Prepared.Dispose();
            var failed = ExceptionDispatchInfo.Capture(failure);
            // One given up while it opened did not stop at a fault that somebody would have to be told of.
            if (failure is not WorkGivenUpException) DoAll(ref failed, () => Stopped(failure));
            LetGo(ref failed, savesSettings: false);
            throw;
        }
        Opened?.Invoke(this);
    }

    /// <summary>What was begun while the window and the graphics device opened, for the plugins' services to take as they are made.</summary>
    public PreparedParts Prepared { get; } = new();

    /// <summary>Begins to open the graphics device, which takes most of a second, and what the plugins have to prepare, beside all that comes before it.</summary>
    private PreparedParts Prepare(ProjectFile project, GameApplicationOptions options, Fluxion.Rhi.Backend backend, Fluxion.Rhi.Adapter adapter, ulong card)
    {
        var parts = new PreparedParts { PlaysSound = options.FixedFrameSeconds is null && !options.IsFilmed };
        if (backend != Fluxion.Rhi.Backend.None && !GlContext.IsGlBackend(backend)) parts.Begin(() => GraphicsDevice.OpenDevice(backend, adapter, card));
        Plugins.Prepare([.. project.EnabledPlugins, .. options.Plugins], parts);
        return parts;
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
    private static ProjectFile ReadProject(string root, out ExceptionDispatchInfo? unreadable)
    {
        unreadable = null;
        try
        {
            return ProjectFile.ReadFolder(root);
        }
        catch (Exception failure) when (failure is FormatException or IOException or UnauthorizedAccessException)
        {
            unreadable = ExceptionDispatchInfo.Capture(failure);
            return ProjectFile.Empty;
        }
    }

    /// <summary>A window made ready while it is hidden, and shown.</summary>
    /// <param name="unseen">All that it would show is kept until it is asked to show itself.</param>
    private void ShowWindow(Window window, GraphicsDevice graphics, ApplicationSettings settings, DisplaySettings display, bool unseen)
    {
        if (unseen) Try("The window could not be hidden", () => ShowElsewhere(new Elsewhere { Width = graphics.WholeWidth, Height = graphics.WholeHeight, Scale = window.ContentScale.X }));
        Try("The window position from the project settings could not be applied", () => GameWindow.Place(Context, window, display));
        if (settings.Icon.Length > 0) Try("The window icon could not be set", () => window.SetIcon(GameWindow.IconOf(ReadPicture(settings.Icon))));
        if (display.MouseCursor.Length > 0) Try("The game's mouse cursor could not be set", () => ShowCursor(ReadPicture(display.MouseCursor), display.MouseCursorHotspot));
        if (display.KeepScreenOn) Try("The screen could not be kept on", () => Context.KeepAwake = true);
        Fluxion.Image.DecodedImage? splash = null;
        if (ShownElsewhere is null)
        {
            if (settings.SplashImage.Length > 0) Try("The splash image could not be loaded", () => splash = ReadPicture(settings.SplashImage));
            graphics.DrawSplash(settings.SplashColor, splash);
        }
        window.Show();
        Try("The window mode from the project settings could not be applied", () => GameWindow.Enter(Context, window, display));
        var (width, height) = window.FramebufferSize;
        if ((width, height) == (graphics.WholeWidth, graphics.WholeHeight) || window.IsIconified) return;
        graphics.Resize(width, height);
        graphics.DrawSplash(settings.SplashColor, splash);
    }

    // --- Shown by another program ---------------------------------------------------------------------------------

    /// <summary>Where another program shows the game, as an editor does in a view of its own; null while its own window does.</summary>
    public Elsewhere? ShownElsewhere { get; private set; }

    /// <summary>Has another program show the game, from the next frame on and until <see cref="ShowItself"/>. The window goes off the screen, and for the game
    /// all is as though it stood where its picture is: it has that size, and it is told of every other. What the game asks of the window meanwhile, as
    /// to fill the screen, is done once that shows itself again. Called anew when the picture there has another size, or gets the keys or
    /// loses them.</summary>
    /// <param name="frames">Takes the frames, from the next one on in pictures of the new size; null while nobody does.</param>
    /// <exception cref="PlatformException">This system's windows cannot be hidden.</exception>
    public void ShowElsewhere(in Elsewhere where, IFrameTaker? frames = null)
    {
        // The window tells of a change of its own; the input may have thought otherwise all along.
        var isTold = Window is { } window && window.IsFocused != where.Focused;
        Window?.ShowElsewhere(where);
        ShownElsewhere = where;
        if (!isTold && Input.Focused != where.Focused) Send(new Event { Kind = EventKind.Focus, State = new() { Value = where.Focused } });
        if (Graphics is { } graphics)
        {
            if (Window is null && (graphics.WholeWidth, graphics.WholeHeight) != (where.Width, where.Height))
                Send(new Event { Kind = EventKind.FramebufferResize, Size = new() { Width = where.Width, Height = where.Height } });
            graphics.ShowInto(frames);
            graphics.Resize(where.Width, where.Height);
        }
        DrawAgain();
    }

    /// <summary>The game is in its own window again, as it last asked to be.</summary>
    public void ShowItself()
    {
        if (ShownElsewhere is null) return;
        ShownElsewhere = null;
        Graphics?.ShowInto(null);
        if (Window is { } window)
        {
            // Until the next frame it has a colour of the game's, where the system would show it white.
            Graphics?.DrawSplash(Settings<ApplicationSettings>().SplashColor, null);
            window.ShowItself();
        }
        DrawAgain();
    }

    /// <summary>Hears in the next frame what the person did to the game's picture elsewhere, a key, a character, the pointer's or a finger's doing, as
    /// though it was done to the window. Places are in the picture's pixels.</summary>
    public void SendFromElsewhere(in Event happened)
    {
        if (Window is { } window) window.Send(happened);
        else Send(happened);
    }

    private readonly Queue<(string[] Files, double X, double Y)> _dropped = new();

    /// <summary>Hears in the next frame that files were dropped on the game's picture elsewhere, at a place in the picture's pixels.</summary>
    public void DropFiles(string[] files, double x, double y) => _dropped.Enqueue((files, x, y));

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

    private Fluxion.Image.DecodedImage ReadPicture(string path) => PictureFormats.Read(Files, path);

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

    /// <summary>The picture the game gave the mouse pointer, in the place of the system's arrow; null for none.</summary>
    public PixelImage? MousePicture => _cursor;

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
    /// <param name="card">Tried first with what was asked for, and no more once it cannot be drawn on; nought for none.</param>
    private (Window, GraphicsDevice) OpenWindow(WindowOptions options, Fluxion.Rhi.Backend asked, Fluxion.Rhi.Adapter adapter, ulong card, bool capture)
    {
        var onlyAsked = capture || asked == Fluxion.Rhi.Backend.None;
        Exception? first = null;
        Fluxion.Rhi.Backend[] tried = onlyAsked ? [asked] : [.. OtherBackends.Prepend(asked).Distinct()];
        foreach (var backend in card == 0 ? tried : [asked, .. tried])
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
                    // The one that opens already is of the first that is tried.
                    : GraphicsDevice.ForWindow(Prepared.Take<Fluxion.Rhi.Device>() ?? GraphicsDevice.OpenDevice(backend, adapter, card), (nint)made.NativeHandle, width, height, capture));
            }
            catch (Exception failure) when (card != 0)
            {
                window?.Destroy();
                Log.Dev($"The graphics card with LUID {card:X} cannot be used with {backend}: {failure.Message}");
                card = 0;
            }
            catch (Exception failure)
            {
                window?.Destroy();
                if (onlyAsked) throw;
                first ??= failure;
                Log.SeriousWarning($"{backend} cannot draw to the window: {failure.Message}");
            }
        }
        throw new InvalidOperationException("Nothing this computer has can draw into the game's window: the log says why of each.", first);
    }

    private void StartLogFile(int runsKept)
    {
        try
        {
            Log.AddWriter(_logFile = new FileLogWriter(Path.Combine(Files.UserRoot, LogFolder), runsKept));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"The log file could not be created: {failure.Message}");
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
        ConsoleWindow.Echo(null);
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
        Try("The mouse pointer could not be released", () => window.CursorMode = CursorMode.Normal);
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
            Log.Error($"The error could not be displayed in the window: {drawing.Message}");
        }
    }

    /// <summary>The settings file as it was read, or as no file would have it: written back at the end only when a
    /// setting changed, so a run that changed none leaves the player's folder alone.</summary>
    private readonly string _settingsAsLoaded;
    /// <summary>The player's inputs in the same way.</summary>
    private readonly string _bindingsAsLoaded;

    /// <summary>The game's files: <c>res://</c>, <c>user://</c>, <c>program://</c> and <c>uid://</c>.</summary>
    public GameFiles Files { get; }
    /// <summary>What the game keeps by name from one run to the next, read from the player's folder when first asked for.</summary>
    public SavedValues Saved => _saved ??= new SavedValues(Files);

    private SavedValues? _saved;
    /// <summary>The loaded resources, made each frame as their background loads come in.</summary>
    public ResourceManager Resources { get; }
    /// <summary>What takes in a scene opened in the background before it opens (<see cref="GameState.LoadSceneAsync"/>): the
    /// renderers add themselves.</summary>
    public List<Scenes.ISceneReadier> SceneReadiers { get; } = [];

    /// <summary>How long each frame may take in what has been read of scenes on their way and make their entities, for all of them: longer
    /// opens a scene sooner, and shorter draws the loading screen more often. As the project says, until it is set.</summary>
    public TimeSpan SceneReadyingTime { get; set; }

    /// <summary>What says how much memory it holds: the renderers and other plugins' services add themselves.</summary>
    public List<IMemoryHolder> MemoryHolders { get; } = [];

    /// <summary>Where the memory is now; the game stands still a moment for it.</summary>
    public MemoryReport MemoryNow() => MemoryReport.Of(MemoryHolders, Graphics);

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
        var each = SceneReadyingTime / _preloads.Count;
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

    /// <summary>The engine's version, which a plugin's <c>MinimumEngine</c> is held against and a project names: <c>1.0.0-alpha.1</c>.</summary>
    public static string EngineVersion { get; } = typeof(GameApplication).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
    /// <summary>The values in the player's files of settings and inputs that could not be taken, each said in words.</summary>
    public IReadOnlyList<string> SettingsProblems { get; }

    /// <summary>The connection to the window system.</summary>
    public Context Context { get; }
    /// <summary>Whether another program runs it, whose graphics it shares: see <see cref="GameApplicationOptions.Host"/>.</summary>
    public bool IsGuest { get; }
    /// <summary>Whether a film is made of the game instead of its being played (<see cref="GameApplicationOptions.IsFilmed"/>). What is on the screen for the one who
    /// plays, as hints of keys, may stay away from it.</summary>
    public bool IsFilmed { get; }
    /// <summary>What does otherwise while a film is made: the renderer and other plugins' services add themselves.</summary>
    public List<IFilmed> Filmed { get; } = [];
    /// <summary>Whether the state runs on and nothing is drawn: for a film, of whose first minutes nothing is to be seen.</summary>
    public bool IsUnseen { get; set; }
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
            else reload.Lose($"Game state {state.GetType().Name} does not exist in the new code. The previous version keeps running.");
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
        if (_makesAhead && state is not (null or MakingAhead.Showing) || _describesInto is not null) return;
        if (State is { Updating: true })
        {
            (_next, _moves) = (state, true);
            return;
        }
        (_next, _moves) = (null, false);
        var previous = State;
        // Let go of when the next state is there, so that what both use is not read again.
        var unused = previous?.WorldIfActive?.SceneResources.HandOver();
        State = null;
        try
        {
            previous?.Deactivate();
            if (state == null) return;
            state.Activate(this);
            State = state;
        }
        finally { unused?.LetGo(); }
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
            if (_describesInto is not null)
            {
                Plugins.Describe(_describesInto);
                return;
            }
            if (_makesAhead)
            {
                MakingAhead.Run(this);
                return;
            }
            if (State is null && MainScene is not null) SetState(new MainSceneState());
            for (var frame = 0; (_frameLimit is not { } limit || frame < limit) && RunFrame(); frame++)
                if (frame == 0) GiveBackWhatLoadingLeft();
        }
        catch (Exception failure)
        {
            Stopped(failure);
            throw;
        }
        if (_capturePath is not null) Graphics?.SaveCapture(_capturePath);
    }

    /// <summary>Starting a game leaves tens of megabytes behind that nothing uses any more, which the runtime would keep for as long as the game runs. Once
    /// the first scene stands they are given back to the system: it takes about 15 ms, unseen after all the loading, and is not done again.</summary>
    private static void GiveBackWhatLoadingLeft() => GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);

    /// <summary>The log told as JSON, and the lines of the input taken as commands of the next frame.</summary>
    private void Supervise()
    {
        ConsoleWindow.Rebind();
        Log.TellAsJson();
        new Thread(() =>
        {
            using var input = new StreamReader(System.Console.OpenStandardInput());
            while (input.ReadLine() is { } line) Hear(line);
        }) { IsBackground = true, Name = "commands from the input" }.Start();
    }

    /// <summary>The game plays on, and not held still by a program that can no longer let it go.</summary>
    private void SupervisorGone()
    {
        Hear("game.pause off");
        Log.Info("The connected program has closed. The game continues without it.");
    }

    /// <summary>Takes a command of another program's, from a thread of its own, for the next frame, which it wakes the game for.</summary>
    private void Hear(string command)
    {
        _commands.Enqueue(command);
        Wake();
    }

    /// <summary>Has a game that waits, minimised or held still, begin its next frame now, from any thread: for what another program asked of it.</summary>
    public void Wake()
    {
        lock (_waking)
        {
            _isWoken = true;
            if (_waits) Context.Post();
        }
    }

    /// <summary>Guards <see cref="_waits"/> and <see cref="_isWoken"/>: only a game that waits is woken, never one whose window system is gone.</summary>
    private readonly Lock _waking = new();
    private bool _waits, _isWoken;

    /// <summary>Waits for the window's events or a command of another program's, at most <paramref name="milliseconds"/>.</summary>
    private void WaitForEvents(int milliseconds)
    {
        bool isWoken;
        lock (_waking) (isWoken, _isWoken, _waits) = (_isWoken, false, true);
        if (isWoken) Context.Pump();
        else Context.PumpWait(milliseconds);
        lock (_waking) _waits = false;
    }

    private readonly bool _makesAhead;
    private readonly string? _describesInto;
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

    /// <summary>Hears what no listener took, before the game does: a tool that works in the game's own picture, as one that picks in it. What it answers with
    /// true the game does not hear.</summary>
    public PlatformEventHandler? ToolInput { get; set; }

    /// <summary>Whether a tool has the mouse and the keys for itself: the game lets go of what is held down then, and a pointer that it has locked is free
    /// until this is over. The tool takes what is to be kept from the game itself (<see cref="ToolInput"/>).</summary>
    public bool IsInputLent
    {
        get;
        set
        {
            if (value && !field) Input.ReleaseEverything();
            field = value;
        }
    }

    /// <summary>How long the last frame took, from its start to the start of the next, in seconds.</summary>
    public double LastFrameSeconds { get; private set; }

    /// <summary>How many frames have run.</summary>
    public long FrameCount { get; private set; }

    private long _frameStarted;
    private readonly FramePacer _pacer = new();
    private long _frameDue;
    /// <summary>The longest a game that is minimised or held still waits for an event before it looks after itself.</summary>
    private const int LongestWaitMilliseconds = 100;

    /// <summary>Whether a minimised game goes on at its pace: as the project says, until it is set. Without it, it runs a few times a
    /// second.</summary>
    public bool RunsMinimized { get; set; }

    /// <summary>For how many frames a game held still is drawn on after the last thing that could change its picture: what is smoothed over
    /// frames comes to rest in them.</summary>
    private const int FramesToRest = 120;
    private int _framesHeld;

    /// <summary>Draws a game held still again until its picture has come to rest: for what changes the picture from outside, as events and
    /// commands do by themselves.</summary>
    public void DrawAgain() => _framesHeld = 0;

    /// <summary>Whether the picture of a game held still has come to rest and stays as it is. One in a headset is drawn on, as the head
    /// moves, and one in another program's window, which may change it at any time.</summary>
    private bool PictureRests => IsHeld && _framesHeld >= FramesToRest && !IsGuest && Graphics is not { PacedElsewhere: true } and not { Flat: not null };

    /// <summary>The state does not run, whatever it is, and the last picture stays: how the program that plays the game pauses
    /// it. A game that pauses itself uses <see cref="GameWorld.Paused"/>.</summary>
    public bool IsHeld
    {
        get;
        set
        {
            // The time it was held is not a frame.
            if (field && !value) State?.WorldIfActive?.Time.Restart();
            var changes = field != value;
            // One that is told to go on before it was held at its first scene is not held there.
            if (!changes && !value) _standsAfterFirst = false;
            field = value;
            DrawAgain();
            if (changes) HeldChanged?.Invoke();
        }
    }

    /// <summary>Raised when the game is held still or let go on: for what goes on without the state, as sounds do.</summary>
    public event Action? HeldChanged;

    /// <summary>Whether it is held still once its state has run a frame.</summary>
    private bool _standsAfterFirst;

    /// <summary>How fast the clock of every world the game runs goes, for the program that plays it: see <see cref="FrameTime.ToolSpeed"/>. More than nought.</summary>
    public float ToolSpeed
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 1;

    private void SayOrSetSpeed(CommandConsole console, IReadOnlyList<string> words)
    {
        if (words.Count > 0 && float.TryParse(words[0], System.Globalization.CultureInfo.InvariantCulture, out var speed) && speed > 0 && float.IsFinite(speed)) ToolSpeed = speed;
        else console.Print(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{ToolSpeed} times as fast as the clock"));
    }

    /// <summary>One frame of the state, as fast as it is told to run.</summary>
    private void UpdateState()
    {
        if (State is not { } state) return;
        if (state.WorldIfActive is { } world) world.Time.ToolSpeed = ToolSpeed;
        state.Update();
        _saved?.Write(now: false);
    }

    private bool _runsOne;

    /// <summary>The scene the game starts in, as the project file names it; null when it names none.</summary>
    public string? MainScene { get; }

    /// <summary>Where a developer wants the player to begin; null as the game says. See <see cref="Fluxion.Core.Application.StartPlace"/>.</summary>
    public StartPlace? StartPlace { get; }

    /// <summary>Which player this game is for, where a developer plays it several times at once to try how they play together: by it each can take another name,
    /// colour or side. It is one in every other game. The windows of the others have the number in their titles.</summary>
    public int Player { get; }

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
        while (_commands.TryDequeue(out var command))
        {
            Console.Execute(command);
            DrawAgain();
        }
        Input.BeginFrame();
        // A minimised game wakes for the window's events, or a few times a second to carry on, and so does one held still whose
        // picture stays; one paced elsewhere keeps that pace.
        var minimized = Window?.IsIconified == true && Graphics?.PacedElsewhere != true;
        if (Window is not null && RunsFreely && (minimized && !RunsMinimized || PictureRests)) WaitForEvents(LongestWaitMilliseconds);
        else Context.Pump();
        FitPointer();
        while (_cameMidFrame.TryDequeue(out var happened) || Context.Poll(out happened))
        {
            PlaceOnFlatLayers(ref happened);
            HandleEvent(happened);
        }
        while (_sent.TryDequeue(out var sent)) HandleEvent(sent);
        while (_dropped.TryDequeue(out var dropped)) Input.DropFiles(new FileDrop(dropped.Files, Input.ToArea(dropped.X, dropped.Y)));
        Input.Gamepads.Read(Context.Gamepads);
        if (QuitRequested) return false;
        if (Resources.IsChanging) DrawAgain();
        using (FrameParts.Of("files read")) Resources.Update();
        UpdatePreloads();
        var systemsStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        Plugins.Update();
        if (!IsHeld)
        {
            UpdateState();
            if (_standsAfterFirst && State?.WorldIfActive is not null) (_standsAfterFirst, IsHeld) = (false, true);
        }
        else if (_runsOne)
        {
            _runsOne = false;
            DrawAgain();
            State?.WorldIfActive?.Time.StepOnce();
            UpdateState();
        }
        HoldPointer();
        var drawStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        // A minimised window is not drawn into, though a headset still shows the flat layers.
        var windowShown = Window?.IsIconified != true;
        if (Graphics is not null && !IsUnseen && (windowShown || Graphics.Flat is not null) && (!PictureRests || Graphics.MovesOnItsOwn)) Graphics.DrawFrame(windowShown);
        if (IsHeld) _framesHeld++;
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
        // A minimised game that runs on has no screen to wait for.
        var least = FramePacer.FrameTicks > 0 || !minimized || !RunsMinimized ? FramePacer.FrameTicks : MinimizedFrameTicks;
        if (least > 0 && RunsFreely && Graphics?.PacedElsewhere != true)
        {
            _frameDue = Math.Max(_frameDue + least, now);
            _pacer.WaitUntil(_frameDue);
        }
        return !QuitRequested;
    }

    /// <summary>Whether it runs for a player: not for a set number of frames, for a picture or for a film, which go as fast as they can.</summary>
    private bool RunsFreely => _frameLimit is null && _capturePath is null && !IsFilmed;

    /// <summary>A minimised game that runs on takes a frame for each fixed step.</summary>
    private long MinimizedFrameTicks => (long)((State?.WorldIfActive?.Time.FixedDelta ?? FrameTime.DefaultFixedDelta) * System.Diagnostics.Stopwatch.Frequency);

    private bool _holdsPointer;

    /// <summary>Holds the pointer in the window, unseen, for as long as the game has it locked, and lets it go while the
    /// game is held still or a tool has it. The window itself lets go of it while another program has the keyboard.</summary>
    private void HoldPointer()
    {
        var holds = Input.Mouse.Locked && !IsHeld && !IsInputLent;
        if (holds == _holdsPointer) return;
        _holdsPointer = holds;
        // The mode is set in a method of its own: a lambda here would take memory in each frame, also when nothing changes.
        if (Window is { } window) SetCursorMode(window, holds ? CursorMode.Disabled : CursorMode.Normal);
    }

    private static void SetCursorMode(Window window, CursorMode mode) => Try("The mouse pointer mode could not be changed", () => window.CursorMode = mode);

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
        // A pointer that only passes over a game held still changes nothing in it.
        if (happened.Kind is not (EventKind.Cursor or EventKind.CursorEnter)) DrawAgain();
        if (happened.Kind == EventKind.FramebufferResize)
        {
            Graphics?.Resize(happened.Size.Width, happened.Size.Height);
            FitPointer();
        }
        var taken = false;
        foreach (var listener in _listeners) taken |= listener(happened);
        if (taken || ToolInput?.Invoke(happened) == true)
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
        ExceptionDispatchInfo? failed = null;
        DoAll(ref failed, FrameParts.End,
            () => _stats?.Finish(Graphics?.Device.Backend.ToString().ToLowerInvariant() ?? "none", MemoryNow()),
            () => SetState(null));
        _disposed = true;
        LetGo(ref failed, savesSettings: !IsGuest && !IsFilmed);
        GC.SuppressFinalize(this);
        failed?.Throw();
    }

    /// <summary>Lets go of all it holds. What draws goes before what it draws with: the plugins' services and the resources, then the GPU, then the
    /// window. The log goes last, for what the others say.</summary>
    private void LetGo(ref ExceptionDispatchInfo? failed, bool savesSettings) => DoAll(ref failed,
        Plugins.Dispose, Resources.Dispose, () => _diagnostics?.Dispose(), () => Graphics?.Dispose(), _pacer.Dispose, () => Window?.Destroy(), () => Context?.Dispose(),
        () => { if (savesSettings) SaveSettings(); }, () => _saved?.Write(now: true), Files.Dispose, StopLogging);

    /// <summary>Writes the settings and the player's inputs, each where the run changed it.</summary>
    private void SaveSettings()
    {
        if (CVars.Save() != _settingsAsLoaded) CVars.SaveTo(Files);
        if (Input.Actions.Player.Write() != _bindingsAsLoaded) Input.Actions.Player.SaveTo(Files);
    }

    /// <summary>Does each of the <paramref name="steps"/>, whatever goes wrong in one before it.</summary>
    /// <param name="failed">What went wrong first, for the caller to throw. The log says what does after it.</param>
    private static void DoAll(ref ExceptionDispatchInfo? failed, params ReadOnlySpan<Action> steps)
    {
        foreach (var step in steps)
            try
            {
                step();
            }
            catch (Exception stopped) when (StoppedCard.IsWhy(stopped))
            {
                // What ends needs the graphics card no more.
                Log.Warning($"The game closed without the graphics card: {stopped.Message}");
            }
            catch (Exception failure)
            {
                if (failed is null) failed = ExceptionDispatchInfo.Capture(failure);
                else Log.Error($"An error occurred while the game was closing: {failure}");
            }
    }
}
