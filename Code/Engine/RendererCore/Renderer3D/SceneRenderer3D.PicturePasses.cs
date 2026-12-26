// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Renderer2D;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

// The game's own passes over the picture: which a frame has, and how the finished colours come through them to what shows them.
public sealed partial class SceneRenderer3D
{
    /// <summary>Passes over the picture of the world's camera, and of each of a headset's eyes, after the camera's own (<see cref="PicturePasses3D"/>):
    /// for a game that has them whatever camera it is seen through.</summary>
    public List<WornPass> PicturePasses { get; } = [];

    /// <summary>Where the passes' own pictures are kept; none before there is something that reads passes.</summary>
    internal Func<Textures2D>? PassPictures { get; set; }

    private readonly PassPipelines _passPipelines;
    private readonly CameraPasses3D _cameraPasses;
    /// <summary>Hands the finished picture on as each format of an output keeps it, once passes were drawn over it (picture-out.fxs).</summary>
    private readonly PipelineOfEachFormat _pictureOut;

    /// <summary>The passes that the frame's camera names, and the renderer's own, made ready. Debug views show what is drawn as it is, and what a
    /// probe or a mirror sees is no picture yet.</summary>
    private void PreparePasses(in FrameAtWork frame)
    {
        _cameraPasses.Begin();
        if (_owner is null) _cameraPasses.LetGoOfGoneShaders();
        if (frame.IsPicture && ShowsLight && frame.Through is not { ShowsPasses: false })
        {
            if (!frame.Camera.IsNone && frame.Camera.TryGet<PicturePasses3D>(out var own)) _cameraPasses.Name(own.Value.Passes);
            if (frame.IsMain && frame.Through is null || _stereo) _cameraPasses.Name(CollectionsMarshal.AsSpan((_owner ?? this).PicturePasses));
        }
        Matrix4x4.Invert(_camera.PlainViewProjection, out var unseen);
        var seen = new PassFrame
        {
            Unseen = unseen, Before = _hasPrevious ? _previousPlain : _camera.PlainViewProjection, Eye = new Vector4(_camera.Eye, 0), Time = (float)frame.World.Time.Elapsed,
        };
        _cameraPasses.Prepare(new CameraPasses3D.Frame(seen, OutputFormat(), OutputKind() == (float)Output3D.Sdr, _sky.Active, MakesNow));
    }

    /// <summary>Where the picture is finished: the target, or what SMAA reads it from to draw it there.</summary>
    private PassDesc TargetPass()
    {
        if (!_post.SmaaOn) return _target.Pass();
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = _post.TonedFor(OutputFormat()), Load = LoadOp.DontCare };
        return pass;
    }

    /// <summary>Ends the pass that wrote the picture into <see cref="TargetPass"/>: nothing is drawn over it after this but the edges SMAA smooths.</summary>
    private void EndPicture(CommandList list)
    {
        if (_lens.On && !_post.SmaaOn) _lens.PaintColour(list, OutputFormat());
        list.EndPass();
        if (!_post.SmaaOn) MarkShadedIn(list);
    }

    /// <summary>The "passes over the picture" pass: over the finished colours, and with them into the target.</summary>
    private void DrawPassesOverPicture(CommandList list)
    {
        _cameraPasses.DrawBeforeTarget(list);
        list.BeginPass(TargetPass());
        list.SetViewport(new Viewport(0, 0, _outWidth, _outHeight));
        if (_cameraPasses.IsUnfinished) HandOn(list, OutputFormat(), _point);
        else _cameraPasses.DrawIntoTarget(list);
        EndPicture(list);
    }

    /// <summary>Draws the finished picture with its passes over the whole of what <paramref name="list"/> has begun, as the output keeps it.</summary>
    private void HandOn(CommandList list, Format format, Sampler sampler)
    {
        list.SetPipeline(_pictureOut.For(format));
        BindView(list);
        BindLighting(list);
        list.SetTexture(0, _cameraPasses.Finished, sampler);
        list.SetTexture(2, _tables.BlueNoise, _point);
        list.Draw(3);
    }
}

/// <summary>What draws over the whole of a picture, whatever its format is: a pipeline for each, made the first time one is met.</summary>
internal sealed class PipelineOfEachFormat(Device device, Func<Format, Pipeline> make) : IDisposable
{
    private readonly Dictionary<Format, Pipeline> _made = [];

    public Pipeline For(Format format) => _made.TryGetValue(format, out var made) ? made : _made[format] = make(format);

    public void Dispose()
    {
        foreach (var pipeline in _made.Values) device.Destroy(pipeline);
    }
}
