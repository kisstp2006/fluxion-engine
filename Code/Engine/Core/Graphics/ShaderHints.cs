// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.ComponentModel;
using Fluxion.Core.Assets;
using Fluxion.Core.Scripting;
using Fluxion.ShaderCompiler;

namespace Fluxion.Core.Graphics;

/// <summary>On one of a shader's pictures: what is read of it, so that it is brought in for that and read right.</summary>
public sealed class ShaderPictureAttribute(ShaderPictureReading reading) : Attribute
{
    public ShaderPictureReading Reading { get; } = reading;
}

/// <summary>What a shader reads of a picture: colours, which a file has as an eye sees them and a shader gets linear; numbers, as they are written;
/// or which way a surface faces.</summary>
public enum ShaderPictureReading : byte { Colour, Numbers, Normal }

/// <summary>What a shader reads where nobody gave it a picture.</summary>
public enum ShaderPictureStandIn : byte { White, Black, Grey, FlatNormal }

/// <summary>On one of a shader's pictures: what is there without one.</summary>
public sealed class ShaderStandInAttribute(ShaderPictureStandIn standIn) : Attribute
{
    public ShaderPictureStandIn StandIn { get; } = standIn;
}

/// <summary>On a shader's vertex stage: how far it moves a point at most, in metres or in pixels.</summary>
public sealed class ReachAttribute(float reach) : Attribute
{
    public float Reach { get; } = reach;
}

/// <summary>On a whole number: it is one for yes and nought for no.</summary>
public sealed class ToggleAttribute : Attribute;

/// <summary>On one of a shader's values or pictures: whoever makes the shader gives it, and nobody is shown a field for it.</summary>
public sealed class HiddenAttribute : Attribute;

/// <summary>One of the hints a shader file may have in <c>[[ ]]</c> before what it declares.</summary>
/// <param name="Form">How it is written, as an example: <c>range(0, 1)</c>.</param>
/// <param name="Read">The same as an attribute of a field in code, which an inspector knows; null where it is not told what it has to be.</param>
public sealed record ShaderHintKind(string Name, string Form, string Doc, Func<ShaderHint, Attribute?> Read);

/// <summary>What the hints of a shader file mean: the same as the attributes on a field of a script. The compiler only hands them on. A plugin adds
/// its own with <see cref="Add"/>.
/// <code>
/// uniform Look {
///     // How much of it is rust.
///     [[range(0, 1), name("Rust")]] float rust = 0.4;
///     [[colour, group("Rust")]] vec3 rust_colour = vec3(0.48, 0.23, 0.09);
/// }
/// [[numbers, black]] texture2d scratches;
/// </code></summary>
public static class ShaderHints
{
    private static readonly ConcurrentDictionary<string, ShaderHintKind> Known = new(new ShaderHintKind[]
    {
        new("range", "range(0, 1)", "from where to where a number goes; a third is the step",
            hint => Numbers(hint, 2, 3) is { } to ? new RangeAttribute(to[0], to[1]) { Step = to.Length > 2 ? to[2] : 0 } : null),
        new("usual", "usual(0, 10)", "from where to where a number usually is, where any other can be typed; the word curved makes the slider finer at its beginning",
            hint => Usual(hint)),
        new("name", "name(\"Rust\")", "what it is called where people see it", hint => OneText(hint) is { } text ? new DisplayNameAttribute(text) : null),
        new("help", "help(\"How much of it is rust\")", "what it does, in a line; without it the comment above is shown", hint => OneText(hint) is { } text ? new DescriptionAttribute(text) : null),
        new("group", "group(\"Rust\")", "the section it stands in", hint => OneText(hint) is { } text ? new CategoryAttribute(text) : null),
        new("unit", "unit(\"m\")", "what a number is measured in", hint => OneText(hint) is { } text ? new UnitAttribute(text) : null),
        new("colour", "colour", "a vector is a colour; a picture has colours in it", hint => hint.Arguments.Length == 0 ? new LinearColorAttribute() : null),
        new("toggle", "toggle", "a whole number is one for yes and nought for no", Plain(new ToggleAttribute())),
        new("numbers", "numbers", "a picture has numbers in it, which are read as they are", Plain(new ShaderPictureAttribute(ShaderPictureReading.Numbers))),
        new("normal", "normal", "a picture says which way the surface faces", Plain(new ShaderPictureAttribute(ShaderPictureReading.Normal))),
        new("white", "white", "a picture nobody gave is white", Plain(new ShaderStandInAttribute(ShaderPictureStandIn.White))),
        new("black", "black", "a picture nobody gave is black, and clear", Plain(new ShaderStandInAttribute(ShaderPictureStandIn.Black))),
        new("grey", "grey", "a picture nobody gave is half as bright as white", Plain(new ShaderStandInAttribute(ShaderPictureStandIn.Grey))),
        new("hidden", "hidden", "it is given by who makes the shader, and no field is shown for it", Plain(new HiddenAttribute())),
        new("used_when", "used_when(snowy, 1)", "it is shown only while another of the values is this", hint =>
            hint.Arguments is [{ Kind: not ShaderArgumentKind.Number } field, .. { Length: > 0 } values] ? new UsedWhenAttribute(field.Text, [.. values.Select(value => value.Text)]) : null),
        new("was", "was(\"rust\")", "what it was called before, so that no material loses what it says",
            hint => hint.Arguments.Length > 0 && Array.TrueForAll(hint.Arguments, name => name.Kind != ShaderArgumentKind.Number) ? new FormerNameAttribute([.. hint.Arguments.Select(name => name.Text)]) : null),
        new("reach", "reach(0.5)", "before a vertex stage: how far it moves a point at most", hint => Numbers(hint, 1, 1) is { } to && to[0] >= 0 ? new ReachAttribute(to[0]) : null),
    }.Select(kind => KeyValuePair.Create(kind.Name, kind)), StringComparer.Ordinal);

    /// <summary>Another way to write one of them.</summary>
    private static readonly Dictionary<string, string> Also = new(StringComparer.Ordinal) { ["color"] = "colour", ["gray"] = "grey" };

    /// <summary>Every hint there is, by its name.</summary>
    public static IEnumerable<ShaderHintKind> All => Known.Values.OrderBy(kind => kind.Name, StringComparer.Ordinal);

    public static void Add(ShaderHintKind kind) => Known[kind.Name] = kind;

    /// <summary>What <paramref name="about"/> says of what is declared there, as the attributes of a field.</summary>
    /// <param name="say">Told what is no hint or is not written as it should be, and where.</param>
    public static FieldHints Of(ShaderAbout about, Action<ShaderPlace, string> say)
    {
        var read = new List<Attribute>();
        foreach (var hint in about.Hints)
        {
            if (!Known.TryGetValue(Also.GetValueOrDefault(hint.Name, hint.Name), out var kind)) say(hint.Place, $"there is no hint `{hint.Name}`");
            else if (kind.Read(hint) is { } attribute) read.Add(attribute);
            else say(hint.Place, $"`{hint.Name}` is written like `{kind.Form}`: {kind.Doc}");
        }
        var doc = read.OfType<DescriptionAttribute>().FirstOrDefault()?.Description ?? about.Comment.ReplaceLineEndings(" ").Trim();
        return new FieldHints(doc.Length > 0 ? doc : null, [.. read]);
    }

    private static Func<ShaderHint, Attribute?> Plain(Attribute attribute) => hint => hint.Arguments.Length == 0 ? attribute : null;

    private static float[]? Numbers(ShaderHint hint, int least, int most) =>
        hint.Arguments.Length >= least && hint.Arguments.Length <= most && Array.TrueForAll(hint.Arguments, argument => argument.Kind == ShaderArgumentKind.Number)
            ? [.. hint.Arguments.Select(argument => argument.Number)]
            : null;

    private static string? OneText(ShaderHint hint) => hint.Arguments is [{ Kind: ShaderArgumentKind.Text } text] ? text.Text : null;

    private static UsualAttribute? Usual(ShaderHint hint)
    {
        const string Curved = "curved";
        var isCurved = hint.Arguments is [_, _, { Kind: ShaderArgumentKind.Word, Text: Curved }];
        return Numbers(isCurved ? hint with { Arguments = hint.Arguments[..2] } : hint, 2, 2) is { } to ? new UsualAttribute(to[0], to[1]) { IsCurved = isCurved } : null;
    }
}
