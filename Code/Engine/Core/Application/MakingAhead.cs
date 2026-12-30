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

    /// <summary>The state each scene is drawn in.</summary>
    internal sealed class Showing : GameState;

    public static void Run(GameApplication application)
    {
        var scenes = ScenesOf(application);
        for (var at = 0; at < scenes.Count; at++)
        {
            Log.Info($"Preparing scene {at + 1} of {scenes.Count}: {scenes[at]}");
            Draw(application, scenes[at]);
        }
        // What code brings into a scene as it is played, which no scene names.
        application.SetState(new Showing());
        foreach (var asset in application.Files.Assets.List())
        {
            var path = Files.GameFiles.ProjectScheme + asset.Path;
            if (scenes.Contains(path) || application.Resources.LoadFile(path, component: "") is not { } file) continue;
            while (!file.Finished && application.RunFrame()) { }
            file.LetGo(onlyIfShared: false);
        }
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
