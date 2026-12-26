// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scenes;

namespace Fluxion.Renderer3D;

// What cards of another kind draw the same scene with, compiled for an export on whatever card its author has.
public sealed partial class SceneRenderer3D
{
    void ISceneReadier.MakeAhead()
    {
        var features = (uint)(_lit.Features | Materials.Features & MaterialFeatures.Compiled);
        var shading = ShadingShaders(features, features | (uint)MaterialFeatures.FrameExtras);
        _shaders.Prepare([.. shading, .. CustomShaders(Path)]);
        // One without a table of pictures has a single way to draw.
        if (!Materials.Bindless) return;
        var other = Path == GeometryPath3D.MeshShaders ? GeometryPath3D.Compute : GeometryPath3D.MeshShaders;
        for (var at = 0; at < shading.Length; at++)
            if (shading[at].Name == ShadeName) shading[at] = shading[at] with { Name = ShadeNameOf(other, bindless: true) };
        _shaders.Prepare([.. shading, .. CustomShaders(other), .. FindPassShaders((true, true, other)), .. FindPassShaders((true, true, Path))]);
    }
}
