// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer3D;

/// <summary>
/// Has the graphics driver compile large shaders beside the frames. A driver turns a shader into the card's own code as its
/// pipeline is made, or on Direct3D 11 at the first draw with it, and the frame waits: seconds for each of the lit
/// passes. So each is made on another device first, on threads of its own, and drawn with once where that is what it
/// takes. The driver keeps what it compiled for every device on the card, whatever else the pipeline says, and the
/// game's own finds it there.
/// </summary>
internal sealed class DriverShaders3D
{
    /// <summary>The side of the picture drawn into: the least there is to draw.</summary>
    private const uint Side = 4;
    private const int Corners = 3;
    /// <summary>The most devices that compile at once: each takes memory of the card for as long.</summary>
    private const int MostDevices = 4;

    /// <summary>What Windows calls the device that draws on the processor. It keeps what it compiled for itself alone, so
    /// drawing with a shader beside the frames would only do the work twice.</summary>
    private const string SoftwareDevice = "Microsoft Basic Render Driver";

    private readonly DeviceDesc _desc;

    /// <summary>The card, by the number Windows gives it.</summary>
    public ulong Card => _desc.AdapterLuid;

    private DriverShaders3D(DeviceDesc desc) => _desc = desc;

    /// <summary>For the card <paramref name="device"/> is on; null where the driver shares nothing between devices.</summary>
    public static DriverShaders3D? For(Device device) =>
        device.Native is { AdapterLuid: not 0 } native && !device.Info.Renderer.StartsWith(SoftwareDevice, StringComparison.Ordinal)
            ? new DriverShaders3D(new DeviceDesc
            {
                Backend = device.Backend, AdapterLuid = native.AdapterLuid,
                // For the bytecode of Direct3D 11's shaders. The others keep their pipelines there, which these would write over.
                ShaderCache = device.Backend == Backend.D3D11 ? device.ShaderCache : 0,
                // Direct3D 11 compiles as it draws.
                CompilesOnly = device.Backend != Backend.D3D11,
            })
            : null;

    /// <summary>Returns once the driver has compiled <paramref name="shaders"/>, each given with the attributes it reads,
    /// and how many it did. What fails here is left for the game's own device to say.</summary>
    public int Compile(IReadOnlyList<(ShaderSources Sources, ShaderAttribute[] Attributes)> shaders)
    {
        var made = 0;
        if (_desc.Backend == Backend.D3D11)
        {
            OnDevice(device => made = DrawWith(device, shaders));
            return made;
        }
        var next = -1;
        ShaderLibrary3D.OnOwnThreads(Math.Min(MostDevices, shaders.Count), _ => OnDevice(device =>
        {
            for (var at = Interlocked.Increment(ref next); at < shaders.Count; at = Interlocked.Increment(ref next))
            {
                PipelineOf(device, shaders[at].Sources, shaders[at].Attributes);
                Interlocked.Increment(ref made);
            }
        }));
        return made;
    }

    private void OnDevice(Action<Device> work)
    {
        try
        {
            using var device = Device.Open(_desc);
            work(device);
        }
        catch (RhiException)
        {
        }
    }

    private static int DrawWith(Device device, IReadOnlyList<(ShaderSources Sources, ShaderAttribute[] Attributes)> shaders)
    {
        var corners = device.CreateBuffer(BufferKind.Vertex, (nuint)(Corners * Attribute(ShaderType.Vec4).Bytes));
        // All made before the first is drawn with: the driver begins on each as it is made, on threads of its own.
        var pipelines = shaders.Select(shader => PipelineOf(device, shader.Sources, shader.Attributes)).ToArray();
        var commands = new CommandList();
        var pass = new PassDesc { ColorCount = (uint)SceneRenderer3D.ShadeFormats.Length };
        for (var at = 0; at < SceneRenderer3D.ShadeFormats.Length; at++) pass.Colors[at] = ColorAttachment.To(Target(device, SceneRenderer3D.ShadeFormats[at]));
        for (var at = 0; at < pipelines.Length; at++)
        {
            commands.Clear();
            if (IsCompute(shaders[at].Sources))
            {
                commands.SetPipeline(pipelines[at]);
                commands.Dispatch(1);
                device.Submit(commands);
                device.Flush();
                continue;
            }
            commands.BeginPass(pass);
            commands.SetPipeline(pipelines[at]);
            commands.SetVertexBuffer(0, corners);
            commands.Draw(Corners);
            commands.EndPass();
            device.Submit(commands);
            device.Flush();
        }
        return pipelines.Length;
    }

    private static Texture Target(Device device, Format format) =>
        device.CreateTexture(new TextureDesc { Dimension = Dimension.D2, Width = Side, Height = Side, Format = format, Usage = Usage.RenderTarget });

    private static bool IsCompute(ShaderSources sources) => sources.HlslCompute is not null || sources.DxilCompute is { Length: > 0 } || sources.SpirvCompute is { Length: > 0 };

    /// <summary>Every attribute is read from the start of one vertex: what is drawn is never seen.</summary>
    private static Pipeline PipelineOf(Device device, ShaderSources sources, ShaderAttribute[] attributes) =>
        IsCompute(sources) ? device.CreateComputePipeline(device.CreateShader(sources)) : device.CreatePipeline(new PipelineSetup
        {
            Shader = device.CreateShader(sources),
            Attributes = [.. attributes.Select(attribute => new VertexAttribute(attribute.Location, Attribute(attribute.Type).Format, 0))],
            Buffers = attributes.Length > 0 ? [new VertexBufferLayout(Attribute(ShaderType.Vec4).Bytes)] : [],
            Cull = Cull.None,
            // Those of the lit passes, whose shaders are the largest.
            ColorFormats = SceneRenderer3D.ShadeFormats,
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
