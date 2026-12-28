// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>On a camera's entity: its picture's light is found by following paths of light through the world, ray by ray,
/// instead of by the renderer's fast ways, and gathered over the frames while nothing moves. Slow: it is what those ways
/// are checked against, and for still pictures. <see cref="Scene3D.PathsTraced"/> says how far it is.
/// <code>
/// camera.Add(new PathTracing3D { Samples = 1024 });
/// </code>
/// Surfaces are drawn by their colour, metalness, roughness, normal map and emission; every light casts a shadow, as soft
/// as the light is large. Clear coats, sheen, films, glass, light under the skin, toon shading, decals, particles and fog
/// are left out. A headset's eyes, probes and render views are drawn as without it.</summary>
[Component(Name = "PathTracing3D", SnakeCaseFields = true)]
public struct PathTracing3D
{
    /// <summary>The most <see cref="Bounces"/> there can be, so that no number keeps the graphics card at one path for ever. Between walls that are
    /// nearly white some of the light would go farther, and is left out.</summary>
    public const int MostBounces = 64;

    public PathTracing3D() { }

    /// <summary>The paths followed from each pixel before the picture is done: four times as many halve its noise.</summary>
    public int Samples = 256;
    /// <summary>How many surfaces light may go by on its way from the one that is seen to a light.</summary>
    [Range(0, MostBounces)] public int Bounces = 8;
    /// <summary>The most paths begun in one frame: fewer keep the frames coming on a slow graphics card, more have the
    /// picture done sooner.</summary>
    public int PathsAFrame = 1 << 18;
    /// <summary>Whether a graphics card that can follows the rays itself: the same picture, sooner. Without it, and on every
    /// other card, a compute shader follows them.</summary>
    public bool HardwareRays = true;
}
