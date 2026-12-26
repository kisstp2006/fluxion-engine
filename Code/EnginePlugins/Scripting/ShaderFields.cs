// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text.Json;
using Fluxion.Core.Graphics;
using Fluxion.ShaderCompiler;

namespace Fluxion.Plugins.Scripting;

/// <summary>What a shader file asks for, its values and then its pictures, as the fields of a code description: so a tool shows what a material gives its
/// shader with the same rows as all else.</summary>
public static class ShaderFields
{
    /// <summary>All but those that a tool keeps for itself, <c>[[hidden]]</c>.</summary>
    /// <param name="pictureType">The type its pictures are of, as <see cref="FieldDescription.Of"/> says it.</param>
    public static IReadOnlyList<FieldDescription> Of(ShaderFile file, string pictureType) =>
        [.. file.Values.Where(static value => value.Hints.Get<HiddenAttribute>() is null).Select(Of), .. file.Pictures.Select(picture => Of(picture.Name, FieldShape.Asset, pictureType, "null", picture.Hints))];

    private static FieldDescription Of(ShaderFileValue value)
    {
        Span<float> all = stackalloc float[4];
        value.Default.CopyTo(all);
        var numbers = all[..value.Count].ToArray();
        if (value.Count > 1) return Of(value.Name, FieldShape.Vector, value.Count switch { 2 => typeof(Vector2), 3 => typeof(Vector3), _ => typeof(Vector4) }, JsonSerializer.Serialize(numbers, CodeJson.Relaxed.SingleArray), value);
        return value.IsWhole
            ? Of(value.Name, FieldShape.Whole, value.Type == ShaderType.Uint ? typeof(uint) : typeof(int), JsonSerializer.Serialize((long)numbers[0], CodeJson.Relaxed.Int64), value)
            : Of(value.Name, FieldShape.Number, typeof(float), JsonSerializer.Serialize(numbers[0], CodeJson.Relaxed.Single), value);
    }

    private static FieldDescription Of(string name, FieldShape shape, Type type, string usual, ShaderFileValue value) => Of(name, shape, CodeDescriber.TypeOf(shape, type)!, usual, value.Hints);

    /// <summary>One field as a code description has it, of what is no code: so whatever has values shows them with the same rows.</summary>
    /// <param name="type">What the code would have it as; for an asset the asset's own type.</param>
    /// <param name="usual">What it is while nobody says anything, as a scene writes it.</param>
    public static FieldDescription Of(string name, FieldShape shape, Type type, string usual, Core.Scripting.FieldHints hints) => Of(name, shape, shape == FieldShape.Asset ? type.FullName! : CodeDescriber.TypeOf(shape, type)!, usual, hints);

    private static FieldDescription Of(string name, FieldShape shape, string type, string usual, Core.Scripting.FieldHints hints) =>
        new(name, name, shape, type, usual, hints.Doc, [], CodeDescriber.HintsOf(hints), CodeDescriber.FormerNamesOf(hints), [], null);
}
