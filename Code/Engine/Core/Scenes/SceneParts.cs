// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Text;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Scenes;

/// <summary>One component of an entity as its part of a scene's JSON, by its name: what a tool reads and writes, which
/// knows a component by its name alone.
/// <code>
/// var before = SceneParts.Get(lamp, "SpotLight3D");           // {"color":[1,0.9,0.8],"intensity":900}
/// SceneParts.Set(lamp, "SpotLight3D", """{ "intensity": 400 }""");
/// </code>
/// A name no component here has is an <see cref="ArgumentException"/>.</summary>
public static class SceneParts
{
    /// <summary>The entity's component as a scene has it, without the fields that hold their defaults, on one line unless
    /// <paramref name="options"/> say otherwise; one that is kept as its text, as its plugin is off, as it was written. Null when it has none.</summary>
    public static string? Get(Entity entity, string component, SceneSaveOptions? options = null)
    {
        var part = Known(component);
        if (part.IsEnabled(entity.World.Entities, entity.Id) is not { } on) return KeptText(entity, part);
        return Written(entity.World, options, writesAll: false, writer => part.Write(writer, entity.Id, disabled: !on));
    }

    /// <summary>The names of the components an entity has, those switched off too: also of one inside an instance, of which no scene's text
    /// tells. One that is kept as its text does nothing there, and is not among them.</summary>
    public static IReadOnlyList<string> On(Entity entity)
    {
        var names = new List<string>();
        if (!entity.IsAlive) return names;
        foreach (var part in SceneComponents.All)
            if (part.IsEnabled(entity.World.Entities, entity.Id) is not null) names.Add(part.Name);
        return names;
    }

    /// <summary>Whether an entity has a component, on or off or kept as its text, by the name scenes have for it.</summary>
    public static bool Has(Entity entity, string component) =>
        entity.IsAlive && SceneComponents.Find(component) is { } part && (part.IsEnabled(entity.World.Entities, entity.Id) is not null || KeptText(entity, part) is not null);

    /// <summary>All that an entity has, as the object a scene would have for it if it stood there by itself: its name, whether it is on, its
    /// groups, each component with all its fields, its scripts and what is kept beside them. What an instance is made of is told so, as no
    /// scene's text has it. A script kept as its text names others as its own file does.</summary>
    /// <param name="options">With the resource manager where a component may hold a resource.</param>
    public static string All(Entity entity, SceneSaveOptions? options = null)
    {
        if (!entity.IsAlive) throw new ArgumentException("the entity is not alive", nameof(entity));
        return Written(entity.World, options, writesAll: false, writer => writer.WriteAllOf(entity.Id));
    }

    /// <summary>As <see cref="Get"/>, with every field, and whether it is switched on.</summary>
    internal static string? GetAll(Entity entity, string component)
    {
        var part = Known(component);
        return part.IsEnabled(entity.World.Entities, entity.Id) is null ? null : Written(entity.World, null, writesAll: true, writer => part.WriteAll(writer, entity.Id));
    }

    /// <summary>Gives the entity's component the fields in <paramref name="json"/>, and leaves its others as they are; an
    /// entity that has none is given one, its others at their defaults. A wrong value is a <see cref="SceneException"/>
    /// that says where, and changes no field of the component. One that needs a plugin which is off is kept as its text, as in a scene.</summary>
    public static void Set(Entity entity, string component, string json, SceneLoadOptions? options = null)
    {
        var part = Known(component);
        var beside = part.Beside;
        // Fields beside the component are written as they are read, so what they were is needed where a later one is wrong.
        var before = beside is null ? "" : Written(entity.World, null, writesAll: false, writer =>
        {
            writer.Json.WriteStartObject();
            beside.Write(writer, entity.Id);
            writer.Json.WriteEndObject();
        });
        if (part.IsEnabled(entity.World.Entities, entity.Id) is null) beside?.Forget(entity.World, entity.Id);
        try
        {
            SceneReader.ReadPart(entity, part, Encoding.UTF8.GetBytes(json), options ?? new SceneLoadOptions());
        }
        catch when (beside is not null)
        {
            beside.Forget(entity.World, entity.Id);
            SceneReader.ReadBeside(entity, beside, Encoding.UTF8.GetBytes(before));
            throw;
        }
    }

    /// <summary>Takes the component off the entity, one that is kept as its text too: whether it had one.</summary>
    public static bool Remove(Entity entity, string component)
    {
        var part = Known(component);
        if (part.IsEnabled(entity.World.Entities, entity.Id) is null) return entity.World.TryGetModule<SceneKept>(out var kept) && kept.Drop(entity.Id, part.Name);
        part.Remove(entity.World.Entities, entity.Id);
        part.Beside?.Forget(entity.World, entity.Id);
        return true;
    }

    /// <summary>Switches the entity's component on or off, one that is kept as its text there; it keeps its fields.</summary>
    public static void SetEnabled(Entity entity, string component, bool on)
    {
        var part = Known(component);
        var entities = entity.World.Entities;
        if (part.IsEnabled(entities, entity.Id) is not null) part.SetEnabled(entities, entity.Id, on);
        else if (KeptText(entity, part) is not { } text) throw new InvalidOperationException($"the entity has no {component} to switch {(on ? "on" : "off")}");
        else if (SceneText.IsOn(text) != on) entity.World.Module<SceneKept>().Keep(entity.Id, part.Name, $$"""{"{{Scene.EnabledKey}}":{{(on ? "true" : "false")}}}""", over: true);
    }

    private static string? KeptText(Entity entity, SceneComponent part) => entity.World.TryGetModule<SceneKept>(out var kept) ? kept.TextOf(entity.Id, part.Name) : null;

    /// <summary>Every field of a component with its default.</summary>
    public static string Defaults(string component)
    {
        using var nowhere = new GameWorld();
        return Defaults(Known(component), nowhere);
    }

    /// <summary>As <see cref="Defaults(string)"/>, for a tool that asks for many: <paramref name="nowhere"/> is any
    /// world, and is not changed.</summary>
    public static string Defaults(SceneComponent component, GameWorld nowhere) => Written(nowhere, null, writesAll: true, component.WriteDefaults);

    /// <summary>Every field of a script, those that hold their defaults too: a new one's are its defaults.</summary>
    public static string AllOf(Script script, GameWorld nowhere) => Written(nowhere, null, writesAll: true, writer =>
    {
        writer.Json.WriteStartObject();
        script.ScriptType.WriteAll(writer, script);
        if (script is IScriptVariables own) own.WriteVariables(writer);
        writer.Json.WriteEndObject();
    });

    /// <summary>What a new script like this one holds: every field, and what it keeps beside them, as a graph its variables. Of one whose type nothing can make, only the latter.</summary>
    public static string StandardOf(Script script) => Written(script.World, null, writesAll: true, writer =>
    {
        writer.Json.WriteStartObject();
        if (script.ScriptType is { CanCreate: true } type) type.WriteAll(writer, type.Create());
        if (script is IScriptVariables own) own.WriteStandards(writer);
        writer.Json.WriteEndObject();
    });

    /// <summary>Gives a script the fields in <paramref name="json"/> and leaves its others. A wrong value is a
    /// <see cref="SceneException"/> that says where; the fields before it are given then.</summary>
    public static void Give(Script script, string json, GameWorld world, SceneLoadOptions? options = null) => SceneReader.ReadFields(world, script, Encoding.UTF8.GetBytes(json), options);

    private static SceneComponent Known(string component) =>
        SceneComponents.Find(component) ?? throw new ArgumentException($"no component here is called \"{component}\"", nameof(component));

    private static string Written(GameWorld world, SceneSaveOptions? options, bool writesAll, Action<SceneWriter> write)
    {
        var text = new ArrayBufferWriter<byte>();
        var writer = new SceneWriter(world, text, options ?? new SceneSaveOptions { Indent = 0 }) { WritesAll = writesAll };
        write(writer);
        writer.Json.Flush();
        return Encoding.UTF8.GetString(text.WrittenSpan);
    }
}
