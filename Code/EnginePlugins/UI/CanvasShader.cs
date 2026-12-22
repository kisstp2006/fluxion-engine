// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.ShaderCompiler;

namespace Fluxion.Plugins.UI;

/// <summary>One of a control shader's own values: its name, its type, where it is in the shader's block, and what it is
/// where a control does not set it. A number is in X, a vector in as many as it has.</summary>
public readonly record struct CanvasShaderValue(string Name, ShaderType Type, uint Offset, Vector4 Default)
{
    /// <summary>How many numbers it is, one to four.</summary>
    public int Count => Type switch { ShaderType.Vec2 => 2, ShaderType.Vec3 => 3, ShaderType.Vec4 => 4, _ => 1 };
}

/// <summary>A shader a control is drawn by (<see cref="ControlShader"/>), a .shader file: Fluxion Shader with one
/// <c>fragment { }</c> stage that writes <c>target</c>, free functions and constants beside it, and at most one uniform
/// block at slot 1 of its own values, each with its default after <c>=</c>. The stage reads:
/// <list type="bullet">
/// <item><c>TEXTURE</c>, the control's picture, white for a <see cref="ColorRect"/>, and <c>UV</c>, where in it the pixel
/// is;</item>
/// <item><c>COLOR</c>, the control's colour with its fade. A stage that does not read it is tinted and faded all the same
/// by what the control is drawn in (<see cref="UiAppearance"/>), and not by the control's own colour;</item>
/// <item><c>SCREEN_TEXTURE</c>, what has been drawn under the control so far this frame, and <c>SCREEN_UV</c>, where in it
/// the pixel is. In the interface of a separate 2D world the screen is that world's picture;</item>
/// <item><c>VIEW_UV</c>, where on the screen the pixel is from its top left, <c>SCREEN_PIXEL_SIZE</c>, one over the
/// screen's size in pixels, and <c>TIME</c>, the interface's clock in seconds.</item>
/// </list>
/// What it writes is laid over the screen by its alpha. A file that cannot be drawn says why in <see cref="Problem"/>, at
/// its own line and column, and its controls are drawn plain.</summary>
public sealed class CanvasShader : IDisposable
{
    public const string Extension = ".shader";
    /// <summary>The slot a file writes its uniform block at.</summary>
    public const uint ValuesSlot = 1;

    private const string EngineResource = "Fluxion.Interface.control.fxs";
    private const string FragmentWord = "fragment", UniformWord = "uniform", TargetWord = "target", ColorWord = "COLOR";
    private const string PictureName = "TEXTURE", ScreenName = "SCREEN_TEXTURE";
    /// <summary>What the file's fragment stage and its <c>target</c> become, for the engine's stage to finish.</summary>
    private const string StageHeader = "void control_stage()", StageTarget = "control_target";
    private const string TargetDeclared = "private vec4 " + StageTarget + ";\n";
    private static readonly HashSet<string> OtherStages = new(StringComparer.Ordinal) { "vertex", "compute", "task", "mesh" };
    private static readonly HashSet<string> EngineInputs = new(StringComparer.Ordinal) { "attribute", "varying" };
    private static readonly HashSet<string> Bindings = new(StringComparer.Ordinal)
    {
        "texture2d", "texture2d_shadow", "texture2d_array", "texture3d", "texture_cube", "sampler", "buffer", "image2d", "image3d", "image2d_array",
    };
    private static readonly Lazy<string> EnginePart = new(() => GraphicsDevice.ReadShader(typeof(CanvasShader).Assembly, EngineResource));

    /// <summary>A word of the file's replaced: where it was, and where what replaced it is in the source.</summary>
    private readonly record struct Edit(int At, int Length, int SourceAt, int SourceLength);

    private readonly byte[] _text;
    private readonly List<Edit> _edits = [];
    private bool _said;

    private CanvasShader(string name, string text)
    {
        Name = name;
        _text = Encoding.UTF8.GetBytes(text);
        Problem = Read();
        if (Problem is null) return;
        (Values, Block, ReadsPicture, ReadsScreen) = ([], [], false, false);
    }

    public string Name { get; }
    /// <summary>Its own values, in the order its block says them.</summary>
    public IReadOnlyList<CanvasShaderValue> Values { get; private set; } = [];
    /// <summary>Why it cannot be drawn, "line:column: what" at the file's own lines; null when it can.</summary>
    public string? Problem { get; }
    /// <summary>Whether it reads what is drawn under it, which is copied for it then.</summary>
    public bool ReadsScreen { get; private set; }
    /// <summary>Whether it reads the control's picture.</summary>
    public bool ReadsPicture { get; private set; }
    /// <summary>Whether it reads the control's colour, and so fades the control itself.</summary>
    internal bool ReadsColor { get; private set; }
    /// <summary>The whole shader: the file with its stage made a function, then the engine's part.</summary>
    internal string Source { get; private set; } = "";
    /// <summary>Its uniform block's bytes with every value at its default.</summary>
    internal byte[] Block { get; private set; } = [];
    /// <summary>Whether the resources let it go, and what it is drawn with can go too.</summary>
    internal bool LetGo { get; private set; }

    /// <summary>The shader of <paramref name="text"/>, checked; <paramref name="name"/> is what the log calls it.</summary>
    public static CanvasShader Read(string name, string text) => new(name, text.Replace("\r\n", "\n", StringComparison.Ordinal));

    /// <summary>The place of <paramref name="name"/> among <see cref="Values"/>; -1 for one it does not have.</summary>
    public int IndexOf(string name)
    {
        for (var index = 0; index < Values.Count; index++)
            if (Values[index].Name == name) return index;
        return -1;
    }

    /// <summary>Says in the log, once, why it cannot be drawn.</summary>
    internal void Say(string problem)
    {
        if (_said) return;
        _said = true;
        Log.Warning($"{Name}:{problem}: its controls are drawn plain");
    }

    public void Dispose() => LetGo = true;

    /// <summary>Makes the source of the file, compiles it, and finds its values; what is wrong with it otherwise.</summary>
    private string? Read()
    {
        ShaderToken[] tokens;
        try
        {
            tokens = ShaderCompiler.ShaderCompiler.Tokenize(_text);
        }
        catch (ShaderException)
        {
            // The compiler says the same, and where.
            return ProblemOf(ShaderCompiler.ShaderCompiler.Compile(_text, new ShaderOptions { Targets = ShaderTargets.Hlsl50 }));
        }
        if (Rewrite(tokens) is { } mistake) return mistake;

        var compiled = ShaderCompiler.ShaderCompiler.Compile(Source, new ShaderOptions { Targets = ShaderTargets.Hlsl50 });
        if (!compiled.Ok) return ProblemOf(compiled);
        if (Array.Find(compiled.Blocks, static block => block.Slot == ValuesSlot) is not { } own) return null;
        Block = new byte[own.Size];
        var values = new List<CanvasShaderValue>();
        foreach (var field in own.Fields)
        {
            if (field.Count > 1 || field.Type is not (ShaderType.Float or ShaderType.Int or ShaderType.Uint or ShaderType.Vec2 or ShaderType.Vec3 or ShaderType.Vec4))
                return $"{PlaceOf(field.Name, tokens)}: `{field.Name}`: a control shader's own values are numbers and vectors of two to four floats";
            var numbers = field.Defaults ?? [];
            float Number(int at) => at < numbers.Length ? numbers[at] : 0;
            var value = new CanvasShaderValue(field.Name, field.Type, field.Offset, new Vector4(Number(0), Number(1), Number(2), Number(3)));
            values.Add(value);
            Put(Block, value, value.Default, value.Count);
        }
        Values = values;
        return null;
    }

    /// <summary>Writes the first <paramref name="count"/> numbers of <paramref name="number"/> where
    /// <paramref name="value"/> is in a block.</summary>
    internal static void Put(Span<byte> block, in CanvasShaderValue value, Vector4 number, int count)
    {
        var at = block[(int)value.Offset..];
        if (value.Type == ShaderType.Int) BitConverter.TryWriteBytes(at, (int)MathF.Round(number.X));
        else if (value.Type == ShaderType.Uint) BitConverter.TryWriteBytes(at, (uint)MathF.Round(Math.Max(number.X, 0)));
        else for (var index = 0; index < Math.Min(count, value.Count); index++) BitConverter.TryWriteBytes(at[(index * sizeof(float))..], number[index]);
    }

    /// <summary>The source: the file's stage a function and its <c>target</c> a value of the engine's, then the engine's
    /// part, with the pictures the file names; or what the file has that it cannot.</summary>
    private string? Rewrite(ShaderToken[] tokens)
    {
        using var source = new MemoryStream(_text.Length);
        var (copiedTo, stages, blocks) = (0, 0, 0);
        void Replace(ShaderToken token, string with)
        {
            source.Write(_text, copiedTo, (int)token.Offset - copiedTo);
            _edits.Add(new Edit((int)token.Offset, (int)token.Length, (int)source.Length, with.Length));
            source.Write(Encoding.UTF8.GetBytes(with));
            copiedTo = (int)(token.Offset + token.Length);
        }

        for (var index = 0; index < tokens.Length; index++)
        {
            var word = WordOf(tokens, index);
            var place = Place((int)tokens[index].Offset);
            if (OtherStages.Contains(word) && WordOf(tokens, index + 1) == "{" || EngineInputs.Contains(word))
                return $"{place}: `{word}` is the engine's: a control's shader is its fragment stage, and what that reads";
            if (Bindings.Contains(word)) return $"{place}: `{word}`: a control's shader reads {PictureName} and {ScreenName}, and no pictures of its own";
            if (word == FragmentWord)
            {
                if (stages++ > 0) return $"{place}: a control's shader has one fragment stage";
                Replace(tokens[index], StageHeader);
            }
            else if (word == UniformWord)
            {
                if (blocks++ > 0) return $"{place}: a control shader's own values are one uniform block";
                if (WordOf(tokens, index + 2) != ":" || WordOf(tokens, index + 3) != ValuesSlot.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    return $"{place}: a control shader's own values are a uniform block at slot {ValuesSlot}: `uniform {WordOf(tokens, index + 1)} : {ValuesSlot} {{`";
            }
            else if (word == TargetWord) Replace(tokens[index], StageTarget);
            else if (word == ColorWord) ReadsColor = true;
            else if (word == PictureName) ReadsPicture = true;
            else if (word == ScreenName) ReadsScreen = true;
        }
        if (stages == 0) return "1:1: a control's shader has a fragment stage, `fragment { }`, and this has none";
        source.Write(_text, copiedTo, _text.Length - copiedTo);

        // The compiler refuses a picture that nothing reads.
        var pictures = "";
        if (ReadsPicture) pictures += $"texture2d {PictureName} : {PictureSlot};\n";
        if (ReadsScreen) pictures += $"texture2d {ScreenName} : {ScreenSlot};\n";
        Source = Encoding.UTF8.GetString(source.ToArray()) + "\n" + TargetDeclared + pictures + EnginePart.Value;
        return null;
    }

    internal static uint PictureSlot => 0;
    /// <summary>After the control's picture, where the shader reads that too.</summary>
    internal uint ScreenSlot => ReadsPicture ? 1u : 0;

    private string WordOf(ShaderToken[] tokens, int index) =>
        index < tokens.Length ? Encoding.UTF8.GetString(_text, (int)tokens[index].Offset, (int)tokens[index].Length) : "";

    private string PlaceOf(string word, ShaderToken[] tokens)
    {
        for (var index = 0; index < tokens.Length; index++)
            if (WordOf(tokens, index) == word) return Place((int)tokens[index].Offset);
        return "1:1";
    }

    /// <summary>The line and column of the byte at <paramref name="offset"/> of the file, from one.</summary>
    private string Place(int offset)
    {
        var before = _text.AsSpan(0, Math.Min(offset, _text.Length));
        return $"{before.Count((byte)'\n') + 1}:{Encoding.UTF8.GetCharCount(before[(before.LastIndexOf((byte)'\n') + 1)..]) + 1}";
    }

    /// <summary>The compiler's first message, at the place in the file it is about.</summary>
    private string ProblemOf(CompiledShader compiled)
    {
        if (compiled.Problems is not [var first, ..]) return "1:1: " + compiled.Log.Trim();
        var offset = (int)first.Offset;
        var moved = 0;
        foreach (var edit in _edits)
        {
            if (offset < edit.SourceAt) break;
            if (offset < edit.SourceAt + edit.SourceLength)
            {
                (offset, moved) = (edit.At, 0);
                break;
            }
            moved = edit.SourceAt + edit.SourceLength - (edit.At + edit.Length);
        }
        return $"{Place(offset - moved)}: {first.Message.Replace(StageTarget, TargetWord, StringComparison.Ordinal)}";
    }
}

/// <summary>Reads and checks a .shader file on a loading thread; what is wrong with it is said as it is taken up.</summary>
internal sealed class CanvasShaderLoader : ResourceLoader<CanvasShader, CanvasShader>
{
    protected override CanvasShader Decode(byte[] bytes, string path) => CanvasShader.Read(path, Encoding.UTF8.GetString(bytes));

    protected override CanvasShader Create(CanvasShader decoded, string path)
    {
        if (decoded.Problem is { } problem) decoded.Say(problem);
        return decoded;
    }
}
