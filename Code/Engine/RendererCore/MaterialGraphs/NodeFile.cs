// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Text;
using Fluxion.Core.Graphics;
using Fluxion.Core.Scripting;
using Fluxion.ShaderCompiler;

namespace Fluxion.MaterialGraphs;

/// <summary>
/// A shader file whose functions are nodes. A parameter is an input, what the function gives is the output, and the comment above it says what it does.
/// <code>
/// // Mixes two values: all of the background at 0, all of the foreground at 1.
/// [[node("mix"), group("mixing"), types("float", "color3"), also("lerp"), everyday]]
/// any mix_values([[input("fg")]] any foreground, [[input("bg")]] any background, [[range(0, 1)]] float mix) {
///     return background + (foreground - background) * mix;
/// }
/// </code>
/// <c>any</c> is each of the types that <c>types</c> names, and <c>texel.any</c> as many parts of a longer one. A project's own file needs none of the hints: its one function is the node. Where a file has
/// several, those with <c>node</c> before them are nodes, and the others are there for them.
/// </summary>
internal sealed class NodeFile
{
    private const string Any = "any", ConstWord = "const";

    /// <summary>A function or a constant of the file as others take it in.</summary>
    /// <param name="Text">Without its hints.</param>
    private sealed record Piece(string Name, string Text, bool IsAny, HashSet<string> Uses);

    private readonly record struct Token(int Start, int End, string Word);

    private readonly byte[] _text;
    private readonly List<Token> _tokens = [];
    private readonly List<Piece> _pieces = [];
    private readonly List<ShaderFault> _faults = [];

    private NodeFile(string name, string text, bool isOwn)
    {
        (Name, Text, _text) = (name, text, Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n")));
        Kinds = Read(isOwn);
    }

    public static NodeFile Read(string name, string text, bool isOwn) => new(name, text, isOwn);

    /// <summary>The file's path, or its name among the engine's.</summary>
    public string Name { get; }
    /// <summary>The file as it stands.</summary>
    public string Text { get; }
    public IReadOnlyList<NodeKind> Kinds { get; }
    public IReadOnlyList<ShaderFault> Faults => _faults;

    private string Slice(int from, int to) => Encoding.UTF8.GetString(_text.AsSpan(from, to - from));

    private List<NodeKind> Read(bool isOwn)
    {
        try
        {
            foreach (var token in ShaderCompiler.ShaderCompiler.Tokenize(_text))
                if (token.Kind != ShaderCompiler.ShaderCompiler.TokenEof) _tokens.Add(new((int)token.Offset, (int)(token.Offset + token.Length), Slice((int)token.Offset, (int)(token.Offset + token.Length))));
        }
        catch (ShaderException)
        {
            // The compiler says below what is no word of the language.
            _tokens.Clear();
        }
        CutToPieces();
        // Any of its types stands for all of them while the compiler looks at it.
        var described = ShaderCompiler.ShaderCompiler.Compile(WithAnyAs(GraphType.Vector3), new ShaderOptions { Targets = ShaderTargets.None, Library = true, Describe = true });
        foreach (var problem in described.Problems) _faults.Add(new((int)problem.Line, (int)problem.Column, problem.Message));
        if (described.Problems.Length > 0) return [];
        var kinds = new List<NodeKind>();
        var isAlone = isOwn && !Array.Exists(described.Functions, static function => Hint(function.About, "node") is not null);
        if (isAlone && described.Functions.Length != 1)
        {
            _faults.Add(described.Functions.Length == 0 ? new(1, 1, "a node is a function, and there is none here")
                : new((int)described.Functions[1].About.Place.Line, (int)described.Functions[1].About.Place.Column, "write [[node]] before each function that is a node: there are several here"));
            return [];
        }
        foreach (var function in described.Functions)
            if (isAlone || Hint(function.About, "node") is not null || Hint(function.About, "end") is not null) kinds.Add(KindOf(function, described.Functions, isOwn));
        return kinds;
    }

    // ---- Its pieces

    /// <summary>Finds each function and constant, with what it calls of the others.</summary>
    private void CutToPieces()
    {
        var (depth, first) = (0, 0);
        for (var index = 0; index < _tokens.Count; index++)
        {
            var word = _tokens[index].Word;
            if (word is "{" or "(" or "[") depth++;
            else if (word is "}" or ")" or "]") depth--;
            if (depth != 0 || word is not ("}" or ";")) continue;
            var from = first;
            while (IsHint(from)) from = BehindHint(from);
            var nameAt = _tokens[from].Word == ConstWord ? from + 2 : from + 1;
            var isAny = false;
            var uses = new HashSet<string>(StringComparer.Ordinal);
            for (var at = from; at <= index; at++)
            {
                isAny |= _tokens[at].Word == Any;
                if (at != nameAt) uses.Add(_tokens[at].Word);
            }
            if (nameAt < index) _pieces.Add(new(_tokens[nameAt].Word, Unhinted(from, index), isAny, uses));
            first = index + 1;
        }
    }

    private bool IsHint(int index) => index + 1 < _tokens.Count && _tokens[index].Word == "[" && _tokens[index + 1].Word == "[" && _tokens[index + 1].Start == _tokens[index].End;

    private int BehindHint(int index)
    {
        while (index + 1 < _tokens.Count && !(_tokens[index].Word == "]" && _tokens[index + 1].Word == "]")) index++;
        return Math.Min(index + 2, _tokens.Count - 1);
    }

    private string Unhinted(int first, int last)
    {
        var text = new StringBuilder();
        var copied = _tokens[first].Start;
        for (var index = first; index <= last; index++)
        {
            if (!IsHint(index)) continue;
            text.Append(Slice(copied, _tokens[index].Start));
            index = BehindHint(index);
            copied = _tokens[index].Start;
        }
        return text.Append(Slice(copied, _tokens[last].End)).ToString();
    }

    /// <summary>What stands for <c>any</c>: a type, or behind a dot as many parts as it has.</summary>
    private static string AnyAs(GraphType type, bool isBehindDot) => isBehindDot ? "xyzw"[..type.Count()] : type.InShader();

    private string WithAnyAs(GraphType type)
    {
        var text = new StringBuilder(_text.Length);
        var (copied, before) = (0, "");
        foreach (var token in _tokens)
        {
            if (token.Word == Any)
            {
                text.Append(Slice(copied, token.Start)).Append(AnyAs(type, before == "."));
                copied = token.End;
            }
            before = token.Word;
        }
        return text.Append(Slice(copied, _text.Length)).ToString();
    }

    /// <summary>Takes a function, and what it needs of the file, into a shader. Says what it is called there.</summary>
    /// <param name="taken">What the shader has, by name.</param>
    /// <param name="isEngines">Whether the engine has something of a name in every such shader.</param>
    public string Take(string function, GraphType type, Dictionary<string, string> taken, Func<string, bool> isEngines, List<string> into)
    {
        if (!_needsType.TryGetValue(function, out var needsType)) needsType = _needsType[function] = NeedsType(PieceOf(function), []);
        var plain = needsType ? $"{function}_{type.InShader()}" : function;
        var (called, owner) = (plain, $"{Name}:{plain}");
        // Another file may have a function of the same name.
        for (var number = 2; taken.TryGetValue(called, out var from) || isEngines(called); number++)
        {
            if (from == owner) return called;
            called = $"{plain}_{number}";
        }
        taken.Add(called, owner);
        var piece = PieceOf(function);
        var renamed = new Dictionary<string, string>(StringComparer.Ordinal) { [function] = called };
        foreach (var other in _pieces)
            if (other != piece && piece.Uses.Contains(other.Name)) renamed[other.Name] = Take(other.Name, type, taken, isEngines, into);
        into.Add(Renamed(piece.Text, renamed, type));
        return called;
    }

    /// <summary>Whether a function is another one for each type; asked for each node of a graph.</summary>
    private readonly ConcurrentDictionary<string, bool> _needsType = new(StringComparer.Ordinal);

    private Piece PieceOf(string function) => _pieces.Find(piece => piece.Name == function) ?? throw new ArgumentException($"{Name} has no function {function}");

    private bool NeedsType(Piece piece, HashSet<string> seen) =>
        seen.Add(piece.Name) && (piece.IsAny || _pieces.Exists(other => other != piece && piece.Uses.Contains(other.Name) && NeedsType(other, seen)));

    private static string Renamed(string text, Dictionary<string, string> names, GraphType type)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var made = new StringBuilder(text.Length);
        var (copied, before) = (0, "");
        foreach (var token in ShaderCompiler.ShaderCompiler.Tokenize(bytes))
        {
            if (token.Kind == ShaderCompiler.ShaderCompiler.TokenEof) break;
            var (start, end) = ((int)token.Offset, (int)(token.Offset + token.Length));
            var word = Encoding.UTF8.GetString(bytes.AsSpan(start..end));
            var isBehindDot = before == ".";
            var other = word == Any ? AnyAs(type, isBehindDot) : isBehindDot ? null : names.GetValueOrDefault(word);
            if (other is not null && other != word)
            {
                made.Append(Encoding.UTF8.GetString(bytes.AsSpan(copied..start))).Append(other);
                copied = end;
            }
            before = word;
        }
        return made.Append(Encoding.UTF8.GetString(bytes.AsSpan(copied..))).ToString();
    }

    // ---- What its hints say

    private static ShaderHint? Hint(ShaderAbout about, string name)
    {
        foreach (var hint in about.Hints)
            if (hint.Name == name) return hint;
        return null;
    }

    private static string? TextOf(ShaderAbout about, string name) => Hint(about, name) is { Arguments: [{ Kind: not ShaderArgumentKind.Number } text, ..] } ? text.Text : null;

    private static string[] TextsOf(ShaderAbout about, string name) => Hint(about, name) is { } hint ? [.. hint.Arguments.Select(static argument => argument.Text)] : [];

    /// <summary>What is said for a graph alone, and is no hint of a shader's own values.</summary>
    private static readonly HashSet<string> OfGraphs = new(StringComparer.Ordinal)
    {
        "node", "types", "icon", "also", "everyday", "picture", "outputs", "passes", "end", "only_in", "writes", "beside", "fixed", "input", "value", "start", "given", "word", "engine", "sampled", "seldom", "typed", "choice", "key", "picture_key", "attribute", "anything", "ignores", "pixels", "kept", "type", "ours", "next",
    };

    private FieldHints HintsOf(ShaderAbout about) => ShaderHints.Of(about with { Hints = [.. about.Hints.Where(static hint => !OfGraphs.Contains(hint.Name))] },
        (place, message) => _faults.Add(new((int)place.Line, (int)place.Column, message, IsFault: false)));

    /// <summary>Whether a type was <c>any</c> before the compiler looked at it.</summary>
    private bool WasAny(string function, string? parameter)
    {
        for (var index = 1; index + 1 < _tokens.Count; index++)
        {
            if (_tokens[index].Word != function || _tokens[index + 1].Word != "(") continue;
            if (parameter is null) return _tokens[index - 1].Word == Any;
            for (var at = index + 1; at < _tokens.Count && _tokens[at].Word != "{"; at++)
                if (_tokens[at].Word == parameter && _tokens[at + 1].Word is "," or ")") return _tokens[at - 1].Word == Any;
        }
        return false;
    }

    private NodeKind KindOf(ShaderFunction function, ShaderFunction[] all, bool isOwn)
    {
        var about = function.About;
        var inputs = new List<NodeInput>();
        var words = new HashSet<string>(StringComparer.Ordinal);
        // Each parameter is one of the node's inputs, a word of the engine's, or a texel of a picture, whose place may be worked out of further inputs.
        NodeArgument[] Take(ShaderFunction from) => [.. from.Parameters.Select(NodeArgument (parameter) =>
        {
            if (TextOf(parameter.About, "word") is { } word)
            {
                words.Add(word);
                return new NodeArgument.OfWord(word);
            }
            if (Hint(parameter.About, "sampled") is { Arguments: [{ } picture, .. var rest] })
            {
                var isEngines = picture.Kind == ShaderArgumentKind.Word;
                if (isEngines) words.Add(picture.Text);
                else if (!inputs.Exists(input => input.Name == picture.Text)) inputs.Add(new(picture.Text, GraphType.Picture, HintsOf(parameter.About)));
                var place = rest is [{ } named, ..] ? Array.Find(all, other => other.Name == named.Text) : null;
                return new NodeArgument.OfPicture(picture.Text, isEngines, place?.Name, place is null ? [] : Take(place));
            }
            if (TextOf(parameter.About, "next") is { } slope) return new NodeArgument.OfNext(slope);
            if (Hint(parameter.About, "engine") is not null) return new NodeArgument.OfPlace(GivenOf(parameter.About));
            var input = InputOf(from.Name, parameter);
            if (!inputs.Exists(other => other.Name == input.Name)) inputs.Add(input);
            return new NodeArgument.OfInput(input.Name, Hint(parameter.About, "kept") is not null);
        })];
        var arguments = Take(function);
        var isEnd = Hint(about, "end") is not null;
        var gives = WasAny(function.Name, null) ? GraphType.None : GraphTypes.Of(function.Returns, Hint(about, "colour") is not null);
        var types = TextsOf(about, "types").Select(GraphTypes.Of).Where(static type => type != GraphType.None).ToArray();
        // It gives what it is made for, but where that would be more or fewer numbers: how long a way is, is one.
        var isMadeFor = types.Length > 0 && (gives == GraphType.None || types.All(type => type.Count() == gives.Count()));
        var outputs = Hint(about, "outputs") is { } named
            ? named.Arguments.Select((argument, lane) => new NodeOutput(argument.Text, GraphType.Number) { Lanes = "xyzw"[lane].ToString() }).ToArray()
            : [new NodeOutput(NodeOutput.Only, isMadeFor ? GraphType.None : gives)];
        var name = TextOf(about, "node") ?? TextOf(about, "end") ?? function.Name;
        return new(name, HintsOf(about with { Hints = [.. about.Hints.Where(static hint => hint.Name is not "colour")] }))
        {
            Inputs = inputs, Outputs = isEnd && types is [GraphType.Material] ? [] : isEnd ? [new(NodeOutput.Only, GraphType.None)] : outputs, Types = types.Length > 0 ? types : isEnd ? [GraphType.Surface] : outputs.Length > 1 ? [GraphType.Several] : [gives],
            Group = TextOf(about, "group") ?? (isEnd ? "surface" : isOwn ? "own" : "other"), Icon = TextOf(about, "icon"), AlsoCalled = TextsOf(about, "also"),
            IsEveryday = Hint(about, "everyday") is not null, HasPicture = Hint(about, "picture") is not null, IsDirection = TextsOf(about, "picture").Contains("direction"), IsEnd = isEnd, OnlyIn = [.. TextsOf(about, "only_in").Select(static ending => "." + ending)],
            File = Name, Function = function.Name, IsOwn = isOwn, Source = this, Passes = Hint(about, "passes") is not null, Ignored = TextsOf(about, "ignores"), IsForPixels = Hint(about, "pixels") is not null, IsNamedOurs = Hint(about, "ours") is not null, Gives = gives, Arguments = arguments, Words = [.. words],
            Writes = isEnd ? [.. all.Where(other => Hint(other.About, "writes") is { Arguments: [_, .. var of] } && Array.Exists(of, end => end.Text == name))
                .Select(other => new NodeWrite(TextOf(other.About, "writes")!, other.Name, Take(other), GraphTypes.Of(other.Returns)) { Beside = TextOf(other.About, "beside") })] : [],
            Fixed = [.. about.Hints.Where(static hint => hint.Name == "fixed" && hint.Arguments.Length == 2).Select(static hint => (hint.Arguments[0].Text, hint.Arguments[1].Text))],
        };
    }

    private static float[]? NumbersOf(ShaderHint? hint, string[] choices) =>
        hint is { Arguments.Length: > 0 } ? [.. hint.Arguments.Select(argument => argument.Kind == ShaderArgumentKind.Number ? argument.Number : Math.Max(0, Array.IndexOf(choices, argument.Text)))] : null;

    private static GivenValue GivenOf(ShaderAbout about) => Enum.TryParse<GivenValue>(TextOf(about, "given"), ignoreCase: true, out var given) ? given : GivenValue.None;

    private NodeInput InputOf(string function, ShaderParameter parameter)
    {
        var about = parameter.About;
        var choices = TextsOf(about, "choice");
        var type = TextOf(about, "type") is { } said ? GraphTypes.Of(said) : WasAny(function, parameter.Name) ? GraphType.None : choices.Length > 0 ? GraphType.Text : GraphTypes.Of(parameter.Type, Hint(about, "colour") is not null);
        return new(TextOf(about, "input") ?? parameter.Name, type, HintsOf(about))
        {
            Choices = choices, TakesAny = Hint(about, "anything") is not null, IsSeldom = Hint(about, "seldom") is not null, IsOurs = Hint(about, "ours") is not null, IsAttribute = Hint(about, "attribute") is not null, IsTyped = Hint(about, "typed") is not null,
            Usual = NumbersOf(Hint(about, "value"), choices) ?? [0], Start = NumbersOf(Hint(about, "start"), choices),
            Given = GivenOf(about),
            Key = TextOf(about, "key"), PictureKey = TextOf(about, "picture_key"),
        };
    }
}
