// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.Scenes;

namespace Fluxion.Renderer3D;

// A scene on its way taken in before it opens: its meshes, materials and pictures onto the GPU, the shaders its materials
// ask for, and its meshes' distance fields where it has light from everywhere.
public sealed partial class SceneRenderer3D : ISceneReadier
{
    /// <summary>What a scene with light from everywhere calls the component that says so.</summary>
    private const string GlobalIlluminationName = nameof(GlobalIllumination3D);

    /// <summary>Whether a buffer was made again since the last frame: the next one's passes take the new one.</summary>
    private bool _remadeBetween;

    /// <inheritdoc/>
    public float Ready(SceneContents scene, TimeSpan time)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var until = Stopwatch.GetTimestamp() + (long)(time.TotalSeconds * Stopwatch.Frequency);
        var meshes = scene.Loaded<Mesh3D>().ToList();
        var missing = meshes.FindAll(mesh => !Pool.Holds(mesh));
        var left = missing.Count;
        if (left > 0) Pool.MakeRoom(missing);
        foreach (var mesh in missing)
        {
            Pool.Add(mesh, Materials);
            left--;
            if (Stopwatch.GetTimestamp() >= until) break;
        }
        _remadeBetween |= Pool.Upload();
        foreach (var material in scene.Loaded<Material>()) Materials.Add(material);
        var unwritten = Materials.WriteUntil(until);
        Materials.WritePictures();
        // What the shaders are made of hangs on all the materials and meshes, and each making of them takes a while.
        var shaded = scene.AllRead && left + unwritten == 0 && CompileShading(_shadeFeatures | (Materials.Features & MaterialFeatures.Compiled)).Usable.IsCompleted;
        if (shaded) RemakeShading();
        var (wanted, waiting) = (meshes.Count + Materials.MaterialCount + 1, left + unwritten + (shaded ? 0 : 1));
        if (_gi is not null && scene.Has(GlobalIlluminationName))
        {
            wanted += Pool.Entries.Count;
            waiting += _gi.Fields.Ready(Pool, Materials, until);
        }
        return 1 - (float)waiting / wanted;
    }
}
