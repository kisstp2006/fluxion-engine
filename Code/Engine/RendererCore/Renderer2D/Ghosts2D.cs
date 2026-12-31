// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Rhi;

namespace Fluxion.Renderer2D;

/// <summary>Things as they stood when <see cref="Ghosts2D.Take"/> was asked for them, seen through the view of then.</summary>
public sealed class Ghost2D : IDisposable
{
    private readonly GraphicsDevice _graphics;

    internal Ghost2D(GraphicsDevice graphics, Texture picture, in View2D view) => (_graphics, Picture, View) = (graphics, picture, view);

    internal Texture Picture { get; private set; }

    /// <summary>Through another one it has to be taken anew.</summary>
    public View2D View { get; }

    public void Dispose()
    {
        if (!Picture.IsNone) _graphics.Device.Destroy(Picture);
        Picture = default;
    }
}

/// <summary>
/// Draws things of a 2D world faintly over a finished picture of it as they stood at other moments, for a tool to show where they come from and where they go: each in the
/// shades of one colour, with an edge.
/// <code>
/// using var ghosts = new Ghosts2D(library, graphics);
/// using var before = ghosts.Take([hero], view);
/// Move(hero);
/// ghosts.Draw([(before, new Vector4(0.6f, 0.7f, 1, 0.5f))], target);
/// </code>
/// </summary>
public sealed class Ghosts2D : IDisposable
{
    private const string Label = "2D ghosts", GhostShader = "Fluxion.Renderer2D.ghost.fxs";
    /// <summary>How far apart the uniforms of two stand, as every card takes it.</summary>
    private const uint ColourStride = 256;

    private readonly Graphics2D _library;
    private readonly GraphicsDevice _graphics;
    private readonly Pipeline _laid;
    private readonly Sampler _sampler;
    private readonly CommandList _commands = new();
    private readonly HashSet<EntityId> _things = [];
    private GpuBuffer _colours;
    private int _room;

    public Ghosts2D(Graphics2D library, GraphicsDevice graphics)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(graphics);
        (_library, _graphics) = (library, graphics);
        _laid = graphics.CreatePicturePipeline(typeof(Ghosts2D).Assembly, GhostShader, GraphicsDevice.ColorFormat, BlendState.Alpha);
        _sampler = graphics.Device.CreateSampler(new SamplerDesc { MinFilter = Filter.Nearest, MagFilter = Filter.Nearest });
    }

    /// <summary>Takes things of one world, with all that hangs from them, as they stand now.</summary>
    /// <param name="view">As large as the picture they will be drawn over.</param>
    public Ghost2D Take(IReadOnlyList<Entity> things, in View2D view)
    {
        ArgumentNullException.ThrowIfNull(things);
        _things.Clear();
        GameWorld? world = null;
        foreach (var thing in things) Add(thing);
        var (width, height) = ((uint)view.Width, (uint)view.Height);
        var picture = _graphics.CreatePicture(width, height, Label);
        if (world is not null) _library.Renderer?.RenderOnly(world, _things, view, new RenderTarget(default, picture, width, height, new Color4(0, 0, 0, 0)));
        return new(_graphics, picture, view);

        void Add(Entity thing)
        {
            if (!thing.IsAlive || !_things.Add(thing.Id)) return;
            world ??= thing.World;
            foreach (var child in thing.Children) Add(child);
        }
    }

    /// <param name="ghosts">Each with its colour as the screen shows it, and in its alpha how strong it is; the last one is on top.</param>
    public void Draw(ReadOnlySpan<(Ghost2D Ghost, Vector4 Colour)> ghosts, in RenderTarget target)
    {
        if (ghosts.IsEmpty) return;
        var device = _graphics.Device;
        if (_room < ghosts.Length)
        {
            if (!_colours.IsNone) device.Destroy(_colours);
            _room = (int)BitOperations.RoundUpToPowerOf2((uint)ghosts.Length);
            _colours = device.CreateBuffer(BufferKind.Uniform, (nuint)(_room * ColourStride), true, Label);
        }
        _commands.Clear();
        _commands.BeginPass((target with { Clear = null }).Pass());
        _commands.SetViewport(new Viewport(0, 0, target.Width, target.Height));
        _commands.SetPipeline(_laid);
        for (var at = 0; at < ghosts.Length; at++)
        {
            var (ghost, colour) = ghosts[at];
            device.UpdateBuffer<Vector4>(_colours, (nuint)(at * ColourStride), new ReadOnlySpan<Vector4>(in colour));
            _commands.SetUniformBuffer(0, _colours, (uint)at * ColourStride, (uint)Marshal.SizeOf<Vector4>());
            _commands.SetTexture(0, ghost.Picture, _sampler);
            _commands.Draw(3);
        }
        _commands.EndPass();
        device.Submit(_commands);
    }

    /// <summary>The ghosts are to be let go of before.</summary>
    public void Dispose()
    {
        var device = _graphics.Device;
        if (!_colours.IsNone) device.Destroy(_colours);
        device.Destroy(_sampler);
        device.Destroy(_laid);
    }
}
