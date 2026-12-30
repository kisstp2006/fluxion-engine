// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Fluxion.Core.Graphics;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer3D;

/// <summary>A custom surface shader, a <c>.shader3d</c> file: Fluxion Shader with a <c>fragment { }</c> stage that says what the surface is, a
/// <c>vertex { }</c> stage that moves it, or both, free functions and constants beside them, one uniform block of its own values, each with its default
/// after <c>=</c>, and pictures of its own. The fragment stage starts with ALBEDO, ALPHA, METALLIC, ROUGHNESS, SHADE, EMISSION, NORMAL_MAP and AO as its material
/// has them and changes what it likes. The engine lights what it leaves in every shading a material has. The vertex stage changes VERTEX and NORMAL, and
/// what it leaves is what the shadows, the outlines and the motion are of too. What a material gives of its values and pictures is kept with the material
/// (<see cref="Material.SurfaceValues"/>, <see cref="Material.SurfacePictures"/>). A file that cannot be drawn says why in <see cref="Problem"/>, at
/// its own lines and columns.</summary>
public sealed class SurfaceShader3D
{
    public const string Extension = ".shader3d";
    /// <summary>A shader that leaves the surface as its material has it.</summary>
    public const string Plain = "fragment {\n}\n";

    private const string SurfaceStage = "fragment", SurfaceFunction = "file_surface", MovingStage = "vertex", MovingFunction = "file_moving";
    private const string NormalMapWord = "NORMAL_MAP", AlphaWord = "ALPHA", ShadeWord = "SHADE", TimeWord = "TIME", PlaceWord = "WORLD_POSITION", CameraWord = "CAMERA_POSITION";

    /// <summary>What makes a shader of a file alone.</summary>
    private static readonly Lazy<string> WholeSource = new(() => ShaderLibrary3D.Source("surface.fxs") + ShaderLibrary3D.Source("surface-pictures-check.fxs") + $$"""

        vertex {
            position = vec4(0.0, 0.0, 0.0, 1.0);
        }

        fragment {
            {{MovingFunction}}();
            {{SurfaceFunction}}();
            target = vec4(ALBEDO + SHADE + EMISSION + NORMAL_MAP + VERTEX + NORMAL, ALPHA * METALLIC * ROUGHNESS * AO);
        }

        """);

    /// <summary>The functions of the stages a file does not have.</summary>
    private static string Missing(ShaderFile file) => (file.HasStage(SurfaceStage) ? "" : $"void {SurfaceFunction}() {{\n}}\n") + (file.HasStage(MovingStage) ? "" : $"void {MovingFunction}() {{\n}}\n");

    /// <summary>What its files may say and are given, for whoever reads or writes one.</summary>
    public static ShaderFileKind Kind { get; } = new()
    {
        What = "a 3D shader", Ending = Extension,
        Stages =
        [
            new(SurfaceStage, SurfaceFunction, "it says what the surface is - ALBEDO, ALPHA and the rest - and the engine lights it"),
            new(MovingStage, MovingFunction, "it moves the thing's corners - VERTEX and NORMAL - before anything is drawn of them", NeedsReach: true, Refused: new Dictionary<string, string>
            {
                ["sample"] = "a vertex stage reads its pictures with `sample_level(picture, place, 0.0)`: a corner has no size on the screen to choose by",
            }),
        ],
        Words =
        [
            new("ALBEDO", ShaderWordUse.Writes, "vec3", "Base color of the surface, linear. Initial value: the color of the material times its texture.", SurfaceStage),
            new(AlphaWord, ShaderWordUse.Writes, "float", "Opacity of the surface. Initial value: that of the material times its texture. With alpha scissor, pixels below the threshold are also removed from the shadow and the outline.", SurfaceStage),
            new("METALLIC", ShaderWordUse.Writes, "float", "Metallic, from 0 to 1. Not used by toon and unlit surfaces.", SurfaceStage),
            new("ROUGHNESS", ShaderWordUse.Writes, "float", "Roughness, from 0 to 1. Not used by toon and unlit surfaces.", SurfaceStage),
            new(ShadeWord, ShaderWordUse.Writes, "vec3", "Shade color of a toon surface, linear. Initial value: that of the material times its texture. Follows ALBEDO if the shader does not use it. Not used by other surfaces.", SurfaceStage),
            new("EMISSION", ShaderWordUse.Writes, "vec3", "Emitted light in nits. Initial value: that of the material times its texture. Not used by unlit surfaces.", SurfaceStage),
            new(NormalMapWord, ShaderWordUse.Writes, "vec3", "Value of the normal map, from 0 to 1. vec3(0.5, 0.5, 1.0) is flat.", SurfaceStage),
            new("VERTEX", ShaderWordUse.Writes, "vec3", "Vertex position in object space, before the transform of the object.", MovingStage),
            new("NORMAL", ShaderWordUse.Writes, "vec3", "Normal in object space.", MovingStage),
            new("AO", ShaderWordUse.Writes, "float", "Ambient occlusion, from 0 to 1.", SurfaceStage),
            new("UV", ShaderWordUse.Reads, "vec2", "UV coordinate of the pixel or vertex, with the offset, rotation and scale of the material."),
            new("COLOR", ShaderWordUse.Reads, "vec4", "Vertex color of the mesh. White, because meshes store no vertex colors."),
            new(PlaceWord, ShaderWordUse.Reads, "vec3", "World position of the pixel, or of the vertex before displacement, in meters."),
            new("WORLD_NORMAL", ShaderWordUse.Reads, "vec3", "World space normal of the mesh. The normal of the triangle while drawing shadows.", SurfaceStage),
            new("WORLD_TANGENT", ShaderWordUse.Reads, "vec3", "World space tangent (U direction).", SurfaceStage),
            new("WORLD_BITANGENT", ShaderWordUse.Reads, "vec3", "World space bitangent (V direction).", SurfaceStage),
            new(CameraWord, ShaderWordUse.Reads, "vec3", "World position of the camera.", SurfaceStage),
            new("EMISSION_COLOR", ShaderWordUse.Reads, "vec3", "Emission of the material without its texture, in nits.", SurfaceStage),
            new(TimeWord, ShaderWordUse.Reads, "float", "Running time of the world in seconds."),
            new("emissionPicture", ShaderWordUse.Calls, "vec3 emissionPicture(vec2 place)", "Emission texture of the material at the given UV coordinate, linear. White if there is none.", SurfaceStage),
            new("toLinear", ShaderWordUse.Calls, "vec3 toLinear(vec3 encoded_colour)", "Converts an sRGB color to linear."),
        ],
        Refused = new Dictionary<string, string>
        {
            ["target"] = "the engine draws the pixel: write ALBEDO, EMISSION and the rest",
            ["discard"] = "holes are the material's: write ALPHA, and cut the material out by it",
            ["texel_fetch"] = "a 3D shader samples its pictures: how large one is kept depends on the device",
        },
        EnginePart = file => WholeSource.Value + Missing(file),
        Template = """
            uniform Look {
                // What its colour is times.
                [[colour]] vec3 tint = vec3(1.0, 1.0, 1.0);
            }

            fragment {
                ALBEDO = ALBEDO * tint;
            }

            """.ReplaceLineEndings("\n"),
    };

    private string? _problem;

    private SurfaceShader3D(string name, string text)
    {
        File = ShaderFile.Read(Kind, name, text);
        Number = NumberOf(File.Text);
        foreach (var fault in File.Faults.Where(fault => fault.IsFault).Take(1)) _problem = fault.ToString();
        if (!MovesCorners) return;
        Reach = File.HintsOf(MovingStage).Get<ReachAttribute>()?.Reach ?? 0;
        (MovesWithTime, MovesByPlace) = (File.Has(MovingStage, TimeWord), File.Has(MovingStage, PlaceWord));
    }

    /// <summary>All that is known of its file: its values and pictures with their hints, and all its mistakes.</summary>
    public ShaderFile File { get; }
    public string Name => File.Name;
    public string Text => File.Text;
    /// <summary>Its own values, in the order its block says them.</summary>
    public IReadOnlyList<ShaderFileValue> Values => File.Values;
    /// <summary>Its own pictures, in the order the file says them.</summary>
    public IReadOnlyList<ShaderFilePicture> Pictures => File.Pictures;
    /// <summary>Why it cannot be drawn, "line:column: what" at the file's own lines, or what the graphics interface said; null when it can.</summary>
    public string? Problem => _problem;
    /// <summary>Whether it says what the surface is, and whether it moves the thing's corners.</summary>
    public bool SaysSurface => File.HasStage(SurfaceStage);
    public bool MovesCorners => File.HasStage(MovingStage);
    /// <summary>How far it moves a corner at most, in the thing's own space.</summary>
    public float Reach { get; }
    /// <summary>Whether where the corners are changes with time, and whether it depends on where the thing is.</summary>
    internal bool MovesWithTime { get; }
    internal bool MovesByPlace { get; }

    /// <summary>Whether it writes the normal map's texel, which the shading then reads.</summary>
    public bool WritesNormalMap => File.Has(NormalMapWord);
    /// <summary>Whether it has a say in how much of the surface is there.</summary>
    public bool WritesAlpha => File.Has(AlphaWord);
    /// <summary>Whether it says where an alpha-tested surface has its holes, and whether those move while nothing else does.</summary>
    internal bool CutsHoles => SaysSurface && WritesAlpha;
    internal bool MovesHoles => CutsHoles && (File.Has(SurfaceStage, TimeWord) || File.Has(SurfaceStage, CameraWord));
    /// <summary>Whether it reads the time, so that what it draws changes while nothing else does.</summary>
    public bool ReadsTime => File.Has(TimeWord);

    /// <summary>What the materials and the shaders call it: the same for the same text in every run, so that what was compiled is found again.</summary>
    internal int Number { get; }

    /// <summary>The shader of <paramref name="text"/>, named <paramref name="name"/>, checked.</summary>
    public static SurfaceShader3D Read(string name, string text) => new(name, text);

    /// <summary>The shader at <paramref name="path"/>, named after its file.</summary>
    public static SurfaceShader3D Load(string path) => Read(Path.GetFileNameWithoutExtension(path), System.IO.File.ReadAllText(path));

    public static bool IsFile(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>Said where a graphics interface does not take what the language does: it is not drawn from then on.</summary>
    internal void Refuse(string problem) => _problem ??= problem;

    /// <summary>A material keeps the number as a float, which holds whole numbers up to here.</summary>
    private const int MostNumbers = 1 << 24;
    private static readonly ConcurrentDictionary<int, UInt128> TextOfNumber = new();

    private static int NumberOf(string text)
    {
        var hash = BitConverter.ToUInt128(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        var number = (int)(uint)(hash % (MostNumbers - 1)) + 1;
        // Another text may have come to the same.
        while (TextOfNumber.GetOrAdd(number, hash) != hash) number = number % (MostNumbers - 1) + 1;
        return number;
    }

    /// <summary>The function a pass runs what it says of the surface by.</summary>
    /// <summary>Whether it says what colour a toon surface has in its shade.</summary>
    internal bool SaysShade => File.Has(SurfaceStage, ShadeWord);

    internal string FunctionName => $"custom_surface_{Number}";

    /// <summary>What it says of the surface as a pass compiles it in beside others: its names made its own, its values and pictures read from its
    /// material's texels (surface-pictures.fxs), and what runs it, <see cref="FunctionName"/>.</summary>
    internal string SurfacePart() => Part(SurfaceStage, FunctionName);

    /// <summary>How it moves the corners, as custom-vertex.fxs has it: the pass that moves them is one shader's alone.</summary>
    internal string MovingPart() => Part(MovingStage, "custom_vertex");

    private string Part(string stage, string function)
    {
        var prefix = $"surface_{Number}_";
        var text = new StringBuilder($"\n// {Name.ReplaceLineEndings(" ")}\n");
        foreach (var value in Values) text.Append($"private {TypeWord(value.Type)} {prefix}{value.Name};\n");
        foreach (var picture in Pictures) text.Append($"private vec4 {prefix}{picture.Name};\n");
        text.Append(File.AsFunctions(stage, prefix, (reader, picture) => $"{ReaderOf(reader, picture)}({prefix}{picture.Name}"));
        text.Append($"\nvoid {function}() {{\n");
        for (var texel = 0; texel < ValueTexels; texel++) text.Append($"    vec4 values_{texel} = custom_value({texel}u);\n");
        foreach (var value in Values)
        {
            var (texel, lane) = ((int)value.Offset / BytesPerTexel, (int)value.Offset % BytesPerTexel / sizeof(float));
            var numbers = $"values_{texel}.{"xyzw".AsSpan(lane, value.Count)}";
            text.Append($"    {prefix}{value.Name} = ").Append(value.Type switch
            {
                ShaderType.Int => $"int(floor({numbers} + 0.5))",
                ShaderType.Uint => $"uint(max(floor({numbers} + 0.5), 0.0))",
                _ => numbers,
            }).Append(";\n");
        }
        for (var index = 0; index < Pictures.Count; index++) text.Append($"    {prefix}{Pictures[index].Name} = custom_picture({index}u);\n");
        return text.Append($"    {prefix}{stage}();\n}}\n").ToString();
    }

    private const int BytesPerTexel = 4 * sizeof(float);
    /// <summary>How many texels its values fill, laid out as its uniform block is.</summary>
    internal int ValueTexels => (File.BlockSize + BytesPerTexel - 1) / BytesPerTexel;

    private static string TypeWord(ShaderType type) => type.ToString().ToLowerInvariant();

    /// <summary>What reads a picture of its own where the file samples it or asks for its size.</summary>
    private static string ReaderOf(string word, ShaderFilePicture picture) => word switch
    {
        "texture_size" => "custom_size",
        "sample_level" => picture.Reading == ShaderPictureReading.Colour ? "custom_sample_level" : "custom_sample_level_numbers",
        _ => picture.Reading == ShaderPictureReading.Colour ? "custom_sample" : "custom_sample_numbers",
    };
}
