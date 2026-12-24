// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.Rhi;

namespace Fluxion.Core.Graphics;

/// <summary>A picture drawn for a view, and its size in pixels.</summary>
public readonly record struct ViewPicture(Texture Texture, uint Width, uint Height);

/// <summary>The pictures drawn for views - a 2D world's, a camera's that draws into a picture of its own - by the
/// entity that draws each, for what shows them elsewhere: a mesh, a 3D sprite. Entities of two worlds are told apart,
/// whatever their ids. What draws one says so each time it makes its texture, and forgets it when it lets the texture
/// go.</summary>
public sealed class ViewPictures
{
    private readonly Dictionary<Entity, ViewPicture> _pictures = [];

    public int Count => _pictures.Count;

    public void Publish(Entity view, Texture texture, uint width, uint height) => _pictures[view] = new ViewPicture(texture, width, height);

    public void Forget(Entity view) => _pictures.Remove(view);

    public bool TryGet(Entity view, out ViewPicture picture) => _pictures.TryGetValue(view, out picture);
}
