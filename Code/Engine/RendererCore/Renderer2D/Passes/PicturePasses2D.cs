// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Ecs;

namespace Fluxion.Renderer2D;

/// <summary>What is drawn over the whole picture of a camera, on that camera's entity: over the 2D world, and a 3D one under it, and under the
/// interface.</summary>
[Component(Name = "PicturePasses2D", SnakeCaseFields = true)]
public struct PicturePasses2D
{
    /// <summary>In the order they are drawn, each over the picture with those before it.</summary>
    public PassList Passes = new();

    public PicturePasses2D() { }

    public static PicturePasses2D Of(params ReadOnlySpan<Handle<PicturePass>> passes) => new() { Passes = PassList.Of(passes) };
}
