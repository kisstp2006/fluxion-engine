// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>What is kept in a field let go of, or another put in its place.</summary>
internal static class DeviceExtensions
{
    /// <summary>Destroys the buffer, if there is one, and leaves none.</summary>
    public static void Release(this Device device, ref GpuBuffer buffer)
    {
        if (!buffer.IsNone) device.Destroy(buffer);
        buffer = default;
    }

    /// <summary>Destroys the texture, if there is one, and leaves none.</summary>
    public static void Release(this Device device, ref Texture texture)
    {
        if (!texture.IsNone) device.Destroy(texture);
        texture = default;
    }

    /// <summary>Destroys the pipeline kept, if there is one, and keeps <paramref name="made"/> in its place.</summary>
    public static void Replace(this Device device, ref Pipeline kept, Pipeline made)
    {
        if (!kept.IsNone) device.Destroy(kept);
        kept = made;
    }
}
