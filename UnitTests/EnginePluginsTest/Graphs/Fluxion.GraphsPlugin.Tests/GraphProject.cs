// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Scripting;
using Fluxion.Platform;
using Fluxion.Plugins.Graphs;
using Fluxion.Plugins.Scripting;
using Graph = Fluxion.Plugins.Scripting.Graph;

namespace Fluxion.GraphsPlugin.Tests;

/// <summary>A game's project with graphs in it, in a folder of its own, and the game of it, without a window.</summary>
internal sealed class GraphProject : IDisposable
{
    public const float FrameSeconds = 1f / 60;
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("Fluxion graphs Égi út ");
    private GameApplication? _game;

    /// <param name="file">What the project's own file says besides its version.</param>
    public GraphProject(string file = """ "plugins": { "enabled": ["Graphs"] } """) => File.WriteAllText(PathOf("project.fluxion"), "{ \"fluxion_project\": 2, " + file + " }");

    public string Folder => _folder.FullName;

    public string PathOf(string name) => Path.Combine(_folder.FullName, name);

    /// <summary>A graph's file, and the id beside it by which scenes name it.</summary>
    public AssetId Add(string name, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(name))!);
        File.WriteAllText(PathOf(name), text);
        using var files = new Core.Files.GameFiles(Folder, PathOf(".user"));
        return files.Assets.EnsureId("res://" + name);
    }

    public GameApplication Game => _game ??= Started();

    public Graphs Graphs => Game.Plugins.Service<GraphsService>().Host.Graphs;

    private GameApplication Started()
    {
        var game = new GameApplication(new GameApplicationOptions { Backend = Backend.None, ProjectRoot = Folder, UserRoot = PathOf(".user"), FixedFrameSeconds = FrameSeconds });
        game.SetState(new Playing());
        game.RunFrame();
        return game;
    }

    /// <summary>A thing in the game with a graph of its own, as a scene gives it one.</summary>
    public GraphScript Put(string name, AssetId graph)
    {
        var thing = Game.State!.World.Spawn();
        thing.Name = name;
        return thing.AddScript(new GraphScript { Asset = graph });
    }

    public void Run(int frames)
    {
        for (var frame = 0; frame < frames; frame++) Game.RunFrame();
    }

    /// <summary>The game ends, and the next that is asked of it begins another.</summary>
    public void End()
    {
        _game?.Dispose();
        _game = null;
    }

    public void Dispose()
    {
        _game?.Dispose();
        if (Directory.Exists(Folder)) _folder.Delete(recursive: true);
    }

    private sealed class Playing : GameState;
}
