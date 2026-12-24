// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json.Nodes;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Core.Scenes;

// A scene is written whole while some of its layers are away: they are written as they were read, and so are the links into them.
public sealed partial class SceneWriter
{
    private SceneLayers? _layers;
    /// <summary>What the templates have the resources hold, for as long as they are there.</summary>
    private readonly HeldResources _held = new();

    /// <summary>Writes a layer that is away: what was read of it, with what is new of the entity that is there.</summary>
    private void WriteAway(EntityId entity, bool writeParent, LoadedLayer layer)
    {
        var (tree, text) = (World.Tree, Parsed(layer.Text).AsObject());
        text[Scene.UuidKey] = UuidInFile(entity).ToString();
        if (!writeParent) text.Remove(Scene.ParentKey);
        else text[Scene.ParentKey] = UuidInFile(tree.ParentOf(entity)).ToString();
        if (tree.NameOf(entity) is { } name) text[Scene.NameKey] = name;
        if (layer.State != LayerState.Making && tree.IsEnabled(entity) != layer.WasOn) text[Scene.EnabledKey] = tree.IsEnabled(entity);
        foreach (var (component, json) in SceneLayers.MovedPlacesOf(layer)) text[component] = Parsed(json);
        text.WriteTo(Json);
    }

    /// <summary>Writes the entities that hang in layers which are away, as they were read.</summary>
    private void WriteHungAway()
    {
        foreach (var hung in _layers?.HungAway ?? [])
        {
            var parent = World.Tree.FindUuid(hung.Parent);
            if (!_options.Root.IsNone && (parent.IsNone || parent != _options.Root && !World.Tree.IsDescendantOf(parent, _options.Root))) continue;
            foreach (var entity in Parsed($"[{hung.Text}]").AsArray()) WriteNode(entity);
        }
    }

    private bool HasEmptyLinks(EntityId entity, string? component, Script? script) => _layers?.EmptyLinksOf(entity, component, script).Any() == true;

    /// <summary>Puts the links into <paramref name="fields"/> that are empty until a layer comes, as their scene has them; one that
    /// an instance's own file has is what <paramref name="before"/> has.</summary>
    private JsonNode Filled(JsonNode fields, EntityId entity, string? component, Script? script, JsonObject? before = null)
    {
        foreach (var link in _layers?.EmptyLinksOf(entity, component, script) ?? [])
        {
            var value = link.Scope.Instance is null ? Parsed($"{{{link.Field}}}")[link.Key] : before?[link.Key];
            fields[link.Key] = value?.DeepClone();
        }
        return fields;
    }
}
