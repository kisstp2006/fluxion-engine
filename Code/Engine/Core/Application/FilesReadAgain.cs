// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;

namespace Fluxion.Core.Application;

/// <summary>Files of the project that were changed beside a running game, which reads them again while it runs: for who follows the project for it, as an editor
/// or <c>fluxion run</c>. A scene is not read again, as the game has its own of it by now.
/// <code>
/// var again = new FilesReadAgain(application, ["res://art/hero.png", "res://levels/one.json"]);
/// // some frames later, on the game's thread:
/// if (again.Outcome.IsDone) Log.Info($"{again.Outcome.Read.Count} files reloaded, {again.Loaded.Count} already loaded.");
/// </code></summary>
public sealed class FilesReadAgain
{
    /// <summary>To be made on the game's thread.</summary>
    /// <param name="paths">As <c>res://</c> paths.</param>
    public FilesReadAgain(GameApplication application, IReadOnlyCollection<string> paths)
    {
        ArgumentNullException.ThrowIfNull(application);
        if (application.State is { WorldIfActive: { } world } state)
        {
            var assets = application.Files.Assets;
            var loaded = state.LoadedScenes.Select(scene => assets.PathOf(scene) ?? scene).ToHashSet(StringComparer.Ordinal);
            Loaded = [.. paths.Where(loaded.Contains)];
            if (world.TryGetModule<SceneKept>(out var kept)) Placed = [.. paths.Where(kept.InstancedFiles().Contains)];
        }
        Outcome = application.Resources.Reload(paths);
    }

    /// <summary>What became of all but the scenes.</summary>
    public ReloadOutcome Outcome { get; }

    /// <summary>Those of the scenes that run: they go on as they were loaded.</summary>
    public IReadOnlyList<string> Loaded { get; } = [];

    /// <summary>Those that things of the world were made of, as prefabs: what is there stays as it is, and what is made from now on is as the file is.</summary>
    public IReadOnlyList<string> Placed { get; } = [];
}
