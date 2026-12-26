// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer2D;

/// <summary>A shader of the game's that draws something flat: what a material draws in the 2D world (<see cref="Shader2D"/>), a control of an
/// interface, or a camera's whole picture (<see cref="PassShader"/>). It is a file with a <c>fragment { }</c> stage that writes <c>target</c>, functions and constants beside it, one uniform block of its own
/// values and up to <see cref="MostPictures"/> pictures of its own. What it writes is laid over what is there by its alpha. A file that cannot be drawn
/// says why in <see cref="Problem"/>, at its own line and column.</summary>
public abstract class FlatShader : IDisposable
{
    /// <summary>A pass reads sixteen pictures, and what the thing shows and the screen may be two of them.</summary>
    public const int MostPictures = 14;

    internal const string FragmentStage = "fragment", TargetWord = "target";
    private protected const string ScreenWord = "SCREEN_TEXTURE", TimeWord = "TIME";
    private const string PictureWord = "TEXTURE", ColorWord = "COLOR";

    /// <summary>What every flat shader may read and write.</summary>
    internal static readonly ShaderWord[] Words =
    [
        new(TargetWord, ShaderWordUse.Writes, "vec4", "What is drawn: red, green and blue, and how much of what is there it hides.", FragmentStage),
        new(PictureWord, ShaderWordUse.Reads, "texture2d", "What the thing shows: its picture, a letter's sheet, white where it has none."),
        new("UV", ShaderWordUse.Reads, "vec2", "Where in TEXTURE the pixel is."),
        new("REGION", ShaderWordUse.Reads, "vec4", "The part of TEXTURE the thing shows: its first corner and its last."),
        new("BOX_UV", ShaderWordUse.Reads, "vec2", "Where in the thing itself the pixel is, nought to one across and down, whatever part of its picture it shows."),
        new(ColorWord, ShaderWordUse.Reads, "vec4", "The thing's own colour, with its fade. A shader that does not read it draws without either."),
        new(TimeWord, ShaderWordUse.Reads, "float", "The seconds that have gone by."),
        new(ScreenWord, ShaderWordUse.Reads, "texture2d", "What is drawn so far, under the thing.", FragmentStage),
        new("SCREEN_UV", ShaderWordUse.Reads, "vec2", "Where in SCREEN_TEXTURE the pixel is.", FragmentStage),
        new("SCREEN_PIXEL_SIZE", ShaderWordUse.Reads, "vec2", "One over the screen's width and height in pixels."),
        new("VIEW_UV", ShaderWordUse.Reads, "vec2", "Where on the screen the pixel is, nought to one from its top left.", FragmentStage),
    ];

    private bool _isSaid;

    private protected FlatShader(ShaderFileKind kind, string name, string text)
    {
        File = ShaderFile.Read(kind, name, text);
        Defaults = new byte[File.BlockSize];
        for (var index = 0; index < Values.Count && Defaults.Length > 0; index++) Put(Defaults, Values[index], Values[index].Default, Values[index].Count);
        foreach (var fault in File.Faults.Where(static fault => fault.IsFault).Take(1)) Problem = fault.ToString();
    }

    /// <summary>All that is known of its file: its values and pictures with their hints, and all its mistakes.</summary>
    public ShaderFile File { get; }
    public string Name => File.Name;
    public string Text => File.Text;
    /// <summary>Its own values, in the order its block says them.</summary>
    public IReadOnlyList<ShaderFileValue> Values => File.Values;
    /// <summary>Its own pictures, in the order the file says them.</summary>
    public IReadOnlyList<ShaderFilePicture> Pictures => File.Pictures;
    /// <summary>Why it cannot be drawn, "line:column: what" at the file's own lines, or what the graphics driver said; null when it can.</summary>
    public string? Problem { get; private set; }
    /// <summary>Whether it reads what is drawn under it, which is copied for it then.</summary>
    public bool ReadsScreen => Problem is null && File.Has(ScreenWord);
    public bool ReadsPicture => File.Has(PictureWord);
    /// <summary>Whether it reads the thing's colour, and so fades the thing itself.</summary>
    public bool ReadsColor => File.Has(ColorWord);
    /// <summary>Whether it reads the time, so that what it draws changes while nothing else does.</summary>
    public bool ReadsTime => File.Has(TimeWord);

    /// <summary>Its uniform block's bytes with every value as the file has it; none where nothing of the block is read.</summary>
    internal byte[] Defaults { get; }
    /// <summary>Whether the resources let it go, and what it is drawn with can go too.</summary>
    internal bool IsLetGo { get; private set; }

    /// <summary>The whole shader that lays it over what is there in one of the ways of <see cref="SpriteBlend"/>.</summary>
    internal virtual string SourceFor(SpriteBlend blend) => File.Source;

    /// <summary>The whole shaders it is likely to be drawn by, compiled while it is loaded.</summary>
    internal virtual IEnumerable<string> SourcesAhead => [SourceFor(SpriteBlend.Alpha)];

    /// <summary>The place of a value among <see cref="Values"/>, by its name or one it had before; -1 for one it does not have.</summary>
    public int IndexOf(string name) => File.IndexOf(name);

    /// <summary>Writes the first <paramref name="count"/> numbers of <paramref name="number"/> where <paramref name="value"/> is in a block.</summary>
    internal static void Put(Span<byte> block, ShaderFileValue value, Vector4 number, int count)
    {
        // A block that nothing reads has no bytes.
        if (block.IsEmpty) return;
        var at = block[(int)value.Offset..];
        if (value.Type == ShaderType.Int) BitConverter.TryWriteBytes(at, (int)MathF.Round(number.X));
        else if (value.Type == ShaderType.Uint) BitConverter.TryWriteBytes(at, (uint)MathF.Round(Math.Max(number.X, 0)));
        else
            for (var index = 0; index < Math.Min(count, value.Count); index++) BitConverter.TryWriteBytes(at[(index * sizeof(float))..], number[index]);
    }

    /// <summary>What stands before the engine's own part: the pictures the file reads. The compiler refuses one that nothing does.</summary>
    internal static string PicturesOf(ShaderFile file) =>
        (file.Has(PictureWord) ? $"texture2d {PictureWord};\n" : "") + (file.Has(ScreenWord) ? $"texture2d {ScreenWord};\n" : "");

    internal static bool IsPicture(string name) => name == PictureWord;
    internal static bool IsScreen(string name) => name == ScreenWord;

    /// <summary>Said where the driver does not take what the language does: it is not drawn from then on.</summary>
    internal void Refuse(string problem)
    {
        Problem ??= problem;
        Say();
    }

    /// <summary>Says in the log, once, why it cannot be drawn.</summary>
    internal void Say()
    {
        if (_isSaid || Problem is null) return;
        _isSaid = true;
        Log.Error($"{Name}:{Problem}");
    }

    public void Dispose()
    {
        IsLetGo = true;
        GC.SuppressFinalize(this);
    }
}

/// <summary>What reads flat shaders' files has in common: each is checked on a loading thread and compiled there for the driver, so that no frame waits
/// for it, and a file changed into one with a mistake leaves the last good one drawn.</summary>
internal abstract class FlatShaderLoader<T>(GraphicsDevice? graphics) : ResourceLoader<T, T> where T : FlatShader
{
    /// <summary>What each file was last. One that is read again and says the same is the same shader: a graph is written anew with each change, and its
    /// shader seldom is another.</summary>
    private readonly ConcurrentDictionary<string, WeakReference<T>> _last = new(StringComparer.Ordinal);

    /// <summary>One in a graph too, <c>water.graph2d#Water.shader2d</c>.</summary>
    public override bool Reloads(string part) => part.Length == 0 || Endings.Any(ending => part.EndsWith(ending, StringComparison.OrdinalIgnoreCase));

    /// <summary>One in a graph has bytes of its own, by its whole name.</summary>
    public override string FileOf(string name) => name;

    protected abstract T Read(string name, string text);

    protected override T Decode(byte[] bytes, string path)
    {
        var text = System.Text.Encoding.UTF8.GetString(bytes);
        if (_last.TryGetValue(path, out var last) && last.TryGetTarget(out var before) && !before.IsLetGo && before.Text == text) return before;
        var shader = Read(path, text);
        if (graphics is not null && shader.Problem is null) FlatShaderPipelines.CompileAhead(graphics, shader);
        _last[path] = new(shader);
        return shader;
    }

    protected override T Create(T decoded, string path)
    {
        decoded.Say();
        return decoded;
    }

    public override T Exchange(T made, T before) => made.Problem is not null && before.Problem is null ? before : made;
}
