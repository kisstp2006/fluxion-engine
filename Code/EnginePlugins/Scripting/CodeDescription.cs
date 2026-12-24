// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

/// <summary>
/// What a tool knows of a game's code without loading it: its components and scripts, the engine's among them, with
/// their fields, defaults and connections; what was wrong as it was built; and the scripting API, as the graphs'
/// palette reads it. Kept as a file that is the same for the same code.
/// <code>
/// var code = CodeDescription.Read("Meadow/.fluxion/code/description.json");
/// var guard = code.Parts.First(part => part.Name == "Meadow.Guard");
/// </code></summary>
/// <param name="Parts">By name.</param>
/// <param name="Api">The scripting core's JSON; <c>{}</c> where no code was loaded.</param>
public sealed record CodeDescription(int Version, IReadOnlyList<PartDescription> Parts, IReadOnlyList<CodeProblem> Problems,
    [property: JsonConverter(typeof(RawJson))] string Api)
{
    /// <summary>The version of the file this writes and reads.</summary>
    public const int CurrentVersion = 1;

    private const int MostTries = 100;
    private static readonly TimeSpan TryAgain = TimeSpan.FromMilliseconds(20);

    /// <summary>Describes the code loaded in this program, one of each script made for its defaults, and the scripting
    /// API of <paramref name="scripting"/>.</summary>
    public static CodeDescription OfLoaded(ScriptingHost scripting, IReadOnlyList<CodeProblem>? problems = null) =>
        new(CurrentVersion, new CodeDescriber().Describe(), problems ?? [], scripting.Api.Describe());

    /// <summary>Writes it whole or not at all: another program may read the file at any time.</summary>
    public void Write(string file)
    {
        file = Path.GetFullPath(file);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var unfinished = $"{file}.{Environment.ProcessId}";
        File.WriteAllText(unfinished, ToJson());
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(unfinished, file, overwrite: true);
                return;
            }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException && attempt < MostTries)
            {
                // Windows replaces no file while it is read.
                Thread.Sleep(TryAgain);
            }
        }
    }

    public static CodeDescription Read(string file)
    {
        using var text = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            var read = JsonSerializer.Deserialize(text, CodeJson.Relaxed.CodeDescription);
            if (read is { Version: CurrentVersion }) return read;
            throw new InvalidDataException($"{file} is a description of version {read?.Version}, and this reads version {CurrentVersion}");
        }
        catch (JsonException wrong)
        {
            throw new InvalidDataException($"{file} is no description of code: {wrong.Message}", wrong);
        }
    }

    public string ToJson() => JsonSerializer.Serialize(this, CodeJson.Relaxed.CodeDescription);
}

/// <summary>A component or a script.</summary>
/// <param name="Name">What a scene names it by.</param>
/// <param name="OfTheGame">Of the game's own code, rather than the engine's.</param>
/// <param name="Hears">The messages a script hears (<c>IHears</c>), by the names the scripting API has for them.</param>
/// <param name="Raises">Its public events.</param>
/// <param name="Fault">Why none can be made, so that its fields have no defaults; null when one can.</param>
public sealed record PartDescription(string Name, bool IsScript, bool OfTheGame, string? Doc, string? Category, IReadOnlyList<string> FormerNames,
    IReadOnlyList<FieldDescription> Fields, IReadOnlyList<string> Hears, IReadOnlyList<EventDescription> Raises, string? Fault);

/// <summary>A field a scene holds.</summary>
/// <param name="Key">What a scene keys it by; the keys joined by <c>", "</c> for a vector saved under one each.</param>
/// <param name="Member">Its name in code.</param>
/// <param name="Of">The type it is of: an enum's, a resource's, a struct's, or the number's own.</param>
/// <param name="Default">The JSON a scene would hold it as, an object of its keys when it has several; null when it is
/// not known.</param>
/// <param name="Choices">An enum's members.</param>
/// <param name="Hints">What the code says of it, by the hint's name: <c>unit</c> is <c>m</c>, <c>range.minimum</c>
/// is <c>0</c>, <c>multiline</c> is <c>true</c>.</param>
/// <param name="Fields">The fields of a <see cref="FieldShape.Group"/>, each keyed inside it.</param>
/// <param name="Item">What each item of a <see cref="FieldShape.List"/> is; null for any other shape.</param>
public sealed record FieldDescription(string Key, string Member, FieldShape Shape, string? Of, [property: JsonConverter(typeof(RawJson))] string? Default, string? Doc,
    IReadOnlyList<ChoiceDescription> Choices, IReadOnlyDictionary<string, string> Hints, IReadOnlyList<string> FormerNames,
    IReadOnlyList<FieldDescription> Fields, FieldDescription? Item);

/// <summary>What an inspector shows a field as.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<FieldShape>))]
public enum FieldShape { Switch, Whole, Number, Text, Choice, Flags, Vector, Turn, Colour, Entity, Asset, List, Group, Other }

/// <summary>An enum's member, by the name a scene gives it.</summary>
public sealed record ChoiceDescription(string Name, long Value, IReadOnlyList<string> FormerNames);

/// <summary>An event of a script's, and the types of what it hands to whoever listens.</summary>
public sealed record EventDescription(string Name, IReadOnlyList<string> Gives);

/// <summary>An error or a warning of the game's code, where it is: line and column from one, nought for a whole
/// file.</summary>
public sealed record CodeProblem(string File, int Line, int Column, string Message, bool IsError)
{
    public static CodeProblem Of(Diagnostic said) => new(said.File, (int)said.Line, (int)said.Column, said.Message, said.Severity == Severity.Error);

    public override string ToString() => $"{(Line == 0 ? File : $"{File}({Line},{Column})")}: {(IsError ? "error" : "warning")} {Message}";
}

[JsonSerializable(typeof(CodeDescription))]
internal sealed partial class CodeJson : JsonSerializerContext
{
    /// <summary>With text as it is, rather than its accents escaped.</summary>
    public static readonly CodeJson Relaxed = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });
}

/// <summary>A text that is JSON itself, and is in the file as such.</summary>
internal sealed class RawJson : JsonConverter<string>
{
    public override bool HandleNull => true;

    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var value = JsonDocument.ParseValue(ref reader);
        return value.RootElement.GetRawText();
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteRawValue(value, skipInputValidation: true);
}
