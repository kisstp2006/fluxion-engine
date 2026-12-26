// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Plugins.Scripting;
using Fluxion.Renderer2D;

/// <summary>What a shader file asks for, told as the fields of a component are.</summary>
internal static class DescribedShaders
{
    private const string PictureType = "Fluxion.Renderer2D.TextureId";

    public static void Run()
    {
        var file = ShaderFile.Read(Shader2D.Kind, "all.shader2d", """
            uniform Look {
                // How much of it is rust.
                [[range(0, 1), name("Rust"), group("Weather")]] float rust = 0.4;
                [[colour]] vec4 tint = vec4(1.0, 0.5, 0.25, 1.0);
                vec2 drift = vec2(0.5, -2.0);
                [[toggle]] int snowy = 1;
                [[used_when(snowy, 1), was("snow")]] float snow_depth = 3.0;
                [[hidden]] float typed = 1.0;
            }
            // What is scratched off.
            [[numbers]] texture2d scratches;

            fragment {
                vec4 drawn = sample(TEXTURE, UV + drift) * tint * rust;
                target = drawn + sample(scratches, UV) * float(snowy) * snow_depth * typed;
            }
            """);
        Program.Check(file.CanBeDrawn, string.Join("; ", file.Faults));
        var fields = ShaderFields.Of(file, PictureType);
        Program.Check(fields.Select(field => field.Key).SequenceEqual(["rust", "tint", "drift", "snowy", "snow_depth", "scratches"]), "all of them, in the file's order");
        Program.Check(fields[0] is { Shape: FieldShape.Number, Of: "Single", Default: "0.4", Doc: "How much of it is rust." } rust && Said(rust) is var said
            && said.Contains("range.maximum=1") && said.Contains("displayName=Rust") && said.Contains("category=Weather"), "a number with its limits: " + fields[0] + Said(fields[0]));
        Program.Check(fields[1] is { Shape: FieldShape.Vector, Of: "System.Numerics.Vector4", Default: "[1,0.5,0.25,1]" } && Said(fields[1]) == "linearColor=true", "a colour: " + fields[1]);
        Program.Check(fields[2] is { Shape: FieldShape.Vector, Of: "System.Numerics.Vector2", Default: "[0.5,-2]" }, "a vector: " + fields[2]);
        Program.Check(fields[3] is { Shape: FieldShape.Whole, Of: "Int32", Default: "1" } && Said(fields[3]) == "toggle=true", "a yes or no: " + fields[3]);
        Program.Check(fields[4].FormerNames.SequenceEqual(["snow"]) && Said(fields[4]) == "usedWhen.field=snowy usedWhen.values=1", "what it was called, and when it counts: " + Said(fields[4]));
        Program.Check(fields[5] is { Shape: FieldShape.Asset, Of: PictureType, Default: "null", Doc: "What is scratched off." } && Said(fields[5]) == "shaderPicture=Numbers", "a picture: " + fields[5]);
    }

    private static string Said(FieldDescription field) => string.Join(" ", field.Hints.Select(hint => $"{hint.Key}={hint.Value}"));
}
