// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;
using Fluxion.Xr;
using Fluxion.Xr.Simulation;

namespace Fluxion.Plugins.XR.Testing;

/// <summary>
/// The images of a simulated swapchain, made as RHI textures on the game's own device, so that the eyes are drawn into real
/// images when no headset is there. Each is cleared once as it is made, so that it rests in the state a runtime's image would.
/// </summary>
public sealed class RhiSwapchainImages(Device device) : ISimulatedImages
{
    /// <summary>The width and height of each eye's images in the test headset: small, so a frame takes no time.</summary>
    public const uint EyeSize = 160;

    /// <summary>The formats a swapchain can have here, which the runtime names by the API's own numbers.</summary>
    private static readonly Format[] Candidates =
        [Format.Rgba8UnormSrgb, Format.Bgra8UnormSrgb, Format.Rgba8Unorm, Format.Bgra8Unorm, Format.Depth32Float, Format.Depth16Unorm];

    private readonly Dictionary<nint, Texture> _textures = [];
    private readonly CommandList _commands = new();

    /// <summary>A headset with eyes of <see cref="EyeSize"/> pixels whose display starts at 90 Hz, so that asking for 72 is seen.</summary>
    public static SimulatedHeadset TestHeadset { get; } = SimulatedHeadset.Default with
    {
        RecommendedWidth = EyeSize, RecommendedHeight = EyeSize, MaxWidth = EyeSize, MaxHeight = EyeSize, RefreshRates = [90f, 72f, 120f],
    };

    /// <summary>How many wrappers of the images the program keeps, asked each time images are let go of.</summary>
    public Func<int>? LiveWrappers { get; set; }

    /// <summary>The most wrappers <see cref="LiveWrappers"/> said were alive while images were let go of: none when the
    /// wrappers go before their swapchains.</summary>
    public int MostWrappersAtDestroy { get; private set; }

    public void Create(GraphicsBinding binding, in SwapchainDesc desc, Span<nint> images)
    {
        var format = FormatNamed(desc.Format);
        var depth = format is Format.Depth32Float or Format.Depth16Unorm;
        _commands.Clear();
        for (var index = 0; index < images.Length; index++)
        {
            var texture = device.CreateTexture(new TextureDesc
            {
                Dimension = Dimension.D2, Width = desc.Width, Height = desc.Height, Format = format, Usage = Usage.RenderTarget,
            }, label: "simulated swapchain image");
            _commands.BeginPass(depth ? new PassDesc { Depth = DepthAttachment.To(texture) } : PassDesc.To(texture));
            _commands.EndPass();
            var image = device.NativeOf(texture);
            _textures[image] = texture;
            images[index] = image;
        }
        device.Submit(_commands);
    }

    public void Destroy(GraphicsBinding binding, ReadOnlySpan<nint> images)
    {
        if (LiveWrappers is { } live) MostWrappersAtDestroy = Math.Max(MostWrappersAtDestroy, live());
        foreach (var image in images)
            if (_textures.Remove(image, out var texture))
                device.Destroy(texture);
    }

    private Format FormatNamed(long nativeFormat)
    {
        foreach (var candidate in Candidates)
            if (device.NativeFormat(candidate) == nativeFormat)
                return candidate;
        throw new NotSupportedException($"The simulated swapchain format {nativeFormat} is not one the tests draw into.");
    }
}
