// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The picture a component names for a pass that reads it alone, as a texture of its own: followed as another is named, as it is
/// loaded and as its file changes. What a view draws is not among them.</summary>
internal sealed class NamedPicture3D(Device device, ResourceManager resources) : IDisposable
{
    private Texture _texture;

    /// <summary>The picture that is there; none while none is named or it has yet to load.</summary>
    public Picture? Picture { get; private set; }

    /// <summary>Its texture, or <paramref name="none"/> where there is no picture, for a pass that has something bound in any case.</summary>
    public Texture TextureOr(Texture none) => Picture is null ? none : _texture;

    /// <summary>Has the picture <paramref name="named"/> names; true where that is another than before.</summary>
    public bool Follow(Handle<Picture> named)
    {
        var picture = named.IsNone ? null : resources.Get(named);
        if (picture is { View.IsNone: false }) picture = null;
        if (ReferenceEquals(picture, Picture)) return false;
        LetGo();
        Picture = picture;
        if (picture is not null) _texture = PictureStreaming.Texture(device, picture, 0);
        return true;
    }

    private void LetGo()
    {
        if (Picture is not null) device.Destroy(_texture);
        Picture = null;
    }

    public void Dispose() => LetGo();
}
