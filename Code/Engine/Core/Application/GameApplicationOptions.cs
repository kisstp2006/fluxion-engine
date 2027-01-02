// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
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
    /// <summary>The folder of what is kept between runs because it is slow to make, compiled shaders and compressed pictures; null is
    /// the one every program on the engine shares (<see cref="Files.DiskCache.Root"/>).</summary>
    public string? CacheRoot { get; set; }
    /// <summary>Whether what an earlier run of this program called is made ready off the game's thread from its start on, rather than in the frame that calls it first; null is no.
    /// It is noted beside <see cref="CacheRoot"/>'s other files. A program that is started by its command line does so (<see cref="FromArguments"/>).</summary>
    public bool? RemembersCalls { get; set; }
    /// <summary>Plays nothing, but makes ahead what the game's scenes are slow to draw for the first time, and copies it into this
    /// folder: what an export runs the game for. Null plays the game.</summary>
    public string? MakeAheadFolder { get; set; }
    /// <summary>Plays nothing, but has each plugin write into this folder what a tool wants to know of the game as it is built (<see cref="Plugins.GameService.Describe"/>),
    /// and ends. Null plays the game.</summary>
    public string? DescribeFolder { get; set; }
    /// <summary>What <see cref="DescribeFolder"/> is on a command line, before the folder.</summary>
    public const string DescribeOption = "--describe";
    /// <summary>Where <c>program://</c> is; null is the running program's own folder.</summary>
    public string? ProgramRoot { get; set; }
    /// <summary>Ends <see cref="GameApplication.Run"/> after this many frames; null runs until the game quits.</summary>
    public int? FrameLimit { get; set; }
    /// <summary>The GPU interface to draw with: Direct3D 11 or 12, Vulkan, OpenGL 3.3 core or OpenGL ES 3.0 (the window is made with that context; the 3D renderer needs compute and does not run on them). Auto
    /// takes the project's, or else the one the plugins draw best with (<see cref="PluginAttribute.Graphics"/>), or Direct3D 11. None, with no window, draws nothing and still runs every layer: for benches. Where a window cannot be drawn into with it, the others are tried, and the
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
    /// <summary>Whether the game draws its first frame and then stands still until it is let go on (<see cref="GameApplication.IsHeld"/>): for a tool
    /// that looks at how it begins.</summary>
    public bool StartsHeld { get; set; }
    /// <summary>Whether the window stays off the screen until <see cref="GameApplication.ShowItself"/>, though the game may ask for it: for a program that
    /// shows the game's frames itself (<see cref="GameApplication.ShowElsewhere"/>).</summary>
    public bool StartsUnseen { get; set; }
    /// <summary>The card to draw on, by its LUID, where the project leaves the choice (<see cref="RenderingSettings.Adapter"/>) and the computer has it: that of the
    /// program that is to show the game's frames, as two cards cannot share a picture. Nought leaves it to the project.</summary>
    public ulong Card { get; set; }
    /// <summary>Whether a film is made of the game instead of its being played: it draws into pictures without a window, on the graphics card, waits for no clock, and
    /// keeps no settings. See <see cref="GameApplication.IsFilmed"/>.</summary>
    public bool IsFilmed { get; set; }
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
    /// <summary>Which of several players the game is started for, from one on, where a developer plays it more than once at the same time on one computer.
    /// See <see cref="GameApplication.Player"/>.</summary>
    public int Player { get; set; } = 1;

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
    public ICollection<UnfitPlugin>? PluginProblems { get; set; }

    /// <summary>The options a game is started with, as its command line changes <paramref name="defaults"/>:
    /// <c>--headless</c> runs with no window, <c>--frames N</c> ends after N frames, <c>--capture FILE.png</c> saves the
    /// last and counts every frame as one fixed step, <c>--size WxH</c>, <c>--width</c>, <c>--height</c> and <c>--backend d3d11|d3d12|vulkan|gl|gles</c> say what to draw, <c>--project FOLDER</c> and
    /// <c>--user FOLDER</c> say where <c>res://</c> and <c>user://</c> are, <c>--cache FOLDER</c> where compiled shaders and the like are kept, <c>--console on|off</c> whether it has a console
    /// window, <c>--log on|off</c> whether its log goes to a file, <c>--vsync on|off</c> whether frames wait for the screen, <c>--stats FILE.json</c> where a report of what
    /// each frame cost goes, and <c>--plugin NAME</c>, which may be given again, turns a plugin on besides the project's. <c>--scene PATH</c> starts in that scene, <c>--overlay FOLDER</c> lays a
    /// folder over the project's, <c>--at X,Y[,Z[,TURN]]</c> says where the player is to begin, <c>--unseen</c> keeps its window off the screen, <c>--held</c> has it stand still after its first frame,
    /// <c>--player N</c> says which of several players it is for, and <c>--supervised</c> speaks JSON with the program that started it.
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
                case "--cache" when next is not null:
                    options.CacheRoot = Path.GetFullPath(next);
                    at++;
                    break;
                case "--make-ahead" when next is not null:
                    (options.MakeAheadFolder, options.Backend, options.SoftwareCapture) = (Path.GetFullPath(next), Backend.None, false);
                    at++;
                    break;
                case DescribeOption when next is not null:
                    (options.DescribeFolder, options.Backend, options.GraphicsBackend, options.SoftwareCapture) = (Path.GetFullPath(next), Backend.None, Fluxion.Rhi.Backend.None, false);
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
                case "--player" when int.TryParse(next, out var player) && player > 0:
                    options.Player = player;
                    at++;
                    break;
                case "--unseen":
                    options.StartsUnseen = true;
                    break;
                case "--held":
                    options.StartsHeld = true;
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
        // One that plays nothing calls little of what a game does.
        options.RemembersCalls ??= options.MakeAheadFolder is null && options.DescribeFolder is null;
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
