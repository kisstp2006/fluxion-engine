// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Renderer2D;

namespace Fluxion.Plugins.UI;

/// <summary>A shader that a control is drawn by (<see cref="ControlShader"/>), a <c>.shader</c> file: see <see cref="FlatShader"/>. <c>TEXTURE</c> is the
/// control's picture, white for a <see cref="ColorRect"/>, and <c>SCREEN_TEXTURE</c> what is drawn under it so far, in the interface of a separate 2D
/// world that world's picture. A stage that does not read <c>COLOR</c> is tinted and faded all the same by what the control is drawn in
/// (<see cref="UiAppearance"/>), and not by the control's own colour.
/// <code>
/// uniform Look { [[range(0, 1)]] float glitch = 0.2; }
///
/// fragment {
///     target = sample(TEXTURE, UV + vec2(sin(UV.y * 80.0 + TIME) * glitch * 0.01, 0.0)) * COLOR;
/// }
/// </code></summary>
public sealed class CanvasShader : FlatShader
{
    public const string Extension = ".shader";

    private static readonly Lazy<string> EnginePart = new(() => GraphicsDevice.ReadShader(typeof(CanvasShader).Assembly, "Fluxion.Interface.control.fxs"));

    /// <summary>What its files may say and are given, for whoever reads or writes one.</summary>
    public static ShaderFileKind Kind { get; } = new()
    {
        What = "a control's shader", Ending = Extension, MostPictures = MostPictures,
        Stages = [new(FragmentStage, "control_stage", "it writes the pixel's colour into `target`", IsNeeded: true)],
        Words = Words,
        Renamed = new Dictionary<string, string> { [TargetWord] = "control_target" },
        EnginePart = static file => PicturesOf(file) + EnginePart.Value,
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

    private CanvasShader(string name, string text) : base(Kind, name, text) { }

    /// <summary>The shader of <paramref name="text"/>, checked; <paramref name="name"/> is what the log calls it.</summary>
    public static CanvasShader Read(string name, string text) => new(name, text);
}

internal sealed class CanvasShaderLoader(GraphicsDevice? graphics) : FlatShaderLoader<CanvasShader>(graphics)
{
    public override IReadOnlyList<string> Endings => [CanvasShader.Extension];
    protected override CanvasShader Read(string name, string text) => CanvasShader.Read(name, text);
}
