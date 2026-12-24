// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;

namespace Fluxion.Renderer3D;

/// <summary>How the 3D world is drawn until the game says otherwise. What the file leaves out is as the renderer has it.
/// <code>
/// "rendering_3d": { "quality": "medium", "render_scale": 1 }
/// </code></summary>
[ProjectSettings("rendering_3d", Label = "3D rendering")]
public sealed class RenderingSettings3D
{
    /// <summary>The preset the others go over: see <see cref="SceneRenderer3D.Quality"/>.</summary>
    public Quality3D? Quality;
    public Antialiasing3D? Antialiasing;
    /// <summary>The share of the picture's width and height the world is drawn at: see <see cref="SceneRenderer3D.RenderScale"/>.</summary>
    public float? RenderScale;
    public int? ShadowAtlasSize;
    public ShadowFilter3D? ShadowFilter;
    /// <summary>How many point, spot and area lights cast shadows at most.</summary>
    public int? MostShadowedLights;
    public bool? ContactShadows;
    /// <summary>Whether the renderer is made only as something first asks for <see cref="Graphics3D.Renderer"/>, for a program that
    /// seldom shows anything of 3D. A game's is made as it starts, before its first world is there to wait for it.</summary>
    public bool MadeWhenAsked;

    /// <summary>Sets what the file says on <paramref name="renderer"/>, and leaves the rest of it as it is.</summary>
    public void ApplyTo(SceneRenderer3D renderer)
    {
        if (Quality is { } quality) renderer.Quality = quality;
        if (Antialiasing is { } antialiasing) renderer.Antialiasing = antialiasing;
        if (RenderScale is { } scale) renderer.RenderScale = scale;
        if (ShadowAtlasSize is { } side) renderer.ShadowAtlasSize = side;
        if (ShadowFilter is { } filter) renderer.ShadowFilter = filter;
        if (MostShadowedLights is { } lights) renderer.MostShadowedLights = lights;
        if (ContactShadows is { } contact) renderer.ContactShadows = contact;
        renderer.Disturb();
    }
}
