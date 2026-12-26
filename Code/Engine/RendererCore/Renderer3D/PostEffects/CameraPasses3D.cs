// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Renderer2D;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The game's own passes over a renderer's picture (<see cref="PicturePasses3D"/>), each at its place in the frame: over the light as the world
/// is drawn, over the light gathered, and over the finished colours. One that does not read the picture goes straight over it, and costs no texture; one
/// that does goes from the picture into another. What a place needs is there only while a camera names passes for it.</summary>
internal sealed class CameraPasses3D : IDisposable
{
    /// <summary>The most a half float holds.</summary>
    private const float BrightestLight = 65504;

    /// <summary>The passes of a place among all of the frame, and the last of them that goes into another texture; before the first where none does.</summary>
    private readonly record struct Stretch(int First, int End, int LastThrough)
    {
        public bool IsEmpty => End == First;
        public bool GoesThrough => !IsEmpty && LastThrough >= First;
    }

    private readonly PassesOfADrawing _passes;
    private readonly PassPipelines _pipelines;
    private readonly Func<Textures2D?> _picturesOf;
    private readonly Sampler _point, _linear;
    private readonly float _flip;
    private readonly List<(WornPass Worn, PicturePass Pass, PassShader Shader)> _named = [];
    /// <summary>What passes go into: the light's other texture; and for the light gathered and for the finished colours the first and the other.</summary>
    private readonly WorkTextures _lightOther, _gathered, _gatheredOther, _finished, _finishedOther;
    private readonly WorkTextures[] _rooms;
    private readonly GraphResource[] _gRooms = new GraphResource[5];
    private RenderGraph? _graph;
    private GraphResource _gLight, _gDepth, _gSurface;
    private int _lightPass, _gatheredPass, _finishedPass;
    private Stretch _overLight, _overGathered, _overFinished;
    private uint _width = 1, _height = 1, _outWidth = 1, _outHeight = 1;
    private Format _finishedFormat = GraphicsDevice.ColorFormat;
    private bool _isStraight, _isCovered;
    private Pipeline _copy;
    private readonly Func<Pipeline> _makeCopy;
    private readonly Device _device;

    /// <param name="pipelines">What the passes are drawn by: all renderers of a scene share them.</param>
    /// <param name="picturesOf">Where the passes' own pictures are.</param>
    /// <param name="makeCopy">Makes what puts light from one texture into another.</param>
    public CameraPasses3D(GraphicsDevice graphics, ResourceManager resources, PassPipelines pipelines, Func<Textures2D?> picturesOf, Sampler point, Sampler linear, Func<Pipeline> makeCopy)
    {
        (_device, _pipelines, _picturesOf, _point, _linear, _makeCopy) = (graphics.Device, pipelines, picturesOf, point, linear, makeCopy);
        _passes = new PassesOfADrawing(graphics, resources, pipelines, "passes over the 3D picture");
        _flip = (_device.Caps.Features & Features.RenderTargetOriginBottomLeft) != 0 ? 1 : -1;
        _lightOther = new WorkTextures(_device, () => [Room(_width, _height, PassPipelines.LightFormat, "3D light under passes")]);
        _gathered = new WorkTextures(_device, () => [Room(_outWidth, _outHeight, PassPipelines.LightFormat, "3D gathered light with passes")]);
        _gatheredOther = new WorkTextures(_device, () => [Room(_outWidth, _outHeight, PassPipelines.LightFormat, "3D gathered light under passes")]);
        _finished = new WorkTextures(_device, () => [Room(_outWidth, _outHeight, _finishedFormat, "3D finished picture")]);
        _finishedOther = new WorkTextures(_device, () => [Room(_outWidth, _outHeight, _finishedFormat, "3D finished picture under passes")]);
        _rooms = [_lightOther, _gathered, _gatheredOther, _finished, _finishedOther];
    }

    private static (TextureDesc, string) Room(uint width, uint height, Format format, string label) =>
        (new TextureDesc { Width = width, Height = height, Format = format, Usage = Usage.RenderTarget | Usage.Sampled }, label);

    private ReadOnlySpan<WorkTextures> Rooms => _rooms;

    /// <summary>Whether passes go over the light gathered, and <see cref="Gathered"/> is what is metered, glows and is toned.</summary>
    public bool OverGathered => !_overGathered.IsEmpty;
    public Texture Gathered { get; private set; }

    /// <summary>Whether the tone pass writes <see cref="Toned"/> and what is drawn over it brings it to the target; else it writes into the target.</summary>
    public bool TakesTone => _isStraight ? _overFinished.GoesThrough : !_overFinished.IsEmpty;
    public Texture Toned => _finished[0];
    /// <summary>The finished picture with the passes over it, encoded, where the output keeps it otherwise.</summary>
    public Texture Finished { get; private set; }

    /// <summary>Whether the output keeps the finished colours otherwise than passes see them, encoded and with the paper white at one: they are drawn
    /// over a picture that does, and it is handed on after them.</summary>
    public bool IsUnfinished => TakesTone && !_isStraight;

    /// <summary>Whether a texture for a pass is on its way.</summary>
    public bool IsComing { get; private set; }

    /// <summary>Whether there are textures for passes: for the tests.</summary>
    public bool Holds
    {
        get
        {
            foreach (var room in Rooms)
                if (room.AreMade) return true;
            return false;
        }
    }

    public void Resize(uint width, uint height, uint outWidth, uint outHeight)
    {
        (_width, _height, _outWidth, _outHeight) = (width, height, outWidth, outHeight);
        foreach (var room in Rooms) room.Reshape();
        TakeTextures();
    }

    /// <summary>Has ready at once what the passes of <paramref name="other"/> go into: the first eye's, for a second.</summary>
    public void HoldAs(CameraPasses3D other)
    {
        FinishIn(other._finishedFormat);
        for (var index = 0; index < Rooms.Length; index++) Rooms[index].Hold(other.Rooms[index].AreMade, now: true);
        TakeTextures();
    }

    private void FinishIn(Format format)
    {
        if (format == _finishedFormat) return;
        _finishedFormat = format;
        _finished.Reshape();
        _finishedOther.Reshape();
        TakeTextures();
    }

    private void TakeTextures()
    {
        if (_graph is not { } graph) return;
        for (var index = 0; index < _gRooms.Length; index++) graph.Replace(_gRooms[index], Rooms[index][0]);
    }

    // ---- The graph ----

    /// <summary>The pass over the light as the world is drawn.</summary>
    public void BuildOverLight(RenderGraph graph, GraphResource light, GraphResource depth, GraphResource surface)
    {
        (_graph, _gLight, _gDepth, _gSurface) = (graph, light, depth, surface);
        for (var index = 0; index < _gRooms.Length; index++) _gRooms[index] = graph.Import(Rooms[index][0], $"picture passes {index}");
        _lightPass = graph.AddPass("passes over the light", DrawOverLight).Reads(depth).Reads(surface).Draws(_gRooms[0]).Draws(light).Index;
    }

    /// <summary>The pass over the light gathered, which <paramref name="lightOf"/> has, one of <paramref name="gathered"/>.</summary>
    public void BuildOverGathered(RenderGraph graph, ReadOnlySpan<GraphResource> gathered, Func<Texture> lightOf)
    {
        var pass = graph.AddPass("passes over the gathered light", list => DrawOverGathered(list, lightOf())).Reads(_gDepth).Reads(_gSurface).Draws(_gRooms[1]).Draws(_gRooms[2]);
        foreach (var resource in gathered) pass.Reads(resource);
        _gatheredPass = pass.Index;
    }

    /// <summary>The pass over the finished colours, which <paramref name="record"/> is, into <paramref name="toned"/> where their edges are smoothed after it.</summary>
    public void BuildOverFinished(RenderGraph graph, GraphResource toned, Action<CommandList> record) =>
        _finishedPass = graph.AddPass("passes over the picture", record).Reads(_gDepth).Reads(_gSurface).Draws(_gRooms[3]).Draws(_gRooms[4]).Draws(toned).Index;

    /// <summary>The two that <see cref="Gathered"/> may be.</summary>
    public ReadOnlySpan<GraphResource> GatheredResources => _gRooms.AsSpan(1, 2);
    /// <summary>What the tone pass may write into, and the two that <see cref="Finished"/> may be.</summary>
    public ReadOnlySpan<GraphResource> FinishedResources => _gRooms.AsSpan(3, 2);

    // ---- The frame ----

    /// <summary>What a frame's passes are told: where what the picture shows is and was, and how its output keeps colours.</summary>
    /// <param name="Finished">The format the finished picture is shown in, and whether that keeps colours as passes see them: <paramref name="IsStraight"/>.</param>
    /// <param name="IsCovered">Whether the light covers the whole picture, as with a sky, and no plain background shows where it does not.</param>
    /// <param name="Now">Whether what they go into is waited for, and not made beside the frames.</param>
    public readonly record struct Frame(PassFrame Seen, Format Finished, bool IsStraight, bool IsCovered, bool Now);

    /// <summary>Another frame begins, without passes until some are named.</summary>
    public void Begin()
    {
        _passes.Begin();
        _named.Clear();
    }

    /// <summary>Takes the passes that something names, after those before them.</summary>
    public void Name(ReadOnlySpan<WornPass> worn)
    {
        foreach (ref readonly var one in worn)
            if (_passes.TryFind(one, out var pass, out var shader)) _named.Add((one, pass, shader));
    }

    /// <summary>Makes ready those named: what they go into, what they are drawn by and what they are told.</summary>
    public void Prepare(in Frame frame)
    {
        (_isStraight, _isCovered) = (frame.IsStraight, frame.IsCovered);
        FinishIn(frame.IsStraight ? frame.Finished : PassPipelines.LightFormat);
        IsComing = false;
        var seen = frame.Seen with { ScreenFlip = _flip, Brightest = BrightestLight, Covers = 1 };
        var (outPixel, drawnPixel) = (new Vector2(1f / _outWidth, 1f / _outHeight), new Vector2(1f / _width, 1f / _height));

        var (any, through, throughLater) = Count(PassPlace.Light);
        var isHeld = Hold(_lightOther, through > 0, frame.Now);
        _overLight = Ready(PassPlace.Light, isHeld, seen with { ScreenPixelSize = drawnPixel }, PassPipelines.LightFormat);

        (any, _, throughLater) = Count(PassPlace.BeforeTone);
        isHeld = Hold(_gathered, any, frame.Now) & Hold(_gatheredOther, throughLater, frame.Now);
        _overGathered = Ready(PassPlace.BeforeTone, isHeld, seen with { ScreenPixelSize = outPixel }, PassPipelines.LightFormat);

        (any, through, _) = Count(PassPlace.AfterTone);
        isHeld = Hold(_finished, _isStraight ? through > 0 : any, frame.Now) & Hold(_finishedOther, through > (_isStraight ? 1 : 0), frame.Now);
        _overFinished = Ready(PassPlace.AfterTone, isHeld, seen with { ScreenPixelSize = outPixel, Brightest = _isStraight ? 1 : BrightestLight, Covers = 0 }, _finishedFormat);
        _passes.Send();
        if (_graph is not { } graph) return;
        graph.SetEnabled(_lightPass, !_overLight.IsEmpty);
        graph.SetEnabled(_gatheredPass, OverGathered);
        graph.SetEnabled(_finishedPass, TakesTone);
    }

    /// <summary>Whether a pass goes from the picture into another, and is not blended over it: one that reads it; the first over the light gathered, which
    /// the next frame's gathers on and is left as it is; and over light that a plain background shows through, one after another, whose shares of a pixel
    /// a blending cannot add up beside the renderer's marks.</summary>
    private bool GoesThrough(PassPlace place, PassShader shader, bool isFirst) =>
        shader.ReadsScreen || (isFirst ? place == PassPlace.BeforeTone : place != PassPlace.AfterTone && !_isCovered);

    /// <summary>Whether passes are named for a place, how many of them go into another texture, and whether one that is not the first does. Those nothing
    /// is seen of at the moment count too: they may come in with the next frame.</summary>
    private (bool Any, int Through, bool ThroughLater) Count(PassPlace place)
    {
        var (any, through, throughLater) = (false, 0, false);
        foreach (var (_, pass, shader) in _named)
        {
            if (pass.At != place) continue;
            if (GoesThrough(place, shader, !any)) (through, throughLater) = (through + 1, throughLater || any);
            any = true;
        }
        return (any, through, throughLater);
    }

    /// <summary>Has a texture there or on its way while it is <paramref name="wanted"/>; false while it is on its way.</summary>
    private bool Hold(WorkTextures room, bool wanted, bool now)
    {
        if (room.Hold(wanted, now)) TakeTextures();
        return !wanted || room.AreMade;
    }

    /// <summary>The passes of <paramref name="place"/>, once there is what they go into.</summary>
    private Stretch Ready(PassPlace place, bool isHeld, in PassFrame frame, Format format)
    {
        IsComing |= !isHeld;
        var (first, lastThrough) = (_passes.Count, -1);
        if (isHeld)
            foreach (var (worn, pass, shader) in _named)
            {
                if (pass.At != place) continue;
                var isThrough = GoesThrough(place, shader, isFirst: _passes.Count == first);
                if (_passes.Add(worn, pass, shader, format, isThrough, frame) && isThrough) lastThrough = _passes.Count - 1;
            }
        return new Stretch(first, _passes.Count, lastThrough);
    }

    /// <summary>Adds what the passes are drawn with to <paramref name="told"/>.</summary>
    public void Tell(ref HashCode told, float time) => _passes.Tell(ref told, time);

    // ---- The passes ----

    /// <summary>Begins a pass of the card's into the whole of a texture.</summary>
    private static void BeginInto(CommandList list, Texture texture, LoadOp load, uint width, uint height)
    {
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = texture, Load = load };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, width, height));
    }

    private void Draw(CommandList list, int index, Texture screen) =>
        _passes.Draw(list, index, _picturesOf(), _linear, screen, _graph!.TextureOf(_gDepth), _graph.TextureOf(_gSurface), _point);

    /// <summary>Draws passes over <paramref name="picture"/>, each that reads it into <paramref name="other"/>, which then is the picture; both as they are
    /// after the last.</summary>
    private (Texture Picture, Texture Other) DrawOver(CommandList list, int first, int end, Texture picture, Texture other, uint width, uint height)
    {
        var isOpen = false;
        for (var index = first; index < end; index++)
        {
            var isThrough = _passes[index].IsThrough;
            if (isThrough)
            {
                if (isOpen) list.EndPass();
                BeginInto(list, other, LoadOp.DontCare, width, height);
                (picture, other) = (other, picture);
            }
            else if (!isOpen) BeginInto(list, picture, LoadOp.Keep, width, height);
            isOpen = true;
            Draw(list, index, isThrough ? other : default);
        }
        if (isOpen) list.EndPass();
        return (picture, other);
    }

    private void DrawOverLight(CommandList list)
    {
        var light = _graph!.TextureOf(_gLight);
        var (picture, _) = DrawOver(list, _overLight.First, _overLight.End, light, _lightOther[0], _width, _height);
        if (picture == light) return;
        if (_copy.IsNone) _copy = _makeCopy();
        BeginInto(list, light, LoadOp.DontCare, _width, _height);
        list.SetPipeline(_copy);
        list.SetTexture(0, picture, _point);
        list.Draw(3);
        list.EndPass();
    }

    private void DrawOverGathered(CommandList list, Texture light)
    {
        var (picture, _) = DrawOver(list, _overGathered.First, _overGathered.First + 1, light, _gathered[0], _outWidth, _outHeight);
        (Gathered, _) = DrawOver(list, _overGathered.First + 1, _overGathered.End, picture, _gatheredOther[0], _outWidth, _outHeight);
    }

    /// <summary>Begins the tone pass's own, into <see cref="Toned"/>.</summary>
    public void BeginToned(CommandList list) => BeginInto(list, Toned, LoadOp.DontCare, _outWidth, _outHeight);

    /// <summary>What goes over the finished colours in textures of their own, before the target is begun: all but what
    /// <see cref="DrawIntoTarget"/> draws.</summary>
    public void DrawBeforeTarget(CommandList list) =>
        (Finished, _) = DrawOver(list, _overFinished.First, _isStraight ? _overFinished.LastThrough : _overFinished.End, _finished[0], _finishedOther[0], _outWidth, _outHeight);

    /// <summary>What goes over the finished colours in the pass of the card's that <paramref name="list"/> has begun into the target: from the last pass that
    /// reads the picture on, or all where none does.</summary>
    public void DrawIntoTarget(CommandList list)
    {
        if (!_isStraight) return;
        for (var index = _overFinished.GoesThrough ? _overFinished.LastThrough : _overFinished.First; index < _overFinished.End; index++) Draw(list, index, Finished);
    }

    public void LetGoOfGoneShaders() => _pipelines.LetGo();

    public void Dispose()
    {
        foreach (var room in Rooms) room.LetGo();
        if (!_copy.IsNone) _device.Destroy(_copy);
        _passes.Dispose();
    }
}
