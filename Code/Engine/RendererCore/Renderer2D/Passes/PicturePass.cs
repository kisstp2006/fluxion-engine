// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;

using Fluxion.MaterialGraphs;

namespace Fluxion.Renderer2D;

/// <summary>Where in a frame of the 3D world a pass is drawn. Over a 2D world every pass is drawn when the world is.</summary>
public enum PassPlace : byte
{
    /// <summary>Over the finished colours: a colour there is what the screen shows, as over a 2D world.</summary>
    AfterTone,
    /// <summary>Over the light the camera gathered, before it is measured for the exposure, glows and becomes colours: what is drawn brighter than one
    /// glows, and what darkens the picture is made up for by an exposure that follows the light. The plain colour of a <c>Background3D</c> is no light
    /// and comes in later: a pass there hides it, but one that reads the picture finds it black.</summary>
    BeforeTone,
    /// <summary>The same, over the light as the world is drawn, before it is gathered over frames: for what follows the edges of things by their depth,
    /// fog or lines, which would flicker later on. It is as large as the world is drawn, which may be smaller than the picture.</summary>
    Light,
}

/// <summary>A pass over the whole of a camera's picture by a shader of the game's: greyness, old film, water before the lens, lines round things. It
/// is a file of its own, <c>.matpass</c>, shared by all cameras that name it:
/// <code>
/// { "base": "uid://…", "shader": "uid://…", "shader_values": { "greyness": 0.4 }, "at": "before_tone" }
/// </code>
/// What a file leaves out is as its <c>base</c> has it, another pass's file, and as here where none says. A camera names its passes in a
/// <see cref="PicturePasses2D"/> or a <c>PicturePasses3D</c>. What a script changes is seen in the next frame.</summary>
[AssetFields("picturepass", Extension)]
public sealed class PicturePass : FlatMaterial
{
    public const string Extension = ".matpass";

    internal static AssetFieldsDescriptor Fields { get; } = AssetFieldsCatalog.Find(typeof(PicturePass))!;

    /// <summary>Where in a frame of the 3D world it is drawn.</summary>
    public PassPlace At { get; set; }
    /// <summary>What draws it; without one there is nothing to draw.</summary>
    [Category(ShaderSection)] public Handle<PassShader> Shader { get; set; }
}

/// <summary>A pass as a camera has it.</summary>
public struct WornPass
{
    public Handle<PicturePass> Pass;
    /// <summary>How much of it is seen: all at one, none at nought, where it takes no time.</summary>
    [Range(0, 1)] public float Strength = 1;

    public WornPass() { }

    public WornPass(Handle<PicturePass> pass, float strength = 1) => (Pass, Strength) = (pass, strength);
}

/// <summary>The passes of a camera, in the order they are drawn; those without a pass are left out.</summary>
[InlineArray(Most)]
public struct PassList
{
    public const int Most = 8;

    private WornPass _first;

    public PassList()
    {
        foreach (ref var pass in this) pass = new WornPass();
    }

    /// <summary>These, each as strong as can be.</summary>
    public static PassList Of(params ReadOnlySpan<Handle<PicturePass>> passes)
    {
        if (passes.Length > Most) throw new ArgumentException($"a camera has at most {Most} passes, not {passes.Length}", nameof(passes));
        var list = new PassList();
        for (var index = 0; index < passes.Length; index++) list[index].Pass = passes[index];
        return list;
    }
}

internal sealed class PicturePassLoader(GameFiles files, ResourceManager resources, Func<Textures2D> texturesOf)
    : FlatMaterialLoader<PicturePass, PassShader>(files, resources, texturesOf, PicturePass.Fields)
{
    public override IReadOnlyList<string> Endings => [PicturePass.Extension, GraphPass.Extension];
    protected override void Wear(PicturePass material, Handle<PassShader> shader) => material.Shader = shader;

    /// <summary>Passes and their shaders are read from here on. Whichever renderer comes first adds it, as cameras of both have passes.</summary>
    public static void AddTo(GameApplication application, Func<Textures2D> texturesOf)
    {
        application.Resources.AddLoader(new PassShaderLoader(application.Graphics));
        application.Resources.AddLoader(new PicturePassLoader(application.Files, application.Resources, texturesOf));
        GraphTarget.Add(GraphPass.Target);
    }
}
