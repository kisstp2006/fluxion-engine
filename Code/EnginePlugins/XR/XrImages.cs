// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Rhi;
using Fluxion.Xr;

namespace Fluxion.Plugins.XR;

/// <summary>A swapchain of the headset, its images as the game's device sees them, and the one drawn into this frame:
/// <see cref="Acquire"/> takes it, <see cref="Release"/> hands it back for the headset to show.</summary>
internal sealed class XrImages : IDisposable
{
    private readonly Device _device;
    private readonly XrSwapchain _swapchain;
    private readonly Texture[] _images;
    private uint _index;

    public XrImages(Device device, XrSession session, Format format, uint width, uint height)
    {
        _device = device;
        (Width, Height) = (width, height);
        var depth = format == XrHeadset.DepthFormat;
        _swapchain = session.CreateSwapchain(new SwapchainDesc
        {
            Usage = depth ? SwapchainUsageFlags.DepthStencilAttachment : SwapchainUsageFlags.ColorAttachment,
            Format = device.NativeFormat(format), Width = width, Height = height, SampleCount = 1, FaceCount = 1, ArraySize = 1, MipCount = 1,
        });
        _images = new Texture[_swapchain.Images.Length];
        try
        {
            for (var index = 0; index < _images.Length; index++)
                _images[index] = device.Wrap(new OutsideTextureDesc
                {
                    Image = _swapchain.Images[index],
                    Texture = new TextureDesc { Dimension = Dimension.D2, Width = width, Height = height, Format = format, Usage = Usage.RenderTarget },
                    State = depth ? OutsideState.DepthWrite : OutsideState.RenderTarget,
                }, "headset image");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public uint Width { get; }
    public uint Height { get; }

    /// <summary>The image drawn into this frame.</summary>
    public Texture Current => _images[_index];

    /// <summary>The whole image, as a layer of the frame names it.</summary>
    public SwapchainSubImage Whole => new()
    {
        Swapchain = _swapchain, Rect = new Rect2Di { Extent = new Extent2Di { Width = (int)Width, Height = (int)Height } },
    };

    /// <summary>How many images are still wrapped as the device's textures.</summary>
    public int Wrapped => _images.Count(image => !image.IsNone);

    /// <summary>Takes the next image and waits until the headset is done with it; false where the runtime refuses.</summary>
    public bool Acquire() => _swapchain.Acquire(out _index) >= 0 && _swapchain.Wait() == XrResult.Success;

    public bool Release() => _swapchain.Release() >= 0;

    /// <summary>Lets go of the wrapped images, which the swapchain they belong to must outlive.</summary>
    public void Unwrap()
    {
        foreach (ref var image in _images.AsSpan())
        {
            if (!image.IsNone) _device.Destroy(image);
            image = default;
        }
    }

    public void Dispose()
    {
        Unwrap();
        _swapchain.Dispose();
    }
}
