// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Core.Graphics;

/// <summary>A picture drawn for a view, and its size in pixels.</summary>
public readonly record struct ViewPicture(Texture Texture, uint Width, uint Height);

/// <summary>The pictures drawn for views - a 2D world's, a camera's that draws into a picture of its own - by the
/// entity that draws each, for what shows them elsewhere: a mesh, a 3D sprite. What draws one says so each time it
/// makes its texture, and forgets it when it lets the texture go.</summary>
public sealed class ViewPictures
{
    private readonly Dictionary<EntityId, ViewPicture> _pictures = [];

    public int Count => _pictures.Count;

    public void Publish(EntityId view, Texture texture, uint width, uint height) => _pictures[view] = new ViewPicture(texture, width, height);

    public void Forget(EntityId view) => _pictures.Remove(view);

    public bool TryGet(EntityId view, out ViewPicture picture) => _pictures.TryGetValue(view, out picture);
}
