// SPDX-License-Identifier: BSD-3-Clause
using System.Text;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer3D;

/// <summary>The 3D renderer's shaders, each a <c>.fxs</c> file embedded in this library, compiled for the device's
/// backend once each: HLSL 5.0 for Direct3D 11, DXIL for Direct3D 12, SPIR-V for Vulkan. A line
/// <c>#include "types.fxs"</c> puts that embedded file in its place, once a shader.</summary>
internal sealed class ShaderLibrary3D(Device device)
{
    private const string Prefix = "Fluxion.Renderer3D.";
    private const string IncludeMark = "#include \"";

    private readonly Dictionary<string, CompiledShader> _compiled = [];

    public Backend Backend => device.Backend;

    /// <summary>The shader <paramref name="name"/> (no extension) for this device, with what it binds.</summary>
    public (Fluxion.Rhi.Shader Shader, CompiledShader Module) Create(string name)
    {
        var module = Compile(name);
        var (hlsl, dxil, spirv) = (module[ShaderTarget.Hlsl50], module[ShaderTarget.Dxil], module[ShaderTarget.SpirvVulkan]);
        var shader = device.CreateShader(new ShaderSources
        {
            HlslVertex = hlsl.VertexText, HlslFragment = hlsl.FragmentText, HlslCompute = hlsl.Text(ShaderStage.Compute),
            DxilVertex = dxil.Bytes(ShaderStage.Vertex), DxilFragment = dxil.Bytes(ShaderStage.Fragment), DxilCompute = dxil.Bytes(ShaderStage.Compute),
            DxilTask = dxil.Bytes(ShaderStage.Task), DxilMesh = dxil.Bytes(ShaderStage.Mesh),
            SpirvVertex = spirv.VertexWords, SpirvFragment = spirv.FragmentWords, SpirvCompute = spirv.Words(ShaderStage.Compute),
            SpirvTask = spirv.Words(ShaderStage.Task), SpirvMesh = spirv.Words(ShaderStage.Mesh),
            Label = name,
        });
        return (shader, module);
    }

    public Pipeline CreateCompute(string name)
    {
        var (shader, _) = Create(name);
        var pipeline = device.CreateComputePipeline(shader, name);
        device.Destroy(shader);
        return pipeline;
    }

    private CompiledShader Compile(string name)
    {
        if (_compiled.TryGetValue(name, out var kept)) return kept;
        var target = device.Backend switch
        {
            Backend.D3D11 => ShaderTargets.Hlsl50,
            Backend.D3D12 => ShaderTargets.Dxil,
            Backend.Vulkan => ShaderTargets.SpirvVulkan,
            _ => throw new NotSupportedException($"the 3D renderer draws with Direct3D 11, Direct3D 12 or Vulkan, not {device.Backend}"),
        };
        var source = Source(name + ".fxs");
        var compiled = Fluxion.ShaderCompiler.ShaderCompiler.Compile(source, new ShaderOptions { Targets = target });
        if (!compiled.Ok) throw new ShaderException(compiled.Status, $"{name}.fxs:\n{compiled.Log}");
        return _compiled[name] = compiled;
    }

    /// <summary>An embedded shader's text with its includes in place.</summary>
    public static string Source(string file)
    {
        var text = new StringBuilder();
        var included = new HashSet<string>(StringComparer.Ordinal);
        Append(text, file, included);
        return text.ToString();
    }

    private static void Append(StringBuilder text, string file, HashSet<string> included)
    {
        if (!included.Add(file)) return;
        using var stream = typeof(ShaderLibrary3D).Assembly.GetManifestResourceStream(Prefix + file)
            ?? throw new InvalidOperationException($"the 3D renderer has no shader {file}");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith(IncludeMark, StringComparison.Ordinal))
            {
                Append(text, line[IncludeMark.Length..line.LastIndexOf('"')], included);
            }
            else text.Append(line).Append('\n');
        }
    }
}
