// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Core.World;

namespace Fluxion.Core.Scenes;

/// <summary>Files that are no scenes and are made instances of in one all the same: a model's, which the plugin that
/// reads models puts together as entities. A scene's entity naming one as its <c>instance</c> is its root, and each
/// entity under it has a UUID made of the instance's and its path from the root, the same each time.
/// <code>{ "uuid": "…", "name": "Desk", "instance": "uid://…", "Transform3D": { "position": { "x": 2 } } }</code></summary>
public sealed class SceneInstancers : WorldModule
{
    /// <summary>Makes the entities of the file at a path and gives their root; throws saying why it cannot.</summary>
    public delegate Entity Make(GameWorld world, ResourceManager resources, string path);

    private readonly Dictionary<string, Make> _byExtension = new(StringComparer.OrdinalIgnoreCase);

    protected override void Initialize() { }

    /// <summary>Has <paramref name="make"/> make the instances of files ending in <paramref name="extension"/>,
    /// <c>.glb</c>.</summary>
    public void Add(string extension, Make make)
    {
        ArgumentException.ThrowIfNullOrEmpty(extension);
        ArgumentNullException.ThrowIfNull(make);
        _byExtension[extension] = make;
    }

    internal Make? For(string path) => _byExtension.GetValueOrDefault(Path.GetExtension(path));

    /// <summary>The UUID of what is at <paramref name="path"/> (its entities' names joined by '/') under the root of
    /// the instance <paramref name="instance"/>.</summary>
    public static Fluxion.Id.Uuid UuidOf(Fluxion.Id.Uuid instance, string path) =>
        Fluxion.Id.Uuid.FromName(instance, System.Text.Encoding.UTF8.GetBytes(path));
}
