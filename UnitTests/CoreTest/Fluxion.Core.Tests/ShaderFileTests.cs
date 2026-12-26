// SPDX-License-Identifier: MIT OR Apache-2.0
// Shaders that games write in files: their values, pictures and hints, every
// mistake at its own place, and what is left out as nothing reads it.
using System.ComponentModel;
using System.Numerics;
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Core.Scripting;
using Fluxion.ShaderCompiler;

internal static partial class Program
{
    /// <summary>A kind of files as an engine would have one: a picture drawn over the screen, whose vertex stage may move it.</summary>
    private static readonly ShaderFileKind ScreenShaders = new()
    {
        What = "a test's shader", Ending = ".testshader",
        Stages = [new("fragment", "file_fragment", "it writes target", IsNeeded: true), new("vertex", "file_vertex", "it moves VERTEX", Refused: new Dictionary<string, string> { ["sample"] = "sample_level" })],
        Words =
        [
            new("UV", ShaderWordUse.Reads, "vec2", "Where on it the pixel is."), new("VERTEX", ShaderWordUse.Writes, "vec2", "Where the corner is.", Stage: "vertex"),
            new("SCREEN", ShaderWordUse.Reads, "texture2d", "What is under it."),
        ],
        Renamed = new Dictionary<string, string> { ["target"] = "file_target" },
        Refused = new Dictionary<string, string> { ["discard"] = "it has no holes" },
        EnginePart = static file => $$"""
            uniform Frame { vec4 place; }
            {{(file.Has("SCREEN") ? "texture2d SCREEN;" : "")}}
            private vec2 UV;
            private vec2 VERTEX;
            private vec4 file_target;
            varying vec2 passed;
            vertex {
                VERTEX = vec2(float(vertex_index & 1), float(vertex_index >> 1));
                {{(file.HasStage("vertex") ? "file_vertex();" : "")}}
                passed = VERTEX;
                position = vec4(VERTEX * place.xy, 0.0, 1.0);
            }
            fragment {
                UV = passed;
                file_fragment();
                target = file_target;
            }
            """,
        MostValues = 4, MostPictures = 2,
    };

    /// <summary>Another kind: a file has either of its stages, and one that moves things says how far.</summary>
    private static readonly ShaderFileKind MovingShaders = ScreenShaders with
    {
        Stages = [ScreenShaders.Stages[0] with { IsNeeded = false }, ScreenShaders.Stages[1] with { NeedsReach = true }],
        EnginePart = static file => ScreenShaders.EnginePart(file) + (file.HasStage("fragment") ? "" : "\nvoid file_fragment() {\n}\n"),
    };

    private static ShaderFile ShaderOf(string text) => ShaderFile.Read(ScreenShaders, "test.testshader", text);

    private static void ShaderFilesRead()
    {
        ShaderValues();
        ShaderPictures();
        ShaderMistakes();
        ShaderLeftOut();
        ShaderStages();
        ShaderAsFunctions();
    }

    /// <summary>Whether the whole shader is one that every interface is written for.</summary>
    private static bool ShaderCompiles(ShaderFile file) => file.CanBeDrawn && ShaderCompiler.Compile(file.Source, new ShaderOptions { Targets = ShaderTargets.All }).Ok;

    private static string FaultsOf(ShaderFile file) => string.Join(" | ", file.Faults);

    private static void ShaderValues()
    {
        var file = ShaderOf("""
            uniform Look {
                // How much of it
                // is rust.
                [[range(0, 1, 0.1), name("Rust")]] float rust = 0.4;
                [[colour, group("Rust"), was("tint", "paint")]] vec3 rust_colour = vec3(0.5, 0.25, 0.1);
                [[usual(0, 20, curved), unit("m"), help("How large a patch is."), used_when(wet, 1)]] float patch_size = 5.0;
                [[toggle]] int wet = 1;
            }
            fragment {
                target = vec4(rust_colour * rust * patch_size, wet == 1 ? 1.0 : UV.x);
            }
            """);
        Check(ShaderCompiles(file) && file.Faults.Count == 0, $"a shader's file with values can be drawn ({FaultsOf(file)})");
        if (file.Values is not [var rust, var colour, var patch, var wet])
        {
            Check(false, "a shader's file has its values");
            return;
        }
        Check(rust is { Name: "rust", Type: ShaderType.Float, Count: 1, Default.X: 0.4f } && rust.Hints.Get<RangeAttribute>() is { Minimum: 0, Maximum: 1 } range && Math.Abs(range.Step - 0.1) < 1e-6
              && rust.Hints.Get<DisplayNameAttribute>()?.DisplayName == "Rust" && rust.Hints.Doc == "How much of it is rust.", $"a value has its range, its name and the comment above it ({rust.Hints.Doc})");
        Check(colour is { Type: ShaderType.Vec3, Count: 3 } && colour.Default == new Vector4(0.5f, 0.25f, 0.1f, 0) && colour.Hints.Get<LinearColorAttribute>() is not null
              && colour.Hints.Get<CategoryAttribute>()?.Category == "Rust", "a value may be a colour, in a section");
        Check(patch.Hints.Get<UsualAttribute>() is { Minimum: 0, Maximum: 20, IsCurved: true } && patch.Hints.Get<UnitAttribute>()?.Unit == "m" && patch.Hints.Doc == "How large a patch is."
              && patch.Hints.Get<UsedWhenAttribute>() is { Field: "wet", Values: ["1"] }, "a value says where it usually is, its unit, its help and when it is used");
        Check(wet is { Type: ShaderType.Int, IsWhole: true, Default.X: 1 } && wet.Hints.Get<ToggleAttribute>() is not null, "a value may be yes or no");
        Check(file.IndexOf("rust_colour") == 1 && file.IndexOf("paint") == 1 && file.IndexOf("nothing") == -1, "a value is found by its name and by one it had before");
        Check(file.BlockName == "Look" && file.BlockSize >= 36, $"its block has its name and size ({file.BlockName}, {file.BlockSize})");

        var odd = ShaderOf("uniform Look {\n    [[range(1), soft]] float a = 1;\n}\n\nfragment { target = vec4(a); }");
        Check(odd.CanBeDrawn && odd.Faults is [{ Line: 2, Column: 7, IsFault: false } range1, { Line: 2, Column: 17, IsFault: false } soft] && range1.Message.Contains("range(0, 1)", StringComparison.Ordinal)
              && soft.Message.Contains("soft", StringComparison.Ordinal), $"a hint that is none, and one written wrong, are said and hurt nothing ({FaultsOf(odd)})");
    }

    private static void ShaderPictures()
    {
        var file = ShaderOf("""
            [[numbers, black, name("Scratches")]] texture2d scratches;
            [[normal]] texture2d bumps;
            fragment { target = sample(scratches, UV) + sample(bumps, UV) + sample(SCREEN, UV); }
            """);
        Check(ShaderCompiles(file) && file.Pictures is [{ Name: "scratches", Reading: ShaderPictureReading.Numbers, StandIn: ShaderPictureStandIn.Black } scratches,
            { Name: "bumps", Reading: ShaderPictureReading.Normal, StandIn: ShaderPictureStandIn.FlatNormal }] && scratches.Hints.Get<DisplayNameAttribute>()?.DisplayName == "Scratches",
            $"a shader's file has pictures of its own, and says what it reads of them ({FaultsOf(file)})");
        Check(file.Has("SCREEN") && !file.Has("VERTEX"), "a shader's file tells what it reads of the engine's");
        var numbered = ShaderOf("uniform Look : 0 { float strength = 0.5; }\ntexture2d own : 0;\nfragment { target = sample(own, UV) * strength + sample(SCREEN, UV); }");
        Check(ShaderCompiles(numbered) && numbered.Values.Count == 1 && numbered.Pictures.Count == 1, $"places it says for its own mean nothing beside the engine's ({FaultsOf(numbered)})");
        Check(ShaderOf("[[colour, grey]] texture2d a;\nfragment { target = sample(a, UV); }").Pictures is [{ Reading: ShaderPictureReading.Colour, StandIn: ShaderPictureStandIn.Grey }], "a picture is of colours, and grey where there is none");
        var moved = ShaderOf("[[reach(0.5)]] vertex { VERTEX.x += 1.0; }\nfragment { target = vec4(UV, 0.0, 1.0); }");
        Check(ShaderCompiles(moved) && moved.HasStage("vertex") && moved.HintsOf("vertex").Get<ReachAttribute>()?.Reach == 0.5f, $"a stage has hints too ({FaultsOf(moved)})");
    }

    private static void ShaderMistakes()
    {
        void Says(string what, string text, params (int Line, int Column, string Part)[] expected)
        {
            var faults = ShaderOf(text).Faults;
            var isSo = faults.Count == expected.Length && expected.Index().All(one => faults[one.Index] is var fault && fault.IsFault
                && (fault.Line, fault.Column) == (one.Item.Line, one.Item.Column) && fault.Message.Contains(one.Item.Part, StringComparison.Ordinal));
            Check(isSo, $"{what} is said where it is: {string.Join(" | ", expected)} ({string.Join(" | ", faults)})");
        }
        Says("every mistake", "fragment {\n    float a = nothing;\n    target = vec4(a) + 1.0 + missing;\n}\n", (2, 15, "nothing"), (3, 30, "missing"));
        Says("a mistake after a word replaced on its line", "fragment { target = target + nowhere; }", (1, 30, "nowhere"));
        Says("a mistake after a comment of other letters", "// árvíztűrő\nfragment { /* ő */ target = nowhere; }", (2, 29, "nowhere"));
        Says("a shader without its stage", "float half() { return 0.5; }", (1, 1, "fragment"));
        Says("a stage too many", "fragment { target = vec4(1.0); }\nfragment { target = vec4(1.0); }", (2, 1, "one fragment stage"));
        Says("a stage of another kind", "fragment { target = vec4(1.0); }\ncompute { }", (2, 1, "no compute stage"));
        Says("what the engine declares", "varying vec2 mine;\nfragment { target = vec4(1.0); }", (1, 1, "varying"));
        Says("a word that means nothing here", "fragment {\n    discard;\n}", (2, 5, "no holes"));
        Says("a name of the engine's", "vec2 UV() { return vec2(1.0); }\nfragment { target = vec4(1.0); }", (1, 6, "UV"));
        Says("a second block", "uniform A { float a; }\nuniform B { float b; }\nfragment { target = vec4(a + b); }", (2, 1, "one uniform block"));
        Says("a value of another kind", "uniform A { mat4 turned; }\nfragment { target = turned * vec4(1.0); }", (1, 18, "turned"));
        Says("a value too many", "uniform A { float a; float b; float c; float d;\n float e; }\nfragment { target = vec4(a + b + c + d + e); }", (2, 8, "at most 4"));
        Says("a picture too many", "texture2d a;\ntexture2d b;\ntexture2d c;\nfragment { target = sample(a, UV) + sample(b, UV) + sample(c, UV); }", (3, 11, "at most 2"));
        Says("a file that takes in another", "#include \"other\"\nfragment { target = vec4(1.0); }", (1, 1, "includes nothing"));
        Check(!ShaderOf("").CanBeDrawn && !ShaderOf("}}}").CanBeDrawn && !ShaderOf("uniform").CanBeDrawn && !ShaderOf("fragment {").CanBeDrawn && !ShaderOf("[[").CanBeDrawn, "half a shader is a mistake, and nothing worse");
    }

    /// <summary>What is there in one stage alone, and files that have one of two.</summary>
    private static void ShaderStages()
    {
        void Says(string what, ShaderFileKind kind, string text, int line, int column, string part)
        {
            var file = ShaderFile.Read(kind, "test.testshader", text);
            Check(file.Faults is [var fault] && !file.CanBeDrawn && (fault.Line, fault.Column) == (line, column) && fault.Message.Contains(part, StringComparison.Ordinal), $"{what} is said at {line}:{column}, with \"{part}\" ({FaultsOf(file)})");
        }
        const string Drawn = "fragment { target = vec4(1.0); }";
        Says("a word of the vertex stage in the other", ScreenShaders, "fragment {\n    target = vec4(VERTEX, 0.0, 1.0);\n}", 2, 19, "`VERTEX` is there in the vertex stage alone");
        Says("a word refused in one stage", ScreenShaders, $"texture2d high;\nvertex {{\n    VERTEX.y += sample(high, UV).r;\n}}\n{Drawn}", 3, 17, "sample_level");
        Check(ShaderCompiles(ShaderOf("texture2d high;\nfragment { target = sample(high, UV); }")), "and is good in the other");
        Says("a file with neither stage", MovingShaders, "float half() { return 0.5; }", 1, 1, "there is no stage");
        Says("a stage that does not say how far it moves", MovingShaders, "vertex { VERTEX.x += 1.0; }", 1, 1, "reach(0.5)");
        SaysWhatMendsIt();
        foreach (var text in (string[])[Drawn, "[[reach(1)]] vertex { VERTEX.x += 1.0; }", "[[reach(1)]] vertex { VERTEX.x += 1.0; }\n" + Drawn])
        {
            var file = ShaderFile.Read(MovingShaders, "test.testshader", text);
            Check(file.Faults.Count == 0 && ShaderCompiles(file), $"a file with either stage or both is a shader: {text.ReplaceLineEndings(" ")} ({FaultsOf(file)})");
        }
        var both = ShaderOf("vertex { VERTEX.x += 1.0; }\nfragment { target = vec4(UV, 0.0, 1.0); }");
        Check(both.Has("fragment", "UV") && !both.Has("vertex", "UV") && both.Has("vertex", "VERTEX") && !both.Has("fragment", "VERTEX"), "a file tells which of its stages reads a word");
        var shared = ShaderOf("float half_of(float x) { return x * UV.x; }\nvertex { VERTEX.x += half_of(1.0); }\nfragment { target = vec4(1.0); }");
        Check(shared.Has("vertex", "UV"), "one that a function beside the stages reads is read by either");
    }

    /// <summary>A tool can write what a fault says is missing at its place, and the fault is gone.</summary>
    private static void SaysWhatMendsIt()
    {
        foreach (var before in (string[])["", "float middle() { return 0.5; }\n\n    ", "// where it goes\n[[help(\"Waves in the wind\")]] "])
        {
            var text = before + "vertex { VERTEX.x += 1.0; }\n";
            var faults = ShaderFile.Read(MovingShaders, "test.testshader", text).Faults;
            if (faults is not [{ Missing: { } missing } fault])
            {
                Check(false, $"a stage without a reach says what is missing ({string.Join(" | ", faults)})");
                continue;
            }
            var lines = text.Split('\n');
            lines[fault.Line - 1] = lines[fault.Line - 1].Insert(fault.Column - 1, missing);
            var mended = ShaderFile.Read(MovingShaders, "test.testshader", string.Join('\n', lines));
            Check(mended.CanBeDrawn && mended.Faults.Count == 0, $"what is missing mends it where it is written: {string.Join(" ", lines)} ({FaultsOf(mended)})");
        }
        Check(ShaderOf("fragment { target = nowhere; }").Faults is [{ Missing: null }], "of a mistake that only its writer can mend nothing is said to be missing");
    }

    /// <summary>What is declared and never read would be refused by a driver: it is left out, and is still one of the values.</summary>
    private static void ShaderLeftOut()
    {
        var file = ShaderOf("uniform Look {\n    float later = 2.0;\n}\n[[black]] texture2d also_later;\nfragment { target = vec4(1.0); }");
        Check(ShaderCompiles(file) && file.Values is [{ Name: "later", Default.X: 2 }] && file.Pictures is [{ Name: "also_later" }] && file.BlockSize == 0 && !file.Source.Contains("later", StringComparison.Ordinal),
            $"what nothing reads yet is among the values and not in the shader ({FaultsOf(file)})");
        Check(ShaderOf(file.Text).Source.Split('\n')[4].StartsWith("void file_fragment()", StringComparison.Ordinal), "and every line stays where it is");
    }

    /// <summary>Many files side by side in one shader: none of their names is another's.</summary>
    private static void ShaderAsFunctions()
    {
        const string Text = """
            uniform Look { float amount = 1.0; }
            [[numbers]] texture2d noise;
            const float middle = 0.5;
            float curve(float x) { return x * middle * amount; }
            [[reach(1)]] vertex { VERTEX.x += curve(1.0); }
            fragment {
                vec4 amount_here = sample(noise, UV * amount);
                float x = curve(amount_here.x);
                target = vec4(x, amount_here.yzw);
            }
            """;
        string Stage(string stage) => ShaderOf(Text).AsFunctions(stage, "one_", (call, picture) => $"{call}_of_{picture.Name}(");
        var (text, moving) = (Stage("fragment"), Stage("vertex"));
        string[] beside = ["const float one_middle = 0.5;", "float one_curve(float one_x) { return one_x * one_middle * one_amount; }"];
        foreach (var expected in (string[])[.. beside, "void one_fragment() {", "vec4 one_amount_here = sample_of_noise(, UV * one_amount);", "target = vec4(one_x, one_amount_here.yzw);"])
            Check(text.Contains(expected, StringComparison.Ordinal), $"a stage of a file as functions has `{expected}` ({text})");
        foreach (var expected in (string[])[.. beside, "void one_vertex() { VERTEX.x += one_curve(1.0); }"])
            Check(moving.Contains(expected, StringComparison.Ordinal), $"and the other has `{expected}` ({moving})");
        Check(!text.Contains("one_vertex", StringComparison.Ordinal) && !moving.Contains("one_fragment", StringComparison.Ordinal), "neither has the other one's");
        Check(!text.Contains("uniform", StringComparison.Ordinal) && !text.Contains("texture2d", StringComparison.Ordinal) && !text.Contains("[[", StringComparison.Ordinal), "and not its values, its pictures or its hints");
    }
}
