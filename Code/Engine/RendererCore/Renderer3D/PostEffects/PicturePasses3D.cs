// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Ecs;
using Fluxion.Renderer2D;

namespace Fluxion.Renderer3D;

/// <summary>What is drawn over the whole picture of a camera of the 3D world, on that camera's entity: each pass at the place of the frame its file says
/// (<see cref="PicturePass.At"/>), and under what a 2D world and the interface draw.</summary>
[Component(Name = "PicturePasses3D", SnakeCaseFields = true)]
public struct PicturePasses3D
{
    /// <summary>In the order they are drawn, those of a place each over the picture with those before it.</summary>
    public PassList Passes = new();

    public PicturePasses3D() { }

    public static PicturePasses3D Of(params ReadOnlySpan<Handle<PicturePass>> passes) => new() { Passes = PassList.Of(passes) };
}
