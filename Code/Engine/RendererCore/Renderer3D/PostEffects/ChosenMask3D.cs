// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>A picture of where chosen meshes are seen, white on black: what a tool's <see cref="Outline3D"/> and <see cref="Veil3D"/> are drawn by.</summary>
internal sealed class ChosenMask3D : IDisposable
{
    private const string WholeShader = "Fluxion.Renderer3D.outline-mask.fxs", SeenShader = "Fluxion.Renderer3D.veil-mask.fxs";

    private readonly MeshShapes3D _shapes;
    private readonly StoodMeshes3D _meshes;
    private readonly MeshMask3D _mask;
    /// <summary>What <see cref="_meshes"/> was gathered from.</summary>
    private (IReadOnlyList<Entity> Chosen, int Changes)? _gathered;

    /// <param name="isHidden">What stands before the chosen ones hides them; else they are in it whole.</param>
    public ChosenMask3D(GraphicsDevice graphics, ResourceManager resources, bool isHidden, string label)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(resources);
        _shapes = new(graphics.Device, label);
        _meshes = new(graphics.Device, resources, _shapes, label);
        _mask = new(graphics, isHidden ? SeenShader : WholeShader, Format.R8Unorm, nearestWins: false, label);
    }

    public Texture Picture => _mask.Picture;
    public Sampler Sampler => _mask.Sampler;

    /// <summary>Draws the meshes of <paramref name="chosen"/> and of all that hangs from them into <see cref="Picture"/>. Those that are not visible are not in it.</summary>
    /// <param name="depth">How far away what is seen is, for a mask of what is not hidden.</param>
    /// <param name="changes">Another number each time something in the world changed. With the number and the list of the last time only the
    /// camera is another, and thousands of things are not looked at again; null where nobody counts.</param>
    /// <returns>False where there is none, and nothing was drawn.</returns>
    public bool Draw(CommandList commands, IReadOnlyList<Entity> chosen, ViewCamera3D camera, uint width, uint height, int? changes, Texture depth = default)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        if (changes is null || !_meshes.IsWhole || _gathered is not { } last || last.Chosen != chosen || last.Changes != changes)
        {
            _gathered = (chosen, changes ?? 0);
            _meshes.Gather(chosen);
        }
        return _mask.Draw(commands, [new(_meshes, Vector4.One)], camera, width, height, depth);
    }

    public void Dispose()
    {
        _mask.Dispose();
        _meshes.Dispose();
        _shapes.Dispose();
    }
}
