// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scenes;

namespace Fluxion.Core.Application;

/// <summary>A game run to make ahead what its players would wait for, as an export does with <c>--make-ahead FOLDER</c>: each of its
/// scenes is read, taken in and drawn for a few frames, without the game's scripts and with nothing to see, and what was kept of
/// that and of the project's other models and pictures - compiled shaders, compressed pictures, meshes' levels and fields - is copied into the folder
/// (<see cref="Files.DiskCache.CopyUsedTo"/>). A state the game itself moves to is passed over, so none of its play begins.</summary>
internal static class MakingAhead
{
    /// <summary>By the last of these a renderer has asked for all it draws a scene with.</summary>
    private const int FramesAScene = 8;
    private static readonly string[] SceneEndings = [".scene", ".json"];
    private const string Told = "Preparing ", Of = " of ", Named = ": ";

    /// <summary>The state each scene is drawn in.</summary>
    internal sealed class Showing : GameState;

    public static void Run(GameApplication application)
    {
        var scenes = ScenesOf(application);
        var others = application.Files.Assets.List().Select(asset => Files.GameFiles.ProjectScheme + asset.Path).Except(scenes).ToList();
        void Tell(int at, string path) => Log.Info($"{Told}{at + 1}{Of}{scenes.Count + others.Count}{Named}{path}");
        for (var at = 0; at < scenes.Count; at++)
        {
            Tell(at, scenes[at]);
            Draw(application, scenes[at]);
        }
        // What code brings into a scene as it is played, which no scene names.
        application.SetState(new Showing());
        for (var at = 0; at < others.Count; at++)
        {
            if (application.Resources.LoadFile(others[at], component: "") is not { } file) continue;
            Tell(scenes.Count + at, others[at]);
            while (!file.Finished && application.RunFrame()) { }
            file.LetGo();
        }
    }

    /// <summary>What a line that such a run said tells of how far it is: the file it is at, from nought on, of how many, and its path. Null for any other line.</summary>
    internal static (int At, int Count, string Path)? Read(string line)
    {
        var told = line.IndexOf(Told, StringComparison.Ordinal);
        if (told < 0) return null;
        var said = line[(told + Told.Length)..];
        var (of, named) = (said.IndexOf(Of, StringComparison.Ordinal), said.IndexOf(Named, StringComparison.Ordinal));
        return of > 0 && named > of && int.TryParse(said[..of], out var at) && int.TryParse(said[(of + Of.Length)..named], out var count) ? (at - 1, count, said[(named + Named.Length)..]) : null;
    }

    private static void Draw(GameApplication application, string scene)
    {
        application.SetState(new Showing());
        var files = application.Preload(scene);
        while (!files.Finished && application.RunFrame()) { }
        try
        {
            Scene.Load(application.State!.World, application.Files.ReadBytes(scene),
                new SceneLoadOptions { Files = application.Files, Resources = application.Resources, WithoutCode = true, Problems = [] }, scene);
            for (var frame = 0; frame < FramesAScene && application.RunFrame(); frame++) { }
            foreach (var readier in application.SceneReadiers) readier.MakeAhead();
        }
        catch (Exception problem) when (problem is SceneException or IOException or FormatException)
        {
            Log.Warning($"{scene} could not be drawn in advance. What only this scene needs is prepared while the game runs: {problem.Message}");
        }
        files.LetGo();
    }

    /// <summary>The game's scenes, the one it starts in first.</summary>
    private static List<string> ScenesOf(GameApplication application)
    {
        var first = application.MainScene is { } main ? application.Files.Assets.PathOf(main) ?? main : null;
        var all = application.Files.Assets.List().Select(asset => Files.GameFiles.ProjectScheme + asset.Path)
            .Where(path => SceneEndings.Contains(Path.GetExtension(path)) && IsScene(application, path));
        return [.. (first is null ? all : all.Prepend(first)).Distinct()];
    }

    private static bool IsScene(GameApplication application, string path) =>
        application.Files.TryReadBytes(path, out var text) && text.AsSpan().IndexOf(Encoding.UTF8.GetBytes($"\"{Scene.Header}\"")) >= 0;
}
