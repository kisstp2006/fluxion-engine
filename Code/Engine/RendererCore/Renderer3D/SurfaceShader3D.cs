// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Numerics;
using System.Text;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer3D;

/// <summary>The kinds of number a surface shader's own values are.</summary>
public enum SurfaceValueKind : byte { Float, Int, Uint, Vec2, Vec3, Vec4 }

/// <summary>One of a surface shader's own values: its name, its kind, and what it is where a material does not set it
/// (<see cref="Material.SurfaceValues"/>).</summary>
public readonly record struct SurfaceValue(string Name, SurfaceValueKind Kind, Vector4 Default);

/// <summary>A custom surface shader, a .shader3d file: Fluxion Shader with one
/// <c>fragment { }</c> stage that says what the surface is, free functions and constants beside it, and at most one
/// uniform block at slot 3 of its own numbers, each with its default after <c>=</c>. The stage starts with ALBEDO,
/// ALPHA, METALLIC, ROUGHNESS, EMISSION, NORMAL_MAP and AO as its material has them and changes what it likes; it
/// reads UV, COLOR, WORLD_POSITION, WORLD_NORMAL, WORLD_TANGENT, CAMERA_POSITION, EMISSION_COLOR and TIME, and calls
/// toLinear and emissionPicture(place), the material's emission picture read anywhere. The engine lights what it
/// leaves in every shading model a material has, PBR, OpenPBR or unlit, and in every pass that draws it. A material's
/// own numbers are kept with its other values (<see cref="Material.SurfaceValues"/>), not bound at slot 3. A file that
/// cannot be drawn says why in <see cref="Problem"/>, at its own lines and columns, and its materials are drawn plain.</summary>
public sealed class SurfaceShader3D
{
    public const string Extension = ".shader3d";
    /// <summary>The most numbers of its own a shader has: one texel of its material's each.</summary>
    public const int MostValues = 16;
    /// <summary>The slot a file writes its uniform block at.</summary>
    public const int ValuesSlot = 3;
    /// <summary>A shader that leaves the surface as its material has it.</summary>
    public const string Plain = "fragment {\n}\n";
    /// <summary>A new shader's text: the material's colour, tinted.</summary>
    public const string Template = "uniform Look : 3 {\n    vec4 tint = vec4(1.0, 1.0, 1.0, 1.0);\n}\n\nfragment {\n    ALBEDO = ALBEDO * tint.rgb;\n}\n";

    private const string WhatItIs = "a 3D shader's fragment stage says what the surface is - ALBEDO, ALPHA and the rest - and the engine lights it";
    private const string BindsNothing =
        "a 3D shader binds nothing of its own: it reads its material's pictures through ALBEDO and the rest, and its own numbers from one uniform block";
    private const string FragmentWord = "fragment", UniformWord = "uniform", TargetWord = "target";
    private const string Body = "engine_surface_body";
    private const string FragmentHeader = "void " + Body + "()";
    private const string EnginePart = "\nvertex {\n    position = vec4(0.0, 0.0, 0.0, 1.0);\n}\n\nfragment {\n    " + Body +
                                      "();\n    target = vec4(ALBEDO + EMISSION + NORMAL_MAP, ALPHA * METALLIC * ROUGHNESS * AO);\n}\n";
    private const string NormalMapWord = "NORMAL_MAP", TimeWord = "TIME";
    private static readonly HashSet<string> Stages = new(StringComparer.Ordinal) { "vertex", "compute", "task", "mesh", "attribute", "varying" };
    private static readonly HashSet<string> Bindings = new(StringComparer.Ordinal)
    {
        "texture2d", "texture2d_shadow", "texture3d", "texture2d_array", "sampler", "buffer", "readonly", "image2d", "shared", "struct", "payload",
    };
    private static readonly Dictionary<string, SurfaceValueKind> Kinds = new(StringComparer.Ordinal)
    {
        ["float"] = SurfaceValueKind.Float, ["int"] = SurfaceValueKind.Int, ["uint"] = SurfaceValueKind.Uint,
        ["vec2"] = SurfaceValueKind.Vec2, ["vec3"] = SurfaceValueKind.Vec3, ["vec4"] = SurfaceValueKind.Vec4,
    };
    private static readonly Lazy<string> Inputs = new(() => OneLine(ShaderLibrary3D.Source("surface.fxs") + ShaderLibrary3D.Source("surface-pictures-check.fxs")));

    private readonly List<Token> _tokens;
    private readonly HashSet<string> _declared = new(StringComparer.Ordinal);
    // Where the block of its own numbers and the fragment stage are among the tokens: the first token of each and the
    // one closing it; -1 where it has none.
    private int _blockFirst = -1, _blockLast = -1, _fragmentFirst = -1, _fragmentOpen = -1, _fragmentLast = -1;

    private SurfaceShader3D(string name, string text)
    {
        Name = name;
        Text = text;
        _tokens = Tokens(text, out var problem);
        var values = new List<SurfaceValue>();
        Values = values;
        Problem = problem ?? Read(values) ?? Checked();
        WritesNormalMap = _tokens.Exists(token => token.Kind == TokenKind.Word && Word(token) == NormalMapWord);
        ReadsTime = _tokens.Exists(token => token.Kind == TokenKind.Word && Word(token) == TimeWord);
    }

    public string Name { get; }
    public string Text { get; }
    /// <summary>Its own numbers, in the order its block says them.</summary>
    public IReadOnlyList<SurfaceValue> Values { get; }
    /// <summary>Why it cannot be drawn, "line:column: what" at the file's own lines; null when it can.</summary>
    public string? Problem { get; }
    /// <summary>Whether it writes the normal map's texel, which the shading then reads.</summary>
    public bool WritesNormalMap { get; }
    /// <summary>Whether it reads the time, so that what it draws changes while nothing else does.</summary>
    public bool ReadsTime { get; }

    /// <summary>The shader of <paramref name="text"/>, named <paramref name="name"/>, checked.</summary>
    public static SurfaceShader3D Read(string name, string text) => new(name, text.Replace("\r\n", "\n", StringComparison.Ordinal));

    /// <summary>The shader at <paramref name="path"/>, named after its file.</summary>
    public static SurfaceShader3D Load(string path) => Read(Path.GetFileNameWithoutExtension(path), File.ReadAllText(path));

    public static bool IsFile(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>The shader as the shading compiles it in beside the others, the <paramref name="number"/>th: its
    /// names made its own, its numbers read from its material's texels from <paramref name="firstTexel"/>, its stage
    /// the function custom_surface_<paramref name="number"/>.</summary>
    internal string Function(int number, int firstTexel)
    {
        var prefix = $"surface_{number}_";
        var text = new StringBuilder($"\n// {Name.Replace('\n', ' ')}\n");
        for (var index = 0; index < Values.Count; index++) text.Append($"private {KindWord(Values[index].Kind)} {prefix}{Values[index].Name};\n");
        var body = new StringBuilder();
        var copiedTo = 0;
        for (var index = 0; index < _tokens.Count; index++)
        {
            var token = _tokens[index];
            var into = _fragmentOpen < index && index < _fragmentLast ? body : text;
            if (index == _blockFirst || index == _fragmentFirst)
            {
                text.Append(Text, copiedTo, token.Start - copiedTo);
                var last = index == _blockFirst ? _blockLast : _fragmentOpen;
                copiedTo = _tokens[last].Start + _tokens[last].Length;
                index = last;
                continue;
            }
            if (index == _fragmentLast)
            {
                body.Append(Text, copiedTo, token.Start - copiedTo);
                copiedTo = token.Start + token.Length;
                continue;
            }
            if (token.Kind != TokenKind.Word || !_declared.Contains(Word(token)) || (index > 0 && IsMark(_tokens[index - 1], '.'))) continue;
            into.Append(Text, copiedTo, token.Start - copiedTo).Append(prefix).Append(Word(token));
            copiedTo = token.Start + token.Length;
        }
        text.Append(Text, copiedTo, Text.Length - copiedTo);
        text.Append($"\nvoid custom_surface_{number}() {{\n");
        for (var index = 0; index < Values.Count; index++)
        {
            var texel = $"material_at(custom_material, {firstTexel + index}u)";
            text.Append($"    {prefix}{Values[index].Name} = ").Append(Values[index].Kind switch
            {
                SurfaceValueKind.Float => $"{texel}.x",
                SurfaceValueKind.Int => $"int(floor({texel}.x + 0.5))",
                SurfaceValueKind.Uint => $"uint(max(floor({texel}.x + 0.5), 0.0))",
                SurfaceValueKind.Vec2 => $"{texel}.xy",
                SurfaceValueKind.Vec3 => $"{texel}.xyz",
                _ => texel,
            }).Append(";\n");
        }
        return text.Append(body).Append("\n}\n").ToString();
    }

    private static string KindWord(SurfaceValueKind kind) => kind switch
    {
        SurfaceValueKind.Float => "float",
        SurfaceValueKind.Int => "int",
        SurfaceValueKind.Uint => "uint",
        SurfaceValueKind.Vec2 => "vec2",
        SurfaceValueKind.Vec3 => "vec3",
        _ => "vec4",
    };

    /// <summary>Its stage, its block and what it declares, or why they cannot be drawn.</summary>
    private string? Read(List<SurfaceValue> values)
    {
        var depth = 0;
        for (var index = 0; index < _tokens.Count; index++)
        {
            var token = _tokens[index];
            if (token.Kind == TokenKind.Mark)
            {
                var mark = Text[token.Start];
                if (mark is '{' or '(' or '[') depth++;
                else if (mark is '}' or ')' or ']') depth--;
                continue;
            }
            if (token.Kind != TokenKind.Word) continue;
            var word = Word(token);
            if (word == TargetWord) return $"{At(token)}: `target` is the engine's";
            if (depth != 0) continue;
            if (Stages.Contains(word)) return $"{At(token)}: `{word}`: {WhatItIs}";
            if (Bindings.Contains(word)) return $"{At(token)}: `{word}`: {BindsNothing}";
            if (word == FragmentWord)
            {
                if (_fragmentFirst >= 0) return $"{At(token)}: a 3D shader has one fragment stage";
                if (index + 1 >= _tokens.Count || !IsMark(_tokens[index + 1], '{')) return $"{At(token)}: `fragment` is followed by its stage, `{{`";
                (_fragmentFirst, _fragmentOpen) = (index, index + 1);
                _fragmentLast = Closing(index + 1);
                if (_fragmentLast < 0) return $"{At(token)}: the fragment stage is not closed";
                continue;
            }
            if (word == UniformWord)
            {
                var problem = Block(index, values);
                if (problem is not null) return problem;
                index = _blockLast;
                continue;
            }
            // A type and a name followed by what a function, a constant or a value of the stage's has.
            if (index + 2 < _tokens.Count && _tokens[index + 1].Kind == TokenKind.Word
                && (IsMark(_tokens[index + 2], '(') || IsMark(_tokens[index + 2], '=') || IsMark(_tokens[index + 2], ';') || IsMark(_tokens[index + 2], '[')))
            {
                _declared.Add(Word(_tokens[index + 1]));
            }
        }
        return _fragmentFirst < 0 ? $"{WhatItIs}: it has no fragment stage" : null;
    }

    /// <summary>The uniform block at <paramref name="first"/>: its slot, and each of its fields a value.</summary>
    private string? Block(int first, List<SurfaceValue> values)
    {
        var token = _tokens[first];
        if (_blockFirst >= 0) return $"{At(token)}: a 3D shader's own numbers are one uniform block";
        var at = first + 1;
        if (at >= _tokens.Count || _tokens[at].Kind != TokenKind.Word) return $"{At(token)}: a uniform block has a name";
        var blockName = Word(_tokens[at++]);
        if (at < _tokens.Count && IsMark(_tokens[at], ':'))
        {
            at++;
            if (at >= _tokens.Count || _tokens[at].Kind != TokenKind.Number) return $"{At(token)}: a uniform block's slot is a number";
            var slot = Word(_tokens[at++]);
            if (slot != ValuesSlot.ToString(CultureInfo.InvariantCulture))
                return $"{At(token)}: a 3D shader's own numbers are one uniform block, at slot {ValuesSlot}: `{blockName}` is at {slot}";
        }
        if (at >= _tokens.Count || !IsMark(_tokens[at], '{')) return $"{At(token)}: `{blockName}` is followed by its fields, `{{`";
        _blockFirst = first;
        _blockLast = Closing(at);
        if (_blockLast < 0) return $"{At(token)}: `{blockName}` is not closed";
        at++;
        Span<float> numbers = stackalloc float[4];
        while (at < _blockLast)
        {
            var type = _tokens[at];
            if (at + 1 >= _blockLast || type.Kind != TokenKind.Word || _tokens[at + 1].Kind != TokenKind.Word)
                return $"{At(type)}: a field of `{blockName}` is a type and a name";
            var name = Word(_tokens[at + 1]);
            if (!Kinds.TryGetValue(Word(type), out var kind))
                return $"{At(type)}: `{Word(type)} {name}`: a 3D shader's own numbers are floats, whole numbers or vectors of two to four floats";
            if (values.Count == MostValues) return $"{At(type)}: a 3D shader has at most {MostValues} numbers of its own";
            at += 2;
            var count = 0;
            if (at < _blockLast && IsMark(_tokens[at], '='))
            {
                for (at++; at < _blockLast && !IsMark(_tokens[at], ';'); at++)
                {
                    if (_tokens[at].Kind == TokenKind.Word && Word(_tokens[at]) is "true" or "false" && count < numbers.Length)
                        numbers[count++] = Word(_tokens[at]) == "true" ? 1 : 0;
                    if (_tokens[at].Kind != TokenKind.Number || count == numbers.Length) continue;
                    if (!float.TryParse(Word(_tokens[at]).TrimEnd('u', 'f'), NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
                        return $"{At(_tokens[at])}: `{Word(_tokens[at])}` is not a number";
                    numbers[count++] = IsMark(_tokens[at - 1], '-') ? -number : number;
                }
            }
            if (at >= _blockLast || !IsMark(_tokens[at], ';')) return $"{At(type)}: `{name}` ends with `;`";
            at++;
            var first4 = count == 0 ? Vector4.Zero : count == 1 ? new Vector4(numbers[0]) : new Vector4(numbers[0], numbers[1], numbers[2], numbers[3]);
            values.Add(new SurfaceValue(name, kind, first4));
            _declared.Add(name);
        }
        return null;
    }

    /// <summary>The shader compiled alone, its stage a function the engine's own fragment stage calls, as the shading
    /// would: what the compiler says against it, at the file's own lines.</summary>
    private string? Checked()
    {
        // The block becomes values of the stage's run, on the lines it was on; the stage a function.
        var fragment = _tokens[_fragmentFirst];
        var edits = new List<(int Start, int End, string With)>
        {
            (fragment.Start, fragment.Start + fragment.Length, FragmentHeader),
        };
        if (_blockFirst >= 0)
        {
            var (start, end) = (_tokens[_blockFirst].Start, _tokens[_blockLast].Start + 1);
            var declared = new StringBuilder();
            foreach (var value in Values) declared.Append($"private {KindWord(value.Kind)} {value.Name}; ");
            edits.Add((start, end, declared.Append('\n', Text.AsSpan(start, end - start).Count('\n')).ToString()));
        }
        edits.Sort((one, other) => one.Start.CompareTo(other.Start));
        var text = new StringBuilder(Inputs.Value).Append(' ');
        var copiedTo = 0;
        foreach (var (start, end, with) in edits)
        {
            text.Append(Text, copiedTo, start - copiedTo).Append(with);
            copiedTo = end;
        }
        text.Append(Text, copiedTo, Text.Length - copiedTo).Append(EnginePart);
        var compiled = Fluxion.ShaderCompiler.ShaderCompiler.Compile(text.ToString(), new ShaderOptions { Targets = ShaderTargets.Hlsl50 });
        if (compiled.Ok) return null;
        if (compiled.Problems is not { Length: > 0 } problems) return compiled.Log.Trim();
        var lines = Text.Count('\n') + 1;
        var problem = problems[0];
        var (line, column) = ((int)problem.Line, (int)problem.Column);
        if (line > lines) return $"the engine's part, {line - lines}:{column}: {problem.Message}";
        if (line == 1) column = Math.Max(column - Inputs.Value.Length - 1, 1);
        if (line == fragment.Line && column > fragment.Column) column -= FragmentHeader.Length - FragmentWord.Length;
        return $"{line}:{column}: {problem.Message}";
    }

    private int Closing(int open)
    {
        var depth = 0;
        for (var index = open; index < _tokens.Count; index++)
        {
            if (IsMark(_tokens[index], '{')) depth++;
            else if (IsMark(_tokens[index], '}') && --depth == 0) return index;
        }
        return -1;
    }

    private string Word(Token token) => Text.Substring(token.Start, token.Length);
    private bool IsMark(Token token, char mark) => token.Kind == TokenKind.Mark && Text[token.Start] == mark;
    private static string At(Token token) => $"{token.Line}:{token.Column}";

    /// <summary>A file of Fluxion Shader on one line, its comments left out, for the shader's own lines to follow it
    /// on its first.</summary>
    private static string OneLine(string text)
    {
        var line = new StringBuilder();
        foreach (var part in text.Split('\n'))
        {
            var trimmed = part.Trim();
            if (trimmed.Length > 0 && !trimmed.StartsWith("//", StringComparison.Ordinal)) line.Append(trimmed).Append(' ');
        }
        return line.ToString().TrimEnd();
    }

    private enum TokenKind : byte { Word, Number, Mark }

    private readonly record struct Token(TokenKind Kind, int Start, int Length, int Line, int Column);

    private static List<Token> Tokens(string text, out string? problem)
    {
        var tokens = new List<Token>();
        problem = null;
        var (line, lineStart, at) = (1, 0, 0);
        while (at < text.Length)
        {
            var character = text[at];
            if (character == '\n')
            {
                (line, lineStart) = (line + 1, at + 1);
                at++;
            }
            else if (char.IsWhiteSpace(character)) at++;
            else if (character == '/' && at + 1 < text.Length && text[at + 1] == '/')
            {
                while (at < text.Length && text[at] != '\n') at++;
            }
            else if (character == '/' && at + 1 < text.Length && text[at + 1] == '*')
            {
                at += 2;
                while (at + 1 < text.Length && !(text[at] == '*' && text[at + 1] == '/'))
                {
                    if (text[at] == '\n') (line, lineStart) = (line + 1, at + 1);
                    at++;
                }
                at += 2;
            }
            else
            {
                var start = at;
                var kind = TokenKind.Mark;
                if (char.IsLetter(character) || character == '_')
                {
                    kind = TokenKind.Word;
                    while (at < text.Length && (char.IsLetterOrDigit(text[at]) || text[at] == '_')) at++;
                }
                else if (char.IsDigit(character) || (character == '.' && at + 1 < text.Length && char.IsDigit(text[at + 1])))
                {
                    kind = TokenKind.Number;
                    while (at < text.Length && (char.IsLetterOrDigit(text[at]) || text[at] == '.'
                                                || ((text[at] == '-' || text[at] == '+') && (text[at - 1] == 'e' || text[at - 1] == 'E')))) at++;
                }
                else
                {
                    if (character == '#' && problem is null) problem = $"{line}:{at - lineStart + 1}: `#`: a 3D shader is one file, and includes nothing";
                    at++;
                }
                tokens.Add(new Token(kind, start, at - start, line, start - lineStart + 1));
            }
        }
        return tokens;
    }
}
