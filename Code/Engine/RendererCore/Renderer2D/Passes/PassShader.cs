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
        new("DEPTH", ShaderWordUse.Reads, "float", "How near the pixel is: one right before the camera, nought where nothing but the sky is.", FragmentStage),
        new("DISTANCE", ShaderWordUse.Reads, "float", "How many metres from the camera what the pixel shows is; a million where that is the sky.", FragmentStage),
        new("NORMAL", ShaderWordUse.Reads, "vec3", "Which way what the pixel shows faces, in the world; nought where that is the sky.", FragmentStage),
        new("MOTION", ShaderWordUse.Reads, "vec2", "How far what the pixel shows moved over the picture since the last frame, in parts of the picture across and down.", FragmentStage),
        new("WORLD_POSITION", ShaderWordUse.Reads, "vec3", "Where in the world what the pixel shows is.", FragmentStage),
        new("depth_at", ShaderWordUse.Calls, "float depth_at(vec2 uv)", "DEPTH at another place of the picture."),
        new("distance_at", ShaderWordUse.Calls, "float distance_at(vec2 uv)", "DISTANCE at another place of the picture."),
        new("normal_at", ShaderWordUse.Calls, "vec3 normal_at(vec2 uv)", "NORMAL at another place of the picture."),
        new("motion_at", ShaderWordUse.Calls, "vec2 motion_at(vec2 uv)", "MOTION at another place of the picture."),
        new("position_at", ShaderWordUse.Calls, "vec3 position_at(vec2 uv)", "WORLD_POSITION at another place of the picture."),
    ];

    /// <summary>What its files may say and are given, for whoever reads or writes one.</summary>
    public static ShaderFileKind Kind { get; } = new()
    {
        What = "a picture pass", Ending = Extension, MostPictures = MostPictures,
        Stages = [new(FragmentStage, "pass_drawn", "it writes the pixel's colour into `target`, and how much of the picture that hides", IsNeeded: true)],
        Words =
        [
            new(TargetWord, ShaderWordUse.Writes, "vec4", "What is drawn: red, green and blue, and how much of the picture it hides.", FragmentStage),
            new(ScreenWord, ShaderWordUse.Reads, "texture2d", "The picture so far, with the passes before this one."),
            new("UV", ShaderWordUse.Reads, "vec2", "Where in SCREEN_TEXTURE the pixel is.", FragmentStage),
            new("SCREEN_UV", ShaderWordUse.Reads, "vec2", "The same as UV, as other shaders call it.", FragmentStage),
            new("VIEW_UV", ShaderWordUse.Reads, "vec2", "Where on the picture the pixel is, nought to one from its top left.", FragmentStage),
            new("SCREEN_PIXEL_SIZE", ShaderWordUse.Reads, "vec2", "One over the picture's width and height in pixels."),
            new(TimeWord, ShaderWordUse.Reads, "float", "The seconds that have gone by."),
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
        Log.Error($"{Name}: it reads {read}, which only a 3D world has: it is not drawn over a 2D one");
    }

    private static bool ReadsWorldIn(ShaderFile file) => Array.Exists(WorldWords, word => file.Has(word.Name));

    private static string Part(string name) => GraphicsDevice.ReadShader(typeof(PassShader).Assembly, "Fluxion.Renderer2D." + name);
}

internal sealed class PassShaderLoader(GraphicsDevice? graphics) : FlatShaderLoader<PassShader>(graphics)
{
    public override IReadOnlyList<string> Endings => [PassShader.Extension];
    protected override PassShader Read(string name, string text) => PassShader.Read(name, text);
}
