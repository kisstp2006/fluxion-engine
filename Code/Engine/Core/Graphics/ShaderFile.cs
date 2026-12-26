// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text;
using Fluxion.Core.Scripting;
using Fluxion.ShaderCompiler;

namespace Fluxion.Core.Graphics;

/// <summary>Something said of a shader file, at its own line and column, both from one.</summary>
/// <param name="IsFault">Whether the shader cannot be drawn with it; what is only odd is said too.</param>
public readonly record struct ShaderFault(int Line, int Column, string Message, bool IsFault = true)
{
    /// <summary>What mends it when it is written at its place; null where nobody can say that but who wrote the shader.</summary>
    public string? Missing { get; init; }

    public override string ToString() => $"{Line}:{Column}: {Message}";
}

/// <summary>One of a shader file's own values, a field of its uniform block.</summary>
/// <param name="Offset">Where it is in the block, in bytes.</param>
/// <param name="Default">What it is where nobody sets it; a number is in X.</param>
public sealed record ShaderFileValue(string Name, ShaderType Type, uint Offset, Vector4 Default, FieldHints Hints)
{
    /// <summary>How many numbers it is, one to four.</summary>
    public int Count => Type switch { ShaderType.Vec2 => 2, ShaderType.Vec3 => 3, ShaderType.Vec4 => 4, _ => 1 };

    public bool IsWhole => Type is ShaderType.Int or ShaderType.Uint;
}

/// <summary>One of a shader file's own pictures.</summary>
public sealed record ShaderFilePicture(string Name, FieldHints Hints)
{
    public ShaderPictureReading Reading { get; } = Hints.Get<ShaderPictureAttribute>()?.Reading ?? ShaderPictureReading.Colour;
    /// <summary>What is read where nobody gave a picture.</summary>
    public ShaderPictureStandIn StandIn { get; } = Hints.Get<ShaderStandInAttribute>()?.StandIn
        ?? (Hints.Get<ShaderPictureAttribute>()?.Reading == ShaderPictureReading.Normal ? ShaderPictureStandIn.FlatNormal : ShaderPictureStandIn.White);
}

/// <summary>
/// A shader a game writes in a file: Fluxion Shader with the stages its <see cref="ShaderFileKind"/> says, functions and constants beside them, one
/// uniform block of the shader's own values, each with what it is by default after <c>=</c>, and pictures of its own. The engine's part, put after it,
/// says the names it reads and writes and has the stages that call it.
/// <para>Every mistake is in <see cref="Faults"/>, at the file's own lines. What is declared and not read yet is no mistake: it is left out of
/// <see cref="Source"/> and is still among the values.</para>
/// </summary>
public sealed class ShaderFile
{
    private const string BlockWord = "uniform", PictureWord = "texture2d", IncludeMark = "#";
    private static readonly HashSet<string> TypeWords = new(Enum.GetValues<ShaderType>().Select(type => ShaderCompiler.ShaderCompiler.Spelling(type, 0)), StringComparer.Ordinal);
    /// <summary>Words that begin what a file leaves to the engine.</summary>
    private static readonly HashSet<string> EngineDeclares = new(StringComparer.Ordinal)
    {
        "attribute", "varying", "texture2d_shadow", "texture2d_array", "texture3d", "texture_cube", "sampler", "buffer", "readonly", "image2d", "image3d", "image2d_array", "shared", "struct",
        "payload", "raytree",
    };
    private static readonly HashSet<string> StageWords = new(StringComparer.Ordinal) { "vertex", "fragment", "compute", "task", "mesh" };

    /// <summary>A word of the file replaced by another: where in its line, and how long both are.</summary>
    private readonly record struct Edit(int Line, int Column, int Length, int With);

    /// <summary>One of the file's words, numbers and marks.</summary>
    private readonly record struct Token(int Start, int Length, uint Kind, int Line, int Column);

    private readonly List<Edit> _edits = [];
    private readonly List<ShaderFault> _faults = [];
    private readonly Token[] _tokens;
    /// <summary>The file with blanks for the slots it writes: each block and picture is given the next that is free.</summary>
    private string _slotless;
    private readonly HashSet<string> _words = new(StringComparer.Ordinal);
    private readonly HashSet<string> _declared = new(StringComparer.Ordinal);
    /// <summary>The block of its values and its pictures: what is left out where the engine keeps those elsewhere.</summary>
    private readonly List<(int First, int Last, string Name, bool IsBlock)> _bound = [];
    private readonly Dictionary<string, (int Word, int Open, int Last)> _stages = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ShaderAbout> _aboutStages = new(StringComparer.Ordinal);

    private ShaderFile(ShaderFileKind kind, string name, string text)
    {
        (Kind, Name, Text) = (kind, name, text);
        _tokens = Tokens();
        _slotless = Text;
        if (_tokens.Length > 0) Look();
        Check();
        _faults.Sort(static (one, other) => (one.Line, one.Column).CompareTo((other.Line, other.Column)));
    }

    /// <summary>The file read and checked.</summary>
    /// <param name="name">What the log calls it.</param>
    public static ShaderFile Read(ShaderFileKind kind, string name, string text) => new(kind, name, text.ReplaceLineEndings("\n"));

    public ShaderFileKind Kind { get; }
    public string Name { get; }
    public string Text { get; }
    /// <summary>Everything said of it, in the order of its lines.</summary>
    public IReadOnlyList<ShaderFault> Faults => _faults;
    public bool CanBeDrawn => !_faults.Exists(fault => fault.IsFault);
    /// <summary>Its own values, in the order its block has them; none of a file that cannot be drawn.</summary>
    public IReadOnlyList<ShaderFileValue> Values { get; private set; } = [];
    public IReadOnlyList<ShaderFilePicture> Pictures { get; private set; } = [];
    /// <summary>What its uniform block is called and how many bytes it is; nothing and nought without one, or where nothing of it is read.</summary>
    public string BlockName { get; private set; } = "";
    public int BlockSize { get; private set; }
    /// <summary>The whole shader: the file with its stages made functions, then the engine's part.</summary>
    public string Source { get; private set; } = "";

    /// <summary>Whether the file has the word, that is whether it reads, writes or calls what the engine calls so.</summary>
    public bool Has(string word) => _words.Contains(word);

    public bool HasStage(string word) => _stages.ContainsKey(word);

    /// <summary>Whether one of its stages has the word, itself or in what stands beside the stages, which it may call.</summary>
    public bool Has(string stage, string word)
    {
        for (var index = 0; index < _tokens.Length; index++)
        {
            if (OtherStageFrom(index, stage) is >= 0 and var last) index = last;
            else if (WordAt(index) == word && WordAt(index - 1) != ".") return true;
        }
        return false;
    }

    /// <summary>The last token of the stage that begins at a token, its hints counted, where that is another than <paramref name="stage"/>; -1 at any
    /// other token.</summary>
    private int OtherStageFrom(int token, string stage)
    {
        foreach (var (word, place) in _stages)
            if (word != stage && (place.Word == token || IsHintMark(token) && StageOf(token) == word)) return place.Last;
        return -1;
    }

    /// <summary>What the file says of one of its stages.</summary>
    public FieldHints HintsOf(string stage) => _aboutStages.TryGetValue(stage, out var about) ? ShaderHints.Of(about, static (_, _) => { }) : FieldHints.None;

    /// <summary>The place of a value among <see cref="Values"/>, by its name or one it had before; -1 for one it does not have.</summary>
    public int IndexOf(string name) => IndexOf(Values, name, static value => value.Name, static value => value.Hints);

    public int IndexOfPicture(string name) => IndexOf(Pictures, name, static picture => picture.Name, static picture => picture.Hints);

    private static int IndexOf<T>(IReadOnlyList<T> all, string name, Func<T, string> nameOf, Func<T, FieldHints> hintsOf)
    {
        for (var index = 0; index < all.Count; index++)
            if (nameOf(all[index]) == name) return index;
        for (var index = 0; index < all.Count; index++)
            if (hintsOf(all[index]).Get<FormerNameAttribute>()?.Names.Contains(name) == true) return index;
        return -1;
    }

    /// <summary>One stage of the file, and what stands beside the stages, as functions of another shader, where many of them stand side by side:
    /// every name it declares has <paramref name="prefix"/> before it, the stage is a function called by that and its word, and its values and pictures
    /// are left to who asks, the values as names that are there and the pictures by what reads them.</summary>
    /// <param name="read">What a call that reads the picture of that name becomes: the word the file calls and the name, to the text up to the place
    /// that is read.</param>
    public string AsFunctions(string stage, string prefix, Func<string, ShaderFilePicture, string> read)
    {
        var text = new StringBuilder(Text.Length * 2);
        var copiedTo = 0;
        void Put(int from, int to, string with)
        {
            text.Append(Text, copiedTo, from - copiedTo).Append(with);
            copiedTo = to;
        }
        for (var index = 0; index < _tokens.Length; index++)
        {
            var token = _tokens[index];
            if (OtherStageFrom(index, stage) is >= 0 and var last)
            {
                Put(token.Start, End(last), "");
                index = last;
                continue;
            }
            if (_bound.Find(bound => bound.First == index) is { Last: > 0 } bound)
            {
                Put(token.Start, End(bound.Last), "");
                index = bound.Last;
                continue;
            }
            // The hints of a stage say nothing here.
            if (IsHintMark(index) && StageOf(index) is { } hinted)
            {
                Put(token.Start, _tokens[_stages[hinted].Word].Start, "");
                index = _stages[hinted].Word - 1;
                continue;
            }
            var word = WordAt(index);
            if (_stages.TryGetValue(word, out var itself) && itself.Word == index)
            {
                Put(token.Start, End(index), $"void {prefix}{word}()");
                continue;
            }
            if (!_declared.Contains(word) || WordAt(index - 1) == ".") continue;
            if (PictureCalled(index) is { } picture)
            {
                var reader = _tokens[index - 2];
                Put(reader.Start, End(index), read(WordAt(index - 2), picture));
            }
            else Put(token.Start, End(index), prefix + word);
        }
        return text.Append(Text, copiedTo, Text.Length - copiedTo).ToString();
    }

    /// <summary>The picture of its own that is read at a token: the first of what a function is given.</summary>
    private ShaderFilePicture? PictureCalled(int token) => WordAt(token - 1) == "(" && IndexOfPicture(WordAt(token)) is >= 0 and var index ? Pictures[index] : null;

    /// <summary>The stage a hint before it is said of.</summary>
    private string? StageOf(int hint)
    {
        var index = hint;
        while (IsHintMark(index))
        {
            while (index < _tokens.Length && !(WordAt(index) == "]" && WordAt(index + 1) == "]")) index++;
            index += 2;
        }
        return _stages.FirstOrDefault(stage => stage.Value.Word == index).Key;
    }

    private bool IsHintMark(int index) => WordAt(index) == "[" && WordAt(index + 1) == "[" && _tokens[index + 1].Start == _tokens[index].Start + 1;

    private int End(int token) => _tokens[token].Start + _tokens[token].Length;

    private string WordAt(int index) => (uint)index < (uint)_tokens.Length ? Text.Substring(_tokens[index].Start, _tokens[index].Length) : "";

    /// <summary>The file's tokens; none of one with something in it that is nothing of the language, which the compiler then says.</summary>
    private Token[] Tokens()
    {
        var bytes = Encoding.UTF8.GetBytes(Text);
        ShaderToken[] found;
        try
        {
            found = ShaderCompiler.ShaderCompiler.Tokenize(bytes);
        }
        catch (ShaderException)
        {
            return [];
        }
        var tokens = new Token[found.Length];
        var (count, at, place, line, lineStart) = (0, 0, 0, 1, 0);
        foreach (var token in found)
        {
            if (token.Kind == ShaderCompiler.ShaderCompiler.TokenEof) break;
            // The compiler counts in bytes, and a comment may be in any language.
            for (; at < token.Offset; place++)
            {
                if (Text[place] == '\n') (line, lineStart) = (line + 1, place + 1);
                at += char.IsLowSurrogate(Text[place]) ? 0 : char.IsHighSurrogate(Text[place]) ? 4 : Encoding.UTF8.GetByteCount(Text.AsSpan(place, 1));
            }
            tokens[count++] = new Token(place, (int)token.Length, token.Kind, line, place - lineStart + 1);
        }
        return tokens[..count];
    }

    private void Say(int token, string message) => _faults.Add(new ShaderFault(_tokens[token].Line, _tokens[token].Column, message));

    /// <summary>Finds the file's stages, block and pictures and the names it declares, and says what it has that is the engine's.</summary>
    private void Look()
    {
        var (depth, first) = (0, 0);
        for (var index = 0; index < _tokens.Length; index++)
        {
            var word = WordAt(index);
            var kind = _tokens[index].Kind;
            if (kind != ShaderCompiler.ShaderCompiler.TokenNumber && kind != ShaderCompiler.ShaderCompiler.TokenText && WordAt(index - 1) != ".") _words.Add(word);
            if (Kind.Refused.TryGetValue(word, out var why)) Say(index, $"`{word}`: {why}");
            if (kind == ShaderCompiler.ShaderCompiler.TokenIdentifier && TypeWords.Contains(WordAt(index - 1)) && Declares(index)) _declared.Add(word);
            if (word is "{" or "(") depth++;
            else if (word is "}" or ")" && --depth == 0 && word == "}") first = index + 1;
            if (depth != 0) continue;
            if (word == ";") first = index + 1;
            else if (EngineDeclares.Contains(word)) Say(index, $"`{word}` is the engine's: {Kind.What} has values and pictures of its own, and what the engine gives it");
            else if (StageWords.Contains(word) && WordAt(index + 1) == "{") Stage(index, word);
            else if (word == BlockWord && Closing(index) is var last and > 0)
            {
                if (_bound.Exists(bound => bound.IsBlock)) Say(index, $"the values of {Kind.What} are one uniform block, and this is another");
                else
                {
                    _bound.Add((first, last, WordAt(index + 1), true));
                    BlankSlot(index + 2);
                }
            }
            else if (word == PictureWord)
            {
                var end = index;
                while (end < _tokens.Length - 1 && WordAt(end) != ";") end++;
                _bound.Add((first, end, WordAt(index + 1), false));
                BlankSlot(index + 2);
            }
        }
        foreach (var stage in Kind.Stages)
            if (stage.IsNeeded && !_stages.ContainsKey(stage.Word)) _faults.Add(new ShaderFault(1, 1, $"there is no {stage.Word} stage, `{stage.Word} {{ }}`, which {Kind.What} has to have: {stage.Doc}"));
        if (_stages.Count == 0 && _faults.Count == 0)
            _faults.Add(new ShaderFault(1, 1, $"there is no stage: {string.Join(", or ", Kind.Stages.Select(stage => $"`{stage.Word} {{ }}`, where {stage.Doc}"))}"));
        foreach (var (word, place) in _stages) LookInStage(Kind.Stages.First(stage => stage.Word == word), place.Open, place.Last);
    }

    /// <summary>Says what a stage has that is there in another one alone, or means nothing in it.</summary>
    private void LookInStage(ShaderFileStage stage, int open, int last)
    {
        for (var index = open; index < last; index++)
        {
            var word = WordAt(index);
            if (WordAt(index - 1) == ".") continue;
            if (stage.Refused?.TryGetValue(word, out var why) == true) Say(index, $"`{word}`: {why}");
            else if (Kind.Words.FirstOrDefault(known => known.Name == word) is { Stage: { } its } && its != stage.Word) Say(index, $"`{word}` is there in the {its} stage alone");
        }
    }

    /// <summary>Takes a slot, <c>: 3</c>, out of what is compiled. Files from before the compiler gave them out have one.</summary>
    private void BlankSlot(int colon)
    {
        if (WordAt(colon) != ":" || _tokens[colon + 1].Kind != ShaderCompiler.ShaderCompiler.TokenNumber) return;
        var (from, to) = (_tokens[colon].Start, End(colon + 1));
        _slotless = string.Concat(_slotless.AsSpan(0, from), new string(' ', to - from), _slotless.AsSpan(to));
    }

    private bool Declares(int name)
    {
        if (!Kind.Words.Any(word => word.Name == WordAt(name))) return true;
        Say(name, $"`{WordAt(name)}` is the engine's: call it something else");
        return false;
    }

    private void Stage(int index, string word)
    {
        if (!Kind.Stages.Any(stage => stage.Word == word)) Say(index, $"{Kind.What} has no {word} stage: it has {string.Join(" and ", Kind.Stages.Select(stage => stage.Word))}");
        else if (_stages.ContainsKey(word)) Say(index, $"{Kind.What} has one {word} stage, and this is another");
        else _stages.Add(word, (index, index + 1, Closing(index)));
    }

    /// <summary>The brace that closes the first one from <paramref name="index"/> on; -1 without one.</summary>
    private int Closing(int index)
    {
        var depth = 0;
        for (; index < _tokens.Length; index++)
        {
            var word = WordAt(index);
            if (word == "{") depth++;
            else if (word == "}" && --depth == 0) return index;
        }
        return -1;
    }

    /// <summary>Compiles the file with the engine's part, finds its values and pictures, and says what is wrong with it.</summary>
    private void Check()
    {
        var file = Rewritten();
        var engine = Kind.EnginePart(this);
        var compiled = ShaderCompiler.ShaderCompiler.Compile(file + "\n" + engine, new ShaderOptions { Targets = ShaderTargets.Hlsl50, Library = true, Describe = true });
        foreach (var problem in compiled.Problems) Say(problem);
        var lines = LineCount;
        // Where the engine's part begins, its own begins too.
        foreach (var function in compiled.Functions)
            if (function.About.Place.Line <= lines && Kind.Stages.FirstOrDefault(stage => stage.Function == function.Name) is { } stage) Take(stage, function.About);
        var pictures = new List<ShaderFilePicture>();
        foreach (var texture in compiled.Textures)
            if (texture.About.Place.Line <= lines) pictures.Add(new ShaderFilePicture(texture.Name, ShaderHints.Of(texture.About, Odd)));
        if (pictures.Count > Kind.MostPictures) Say(compiled.Textures[Kind.MostPictures].About.Place, $"{Kind.What} has at most {Kind.MostPictures} pictures of its own");
        var values = new List<ShaderFileValue>();
        var own = Array.Find(compiled.Blocks, block => block.About.Place.Line <= lines);
        foreach (var field in own?.Fields ?? [])
        {
            if (field.Count > 1 || field.Type is not (ShaderType.Float or ShaderType.Int or ShaderType.Uint or ShaderType.Vec2 or ShaderType.Vec3 or ShaderType.Vec4))
                Say(field.About.Place, $"`{field.Name}`: the values of {Kind.What} are numbers and vectors of two to four floats");
            if (values.Count == Kind.MostValues) Say(field.About.Place, $"{Kind.What} has at most {Kind.MostValues} values of its own");
            values.Add(new ShaderFileValue(field.Name, field.Type, field.Offset, DefaultOf(field), ShaderHints.Of(field.About, Odd)));
        }
        if (!CanBeDrawn) return;
        (Values, Pictures) = (values, pictures);
        var isBlockRead = own is not null && values.Exists(value => Uses(value.Name) > 1);
        (BlockName, BlockSize) = isBlockRead ? (own!.Name, (int)own.Size) : ("", 0);
        Source = Without(file, bound => bound.IsBlock ? isBlockRead : Uses(bound.Name) > 1) + "\n" + engine;
    }

    /// <summary>How often the file has a name, where it is declared among them.</summary>
    private int Uses(string name)
    {
        var uses = 0;
        for (var index = 0; index < _tokens.Length; index++)
            if (WordAt(index - 1) != "." && WordAt(index) == name) uses++;
        return uses;
    }

    private static Vector4 DefaultOf(ShaderField field)
    {
        var numbers = field.Defaults ?? [];
        float Number(int at) => at < numbers.Length ? numbers[at] : 0;
        return new Vector4(Number(0), Number(1), Number(2), Number(3));
    }

    private void Take(ShaderFileStage stage, ShaderAbout about)
    {
        const string Reach = "[[reach(0.5)]] ";
        _aboutStages[stage.Word] = about;
        if (ShaderHints.Of(about, Odd).Get<ReachAttribute>() is null && stage.NeedsReach)
            Say(about.Place, $"say how far the {stage.Word} stage moves a point at most, `{Reach}{stage.Word} {{ }}`: by that the engine knows what of it may be in sight", Reach);
    }

    /// <summary>The file with its stages made functions and its words called as the engine's part does.</summary>
    private string Rewritten()
    {
        var text = new StringBuilder(Text.Length + 64);
        var copiedTo = 0;
        for (var index = 0; index < _tokens.Length; index++)
        {
            var word = WordAt(index);
            var with = _stages.TryGetValue(word, out var stage) && stage.Word == index ? $"void {Kind.Stages.First(known => known.Word == word).Function}()"
                : Kind.Renamed.GetValueOrDefault(word);
            if (with is null || WordAt(index - 1) == ".") continue;
            var token = _tokens[index];
            text.Append(_slotless, copiedTo, token.Start - copiedTo).Append(with);
            copiedTo = token.Start + token.Length;
            _edits.Add(new Edit(token.Line, token.Column, token.Length, with.Length));
        }
        return text.Append(_slotless, copiedTo, _slotless.Length - copiedTo).ToString();
    }

    /// <summary>The file without what nothing reads, which no graphics driver would keep.</summary>
    private string Without(string file, Func<(int First, int Last, string Name, bool IsBlock), bool> isRead)
    {
        if (_bound.TrueForAll(bound => isRead(bound))) return file;
        // What it declares is the same in both texts, and no word in it is replaced.
        foreach (var bound in _bound)
        {
            if (isRead(bound)) continue;
            var declared = _slotless[_tokens[bound.First].Start..End(bound.Last)];
            file = file.Replace(declared, string.Create(declared.Length, declared, static (blank, from) =>
            {
                for (var at = 0; at < blank.Length; at++) blank[at] = from[at] == '\n' ? '\n' : ' ';
            }), StringComparison.Ordinal);
        }
        return file;
    }

    private int LineCount => Text.Count('\n') + 1;

    private void Odd(ShaderPlace place, string message)
    {
        var (line, column) = PlaceOf((int)place.Line, (int)place.Column);
        _faults.Add(new ShaderFault(line, column, message, IsFault: false));
    }

    private void Say(ShaderPlace place, string message, string? missing = null)
    {
        var (line, column) = PlaceOf((int)place.Line, (int)place.Column);
        _faults.Add(new ShaderFault(line, column, message) { Missing = missing });
    }

    /// <summary>What the compiler says, at the file's own place and in the file's own words.</summary>
    private void Say(ShaderProblem problem)
    {
        var message = problem.Message;
        foreach (var (word, with) in Kind.Renamed) message = message.Replace(with, word, StringComparison.Ordinal);
        foreach (var stage in Kind.Stages) message = message.Replace($"`{stage.Function}`", $"`{stage.Word}`", StringComparison.Ordinal);
        if (problem.Line > LineCount)
        {
            // Of the file it is only that something is not there, or is not what the engine's part takes it for.
            if (_faults.Count == 0) _faults.Add(new ShaderFault(1, 1, $"the engine's part, {problem.Line - LineCount}:{problem.Column}: {message}"));
            return;
        }
        var (line, column) = PlaceOf((int)problem.Line, (int)problem.Column);
        if (Text.Split('\n')[line - 1].AsSpan(Math.Min(column - 1, Text.Split('\n')[line - 1].Length)).StartsWith(IncludeMark, StringComparison.Ordinal))
            message = $"{Kind.What} is one file, and includes nothing";
        // What the engine said of the line already is not said again.
        if (!_faults.Exists(fault => fault.IsFault && fault.Line == line)) _faults.Add(new ShaderFault(line, column, message));
    }

    /// <summary>Where in the file a place of the whole shader is, the words replaced on its line taken into account.</summary>
    private (int Line, int Column) PlaceOf(int line, int column)
    {
        var moved = 0;
        foreach (var edit in _edits)
        {
            if (edit.Line != line || column < edit.Column + moved) continue;
            if (column < edit.Column + moved + edit.With) return (line, edit.Column);
            moved += edit.With - edit.Length;
        }
        return (line, column - moved);
    }
}
