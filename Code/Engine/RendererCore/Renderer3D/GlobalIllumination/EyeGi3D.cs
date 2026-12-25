// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The light from everywhere as a headset's second eye sees it: the fields and probes its owner lit for both, and the light from
/// nearby and the reflections of the eye's own screen, in rows of the owner's atlas and with a block of their own.</summary>
internal sealed class EyeGi3D : IDisposable
{
    private readonly Device _device;
    private readonly GiRenderer3D _owner;
    private readonly GpuBuffer _uniform;
    private readonly Sampler _linear;
    private GiSources3D? _sources;

    public EyeGi3D(Device device, GiRenderer3D owner, Action<CommandList> bindShading)
    {
        (_device, _owner) = (device, owner);
        _uniform = device.CreateBuffer(BufferKind.Uniform, GiBlock.Size, true, "3D global illumination for the second eye");
        _linear = device.CreateSampler(Samplers3D.LinearOfFirst);
        Screen = new ScreenGi3D(owner.Work)
        {
            BindBlock = BindBlock,
            BindShading = list =>
            {
                bindShading(list);
                list.SetTexture(GiRenderer3D.AtlasSlot, owner.Atlas, _linear);
                list.SetStorageBuffer(ProbeGi3D.ReadSlot, owner.Probes.ReadMarks);
            },
        };
    }

    public ScreenGi3D Screen { get; }
    public GraphResource AtlasResource => _sources!.Atlas;
    /// <summary>Whether the screen's passes run or are about to, as in the owner's eye.</summary>
    public bool ScreenWanted => _owner.ScreenWanted;

    public void Resize(int width, int height)
    {
        Screen.Resize(width, height);
        _owner.FitScreens();
    }

    public void Build(RenderGraph graph, GraphResource skyAtlas) => _sources = GiSources3D.Import(graph, _owner, skyAtlas);

    public void BuildScreen(RenderGraph graph, in ScreenInputs3D frame) => Screen.Build(graph, frame, _sources!, _owner.Fields, _owner.Probes);

    /// <summary>The owner's frame as an eye at <paramref name="eye"/> lit by <paramref name="lights"/> reads it, once the owner has
    /// drawn its own.</summary>
    public void Update(RenderGraph graph, LightList lights, Vector3 eye)
    {
        _sources!.Reimport(graph, _owner);
        Screen.Reimport(graph);
        var block = _owner.Block;
        if (_owner.ScreenLight || _owner.ScreenReflections)
        {
            block.Eye = new Vector4(eye, 1);
            Screen.Fill(ref block, _owner.SecondEyeTop, _owner.Settings, _owner.Preset);
            _owner.ChooseHitLights(ref block, lights, eye);
        }
        _device.UpdateBuffer(_uniform, 0, MemoryMarshal.CreateReadOnlySpan(ref block, 1));
    }

    public void Enable(RenderGraph graph) => Screen.Enable(graph, _owner.ScreenLight, _owner.ScreenReflections, _owner.Active, _owner.Probes.GlowsLit);

    private void BindBlock(CommandList list) => list.SetUniformBuffer(GiRenderer3D.UniformSlot, _uniform, 0, GiBlock.Size);

    /// <summary>What the eye's lit passes read of the light from everywhere.</summary>
    public void Bind(CommandList list)
    {
        BindBlock(list);
        list.SetTexture(GiRenderer3D.AtlasSlot, _owner.Atlas, _linear);
    }

    public void Dispose()
    {
        _device.Destroy(_uniform);
        _device.Destroy(_linear);
    }
}
