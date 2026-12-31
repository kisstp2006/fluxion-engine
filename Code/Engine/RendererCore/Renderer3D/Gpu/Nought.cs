// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>What a new texture or buffer is given so that it begins at nought where the next frame reads it as the frame before's.
/// Direct3D 12 begins every one so by itself, and is given nothing: so many bytes would fill what uploads go
/// through, and the processor would wait a frame for the graphics card to empty it. Elsewhere its memory may
/// still hold what another renderer left: light, or a NaN.</summary>
internal static class Nought
{
    public static bool IsGiven(Device device) => device.Backend == Backend.D3D12;

    public static ReadOnlySpan<byte> For(Device device, long bytes) => IsGiven(device) ? default : new byte[bytes];

    /// <summary>A storage buffer that begins at nought.</summary>
    public static GpuBuffer Buffer(Device device, long bytes, string label) => IsGiven(device)
        ? device.CreateBuffer(BufferKind.Storage, (nuint)bytes, label: label)
        : device.CreateBuffer<byte>(BufferKind.Storage, new byte[bytes], label: label);
}
