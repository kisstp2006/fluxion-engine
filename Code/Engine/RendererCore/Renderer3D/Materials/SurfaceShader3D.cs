// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Fluxion.Core.Graphics;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer3D;

/// <summary>A custom surface shader, a <c>.shader3d</c> file: Fluxion Shader with one <c>fragment { }</c> stage that says what the surface is,
/// free functions and constants beside it, one uniform block of its own values, each with its default after <c>=</c>, and pictures of its own. The
/// stage starts with ALBEDO, ALPHA, METALLIC, ROUGHNESS, EMISSION, NORMAL_MAP and AO as its material has them and changes what it likes. The engine
/// lights what it leaves in every shading a material has. What a material gives of its values and pictures is kept with the material
/// (<see cref="Material.SurfaceValues"/>, <see cref="Material.SurfacePictures"/>). A file that cannot be drawn says why in <see cref="Problem"/>, at
/// its own lines and columns.</summary>
public sealed class SurfaceShader3D
{
    public const string Extension = ".shader3d";
    /// <summary>A shader that leaves the surface as its material has it.</summary>
    public const string Plain = "fragment {\n}\n";

    private const string Stage = "fragment", StageFunction = "file_surface";
    private const string NormalMapWord = "NORMAL_MAP", AlphaWord = "ALPHA", TimeWord = "TIME";

    /// <summary>What makes a shader of a file alone.</summary>
    private static readonly Lazy<string> WholeSource = new(() => ShaderLibrary3D.Source("surface.fxs") + ShaderLibrary3D.Source("surface-pictures-check.fxs") + $$"""

        vertex {
            position = vec4(0.0, 0.0, 0.0, 1.0);
        }

        fragment {
            {{StageFunction}}();
            target = vec4(ALBEDO + EMISSION + NORMAL_MAP, ALPHA * METALLIC * ROUGHNESS * AO);
        }
        """);

    /// <summary>What its files may say and are given, for whoever reads or writes one.</summary>
    public static ShaderFileKind Kind { get; } = new()
    {
        What = "a 3D shader", Ending = Extension,
        Stages = [new(Stage, StageFunction, "it says what the surface is - ALBEDO, ALPHA and the rest - and the engine lights it", IsNeeded: true)],
        Words =
        [
            new("ALBEDO", ShaderWordUse.Writes, "vec3", "The surface's colour, linear: at first the material's, times its picture."),
            new(AlphaWord, ShaderWordUse.Writes, "float", "How much of the surface is there: at first the material's, times its picture's."),
            new("METALLIC", ShaderWordUse.Writes, "float", "How much of a metal it is, nought to one. Toon and unlit surfaces do not read it."),
            new("ROUGHNESS", ShaderWordUse.Writes, "float", "How rough it is, nought to one. Toon and unlit surfaces do not read it."),
            new("EMISSION", ShaderWordUse.Writes, "vec3", "The light it gives off, in nits: at first the material's, times its picture. An unlit surface does not read it."),
            new(NormalMapWord, ShaderWordUse.Writes, "vec3", "Its normal map's texel, nought to one: vec3(0.5, 0.5, 1.0) is flat."),
            new("AO", ShaderWordUse.Writes, "float", "How much of the light from everywhere reaches it, nought to one."),
            new("UV", ShaderWordUse.Reads, "vec2", "Where on the material's pictures the pixel is, moved, turned and scaled as the material says."),
            new("COLOR", ShaderWordUse.Reads, "vec4", "The mesh's own colour there; white, as meshes keep none."),
            new("WORLD_POSITION", ShaderWordUse.Reads, "vec3", "Where in the world the pixel is, in metres."),
            new("WORLD_NORMAL", ShaderWordUse.Reads, "vec3", "Which way the mesh faces there."),
            new("WORLD_TANGENT", ShaderWordUse.Reads, "vec3", "Which way the pictures go across there."),
            new("CAMERA_POSITION", ShaderWordUse.Reads, "vec3", "Where in the world the camera is."),
            new("EMISSION_COLOR", ShaderWordUse.Reads, "vec3", "The material's emission without its picture, in nits."),
            new(TimeWord, ShaderWordUse.Reads, "float", "The seconds the world has run."),
            new("emissionPicture", ShaderWordUse.Calls, "vec3 emissionPicture(vec2 place)", "The material's emission picture at any place, linear; white where it has none."),
            new("toLinear", ShaderWordUse.Calls, "vec3 toLinear(vec3 encoded_colour)", "An sRGB colour as linear light."),
        ],
        Refused = new Dictionary<string, string>
        {
            ["target"] = "the engine draws the pixel: write ALBEDO, EMISSION and the rest",
            ["discard"] = "holes are the material's: write ALPHA, and cut the material out by it",
            ["texel_fetch"] = "a 3D shader samples its pictures: how large one is kept depends on the device",
        },
        EnginePart = _ => WholeSource.Value,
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
    /// <summary>Whether it writes the normal map's texel, which the shading then reads.</summary>
    public bool WritesNormalMap => File.Has(NormalMapWord);
    /// <summary>Whether it has a say in how much of the surface is there.</summary>
    public bool WritesAlpha => File.Has(AlphaWord);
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

    /// <summary>The function a pass runs it by.</summary>
    internal string FunctionName => $"custom_surface_{Number}";

    /// <summary>The shader as a pass compiles it in beside others: its names made its own, its values and pictures read from its material's
    /// texels (surface-pictures.fxs), and what runs it, <see cref="FunctionName"/>.</summary>
    internal string Function()
    {
        var prefix = $"surface_{Number}_";
        var text = new StringBuilder($"\n// {Name.ReplaceLineEndings(" ")}\n");
        foreach (var value in Values) text.Append($"private {TypeWord(value.Type)} {prefix}{value.Name};\n");
        foreach (var picture in Pictures) text.Append($"private vec4 {prefix}{picture.Name};\n");
        text.Append(File.AsFunctions(prefix, (reader, picture) => $"{ReaderOf(reader, picture)}({prefix}{picture.Name}"));
        text.Append($"\nvoid {FunctionName}() {{\n");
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
        return text.Append($"    {prefix}{Stage}();\n}}\n").ToString();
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
