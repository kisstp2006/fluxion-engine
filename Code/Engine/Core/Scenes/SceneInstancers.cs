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
    /// <summary>Makes the entities of the file at a path under <paramref name="root"/>, which is there and may be on its
    /// own, and gives the root what the file says of it. Each step makes an entity or a few, whole, and says how much of the
    /// file is made, nought to one; throws saying why it cannot.</summary>
    public delegate IEnumerable<float> Make(GameWorld world, ResourceManager resources, string path, Entity root);

    private const char PathSeparator = '/', NumberMark = '#';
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
    /// the instance <paramref name="instance"/>. Of children with one name the second is <c>Lamp#2</c>, and so on, and a
    /// child with none is a number alone, <c>#1</c>.</summary>
    public static Fluxion.Id.Uuid UuidOf(Fluxion.Id.Uuid instance, string path) =>
        Fluxion.Id.Uuid.FromName(instance, System.Text.Encoding.UTF8.GetBytes(path));

    /// <summary>What a child is called in the path of <see cref="UuidOf"/>; <paramref name="taken"/> has the names of the
    /// children before it.</summary>
    public static string StepOf(string? name, HashSet<string> taken)
    {
        name ??= "";
        if (name.Length > 0 && taken.Add(name)) return name;
        for (var number = name.Length > 0 ? 2 : 1; ; number++)
            if ($"{name}{NumberMark}{number}" is var numbered && taken.Add(numbered)) return numbered;
    }

    /// <summary>The path of what is called <paramref name="step"/> under what is at <paramref name="path"/>, which is empty for the root.</summary>
    public static string Join(string path, string step) => path.Length == 0 ? step : $"{path}{PathSeparator}{step}";
}
