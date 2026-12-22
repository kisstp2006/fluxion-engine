// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer3D;

/// <summary>
/// Has the graphics driver compile large shaders beside the frames. A Direct3D 11 driver turns a shader into the card's
/// own code at the first draw with it, and the frame waits: more than ten seconds for the lit passes. So each is
/// drawn with once on a second device, on the thread that asks. The driver keeps what it compiled for every device on
/// the card, and the game's own first draw finds it there.
/// </summary>
internal sealed class DriverShaders3D
{
    /// <summary>The side of the picture drawn into: the least there is to draw.</summary>
    private const uint Side = 4;
    private const int Corners = 3;
    /// <summary>What the lit passes write: the light, and the surface for the screen's GI.</summary>
    private const Format Light = Format.Rgba16Float, Surface = ScreenGi3D.SurfaceFormat;

    /// <summary>What Windows calls the device that draws on the processor. It keeps what it compiled for itself alone, so
    /// drawing with a shader beside the frames would only do the work twice.</summary>
    private const string SoftwareDevice = "Microsoft Basic Render Driver";

    private readonly DeviceDesc _desc;

    private DriverShaders3D(DeviceDesc desc) => _desc = desc;

    /// <summary>For the card <paramref name="device"/> is on; null where the driver compiles a shader as its pipeline is
    /// made, not as it is drawn with, or shares nothing between devices.</summary>
    public static DriverShaders3D? For(Device device) =>
        device.Backend == Backend.D3D11 && device.Native is { AdapterLuid: not 0 } native && !device.Info.Renderer.StartsWith(SoftwareDevice, StringComparison.Ordinal)
            ? new DriverShaders3D(new DeviceDesc { Backend = device.Backend, ShaderCache = device.ShaderCache, AdapterLuid = native.AdapterLuid })
            : null;

    /// <summary>Returns once the driver has compiled <paramref name="shaders"/>, each given with the attributes it reads.
    /// What fails here is left for the game's own device to say.</summary>
    public void Compile(IReadOnlyList<(ShaderSources Sources, ShaderAttribute[] Attributes)> shaders)
    {
        try
        {
            using var device = Device.Open(_desc);
            var light = Target(device, Light);
            var surface = Target(device, Surface);
            var corners = device.CreateBuffer(BufferKind.Vertex, (nuint)(Corners * Attribute(ShaderType.Vec4).Bytes));
            // All made before the first is drawn with: the driver begins on each as it is made, on threads of its own.
            var pipelines = shaders.Select(shader => PipelineOf(device, shader.Sources, shader.Attributes)).ToArray();
            var commands = new CommandList();
            var pass = PassDesc.To(light);
            pass.ColorCount = 2;
            pass.Colors[1] = ColorAttachment.To(surface);
            foreach (var pipeline in pipelines)
            {
                commands.Clear();
                commands.BeginPass(pass);
                commands.SetPipeline(pipeline);
                commands.SetVertexBuffer(0, corners);
                commands.Draw(Corners);
                commands.EndPass();
                device.Submit(commands);
                device.Flush();
            }
        }
        catch (RhiException)
        {
        }
    }

    private static Texture Target(Device device, Format format) =>
        device.CreateTexture(new TextureDesc { Dimension = Dimension.D2, Width = Side, Height = Side, Format = format, Usage = Usage.RenderTarget });

    /// <summary>Every attribute is read from the start of one vertex: what is drawn is never seen.</summary>
    private static Pipeline PipelineOf(Device device, ShaderSources sources, ShaderAttribute[] attributes) =>
        device.CreatePipeline(new PipelineSetup
        {
            Shader = device.CreateShader(sources),
            Attributes = [.. attributes.Select(attribute => new VertexAttribute(attribute.Location, Attribute(attribute.Type).Format, 0))],
            Buffers = attributes.Length > 0 ? [new VertexBufferLayout(Attribute(ShaderType.Vec4).Bytes)] : [],
            Cull = Cull.None,
            ColorFormats = [Light, Surface],
        });

    private static (VertexFormat Format, uint Bytes) Attribute(ShaderType type)
    {
        var format = type switch
        {
            ShaderType.Float => VertexFormat.Float,
            ShaderType.Vec2 => VertexFormat.Float2,
            ShaderType.Vec3 => VertexFormat.Float3,
            ShaderType.Vec4 => VertexFormat.Float4,
            ShaderType.Int => VertexFormat.Int,
            _ => VertexFormat.UInt,
        };
        return (format, Fluxion.Rhi.Rhi.SizeOf(format));
    }
}
