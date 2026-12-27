// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Text;
using Fluxion.Core.World;

namespace Fluxion.Core.Scenes;

/// <summary>Tells what things of a running world have, for a tool that shows it while the world runs. Asked often, it takes no memory for as long as
/// a thing stays as it is.
/// <code>
/// var watch = new EntityWatch(world, resources);
/// byte[]? seen = null;
/// // a few times a second:
/// if (watch.HasChanged(lamp, ref seen)) Show(watch.All(lamp));
/// </code></summary>
public sealed class EntityWatch
{
    private readonly ArrayBufferWriter<byte> _all = new();
    private readonly SceneWriter _writer;

    /// <param name="resources">What tells the asset of each resource that a component holds.</param>
    public EntityWatch(GameWorld world, Resources.ResourceManager? resources = null) =>
        _writer = new(world, _all, new SceneSaveOptions { Indent = 0, Resources = resources }) { TellsAllScripts = true };

    /// <summary>Whether the entity has something else than when it was asked for before.</summary>
    /// <param name="seen">What it had then, kept by the caller for each entity; null the first time.</param>
    public bool HasChanged(Entity entity, ref byte[]? seen)
    {
        var look = _writer.LookOf(entity.Id);
        if (seen is not null && look.SequenceEqual(seen)) return false;
        // Of the same length often, as when a thing turns round: the room for it is used again.
        if (seen?.Length != look.Length) seen = new byte[look.Length];
        look.CopyTo(seen);
        return true;
    }

    /// <summary>All the entity has, as <see cref="SceneParts.All"/> tells it, and its scripts too that no scene could make.</summary>
    public string All(Entity entity)
    {
        _all.ResetWrittenCount();
        _writer.Json.Reset();
        _writer.WriteAllOf(entity.Id);
        _writer.Json.Flush();
        return Encoding.UTF8.GetString(_all.WrittenSpan);
    }
}
