// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>What is kept in a field let go of, or another put in its place; and pipelines made of a shader that goes with it.</summary>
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

    /// <summary>What is on its way, waited for by who only lets go of it: none where the card refused it or stopped, which is then nobody's
    /// trouble any more.</summary>
    public static T FinishOrNone<T>(this InMaking<T> making) where T : struct
    {
        try
        {
            return making.Finish();
        }
        catch (RhiException)
        {
            return default;
        }
    }

    /// <summary>The pipeline of a shader made for it alone, which is let go of here, also where the card refuses the pipeline.</summary>
    public static Pipeline MakePipeline(this Device device, PipelineSetup setup)
    {
        try
        {
            return device.CreatePipeline(setup);
        }
        finally
        {
            device.Destroy(setup.Shader);
        }
    }

    /// <summary>Destroys the pipeline kept, if there is one, and keeps <paramref name="made"/> in its place.</summary>
    public static void Replace(this Device device, ref Pipeline kept, Pipeline made)
    {
        if (!kept.IsNone) device.Destroy(kept);
        kept = made;
    }
}
