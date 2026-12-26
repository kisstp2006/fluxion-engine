// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using Fluxion.ShaderCompiler;

namespace Fluxion.MaterialGraphs;

/// <summary>What goes over a wire of a graph, or stands in one of its fields: MaterialX's types.</summary>
public enum GraphType : byte
{
    None,
    Number,
    Whole,
    YesNo,
    Colour,
    ColourAlpha,
    Vector2,
    Vector3,
    Vector4,
    Picture,
    Text,
    Surface,
    Displacement,
    Material,
    /// <summary>What a node with several outputs says of itself.</summary>
    Several,
}

/// <summary>Whether an output can be joined to an input.</summary>
public enum GraphFit : byte
{
    No,
    /// <summary>It is given as it is, or each number of the input takes the one there is.</summary>
    Yes,
    /// <summary>A node between them makes one of the other, and a person chooses how: a colour's brightness, or its red.</summary>
    ByNode,
}

/// <summary>MaterialX's types as words, as the shader has them, and one made of another.</summary>
public static class GraphTypes
{
    private static readonly string[] Words = ["", "float", "integer", "boolean", "color3", "color4", "vector2", "vector3", "vector4", "filename", "string", "surfaceshader", "displacementshader", "material", "multioutput"];
    private const string Lanes = "xyzw";
    private static readonly char[] Between = [',', ' ', '\t', '\r', '\n'];

    /// <summary>The type a document calls <paramref name="word"/>; <see cref="GraphType.None"/> for one that is not known.</summary>
    public static GraphType Of(string? word) => word is { Length: > 0 } && Array.IndexOf(Words, word) is > 0 and var index ? (GraphType)index : GraphType.None;

    /// <summary>What a document calls it.</summary>
    public static string Word(this GraphType type) => Words[(int)type];

    /// <summary>How many numbers it is; nought for what is none.</summary>
    public static int Count(this GraphType type) => type switch
    {
        GraphType.Number or GraphType.Whole or GraphType.YesNo => 1,
        GraphType.Vector2 => 2,
        GraphType.Colour or GraphType.Vector3 => 3,
        GraphType.ColourAlpha or GraphType.Vector4 => 4,
        _ => 0,
    };

    public static bool IsColour(this GraphType type) => type is GraphType.Colour or GraphType.ColourAlpha;

    /// <summary>What a shader calls it.</summary>
    public static string InShader(this GraphType type) => type switch
    {
        GraphType.Whole => "int",
        GraphType.YesNo => "bool",
        _ => type.Count() is > 1 and var count ? "vec" + count : "float",
    };

    /// <summary>The type a shader's is, where it says no more: a vector of three is a direction, not a colour.</summary>
    public static GraphType Of(ShaderType type, bool isColour = false) => type switch
    {
        ShaderType.Float => GraphType.Number,
        ShaderType.Int or ShaderType.Uint => GraphType.Whole,
        ShaderType.Bool => GraphType.YesNo,
        ShaderType.Vec2 => GraphType.Vector2,
        ShaderType.Vec3 => isColour ? GraphType.Colour : GraphType.Vector3,
        ShaderType.Vec4 => isColour ? GraphType.ColourAlpha : GraphType.Vector4,
        _ => GraphType.None,
    };

    /// <summary>Whether a value of one type can go into another.</summary>
    public static GraphFit Fits(GraphType from, GraphType to)
    {
        if (from == to) return GraphFit.Yes;
        var (has, takes) = (from.Count(), to.Count());
        if (has == 0 || takes == 0) return GraphFit.No;
        return has == 1 || has == takes ? GraphFit.Yes : GraphFit.ByNode;
    }

    /// <summary>A shader's words for a value of one type as another: a number for each of a vector's, the first of too many, and nought for what is
    /// missing, or one where that is how much of a colour is there.</summary>
    public static string Made(string words, GraphType from, GraphType to)
    {
        var (has, takes) = (from.Count(), to.Count());
        if (from == to || from.InShader() == to.InShader()) return words;
        if (from == GraphType.YesNo) return Made($"({words} ? 1.0 : 0.0)", GraphType.Number, to);
        if (from == GraphType.Whole) return to == GraphType.YesNo ? $"({words} != 0)" : Made($"float({words})", GraphType.Number, to);
        if (has > takes) words = $"{Held(words)}.{Lanes.AsSpan(0, takes)}";
        else if (has == 1 && takes > 1) return $"{to.InShader()}({words})";
        else if (has < takes) return $"{to.InShader()}({words}{string.Concat(Enumerable.Range(has, takes - has).Select(lane => lane == 3 && from.IsColour() ? ", 1.0" : ", 0.0"))})";
        return to switch { GraphType.Whole => $"int({words})", GraphType.YesNo => $"({words} > 0.5)", _ => words };
    }

    /// <summary>Words that something can be asked of by a dot.</summary>
    private static string Held(string words) => words.AsSpan().ContainsAnyExcept(PartOfName) && !words.EndsWith(')') ? $"({words})" : words;
    internal static readonly System.Buffers.SearchValues<char> PartOfName = System.Buffers.SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_");

    /// <summary>The numbers of a value as a document writes it, <c>0.5, 0.2, 1</c>; null for what is no numbers. One stands for all of a vector's.</summary>
    public static float[]? Numbers(string text, GraphType type)
    {
        if (type == GraphType.YesNo) return [text.Trim() is "true" or "1" ? 1 : 0];
        var words = text.Split(Between, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || words.Length != 1 && words.Length < type.Count()) return null;
        var numbers = new float[type.Count()];
        for (var index = 0; index < numbers.Length; index++)
            if (!TryNumber(words[words.Length == 1 ? 0 : index], out numbers[index])) return null;
        return numbers;
    }

    /// <summary>Whether <see cref="Numbers"/> finds some.</summary>
    public static bool AreNumbers(string text, GraphType type)
    {
        if (type == GraphType.YesNo) return true;
        var (count, needed) = (0, type.Count());
        for (var rest = text.AsSpan(); rest.IndexOfAnyExcept(Between) is >= 0 and var start; count++)
        {
            rest = rest[start..];
            var length = rest.IndexOfAny(Between) is >= 0 and var end ? end : rest.Length;
            if (count < needed && !TryNumber(rest[..length], out _)) return false;
            rest = rest[length..];
        }
        return count == 1 || count > 0 && count >= needed;
    }

    /// <summary>A number, or a yes or no as one: what compares numbers compares those too.</summary>
    private static bool TryNumber(ReadOnlySpan<char> word, out float number)
    {
        number = word is "true" ? 1 : 0;
        return word is "true" or "false" || float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && float.IsFinite(number);
    }

    /// <summary>Numbers as a document writes them.</summary>
    public static string Text(ReadOnlySpan<float> numbers, GraphType type)
    {
        if (type == GraphType.YesNo) return numbers[0] != 0 ? "true" : "false";
        var words = new string[numbers.Length];
        for (var index = 0; index < words.Length; index++) words[index] = numbers[index].ToString("R", CultureInfo.InvariantCulture);
        return string.Join(", ", words);
    }

    /// <summary>Numbers as a shader writes them.</summary>
    public static string Literal(ReadOnlySpan<float> numbers, GraphType type)
    {
        if (type == GraphType.YesNo) return numbers[0] != 0 ? "true" : "false";
        if (type == GraphType.Whole) return ((int)MathF.Round(numbers[0])).ToString(CultureInfo.InvariantCulture);
        if (numbers.Length == 1) return Number(numbers[0]);
        var isSame = !numbers.ContainsAnyExcept(numbers[0]);
        return $"{type.InShader()}({(isSame ? Number(numbers[0]) : string.Join(", ", numbers.ToArray().Select(Number)))})";
    }

    private static string Number(float number)
    {
        var text = number.ToString("0.0########", CultureInfo.InvariantCulture);
        // Too small for that many places.
        return number != 0 && float.Parse(text, CultureInfo.InvariantCulture) is var read && MathF.Abs(read - number) > MathF.Abs(number) * 1e-4f ? number.ToString("0.0#######e+0", CultureInfo.InvariantCulture) : text;
    }
}
