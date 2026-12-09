// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Commands;
using Fluxion.Core.Configuration;
using Fluxion.Core.Files;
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
}

/// <summary>A game in a window: the platform and its window, the input fed from its events, and the
/// <see cref="GameState"/> whose world runs each frame. <see cref="Run"/> runs frames until the window is closed or
/// <see cref="RequestQuit"/> is called; <see cref="RunFrame"/> runs one, for a host with its own loop.</summary>
public class GameApplication : IDisposable
{
    private bool _disposed;

    public GameApplication(GameApplicationOptions? options = null)
    {
        options ??= new GameApplicationOptions();
        FixedFrameSeconds = options.FixedFrameSeconds;
        Console.Add(new ConsoleCommand("quit", "Ends the game after this frame", (_, _) => RequestQuit()));
        Files = new GameFiles(options.ProjectRoot ?? Environment.CurrentDirectory,
            options.UserRoot ?? GameFiles.DefaultUserRoot(options.Title), options.ProgramRoot);
        Resources = new ResourceManager(Files);
        try
        {
            SettingsProblems = CVars.LoadFrom(Files);
            _settingsAsLoaded = CVars.Save();
            using (var project = ProjectFile.Read(Files)) Plugins.Start(project, this, EngineVersion);
            Context = Context.Create(options.Backend);
        }
        catch
        {
            Plugins.Dispose();
            Resources.Dispose();
            Files.Dispose();
            throw;
        }
        if (Context.Backend == Backend.None) return;
        try
        {
            Window = Context.CreateWindow(new WindowOptions
            {
                Title = options.Title, Width = options.Width, Height = options.Height, Resizable = options.Resizable,
            });
        }
        catch
        {
            Context.Dispose();
            Plugins.Dispose();
            Resources.Dispose();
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
        while (RunFrame()) { }
    }

    /// <summary>One frame: the window's events into the input, then the state's world. False once the application
    /// should end.</summary>
    public bool RunFrame()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Input.BeginFrame();
        Context.Pump();
        while (Context.Poll(out var happened)) HandleEvent(happened);
        Input.Pads.Read(Context.Gamepads);
        if (QuitRequested) return false;
        Resources.Update();
        Plugins.Update();
        State?.Update();
        return !QuitRequested;
    }

    /// <summary>One platform event: a close ends the application, and the rest of this window's, and the process's
    /// own, go to the input.</summary>
    protected virtual void HandleEvent(in Event happened)
    {
        const uint ProcessWide = 0;
        if (happened.Window != ProcessWide && happened.Window != Window?.Id) return;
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
            Window?.Destroy();
            Context.Dispose();
            try
            {
                if (CVars.Save() != _settingsAsLoaded) CVars.SaveTo(Files);
            }
            finally
            {
                Plugins.Dispose();
                Resources.Dispose();
                Files.Dispose();
            }
            GC.SuppressFinalize(this);
        }
    }
}
