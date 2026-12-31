// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>Things as they stood when <see cref="Ghosts3D.Take"/> was asked for them.</summary>
public sealed class Ghost3D : IDisposable
{
    internal Ghost3D(StoodMeshes3D meshes) => Meshes = meshes;
    internal StoodMeshes3D Meshes { get; }

    /// <summary>Whether it was let go of, by itself or with all others.</summary>
    public bool IsGone { get; private set; }

    /// <summary>Is told as it is let go of.</summary>
    internal Action<Ghost3D>? Gone { get; init; }

    public void Dispose()
    {
        if (IsGone) return;
        IsGone = true;
        Meshes.Dispose();
        Gone?.Invoke(this);
    }
}

/// <summary>
/// Draws things faintly over a finished picture of their world as they stood at other moments, for a tool to show where they come from and where they go. Each is of one
/// colour, stronger at its edge, and what stands before it hides it.
/// <code>
/// using var ghosts = new Ghosts3D(graphics, resources);
/// using var before = ghosts.Take([robot]);
/// Move(robot);
/// ghosts.Draw([(before, new Vector4(0.6f, 0.7f, 1, 0.5f))], camera, target, depth);
/// </code>
/// </summary>
public sealed class Ghosts3D : IDisposable
{
    private const string Label = "ghosts", MaskShader = "Fluxion.Renderer3D.ghost-mask.fxs", GhostShader = "Fluxion.Renderer3D.ghost.fxs";

    private readonly Device _device;
    private readonly ResourceManager _resources;
    private readonly MeshShapes3D _shapes;
    private readonly MeshMask3D _mask;
    private readonly Pipeline _laid;
    private readonly CommandList _commands = new();
    private MeshMask3D.Group[] _groups = [];
    private readonly HashSet<Ghost3D> _all = [];

    public Ghosts3D(GraphicsDevice graphics, ResourceManager resources)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(resources);
        (_device, _resources) = (graphics.Device, resources);
        _shapes = new(_device, Label);
        _mask = new(graphics, MaskShader, Format.Rgba8Unorm, nearestWins: true, Label);
        _laid = graphics.CreatePicturePipeline(typeof(Ghosts3D).Assembly, GhostShader, GraphicsDevice.ColorFormat, BlendState.Alpha);
    }

    /// <summary>Takes the meshes of things, and of all that hangs from them, as they stand now: whoever bends them is asked for that first, so they may have moved since the
    /// last frame.</summary>
    public Ghost3D Take(IReadOnlyList<Entity> things)
    {
        ArgumentNullException.ThrowIfNull(things);
        foreach (var thing in things)
            if (thing.IsAlive && thing.World.TryGetModule<Deformations3D>(out var deformations))
            {
                deformations.AskNow();
                break;
            }
        var meshes = new StoodMeshes3D(_device, _resources, _shapes, Label);
        meshes.Gather(things);
        var ghost = new Ghost3D(meshes) { Gone = gone => _all.Remove(gone) };
        _all.Add(ghost);
        return ghost;
    }

    /// <summary>Draws them over <paramref name="target"/>. Where two are, the nearer one is seen.</summary>
    /// <param name="ghosts">Each with its colour as the screen shows it, and in its alpha how strong it is.</param>
    /// <param name="depth">What <see cref="SceneRenderer3D.DepthInto"/> was given when the picture was drawn.</param>
    public void Draw(ReadOnlySpan<(Ghost3D Ghost, Vector4 Colour)> ghosts, ViewCamera3D camera, in RenderTarget target, Texture depth)
    {
        if (_groups.Length < ghosts.Length) _groups = new MeshMask3D.Group[ghosts.Length];
        for (var at = 0; at < ghosts.Length; at++) _groups[at] = new(ghosts[at].Ghost.Meshes, ghosts[at].Colour);
        _commands.Clear();
        if (!_mask.Draw(_commands, _groups.AsSpan(0, ghosts.Length), camera, target.Width, target.Height, depth)) return;
        _commands.BeginPass((target with { Clear = null }).Pass());
        _commands.SetViewport(new Viewport(0, 0, target.Width, target.Height));
        _commands.SetPipeline(_laid);
        _commands.SetTexture(0, _mask.Picture, _mask.Sampler);
        _commands.Draw(3);
        _commands.EndPass();
        _device.Submit(_commands);
    }

    /// <summary>All ghosts are let go of too.</summary>
    public void Dispose()
    {
        foreach (var ghost in _all) ghost.Dispose();
        _mask.Dispose();
        _shapes.Dispose();
        _device.Destroy(_laid);
    }
}
