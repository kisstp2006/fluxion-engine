// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Messages;
using Fluxion.Core.Project;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Scripting;

// What a scene connects, a message to a method, the settings files are imported by, and those of a project.
internal sealed partial class CodeDescriber
{
    private const string PointsAt = "pointsAt", SetterStart = "Set";

    /// <summary>What a connection may have any entity do, whatever is on it.</summary>
    public List<MethodDescription> DescribeEntity() => AnswersOf(typeof(Core.World.Entity), nameof(Core.World.Entity));

    /// <summary>The settings of each kind of files, by the kind.</summary>
    public List<ImportDescription> DescribeImports() => [.. ImportSettingsCatalog.All.Select(Describe)];

    private ImportDescription Describe(ImportSettingsDescriptor settings)
    {
        var defaults = Given("{}");
        return new(settings.Kind, settings.Endings, [.. settings.Fields.Select(field => Describe(settings.Type, field.Key, field.Name, field.Type, field.Hints, defaults, defaults is null ? null : Given, snakeCase: true))]);

        JsonElement? Given(string json)
        {
            try
            {
                var read = settings.Create();
                settings.Read(read, JsonElement.Parse(json), "");
                return JsonElement.Parse(settings.TextOf(read));
            }
            catch (Exception)
            {
                // A class of the game's may throw as it is made: it is described without defaults.
                return null;
            }
        }
    }

    /// <summary>The sections of a project's settings, by the section.</summary>
    public List<SettingsDescription> DescribeSettings() => [.. SettingsCatalog.All.OrderBy(settings => settings.Section, StringComparer.Ordinal).Select(Describe)];

    private SettingsDescription Describe(SettingsDescriptor settings)
    {
        JsonElement? usual = null;
        try
        {
            var text = new ArrayBufferWriter<byte>();
            using (var writer = new Utf8JsonWriter(text))
            {
                writer.WriteStartObject();
                settings.Write(settings.Create(), writer, secrets: false);
                writer.WriteEndObject();
            }
            usual = JsonElement.Parse(text.WrittenSpan);
        }
        catch (Exception)
        {
            // A class of the game's may throw as it is made: it is described without defaults.
        }
        return new(settings.Section, settings.Label, settings.Plugin, settings.Hints.Doc, [.. settings.Fields.Where(field => !field.Secret).Select(field =>
        {
            var described = Describe(settings.Type, field.Key, field.Name, field.Type, field.Hints, usual, null, snakeCase: true);
            return IsWrittenItsOwnWay(ItemOf(field.Type) ?? field.Type) ? described with { Shape = FieldShape.Other, Fields = [], Item = null } : described;
        })]);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = Reflects)]
    private static bool IsWrittenItsOwnWay(Type type) =>
        type.GetInterfaces().Any(contract => contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(ISettingValue<>));

    /// <summary>The kinds of files that classes describe, each key with what it is where no file says.</summary>
    public List<AssetDescription> DescribeAssets() => [.. AssetFieldsCatalog.All.Select(Describe)];

    private AssetDescription Describe(AssetFieldsDescriptor asset)
    {
        JsonElement? usual = null;
        try
        {
            usual = JsonElement.Parse(asset.TextOf(asset.Create()));
        }
        catch (Exception)
        {
            // A class of the game's may throw as it is made: it is described without defaults.
        }
        return new(asset.Kind, asset.Endings, FieldsOf(asset.Type, asset.Fields, usual)) { Doc = asset.Hints.Doc, Type = NameOf(asset.Type) };
    }

    private List<FieldDescription> FieldsOf(Type owner, IReadOnlyList<AssetField> fields, JsonElement? usual) => [.. fields.Select(field =>
    {
        var described = Describe(owner, field.Key, field.Name, field.Type, field.Hints, usual, null, snakeCase: true);
        if (field.Fields.Count == 0) return described;
        JsonElement? within = usual is { ValueKind: JsonValueKind.Object } all && all.TryGetProperty(field.Key, out var group) ? group : null;
        // A group is a class; an asset with something said beside it stays one.
        return described with { Shape = described.Shape == FieldShape.Other ? FieldShape.Group : described.Shape, Fields = FieldsOf(field.Type, field.Fields, within) };
    })];

    /// <summary>The messages a part sends that a connection can hear: those declared inside it, and those it says it sends.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = Reflects)]
    [UnconditionalSuppressMessage("Trimming", "IL2075", Justification = Reflects)]
    private List<MessageDescription> SentBy(Type part)
    {
        var messages = new List<Type>();
        for (var level = part; level is not null; level = level.BaseType)
        {
            messages.AddRange(level.GetNestedTypes().Where(nested => nested.IsDefined(typeof(MessageAttribute))));
            messages.AddRange(level.GetCustomAttributes<SendsAttribute>(inherit: false).Select(sends => sends.Message));
        }
        return [.. messages.Distinct().Where(message => !message.IsGenericType && MessageOf(message) is not null).OrderBy(ShortNameOf, StringComparer.Ordinal)
            .Select(message => new MessageDescription(ShortNameOf(message), MessageOf(message)!.Doc, FieldsOf(message, null, null, snakeCase: false, 1)))];
    }

    /// <summary>The message as the API has it; null for one that is not in it, and that no entity hears.</summary>
    private static ApiEvent? MessageOf(Type message) =>
        ScriptApiParts.Of(message.Assembly.GetName().Name!)?.Events.FirstOrDefault(known => known.Name == ShortNameOf(message) && known.GetType().IsGenericType);

    private List<MethodDescription> AnswersOf(ScriptType script) =>
        [.. script.Answers.Select(answer => new MethodDescription(answer.Name, answer.Doc, ParametersOf(script.Type, answer.Name, answer.Parameters)))];

    /// <summary>What the scripting API has of a component or an entity, but what only tells something.</summary>
    private List<MethodDescription> AnswersOf(Type type, string name) =>
        [.. (ScriptApiParts.Of(type.Assembly.GetName().Name!)?.Classes.FirstOrDefault(known => known.Name == name)?.Methods ?? []).Where(method => !method.Pure)
            .Select(method => new MethodDescription(method.Name, method.Doc, ParametersOf(type, method.Name, method.Parameters)) { GivesBack = method.Result is not null })];

    private List<FieldDescription> ParametersOf(Type type, string method, ApiParameter[] parameters)
    {
        var types = TypesTaken(type, method, parameters);
        return [.. parameters.Select((parameter, index) =>
        {
            var described = Describe("", parameter.Name, types[index], FieldHints.None, null, null, snakeCase: false, 0);
            return described with { Key = parameter.Name, Default = DefaultOf(parameter, described) };
        })];
    }

    /// <summary>The types of a method's parameters. What is called SetVolume may be the property Volume, given.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = Reflects)]
    private static Type[] TypesTaken(Type type, string method, ApiParameter[] parameters)
    {
        var names = parameters.Select(parameter => parameter.Name);
        foreach (var found in type.GetMethods())
            if (found.Name == method && found.GetParameters() is var taken && taken.Select(parameter => parameter.Name).SequenceEqual(names)) return [.. taken.Select(parameter => Plain(parameter.ParameterType))];
        var member = method.StartsWith(SetterStart, StringComparison.Ordinal) ? method[SetterStart.Length..] : method;
        var value = type.GetProperty(member)?.PropertyType ?? type.GetField(member)?.FieldType ?? typeof(object);
        return [.. parameters.Select(_ => Plain(value))];
    }

    private static Type Plain(Type type)
    {
        if (type.IsByRef) type = type.GetElementType()!;
        return type == typeof(ReadOnlySpan<char>) ? typeof(string) : type;
    }

    /// <summary>A parameter's default as a scene would give it; null for one that has to be given.</summary>
    private static string? DefaultOf(ApiParameter parameter, FieldDescription described) => parameter.Default switch
    {
        null => null,
        bool on => on ? "true" : "false",
        string text => JsonSerializer.Serialize(text, CodeJson.Relaxed.String),
        ulong when described.Shape == FieldShape.Entity => "null",
        var number when described.Choices.FirstOrDefault(choice => choice.Value == Convert.ToInt64(number, CultureInfo.InvariantCulture)) is { } choice && described.Shape == FieldShape.Choice => $"\"{choice.Name}\"",
        var number => Convert.ToString(number, CultureInfo.InvariantCulture),
    };

    /// <summary>What a scene names a component or a script by.</summary>
    private static string PartNameOf(Type part) =>
        part.IsAssignableTo(typeof(Script)) ? ScriptTypes.Of(part).Name : part.GetCustomAttribute<ComponentAttribute>()?.Name ?? part.Name;

    /// <summary>The part of an entity a field holds, when it holds one.</summary>
    private static Type? PartHeldBy(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Core.World.Component<>) ? type.GetGenericArguments()[0] : null;
}
