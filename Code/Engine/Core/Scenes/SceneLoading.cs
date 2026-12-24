// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Scenes;

/// <summary>A scene on its way in the background: what <see cref="Application.GameState.LoadSceneAsync"/> gives, for a
/// loading screen to show. The files the scene names are read on the loading threads, the application's
/// <see cref="Application.GameApplication.SceneReadiers"/> take in what they hold, and then its entities are made, all of it a little a
/// frame. The state has it whole or not at all: until the last of it is made, none of it runs, is drawn or is found.</summary>
public sealed class SceneLoading
{
    private const double DefaultReadyingMilliseconds = 8;

    private readonly SceneOpening? _opening;

    internal SceneLoading(GameWorld world, GameFiles files, ResourceManager resources, string path, EntityId parent, IReadOnlyList<ISceneReadier> readiers)
    {
        Path = path;
        try
        {
            var scene = files.ReadBytes(path);
            _opening = SceneReader.Open(world, scene, OptionsOf(files, resources, parent, readiers), path,
                new FilesOnTheirWay(new SceneFiles(scene, files, resources, leavesLayers: true), readiers));
        }
        catch (Exception failure)
        {
            Fail(failure);
        }
    }

    public string Path { get; }

    /// <summary>How long each frame may take in what has been read and make entities, for all the scenes on their way: longer opens a scene
    /// sooner, and shorter draws the loading screen more often.</summary>
    public static TimeSpan ReadyingTime { get; set; } = TimeSpan.FromMilliseconds(DefaultReadyingMilliseconds);

    /// <summary>How much of the scene is done, its files and its entities, nought to one.</summary>
    public float Progress => Finished ? 1 : _opening!.Progress;

    /// <summary>The file a loading screen can say it waits for; null when all are read.</summary>
    public string? CurrentFile => Finished ? null : _opening!.Current;

    /// <summary>Whether the scene is open, or could not be: <see cref="Error"/> says which.</summary>
    public bool Finished { get; private set; }

    /// <summary>Why the scene could not be opened; null for one that was, or is still on its way. A file of its that
    /// cannot be read does not stop it, as with <see cref="Application.GameState.LoadScene"/>.</summary>
    public string? Error { get; private set; }

    /// <summary>The roots the scene made; empty until it is open.</summary>
    public IReadOnlyList<Entity> Roots { get; private set; } = [];

    /// <summary>Goes on with it for about <paramref name="time"/>: whether it is open, or cannot be.</summary>
    internal bool Continue(TimeSpan time)
    {
        if (Finished) return true;
        try
        {
            if (!_opening!.Continue(time)) return false;
            Roots = _opening.Roots;
            Finished = true;
        }
        catch (Exception failure)
        {
            Fail(failure);
        }
        return true;
    }

    /// <summary>The state it was for was left: nothing of it stays.</summary>
    internal void LetGo() => _opening?.Dispose();

    /// <summary>How a game opens its scenes: the layers are made when a viewpoint is near.</summary>
    internal static SceneLoadOptions OptionsOf(GameFiles files, ResourceManager resources, EntityId parent, IReadOnlyList<ISceneReadier> readiers) =>
        new() { Files = files, Resources = resources, Parent = parent, LayersByDistance = true, Readiers = readiers };

    private void Fail(Exception failure)
    {
        Error = failure.Message;
        Finished = true;
        Log.Error(failure.Message.Contains(Path, StringComparison.Ordinal) ? failure.Message : $"{Path}: {failure.Message}");
    }
}
