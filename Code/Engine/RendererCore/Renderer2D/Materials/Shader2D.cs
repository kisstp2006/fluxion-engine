// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;

namespace Fluxion.Renderer2D;

/// <summary>A shader of the 2D world, a <c>.shader2d</c> file, that a <see cref="Material2D"/> draws sprites, text and tiles by: see
/// <see cref="FlatShader"/>. It may have a <c>vertex { }</c> stage too, which moves the corners of each sprite, letter or tile; before it stands how far
/// it moves one at most, <c>[[reach(20)]]</c>, by which what is out of sight is left out. Without that it is always drawn.
/// <code>
/// uniform Look { [[range(0, 0.1), name("Wave")]] float wave = 0.02; }
/// texture2d noise;
///
/// fragment {
///     vec2 moved = UV + (sample(noise, BOX_UV + TIME * 0.1).rg - 0.5) * wave;
///     target = sample(TEXTURE, moved) * COLOR;
/// }
/// </code></summary>
public sealed class Shader2D : FlatShader
{
    public const string Extension = ".shader2d";
    private const string VertexStage = "vertex";
    /// <summary>The uniform block with what covers the thing that is drawn.</summary>
    internal const string CoverBlock = "SpriteCover";

    private static readonly Lazy<string> Box = new(() => Part("sprite-box.fxs")), Draw = new(() => Part("shader2d.fxs")),
        Over = new(() => Part("sprite-over.fxs")), Multiplied = new(() => Part("sprite-multiplied.fxs"));

    /// <summary>What its files may say and are given, for whoever reads or writes one.</summary>
    public static ShaderFileKind Kind { get; } = new()
    {
        What = "a 2D shader", Ending = Extension, MostPictures = MostPictures,
        Stages =
        [
            new(FragmentStage, "sprite_drawn", "it writes the pixel's colour into `target`", IsNeeded: true),
            new(VertexStage, "sprite_moved", "it moves the corners of each sprite, letter or tile: it changes VERTEX", Refused: new Dictionary<string, string>
            {
                ["sample"] = "a vertex stage reads its pictures with `sample_level(picture, place, 0.0)`: a corner has no size on the screen to choose by",
            }),
        ],
        Words =
        [
            .. Words,
            new("VERTEX", ShaderWordUse.Writes, "vec2", "Vertex position from the top left corner of the object, in world units, rotated with the object.", VertexStage),
            new("WORLD_POSITION", ShaderWordUse.Reads, "vec2", "World position of the pixel or vertex."),
        ],
        Renamed = new Dictionary<string, string> { [TargetWord] = "sprite_target" },
        EnginePart = file => PicturesOf(file) + Box.Value + Over.Value + Draw.Value + (file.HasStage(VertexStage) ? "" : "\nvoid sprite_moved() {\n}\n"),
        Template = """
            uniform Look {
                // What its colour is times.
                [[colour]] vec4 tint = vec4(1.0, 1.0, 1.0, 1.0);
            }

            fragment {
                target = sample(TEXTURE, UV) * COLOR * tint;
            }

            """.ReplaceLineEndings("\n"),
    };

    private Shader2D(string name, string text) : base(Kind, name, text)
    {
        if (File.HasStage(VertexStage)) Reach = File.HintsOf(VertexStage).Get<ReachAttribute>()?.Reach ?? float.PositiveInfinity;
    }

    /// <summary>How far it moves a corner at most, in world units; without end where the file does not say.</summary>
    public float Reach { get; }

    /// <summary>The shader of <paramref name="text"/>, checked; <paramref name="name"/> is what the log calls it.</summary>
    public static Shader2D Read(string name, string text) => new(name, text);

    internal override string SourceFor(SpriteBlend blend) =>
        blend == SpriteBlend.Multiply ? File.Source.Replace(Over.Value, Multiplied.Value, StringComparison.Ordinal) : File.Source;

    /// <summary>What draws a thing without a shader of its own where a colour covers it.</summary>
    internal static Shader2D ReadPlain() => new("plain" + Extension, Part("plain" + Extension));

    /// <summary>The engine's own shader of what has no material, laid over what is there in one of the ways.</summary>
    internal static string PlainSource(SpriteBlend blend) => Box.Value + (blend == SpriteBlend.Multiply ? Multiplied : Over).Value + Part("sprite.fxs");

    private static string Part(string name) => GraphicsDevice.ReadShader(typeof(Shader2D).Assembly, "Fluxion.Renderer2D." + name);
}

internal sealed class Shader2DLoader(GraphicsDevice? graphics) : FlatShaderLoader<Shader2D>(graphics)
{
    public override IReadOnlyList<string> Endings => [Shader2D.Extension];
    protected override Shader2D Read(string name, string text) => Shader2D.Read(name, text);
}
