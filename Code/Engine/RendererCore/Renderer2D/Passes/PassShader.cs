// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;

namespace Fluxion.Renderer2D;

/// <summary>A shader over the whole of a camera's picture, a <c>.shaderpass</c> file, that a <see cref="PicturePass"/> draws by: see
/// <see cref="FlatShader"/>. What it writes into <c>target</c> is laid over the picture by its alpha. Over a 3D world it may also read how far each
/// pixel is, which way what is there faces and how it moved; one that does is not drawn over a 2D world, where there is nothing of the kind.
/// <code>
/// uniform Look { [[range(0, 1), name("Greyness")]] float greyness = 0.6; }
///
/// fragment {
///     float far = smoothstep(5.0, 60.0, DISTANCE);
///     vec3 seen = sample(SCREEN_TEXTURE, UV).rgb;
///     target = vec4(vec3(dot(seen, vec3(0.33))), far * greyness);
/// }
/// </code></summary>
public sealed class PassShader : FlatShader
{
    public const string Extension = ".shaderpass";
    /// <summary>A pass reads sixteen pictures, and the screen, the depths and the normals may be three of them.</summary>
    public new const int MostPictures = 13;

    /// <summary>The engine's textures of a 3D world, as pass-world.fxs names them.</summary>
    internal const string DepthTexture = "pass_depth", SurfaceTexture = "pass_surface";

    private static readonly Lazy<string> Draw = new(() => Part("pass.fxs")), Over = new(() => Part("pass-over.fxs")), Through = new(() => Part("pass-through.fxs")),
        World = new(() => Part("pass-world.fxs"));

    /// <summary>What is there over a 3D world alone.</summary>
    private static readonly ShaderWord[] WorldWords =
    [
        new("DEPTH", ShaderWordUse.Reads, "float", "Depth of the pixel: 1 at the near plane, 0 at the sky.", FragmentStage),
        new("DISTANCE", ShaderWordUse.Reads, "float", "Distance of the pixel from the camera in meters. 1,000,000 at the sky.", FragmentStage),
        new("NORMAL", ShaderWordUse.Reads, "vec3", "World space surface normal. Zero at the sky.", FragmentStage),
        new("MOTION", ShaderWordUse.Reads, "vec2", "Movement of the pixel since the previous frame, in UV.", FragmentStage),
        new("WORLD_POSITION", ShaderWordUse.Reads, "vec3", "World position of the surface visible at the pixel.", FragmentStage),
        new("depth_at", ShaderWordUse.Calls, "float depth_at(vec2 uv)", "DEPTH at the given UV coordinate."),
        new("distance_at", ShaderWordUse.Calls, "float distance_at(vec2 uv)", "DISTANCE at the given UV coordinate."),
        new("normal_at", ShaderWordUse.Calls, "vec3 normal_at(vec2 uv)", "NORMAL at the given UV coordinate."),
        new("motion_at", ShaderWordUse.Calls, "vec2 motion_at(vec2 uv)", "MOTION at the given UV coordinate."),
        new("position_at", ShaderWordUse.Calls, "vec3 position_at(vec2 uv)", "WORLD_POSITION at the given UV coordinate."),
    ];

    /// <summary>What its files may say and are given, for whoever reads or writes one.</summary>
    public static ShaderFileKind Kind { get; } = new()
    {
        What = "a picture pass", Ending = Extension, MostPictures = MostPictures,
        Stages = [new(FragmentStage, "pass_drawn", "it writes the pixel's colour into `target`, and how much of the picture that hides", IsNeeded: true)],
        Words =
        [
            new(TargetWord, ShaderWordUse.Writes, "vec4", "Output color: red, green, blue and alpha.", FragmentStage),
            new(ScreenWord, ShaderWordUse.Reads, "texture2d", "Image after the previous passes."),
            new("UV", ShaderWordUse.Reads, "vec2", "UV coordinate of the pixel in SCREEN_TEXTURE.", FragmentStage),
            new("SCREEN_UV", ShaderWordUse.Reads, "vec2", "Same as UV, named as in other shaders.", FragmentStage),
            new("VIEW_UV", ShaderWordUse.Reads, "vec2", "Position of the pixel in the image, from 0 to 1, starting at the top left.", FragmentStage),
            new("SCREEN_PIXEL_SIZE", ShaderWordUse.Reads, "vec2", "Size of one pixel in UV: 1 / image resolution."),
            new(TimeWord, ShaderWordUse.Reads, "float", "Elapsed time in seconds."),
            .. WorldWords,
        ],
        Renamed = new Dictionary<string, string> { [TargetWord] = "pass_target" },
        EnginePart = file => (file.Has(ScreenWord) ? Through : Over).Value + Draw.Value + (ReadsWorldIn(file) ? World.Value : "\nvoid pass_look() {\n}\n"),
        Template = """
            uniform Look {
                // How dark the picture gets towards its corners.
                [[range(0, 1), name("Darkness")]] float darkness = 0.5;
            }

            fragment {
                float away = length(VIEW_UV - vec2(0.5));
                target = vec4(0.0, 0.0, 0.0, smoothstep(0.35, 0.75, away) * darkness);
            }

            """.ReplaceLineEndings("\n"),
    };

    private bool _isSaidFlat;

    private PassShader(string name, string text) : base(Kind, name, text) => ReadsWorld = ReadsWorldIn(File);

    /// <summary>Whether it reads what only a 3D world has: depths, normals, how things moved.</summary>
    public bool ReadsWorld { get; }

    /// <summary>The shader of <paramref name="text"/>, checked; <paramref name="name"/> is what the log calls it.</summary>
    public static PassShader Read(string name, string text) => new(name, text);

    /// <summary>The whole shader: one that goes straight over the picture by blending, or one that reads the picture and writes it with itself over it
    /// into another.</summary>
    internal string SourceFor(bool isThrough) =>
        isThrough && !File.Has(ScreenWord) ? File.Source.Replace(Over.Value, Through.Value, StringComparison.Ordinal) : File.Source;

    internal override IEnumerable<string> SourcesAhead => File.Has(ScreenWord) ? [File.Source] : [File.Source, SourceFor(isThrough: true)];

    /// <summary>Says once that it is not drawn over a 2D world. It is no mistake of its own: over a 3D one it is.</summary>
    internal void SayNothingToRead()
    {
        if (_isSaidFlat) return;
        _isSaidFlat = true;
        var read = WorldWords.First(word => File.Has(word.Name)).Name;
        Log.Error($"{Name}: The shader reads {read}, which is only available in 3D. The pass is not drawn in 2D.");
    }

    private static bool ReadsWorldIn(ShaderFile file) => Array.Exists(WorldWords, word => file.Has(word.Name));

    private static string Part(string name) => GraphicsDevice.ReadShader(typeof(PassShader).Assembly, "Fluxion.Renderer2D." + name);
}

internal sealed class PassShaderLoader(GraphicsDevice? graphics) : FlatShaderLoader<PassShader>(graphics)
{
    public override IReadOnlyList<string> Endings => [PassShader.Extension];
    protected override PassShader Read(string name, string text) => PassShader.Read(name, text);
}
