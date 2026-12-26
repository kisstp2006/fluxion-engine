// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Threading;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

// A scene or a model on its way taken in before it is drawn: its meshes, materials and pictures onto the GPU, the shaders its
// materials ask for, and its meshes' distance fields where it has light from everywhere; and a renderer made without a window
// standing still for it.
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
        var until = After(time);
        var meshes = scene.Loaded<Mesh3D>().ToList();
        var left = TakeIn(meshes, scene.Loaded<Material>().ToList(), until);
        // What the shaders are made of hangs on all the materials and meshes, and each making of them takes a while.
        var shaded = scene.AllRead && left == 0 && ShadingIsReady();
        var (wanted, waiting) = (meshes.Count + Materials.MaterialCount + 1, left + (shaded ? 0 : 1));
        if (_gi is not null && scene.Has(GlobalIlluminationName))
        {
            wanted += Pool.Entries.Count;
            waiting += _gi.Fields.Ready(Pool, Materials, until);
        }
        if (scene.Has(nameof(Shadow3D)))
        {
            _shadows.Prepare();
            wanted++;
            waiting += _shadows.IsReadied ? 0 : 1;
        }
        return 1 - (float)waiting / wanted;
    }

    /// <summary>Takes in more of the meshes of <paramref name="handles"/> and their materials, for about <paramref name="time"/> and never less
    /// than one of them once there is room for them, so that no frame halts for them once they are drawn; how much of them is in, nought to one. Called on
    /// the game's thread, each frame until it says one. A shader still being compiled is not waited for: a material is drawn
    /// plain until its own is there.</summary>
    public float Ready(ReadOnlySpan<Handle<Mesh3D>> handles, TimeSpan time)
    {
        var meshes = new List<Mesh3D>();
        foreach (var handle in handles)
            if (_resources.Get(handle) is { } mesh) meshes.Add(mesh);
        var until = After(time);
        var left = TakeIn(meshes, meshes.SelectMany(MaterialsOf).Distinct().ToList(), until);
        if (left == 0)
        {
            RemakeShading();
            if (_litNext is not null || !_custom.CanRun(Materials.SolidShaders)) left = 1;
        }
        // Their distance fields are begun too: the light from everywhere finds them as they come, and goes on without them.
        if (_gi is { Active: true }) _gi.Fields.Ready(Pool, Materials, until);
        return 1 - (float)left / (meshes.Count + Materials.MaterialCount + 1);
    }

    private static long After(TimeSpan time) => time == TimeSpan.MaxValue ? long.MaxValue : Stopwatch.GetTimestamp() + (long)(time.TotalSeconds * Stopwatch.Frequency);

    private IEnumerable<Material> MaterialsOf(Mesh3D mesh)
    {
        foreach (var surface in mesh.Surfaces)
            if (_resources.Get(surface.Material) is { } material) yield return material;
    }

    /// <summary>Puts materials and meshes the table and the pool have not got onto the GPU until the time <paramref name="until"/>;
    /// how many are left.</summary>
    private int TakeIn(List<Mesh3D> meshes, List<Material> materials, long until)
    {
        // The materials first, as a mesh in the pool brings its own along, which the next frame would write all at once.
        materials.RemoveAll(Materials.Holds);
        meshes = meshes.FindAll(mesh => !Pool.Holds(mesh));
        var left = materials.Count + meshes.Count;
        if (meshes.Count > 0)
        {
            Pool.MakeRoom(meshes);
            _remadeBetween |= Pool.Upload();
        }
        foreach (var material in materials)
        {
            if (Materials.Take(material, until)) left--;
            if (Stopwatch.GetTimestamp() >= until) break;
        }
        Materials.WritePictures();
        // The larger buffers are made and filled while the frames go on: a mesh that found no room would hold one for them.
        if (left > meshes.Count || Pool.MakesRoom) return left;
        foreach (var mesh in meshes)
        {
            if (Stopwatch.GetTimestamp() >= until && left < materials.Count + meshes.Count) break;
            Pool.Add(mesh, Materials);
            left--;
        }
        _remadeBetween |= Pool.Upload();
        return left;
    }

    /// <summary>Whether the lit passes draw all the materials ask for; what is missing goes on being made.</summary>
    private bool ShadingIsReady()
    {
        RemakeShading();
        return _litNext is null && ShadesAsAsked && _custom.CanRun(Materials.SolidShaders) && (Materials.Features & MaterialFeatures.Compiled & ~_lit.Features) == 0;
    }

    /// <summary>Compiles, beside the frames of <paramref name="graphics"/>, what a renderer made there waits for: a program whose
    /// window must not stand still makes its renderer once this is done, and gives it <see cref="NeverWaits"/>. Nothing is left to
    /// do where an earlier run on the machine kept them.</summary>
    public static Task CompileAhead(GraphicsDevice graphics)
    {
        var device = graphics.Device;
        var path = FastestPath(device);
        var library = new ShaderLibrary3D(device);
        const uint Extras = (uint)MaterialFeatures.FrameExtras;
        var shade = ShadeNameOf(path, (device.Caps.Features & Features.Bindless) != 0);
        var lit = library.Optimise(shade, [new(shade, NoExtensions), new(shade, Extras)]);
        return Task.WhenAll(lit.Usable, Task.Factory.StartNew(() => library.Prepare(PassShaders(device, path)), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default), BackgroundWork.Run(LightingTables.MakeAhead));
    }

    /// <summary>A renderer on its way for a program whose window must not stand still: <see cref="RendererOpening3D.Continue"/> is asked each
    /// frame and says when it is there.</summary>
    public static RendererOpening3D Begin(GraphicsDevice graphics, ResourceManager resources, GeometryPath3D? path = null)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(resources);
        return new RendererOpening3D(graphics, resources, path);
    }

    /// <summary>For a program whose window must not stand still: the first frames too are drawn plain while the shaders their materials
    /// ask for are compiled. A game waits for them there, as nothing is seen of it before.</summary>
    public bool NeverWaits { get; set; }

    /// <summary>The pictures of <paramref name="model"/> made ready for this renderer's device, on any thread, so that the
    /// first frame the model is in does not wait for them.</summary>
    public void Ready(ModelDrawing3D model) => Materials.Ready(model.Pictures);
}
