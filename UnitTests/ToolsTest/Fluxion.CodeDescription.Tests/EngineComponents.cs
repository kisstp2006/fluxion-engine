// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Diagnostics;

/// <summary>Every component of every engine module, by its name: read, written, its defaults, and what is said of its
/// fields.</summary>
internal static class EngineComponents
{
    public static void Run()
    {
        using var world = new GameWorld();
        foreach (var component in SceneComponents.All)
        {
            var text = SceneParts.Defaults(component.Name);
            using var defaults = JsonDocument.Parse(text);
            Program.Check(defaults.RootElement.EnumerateObject().Select(field => field.Name).SequenceEqual(component.Fields.SelectMany(field => field.Name.Split(", "))),
                          $"{component.Name}'s defaults name each of its fields, in order: {text}");
            var entity = world.Spawn();
            SceneParts.Set(entity, component.Name, "{}");
            var given = SceneParts.Get(entity, component.Name)!;
            SceneParts.Set(entity, component.Name, given);
            Program.Check(SceneParts.Get(entity, component.Name) == given, $"{component.Name} given back what it gave is as it was: {given}");
            FieldByField(world, component, defaults.RootElement, given);
        }
        Program.Check(Log.ErrorCount + Log.WarningCount == 0, "nothing is wrong with any of them");
    }

    /// <summary>Each field given its default alone changes nothing: a text beside the component is kept though it is empty.
    /// A default no scene may give, such as an endless number or a mesh of none, is written as null.</summary>
    private static void FieldByField(GameWorld world, SceneComponent component, JsonElement defaults, string given)
    {
        foreach (var field in defaults.EnumerateObject())
        {
            if (field.Value.ValueKind == JsonValueKind.Null) continue;
            var entity = world.Spawn();
            var alone = $$"""{"{{field.Name}}":{{field.Value.GetRawText()}}}""";
            SceneParts.Set(entity, component.Name, alone);
            var after = SceneParts.Get(entity, component.Name);
            Program.Check(after == given || after == alone, $"{component.Name}.{field.Name} given its default is as without it: {after}");
        }
    }
}
