// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;

namespace Fluxion.Renderer2D;

/// <summary>How the 2D world is drawn.</summary>
[ProjectSettings("rendering_2d", Label = "2D rendering")]
public sealed class RenderingSettings2D
{
    /// <summary>How a picture that does not say is read: nearest keeps pixel art's pixels square.</summary>
    public TextureFilter DefaultTextureFilter = TextureFilter.Linear;
}
