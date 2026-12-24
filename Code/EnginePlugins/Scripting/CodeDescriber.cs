// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Scripting;

/// <summary>Describes the components and scripts of the code loaded now. A script's defaults are a new one's, so one of
/// each is made: <paramref name="making"/> is told its name first, for whoever waits to know which never came back, and
/// one named in <paramref name="faults"/> is not made again.</summary>
internal sealed class CodeDescriber(Action<string>? making = null, IReadOnlyDictionary<string, string>? faults = null)
{
    private const string Reflects = "A description is made of code loaded at run time, which only a build run by the JIT does.";
    private const string TakesArguments = "each of its constructors takes arguments, so a scene cannot make one";
    /// <summary>What a component's own field and a script's fields are inside of: more than any the generators take.</summary>
    private const int MostNesting = 8;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly IReadOnlyDictionary<string, string> NoHints = new Dictionary<string, string>();

    /// <summary>Every component and script a scene can name, by name.</summary>
    public List<PartDescription> Describe()
    {
        // The components are described first: none of the game's code runs for them.
        using var nowhere = new GameWorld();
        var parts = new List<PartDescription>();
        foreach (var component in SceneComponents.All) parts.Add(Describe(component, nowhere));
        foreach (var script in ScriptTypes.All)
            if (!script.Type.IsAbstract) parts.Add(Describe(script, nowhere));
        parts.Sort(static (first, second) => string.CompareOrdinal(first.Name, second.Name));
        return parts;
    }

    /// <summary>Makes one of each of these scripts, for whoever waits to know which come back.</summary>
    public void Try(IEnumerable<string> scripts)
    {
        using var nowhere = new GameWorld();
        foreach (var name in scripts)
            if (ScriptTypes.Find(name) is { } script) Describe(script, nowhere);
    }

    private static PartDescription Describe(SceneComponent component, GameWorld nowhere)
    {
        var snakeCase = component.Type.GetCustomAttribute<ComponentAttribute>()?.SnakeCaseFields == true;
        using var defaults = JsonDocument.Parse(SceneParts.Defaults(component, nowhere));
        var fields = component.Fields.Select(field => Describe(field.Name, field.Member, field.Type, field.Hints, defaults.RootElement, snakeCase)).ToList();
        return Part(component.Name, component.Type, component.Hints, fields, null);
    }

    private PartDescription Describe(ScriptType script, GameWorld nowhere)
    {
        var fault = faults?.GetValueOrDefault(script.Name) ?? (script.CanCreate ? null : TakesArguments);
        JsonDocument? defaults = null;
        if (fault is null)
        {
            making?.Invoke(script.Name);
            try
            {
                defaults = JsonDocument.Parse(SceneParts.AllOf(script.Create(), nowhere));
            }
            catch (Exception thrown)
            {
                var cause = thrown.GetBaseException();
                fault = $"its constructor threw {cause.GetType().Name}: {cause.Message}";
            }
        }
        using (defaults)
        {
            var fields = script.Fields.Select(field => Describe(field.Name, field.Member, field.ValueType, field.Hints, defaults?.RootElement, snakeCase: false)).ToList();
            return Part(script.Name, script.Type, script.Hints, fields, fault) with { IsScript = true, Hears = HeardBy(script.Type), Raises = RaisedBy(script.Type) };
        }
    }

    private static PartDescription Part(string name, Type type, FieldHints hints, List<FieldDescription> fields, string? fault) =>
        new(name, IsScript: false, type.IsCollectible, hints.Doc, hints.Get<CategoryAttribute>()?.Category, FormerNamesOf(hints), fields, [], [], fault);

    private static FieldDescription Describe(string key, string member, Type type, FieldHints hints, JsonElement? owner, bool snakeCase, int depth = 0)
    {
        var given = DefaultOf(key, owner);
        var shape = ShapeOf(type);
        var item = shape == FieldShape.List && depth < MostNesting ? ItemOf(type) : null;
        return new(key, member, shape, TypeOf(shape, type), given?.Text, hints.Doc, ChoicesOf(type), HintsOf(hints), FormerNamesOf(hints),
            shape == FieldShape.Group && depth < MostNesting ? FieldsOf(type, given?.Value, snakeCase, depth + 1) : [],
            item is null ? null : Describe("", "", item, FieldHints.None, null, snakeCase, depth + 1));
    }

    /// <summary>The JSON a field's default is, out of its owner's; of several keys, an object of them.</summary>
    private static (string Text, JsonElement Value)? DefaultOf(string key, JsonElement? owner)
    {
        if (owner is not { ValueKind: JsonValueKind.Object } object_) return null;
        if (object_.TryGetProperty(key, out var value)) return (value.GetRawText(), value);
        var keys = key.Split(", ").Where(part => object_.TryGetProperty(part, out _)).ToList();
        return keys.Count == 0 ? null : ("{" + string.Join(",", keys.Select(part => $"\"{part}\":{object_.GetProperty(part).GetRawText()}")) + "}", object_);
    }

    private static FieldShape ShapeOf(Type type)
    {
        if (type.IsEnum) return type.IsDefined(typeof(FlagsAttribute)) ? FieldShape.Flags : FieldShape.Choice;
        if (type == typeof(bool)) return FieldShape.Switch;
        if (type == typeof(float) || type == typeof(double)) return FieldShape.Number;
        if (type.IsPrimitive && type != typeof(char)) return FieldShape.Whole;
        if (type == typeof(string)) return FieldShape.Text;
        if (type == typeof(Vector2) || type == typeof(Vector3) || type == typeof(Vector4)) return FieldShape.Vector;
        if (type == typeof(Quaternion)) return FieldShape.Turn;
        if (type == typeof(Color)) return FieldShape.Colour;
        if (type == typeof(EntityId) || type == typeof(Core.World.Entity)) return FieldShape.Entity;
        if (type == typeof(AssetId) || ResourceOf(type) is not null) return FieldShape.Asset;
        if (NamesAsset(type) is { } asset) return asset ? FieldShape.Asset : FieldShape.Text;
        if (ItemOf(type) is { } item) return type.IsValueType && item == typeof(byte) ? FieldShape.Text : FieldShape.List;
        return type.IsValueType && !type.IsPrimitive ? FieldShape.Group : FieldShape.Other;
    }

    /// <summary>What a list holds, or an array of a fixed length inside a component; null for what is neither.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = Reflects)]
    private static Type? ItemOf(Type type) =>
        type.IsArray ? type.GetElementType()
        : type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>) ? type.GetGenericArguments()[0]
        : type.IsDefined(typeof(InlineArrayAttribute)) ? type.GetFields(Instance)[0].FieldType
        : null;

    private static Type? ResourceOf(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Handle<>) ? type.GetGenericArguments()[0] : null;

    /// <summary>Whether what a plugin names in a scene is an asset; null for a type of no such names.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = Reflects)]
    [UnconditionalSuppressMessage("Trimming", "IL2060", Justification = Reflects)]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = Reflects)]
    private static bool? NamesAsset(Type type)
    {
        if (!type.GetInterfaces().Any(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(ISceneNamed<>))) return null;
        return (bool)new Func<bool>(NamesAsset<AnyNamed>).Method.GetGenericMethodDefinition().MakeGenericMethod(type).Invoke(null, null)!;
    }

    private static bool NamesAsset<T>() where T : struct, ISceneNamed<T> => T.NamesAsset;

    /// <summary>What stands for any such type where the compiler wants one.</summary>
    private readonly struct AnyNamed : ISceneNamed<AnyNamed>
    {
        static AnyNamed ISceneNamed<AnyNamed>.Read(SceneReader reader, ref Utf8JsonReader json, string key) => default;
        static void ISceneNamed<AnyNamed>.Write(SceneWriter writer, AnyNamed value) => writer.TextValue(null);
    }

    private static string? TypeOf(FieldShape shape, Type type) => shape switch
    {
        FieldShape.List => null,
        FieldShape.Asset when ResourceOf(type) is { } resource => NameOf(resource),
        _ => NameOf(type),
    };

    /// <summary>A struct's fields, as the generators find them: all it has, however private, a hidden one under its
    /// property's name.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = Reflects)]
    private static List<FieldDescription> FieldsOf(Type type, JsonElement? defaults, bool snakeCase, int depth)
    {
        var fields = new List<FieldDescription>();
        foreach (var field in type.GetFields(Instance))
        {
            var name = field.Name.StartsWith('<') ? field.Name[1..field.Name.IndexOf('>')] : field.Name;
            MemberInfo said = field.Name.StartsWith('<') && type.GetProperty(name, Instance) is { } property ? property : field;
            var key = said.GetCustomAttribute<SavedAsAttribute>() is { } saved && snakeCase ? string.Join(", ", saved.Names) : snakeCase ? SnakeCase(name) : name;
            var hints = new FieldHints(null, [.. said.GetCustomAttributes().Where(hint => hint is FieldHintAttribute or FormerNameAttribute || hint.GetType().Namespace == typeof(CategoryAttribute).Namespace)]);
            fields.Add(Describe(key, name, field.FieldType, hints, defaults, snakeCase, depth));
        }
        return fields;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = Reflects)]
    private static IReadOnlyList<ChoiceDescription> ChoicesOf(Type type)
    {
        if (!type.IsEnum) return [];
        var choices = new List<ChoiceDescription>();
        foreach (var member in type.GetFields(BindingFlags.Static | BindingFlags.Public))
        {
            var number = member.GetRawConstantValue()!;
            var value = number is ulong large ? unchecked((long)large) : Convert.ToInt64(number, CultureInfo.InvariantCulture);
            choices.Add(new(SnakeCase(member.Name), value, member.GetCustomAttribute<FormerNameAttribute>()?.Names ?? []));
        }
        return choices;
    }

    private static IReadOnlyList<string> FormerNamesOf(FieldHints hints) => hints.Get<FormerNameAttribute>()?.Names ?? [];

    /// <summary>Each hint by its attribute's name: the value of its one property, or each of several after a dot.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = Reflects)]
    private static IReadOnlyDictionary<string, string> HintsOf(FieldHints hints)
    {
        if (hints.All.Count == 0) return NoHints;
        const string Ending = "Attribute";
        var said = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var hint in hints.All)
        {
            if (hint is FormerNameAttribute) continue;
            var type = hint.GetType();
            var name = CamelCase(type.Name.EndsWith(Ending, StringComparison.Ordinal) ? type.Name[..^Ending.Length] : type.Name);
            var properties = type.GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(property => property.Name != nameof(Attribute.TypeId)).ToList();
            if (properties.Count == 0) said[name] = "true";
            foreach (var property in properties)
                if (property.GetValue(hint) is { } value) said[properties.Count == 1 ? name : $"{name}.{CamelCase(property.Name)}"] = TextOf(value);
        }
        return said;
    }

    private static string TextOf(object value) => value switch
    {
        bool switched => switched ? "true" : "false",
        IEnumerable<string> list => string.Join(",", list),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
    };

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = Reflects)]
    private static List<string> HeardBy(Type script) =>
        [.. script.GetInterfaces().Where(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IHears<>))
            .Select(contract => ShortNameOf(contract.GetGenericArguments()[0])).Order(StringComparer.Ordinal)];

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = Reflects)]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = Reflects)]
    private static List<EventDescription> RaisedBy(Type script) =>
        [.. script.GetEvents(BindingFlags.Instance | BindingFlags.Public).Where(raised => raised.EventHandlerType is not null)
            .Select(raised => new EventDescription(raised.Name, [.. raised.EventHandlerType!.GetMethod("Invoke")!.GetParameters().Select(parameter => NameOf(parameter.ParameterType))]))
            .OrderBy(raised => raised.Name, StringComparer.Ordinal)];

    /// <summary>A type's name as C# writes it, its namespace before it.</summary>
    private static string NameOf(Type type)
    {
        if (type.IsByRef) return NameOf(type.GetElementType()!);
        if (type.IsArray) return NameOf(type.GetElementType()!) + "[]";
        return type is { IsPrimitive: false, Namespace: { Length: > 0 } space } && type != typeof(string) ? $"{space}.{ShortNameOf(type)}" : ShortNameOf(type);
    }

    /// <summary>A type's name inside its namespace, as the scripting API names messages.</summary>
    private static string ShortNameOf(Type type)
    {
        var name = type.DeclaringType is { } outer ? $"{ShortNameOf(outer)}.{type.Name}" : type.Name;
        var arguments = name.IndexOf('`');
        return arguments < 0 ? name : $"{name[..arguments]}<{string.Join(", ", type.GetGenericArguments().Select(NameOf))}>";
    }

    private static string CamelCase(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];

    /// <summary><c>AngularVelocity</c> as <c>angular_velocity</c>, as the generators name what a scene saves.</summary>
    private static string SnakeCase(string name)
    {
        var text = new StringBuilder(name.Length);
        for (var index = 0; index < name.Length; index++)
        {
            var isUpper = char.IsUpper(name[index]);
            var afterLower = index > 0 && (char.IsLower(name[index - 1]) || char.IsDigit(name[index - 1]));
            var endsAcronym = index > 0 && char.IsUpper(name[index - 1]) && index + 1 < name.Length && char.IsLower(name[index + 1]);
            if (isUpper && (afterLower || endsAcronym)) text.Append('_');
            text.Append(char.ToLowerInvariant(name[index]));
        }
        return text.ToString();
    }
}
