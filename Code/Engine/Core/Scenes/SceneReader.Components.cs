// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Ecs;
using GameEntity = Fluxion.Core.World.Entity;

namespace Fluxion.Core.Scenes;

// The components of an entity. One that needs a plugin which is off is kept as it is written, as one is that no code here has.
public sealed partial class SceneReader
{
    /// <summary>Whether what is read is a component, which is kept whole where any of its fields needs a plugin that is off.</summary>
    private bool _readsComponent;

    /// <summary>Says that <paramref name="key"/> names what a plugin's service gives out, and that this world is without the service as its plugin is off.
    /// It is no fault of the scene: the component is not put on its entity, its text is kept and written back as it was, and the log says so once. A script
    /// is there all the same, and has what it has without the field.</summary>
    /// <param name="missing">What the world is without: <c>this world has no sound, as the Audio plugin is off</c>.</param>
    [DoesNotReturn]
    public void FailWithoutService(string key, string missing) =>
        throw new SceneException($"{Where(key)}: {missing}") { Place = PlaceOf(key), Reason = missing, IsWithoutService = true };

    private void ReadComponent(SceneComponent component, EntityId entity, ref Utf8JsonReader json, bool isInstance)
    {
        World.TryGetModule<SceneKept>(out var kept);
        if (isInstance && kept?.TextOf(entity, component.Name) is not null)
        {
            // What the instance's own scene says of it is text, and so is what this one says over that.
            kept.Keep(entity, component.Name, RawText(ref json), over: true);
            return;
        }
        var whole = json;
        (_component, _readsComponent) = (component.Name, true);
        try
        {
            component.Read(this, entity, ref json, isInstance);
            if (ReadsAgain) kept?.Drop(entity, component.Name);
        }
        catch (SceneException missing) when (missing.IsWithoutService)
        {
            json = whole;
            KeepAsText(component, entity, RawText(ref json), isInstance);
            if (ListsProblems) AddProblem(missing.Place!, missing.Reason, SceneProblemKind.UnknownComponent);
            else if (World.Module<SceneKept>().IsNews(component.Name)) Log.Warning($"{missing.Message}. {component.Name} does nothing here, on this entity and on others, and is kept as it is written");
        }
        finally
        {
            _readsComponent = false;
        }
        _component = "";
    }

    /// <summary>Keeps a component's text in its place. On an instance whose own scene had put it on, that is its text first.</summary>
    private void KeepAsText(SceneComponent component, EntityId entity, string json, bool isInstance)
    {
        var kept = World.ModuleOrAdd<SceneKept>();
        if (component.IsEnabled(World.Entities, entity) is not null)
        {
            if (isInstance) kept.Keep(entity, component.Name, SceneParts.Get(new GameEntity(World, entity), component.Name, new SceneSaveOptions { Indent = 0, Resources = _options.Resources })!);
            component.Remove(World.Entities, entity);
        }
        component.Beside?.Forget(World, entity);
        kept.Keep(entity, component.Name, json, over: isInstance);
    }
}
