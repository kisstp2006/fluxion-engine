// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer3D;

// The passes that cull, draw and light the world, each as it is recorded.
public sealed partial class SceneRenderer3D
{
    /// <summary>How many pixels a mesh's level may be off by.</summary>
    private float LodErrorPixels(Scene3D scene) => MathF.Max(scene.LodErrorPixels / DetailScale, Scene3D.LeastLodErrorPixels);

    private void WriteView(Scene3D scene)
    {
        var plain = _camera.PlainViewProjection;
        if (!scene.FreezeCulling || !_hasPrevious)
        {
            _cullingPrevious = _hasPrevious ? _cullingPlain : plain;
            (_cullingPlain, _cullingEye, _cullingForward, _cullingOrthographic) = (plain, _camera.Eye, _camera.Forward, _camera.Orthographic);
            _cullingDetail = _camera.Projection.M22 * _outHeight / 2 / LodErrorPixels(scene);
        }
        else _cullingPrevious = _cullingPlain;
        var view = new ViewBlock
        {
            ViewProjection = _camera.ViewProjection, MotionViewProjection = plain,
            PreviousViewProjection = _hasPrevious ? _previousPlain : plain,
            CullingViewProjection = _cullingPlain, CullingPreviousViewProjection = _cullingPrevious,
            Eye = new Vector4(_cullingEye, _cullingOrthographic ? 1 : 0), Forward = new Vector4(_cullingForward, _cullingDetail),
            Screen = new Vector4(_width, _height, 1f / _width, 1f / _height),
            Pyramid = new Vector4(_pyramidWidth, _pyramidHeight, _pyramidLevels, !_pyramidHolds ? NoPyramid : OcclusionCulling ? PyramidCulls : PyramidHolds),
            InstanceCount = (uint)Scene.Count, ViewLayers = _viewLayers, DebugView = (uint)_debugView, FrameIndex = (uint)_frame,
            ItemCapacity = Math.Min((uint)_items.Room, MostItems), ClusterCapacity = (uint)_clusters.Room, CornerCapacity = CornerCapacity, IndexCapacity = (uint)_clusterIndices.Room,
        };
        CameraView3D.Planes(_cullingPlain, view.Frustum);
        MemoryMarshal.Write(_uniformBytes, in view);
        for (var slot = 0; slot < PassSlotCount; slot++)
        {
            var pass = PassOf(slot);
            pass.FullCorners = _fullCorners;
            if (slot < ArgumentsSlot && NumbersClusters) pass.Stage = GpuConstants.EmitsNumbers;
            MemoryMarshal.Write(_uniformBytes.AsSpan(ViewBlock.Size + slot * UniformSlot), in pass);
        }
    }

    /// <summary>The pass blocks, by slot: the instance culling and emission of each phase, the arguments of each phase
    /// and stage, the meshlet culling of each phase and kind, and each kind of surfaces shaded.</summary>
    private static PassBlock PassOf(int slot) => slot switch
    {
        < ArgumentsSlot => new PassBlock { Phase = (uint)slot },
        < MeshletsSlot => new PassBlock { Phase = (uint)((slot - ArgumentsSlot) / StagesPerPhase), Stage = (uint)((slot - ArgumentsSlot) % StagesPerPhase) },
        >= ShadeSlot => new PassBlock { Kind = (uint)(slot - ShadeSlot) },
        _ => new PassBlock { Phase = (uint)((slot - MeshletsSlot) / KindCount), Kind = (uint)((slot - MeshletsSlot) % KindCount) },
    };

    private void BindView(CommandList list) => list.SetUniformBuffer(0, _uniforms, 0, ViewBlock.Size);

    private void BindPass(CommandList list, int slot) => list.SetUniformBuffer(1, _uniforms, (uint)(ViewBlock.Size + slot * UniformSlot), UniformSlot);

    private static (uint Across, uint Down) Groups(uint groups) =>
        (Math.Clamp(groups, 1, GpuConstants.DispatchWidth), Math.Max(ThreadGroups.For(groups, GpuConstants.DispatchWidth), 1));

    private void Reset(CommandList list)
    {
        list.Timestamp(MarkStart);
        if (FirstEye) list.Timestamp(MarkFirstEyeStart);
        list.SetPipeline(_reset);
        list.SetStorageBuffer(0, _counters);
        list.Dispatch(Counter.Words / Counter.ResetGroup);
    }

    /// <summary>The instances that changed put where they go, a word a thread.</summary>
    private void Scatter(CommandList list)
    {
        var instances = Scene.Instances;
        var count = (uint)instances.ScatteredCount;
        var instanceBytes = (uint)Unsafe.SizeOf<GpuInstance>();
        list.SetPipeline(_scatter);
        list.SetStorageBuffer(0, instances.Buffer);
        list.SetStorageBuffer(1, instances.Packed, 0, count * instanceBytes);
        list.SetStorageBuffer(2, instances.Targets, 0, count * sizeof(uint));
        list.Dispatch((count * instanceBytes / sizeof(uint) + GroupSize - 1) / GroupSize);
    }

    private void Bend(CommandList list)
    {
        list.SetPipeline(_skin);
        list.SetStorageBuffer(0, Scene.SkinJobs.Buffer);
        list.SetStorageBuffer(1, Pool.Vertices.Buffer);
        list.SetStorageBuffer(2, Pool.SkinVertices.Buffer);
        list.SetStorageBuffer(3, Scene.Bones.Buffer);
        list.SetStorageBuffer(4, Pool.MorphRanges.Buffer);
        list.SetStorageBuffer(5, Pool.MorphDeltas.Buffer);
        list.SetStorageBuffer(6, Scene.MorphWeights.Buffer);
        list.Dispatch((uint)Math.Max(Scene.SkinChunks, 1), (uint)Scene.SkinJobs.Count);
    }

    /// <summary>The corners that custom surface shaders move, shader by shader.</summary>
    private void MoveCorners(CommandList list)
    {
        // They come and go with the shaders, so the graph does not know their buffers.
        foreach (var batch in Scene.Corners.Batches.Values)
            if (batch.Jobs.Count > 0) list.Barrier(batch.Jobs.Buffer, Access.Storage);
        // No two of them write the same corner: none waits for another.
        foreach (var (number, batch) in Scene.Corners.Batches)
        {
            if (batch.Jobs.Count == 0 || _movers.Of(number) is not { IsNone: false } mover) continue;
            list.SetPipeline(mover);
            BindView(list);
            BindLighting(list);
            BindPictures(list);
            list.SetStorageBuffer(0, batch.Jobs.Buffer);
            list.SetStorageBuffer(1, Pool.Vertices.Buffer);
            list.SetStorageBuffer(2, Scene.Instances.Buffer);
            list.Dispatch((uint)batch.Groups, (uint)batch.Jobs.Count);
        }
    }

    private void BoundBent(CommandList list)
    {
        list.SetPipeline(_bound);
        list.SetStorageBuffer(0, Scene.BoundsJobs.Buffer);
        list.SetStorageBuffer(1, Pool.Meshlets.Buffer);
        list.SetStorageBuffer(2, Pool.MeshletSkins.Buffer);
        list.SetStorageBuffer(3, Pool.MeshletBones.Buffer);
        list.SetStorageBuffer(4, Scene.Bones.Buffer);
        list.SetStorageBuffer(5, Scene.Bounds.Buffer);
        list.Dispatch((uint)Math.Max(Scene.BoundsChunks, 1), (uint)Scene.BoundsJobs.Count);
    }

    private void CullInstances(CommandList list, uint phase)
    {
        list.SetPipeline(_cullInstances);
        BindView(list);
        BindPass(list, (int)phase);
        list.SetStorageBuffer(0, Scene.Instances.Buffer);
        list.SetStorageBuffer(1, Pool.Meshes.Buffer);
        list.SetStorageBuffer(2, _counters);
        list.SetStorageBuffer(3, _items.Buffer);
        list.SetStorageBuffer(4, _retests.Buffer);
        list.SetStorageBuffer(5, Pool.Levels.Buffer);
        list.SetTexture(0, _pyramid, _point);
        if (phase == GpuConstants.FirstPhase)
        {
            var (across, down) = Groups(ThreadGroups.For((uint)Scene.Count, GroupSize));
            list.Dispatch(across, down);
        }
        else list.DispatchIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.Retest));
    }

    private void Arguments(CommandList list, uint phase, uint stage)
    {
        list.SetPipeline(_argumentsPipeline);
        BindView(list);
        BindPass(list, ArgumentsSlot + (int)(phase * StagesPerPhase + stage));
        list.SetStorageBuffer(0, _counters);
        list.SetStorageBuffer(1, _arguments);
        list.Dispatch(1);
    }

    private void CullMeshlets(CommandList list, uint phase)
    {
        list.SetPipeline(_cullMeshlets);
        BindView(list);
        list.SetStorageBuffer(0, Scene.Instances.Buffer);
        list.SetStorageBuffer(1, Pool.Meshlets.Buffer);
        list.SetStorageBuffer(2, _items.Buffer);
        list.SetStorageBuffer(3, _counters);
        list.SetStorageBuffer(4, _clusters.Buffer);
        list.SetStorageBuffer(5, Scene.Bounds.Buffer);
        list.SetTexture(0, _pyramid, _point);
        list.SetTexture(1, Materials.MaterialTexture, _point);
        for (var kind = GpuConstants.SolidKind; kind <= GpuConstants.MaskedKind; kind++)
        {
            BindPass(list, MeshletsSlot + (int)(phase * KindCount + kind));
            list.DispatchIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.Items + phase * KindCount + kind));
        }
    }

    private void Emit(CommandList list, uint phase)
    {
        list.SetPipeline(_emit);
        BindView(list);
        BindPass(list, (int)phase);
        list.SetStorageBuffer(0, Scene.Instances.Buffer);
        list.SetStorageBuffer(1, Pool.Meshlets.Buffer);
        list.SetStorageBuffer(2, Pool.MeshletData.Buffer);
        list.SetStorageBuffer(3, Pool.Vertices.Buffer);
        list.SetStorageBuffer(4, _clusters.Buffer);
        list.SetStorageBuffer(5, _counters);
        list.SetStorageBuffer(6, _corners.Buffer);
        list.SetStorageBuffer(7, _clusterIndices.Buffer);
        list.DispatchIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.Emit + phase));
    }

    private PassDesc PrepassTargets(uint phase)
    {
        var load = phase == GpuConstants.FirstPhase ? LoadOp.Clear : LoadOp.Keep;
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = _graph.TextureOf(_gPrepass), Load = load, ClearColor = new Color4(0, 0, 0, 0) };
        pass.Depth = new DepthAttachment { Texture = _graph.TextureOf(_gDepth), Load = load, ClearDepth = 0 };
        return pass;
    }

    /// <summary>The "lens fill" pass: once what reads the scene's depth has read it, the depth of the tiles the lens hides
    /// beyond the frame's margin filled at the near plane, where nothing is then shaded.</summary>
    private void FillLens(CommandList list) => _lens.Fill(list, _graph.TextureOf(_gDepth), DepthFormat, _width, _height);

    /// <summary>How far round it, in drawn pixels, what a seen pixel shows reads the frame through the passes on, one
    /// after another (LensMask3D); without end where a refraction may read it anywhere.</summary>
    private float LensReads(bool lineArt, bool scatters)
    {
        if (_after.Refracts) return float.PositiveInfinity;
        var reads = _temporalOn ? TemporalReads : 0;
        if (_fsrOn) reads += FsrReads;
        if (_post.SmaaOn) reads += (_post.SmaaSearch + SmaaReads) * _width / (float)Math.Max(_outWidth, 1);
        if (lineArt) reads += _toon.LineReach;
        if (scatters) reads += SubsurfaceReads;
        return reads + _sky.CloudReach(_width);
    }

    /// <summary>The mesh decals into the decal buffer's layers, a pass each, over the frame's depth.</summary>
    private void DrawMeshDecals(CommandList list)
    {
        var buffer = _graph.TextureOf(_gMeshDecals);
        var depth = _graph.TextureOf(_gDepth);
        for (var layer = 0u; layer < MeshDecalRenderer3D.Layers; layer++)
        {
            list.BeginPass(MeshDecalRenderer3D.LayerPass(buffer, layer, depth));
            list.SetViewport(new Viewport(0, 0, _width, _height));
            _meshDecals.Use(list);
            BindView(list);
            BindPictures(list);
            _meshDecals.Draw(list, layer);
            list.EndPass();
        }
    }

    private void BindPictures(CommandList list)
    {
        list.SetTexture(1, Materials.MaterialTexture, _point);
        if (Materials.Bindless) list.SetBindless(Materials.Table);
        else list.SetTexture(2, Materials.PictureArray, Materials.ArraySampler);
    }

    private void PrepassCompute(CommandList list, uint phase)
    {
        list.BeginPass(PrepassTargets(phase));
        list.SetViewport(new Viewport(0, 0, _width, _height));
        for (var kind = GpuConstants.SolidKind; kind <= GpuConstants.MaskedKind; kind++)
        {
            list.SetPipeline(kind == GpuConstants.SolidKind ? _prepass : _cutOuts.For(CutOutPass3D.Prepass, _prepassMasked));
            BindView(list);
            BindPass(list, (int)phase);
            if (kind == GpuConstants.MaskedKind)
            {
                BindPictures(list);
                BindLighting(list);
            }
            BindCorners(list);
            for (var shading = GpuConstants.ShadesPlain; shading <= GpuConstants.ShadesExtended; shading++) DrawRegion(list, phase, kind, shading);
        }
        list.EndPass();
    }

    /// <summary>The corners of the frame's clusters, the second halves of the full ones as a stream of their own: past those it runs on
    /// into the corners, which the shaders leave be.</summary>
    private void BindCorners(CommandList list)
    {
        list.SetVertexBuffer(0, _corners.Buffer, _fullCorners * CornerBytes);
        list.SetVertexBuffer(1, _corners.Buffer);
        list.SetIndexBuffer(_clusterIndices.Buffer, IndexFormat.U32);
    }

    /// <summary>Draws the triangles a phase found of one kind of meshlet whose materials ask for one shading, where any material does.</summary>
    private void DrawRegion(CommandList list, uint phase, uint kind, uint shading)
    {
        if (!AsksFor(shading)) return;
        DrawIndices(list, phase, kind, shading, custom: false);
        if (Materials.SolidDrawn.Count > 0) DrawIndices(list, phase, kind, shading, custom: true);
    }

    /// <summary>The same of those with a custom surface shader or of those without one.</summary>
    private void DrawIndices(CommandList list, uint phase, uint kind, uint shading, bool custom)
    {
        var region = kind * GpuConstants.ShadingsWithCustom + (custom ? GpuConstants.Shadings : 0) + shading - GpuConstants.ShadesPlain;
        list.DrawIndexedIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.Draw + phase * GpuConstants.IndexRegions + region));
    }

    /// <summary>Whether a material asks for this shading.</summary>
    private bool AsksFor(uint shading)
    {
        var asked = Materials.Features & MaterialFeatures.Compiled & ~MaterialFeatures.Custom;
        return shading switch
        {
            GpuConstants.ShadesOpenBase => (asked & MaterialFeatures.OpenPbr) != 0,
            GpuConstants.ShadesExtended => (asked & ~MaterialFeatures.OpenPbr) != 0,
            _ => true,
        };
    }

    private void BindMeshBuffers(CommandList list)
    {
        list.SetStorageBuffer(0, Scene.Instances.Buffer);
        list.SetStorageBuffer(1, Pool.Meshlets.Buffer);
        list.SetStorageBuffer(2, Pool.MeshletData.Buffer);
        list.SetStorageBuffer(3, Pool.Vertices.Buffer);
    }

    private void PrepassMesh(CommandList list, uint phase)
    {
        list.BeginPass(PrepassTargets(phase));
        list.SetViewport(new Viewport(0, 0, _width, _height));
        for (var kind = GpuConstants.SolidKind; kind <= GpuConstants.MaskedKind; kind++)
        {
            list.SetPipeline(kind == GpuConstants.SolidKind ? _meshPrepass : _cutOuts.For(CutOutPass3D.Prepass, _meshPrepassMasked));
            BindView(list);
            BindPass(list, MeshletsSlot + (int)(phase * KindCount + kind));
            BindMeshBuffers(list);
            list.SetStorageBuffer(4, _items.Buffer);
            list.SetStorageBuffer(5, _counters);
            list.SetStorageBuffer(6, Scene.Bounds.Buffer);
            list.SetStorageBuffer(7, _clusters.Buffer);
            list.SetTexture(0, _pyramid, _point);
            if (kind == GpuConstants.MaskedKind)
            {
                BindPictures(list);
                BindLighting(list);
            }
            list.DrawMeshIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.Items + phase * KindCount + kind));
        }
        list.EndPass();
    }

    private void BuildPyramid(CommandList list, uint phase)
    {
        list.SetPipeline(_pyramidFirst);
        BindView(list);
        list.SetTexture(0, _graph.TextureOf(_gDepth), _point);
        list.SetStorageTexture(0, _pyramid, 0);
        list.Dispatch(ThreadGroups.For(_pyramidWidth, PyramidGroup), ThreadGroups.For(_pyramidHeight, PyramidGroup));
        // Two levels a dispatch, and the last alone when the count left is odd.
        for (uint level = 1; level < _pyramidLevels; level += 2)
        {
            var two = level + 1 < _pyramidLevels;
            var coarsest = two ? level + 1 : level;
            list.Barrier(_pyramid, Access.Storage);
            list.SetPipeline(two ? _pyramidNextTwo : _pyramidNext);
            list.SetStorageTexture(0, _pyramid, level - 1);
            list.SetStorageTexture(1, _pyramid, level);
            if (two) list.SetStorageTexture(2, _pyramid, coarsest);
            var (width, height) = (Math.Max(_pyramidWidth >> (int)coarsest, 1), Math.Max(_pyramidHeight >> (int)coarsest, 1));
            list.Dispatch(ThreadGroups.For(width, PyramidGroup), ThreadGroups.For(height, PyramidGroup));
        }
        if (phase == GpuConstants.SecondPhase) list.Timestamp(MarkCulled);
    }

    /// <summary>The frame's light, cleared to nothing drawn, over the prepass's depth.</summary>
    private PassDesc ShadeTarget()
    {
        var pass = new PassDesc { ColorCount = (uint)ShadeFormats.Length };
        pass.Colors[0] = new ColorAttachment { Texture = _graph.TextureOf(_gLight), Load = LoadOp.Clear, ClearColor = new Color4(0, 0, 0, 0) };
        // Where nothing is drawn nothing is reflected: as rough as a surface goes.
        pass.Colors[1] = new ColorAttachment { Texture = _surfaces, Load = LoadOp.Clear, ClearColor = new Color4(1, 1, 1, 1) };
        for (var at = 0; at < _gLeft.Length; at++)
            pass.Colors[FirstLeft + at] = new ColorAttachment { Texture = _graph.TextureOf(_gLeft[at]), Load = LoadOp.Clear, ClearColor = new Color4(0, 0, 0, 0) };
        pass.Depth = new DepthAttachment { Texture = _graph.TextureOf(_gDepth), Load = LoadOp.Keep };
        return pass;
    }

    private void BindLighting(CommandList list) => list.SetUniformBuffer(SlotLighting, _uniforms, LightingOffset, LightingBlock.Size);

    /// <summary>What the screen's GI passes read of the frame: the View and Lighting blocks and the exposure.</summary>
    private void BindScreenFrame(CommandList list)
    {
        BindView(list);
        BindLighting(list);
        list.SetTexture(SlotExposure, _exposureState, _point);
    }

    /// <summary>What the lit passes read besides the materials: the lights and their bins, the tables, the exposure,
    /// for the <paramref name="opaque"/> ones the frame's mesh decals, and for the others the fog.</summary>
    private void BindLights(CommandList list, bool opaque = true)
    {
        BindLighting(list);
        list.SetTexture(SlotLights, _lights.Texture, _point);
        list.SetTexture(SlotTiles, _graph.TextureOf(_gTiles), _point);
        list.SetTexture(SlotTables, _tables.Tables, _linear);
        if (opaque) list.SetTexture(SlotMeshDecals, _meshDecalsOn ? _graph.TextureOf(_gMeshDecals) : _meshDecals.Untouched1x1, _point);
        if (opaque) list.SetTexture(SlotCustomLayers, _customOn ? CustomLayers : _custom.Untouched1x1, _point);
        list.SetTexture(SlotSheets, opaque ? _characterDecals.Sheets : _characterDecals.Untouched1x1, _linear);
        BindGi(list);
        list.SetTexture(SlotExposure, _exposureState, _point);
        _shadows.Bind(list);
        _sky.Bind(list);
        _toon.Bind(list, _point);
        if (!opaque) _fog.BindTransparent(list);
    }

    /// <summary>What the fog's cells are lit with: the lights, their spheres, the tables (with the profiles in them), the
    /// exposure, the shadows and the sky.</summary>
    private void BindFogLights(CommandList list)
    {
        list.SetStorageBuffer(0, _lights.Spheres);
        list.SetTexture(SlotLights, _lights.Texture, _point);
        list.SetTexture(SlotTables, _tables.Tables, _linear);
        BindAir(list);
        _shadows.Bind(list);
    }

    /// <summary>What the fog's integration and its drawing read besides the grid: the exposure and the sky.</summary>
    private void BindAir(CommandList list)
    {
        list.SetTexture(SlotExposure, _exposureState, _point);
        _sky.Bind(list);
    }

    /// <summary>The light from everywhere the lit passes read: the world's, a second eye's and a render view's from
    /// their owner, or an empty block for a probe's faces.</summary>
    private void BindGi(CommandList list)
    {
        if (_eyeGi is not null)
        {
            _eyeGi.Bind(list);
            return;
        }
        var viewing = !ViewOf.IsNone || _mirrored is not null;
        if ((viewing ? _owner!._gi : _gi) is { } gi)
        {
            gi.Bind(list, elsewhere: viewing);
            return;
        }
        list.SetUniformBuffer(GiRenderer3D.UniformSlot, _noGiBlock, 0, GiBlock.Size);
        list.SetTexture(GiRenderer3D.AtlasSlot, _nothing, _linear);
    }

    /// <summary>What the probes' rays are shaded with: what the lit passes bind for the lights, the materials and the sky.</summary>
    private void BindHitShading(CommandList list)
    {
        BindView(list);
        BindLighting(list);
        BindPictures(list);
        list.SetTexture(SlotLights, _lights.Texture, _point);
        list.SetTexture(SlotTables, _tables.Tables, _linear);
        _sky.Bind(list);
    }

    /// <summary>What each custom surface shader says of the solid surfaces that run it, where the prepass left them, for the shading to read.</summary>
    private void RunCustomSurfaces(CommandList list)
    {
        var pass = new PassDesc { ColorCount = CustomSurfaces3D.Layers };
        // Only the first layer says where a shader ran, and is read everywhere.
        for (var layer = 0; layer < CustomSurfaces3D.Layers; layer++)
            pass.Colors[layer] = new ColorAttachment { Texture = CustomLayers, Layer = (uint)layer, Load = layer == 0 ? LoadOp.Clear : LoadOp.DontCare, ClearColor = new Color4(0, 0, 0, 0) };
        pass.Depth = new DepthAttachment { Texture = _graph.TextureOf(_gDepth), Load = LoadOp.Keep };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, _width, _height));
        foreach (var pipeline in _custom.Of(Materials.SolidDrawn))
        {
            list.SetPipeline(pipeline);
            BindView(list);
            BindLighting(list);
            BindPictures(list);
            list.SetTexture(SlotExposure, _exposureState, _point);
            if (Path == GeometryPath3D.MeshShaders)
            {
                BindMeshBuffers(list);
                list.SetStorageBuffer(5, _counters);
                list.SetStorageBuffer(7, _clusters.Buffer);
                list.DrawMeshIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.Chosen));
                continue;
            }
            BindCorners(list);
            for (var kind = GpuConstants.SolidKind; kind <= GpuConstants.MaskedKind; kind++)
                for (var shading = GpuConstants.ShadesPlain; shading <= GpuConstants.ShadesExtended; shading++)
                {
                    if (!AsksFor(shading)) continue;
                    DrawIndices(list, GpuConstants.FirstPhase, kind, shading, custom: true);
                    DrawIndices(list, GpuConstants.SecondPhase, kind, shading, custom: true);
                }
        }
        list.EndPass();
    }

    /// <summary>The opaque surfaces lit where the prepass left them, each by a shader with no more code than its material
    /// asks for, or all of them counted over each other.</summary>
    private void Shade(CommandList list, bool overdraw)
    {
        list.BeginPass(ShadeTarget());
        list.SetViewport(new Viewport(0, 0, _width, _height));
        if (overdraw) DrawSurfaces(list, _overdraw, GpuConstants.ShadesAll);
        else if (_debugView != DebugView3D.None) DrawSurfaces(list, _viewed, GpuConstants.ShadesAll);
        else
        {
            var all = _lit.Features & ~MaterialFeatures.Custom;
            var plain = ShadingOf(_lit.Plain, MaterialFeatures.None);
            var onlyPlain = all == MaterialFeatures.None;
            // The rest's shader has the code of all the kinds.
            var asOne = !ShadersByKind && !_lit.Extended.IsNone;
            DrawSurfaces(list, asOne ? ShadingOf(_lit.Extended, all) : plain, onlyPlain || asOne ? GpuConstants.ShadesAll : GpuConstants.ShadesPlain);
            if (!onlyPlain && !asOne)
            {
                // A kind new to the materials is drawn plain until its shading is made.
                if (AsksFor(GpuConstants.ShadesOpenBase))
                    DrawSurfaces(list, _lit.OpenBase.IsNone ? plain : ShadingOf(_lit.OpenBase, (MaterialFeatures)OpenBase), GpuConstants.ShadesOpenBase);
                if (AsksFor(GpuConstants.ShadesExtended))
                    DrawSurfaces(list, _lit.Extended.IsNone ? plain : ShadingOf(_lit.Extended, all), GpuConstants.ShadesExtended);
            }
        }
        list.EndPass();
    }

    /// <summary>The light from everywhere added to the opaque surfaces', as much of it as their shading left for it: a shader of its own
    /// for it reads the many probes on far more pixels at a time than the surfaces' own could (light-around.fxs).</summary>
    private void LightAround(CommandList list)
    {
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = _graph.TextureOf(_gLight), Load = LoadOp.Keep };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, _width, _height));
        list.SetPipeline((_frameExtras & MaterialFeatures.FrameProbes) != 0 ? _aroundLightWithProbes : _aroundLight);
        BindView(list);
        BindLighting(list);
        list.SetTexture(SlotLights, _lights.Texture, _point);
        list.SetTexture(SlotTiles, _graph.TextureOf(_gTiles), _point);
        BindGi(list);
        list.SetTexture(SlotExposure, _exposureState, _point);
        _sky.Bind(list);
        list.SetTexture(SlotNormals, _graph.TextureOf(_gPrepass), _point);
        list.SetTexture(SlotSurfaces, _surfaces, _point);
        for (var at = 0; at < _gLeft.Length; at++) list.SetTexture(LeftSlots[at], _graph.TextureOf(_gLeft[at]), _point);
        list.SetTexture(SlotDepth, _graph.TextureOf(_gDepth), _point);
        list.Draw(WholePicture);
        list.EndPass();
    }

    private void DrawSurfaces(CommandList list, Pipeline pipeline, uint kind)
    {
        list.SetPipeline(pipeline);
        BindView(list);
        BindPass(list, ShadeSlot + (int)kind);
        if (Path == GeometryPath3D.MeshShaders)
        {
            BindMeshBuffers(list);
            list.SetStorageBuffer(5, _counters);
            list.SetStorageBuffer(7, _clusters.Buffer);
        }
        BindPictures(list);
        BindLights(list);
        if (Path == GeometryPath3D.MeshShaders)
        {
            list.DrawMeshIndirect(_arguments, ArgumentSlot.Offset(ArgumentSlot.Drawn));
            return;
        }
        BindCorners(list);
        for (var meshlets = GpuConstants.SolidKind; meshlets <= GpuConstants.MaskedKind; meshlets++)
            for (var shading = GpuConstants.ShadesPlain; shading <= GpuConstants.ShadesExtended; shading++)
            {
                if (kind != GpuConstants.ShadesAll && kind != shading) continue;
                DrawRegion(list, GpuConstants.FirstPhase, meshlets, shading);
                DrawRegion(list, GpuConstants.SecondPhase, meshlets, shading);
            }
    }

    /// <summary>The toon outlines' hulls: into the prepass's depth, normals and motion, or shaded over the frame's light
    /// where their prepass left them.</summary>
    private void Outlines(CommandList list, bool prepass)
    {
        if (prepass) list.BeginPass(PrepassTargets(GpuConstants.SecondPhase));
        else
        {
            var pass = new PassDesc { ColorCount = 1 };
            pass.Colors[0] = new ColorAttachment { Texture = _graph.TextureOf(_gLight), Load = LoadOp.Keep };
            pass.Depth = new DepthAttachment { Texture = _graph.TextureOf(_gDepth), Load = LoadOp.Keep };
            list.BeginPass(pass);
        }
        list.SetViewport(new Viewport(0, 0, _width, _height));
        _toon.UseOutlines(list, prepass, _cutOuts);
        BindView(list);
        BindPictures(list);
        if (prepass) BindLighting(list);
        else BindLights(list);
        list.SetIndexBuffer(Pool.AfterIndices.Buffer, IndexFormat.U32);
        _toon.DrawOutlines(list);
        list.EndPass();
    }

    /// <summary>The toon characters' own shadows, each into its tile of the toon atlas.</summary>
    private void ToonShadows(CommandList list)
    {
        _toon.BeginShadows(list, _cutOuts);
        BindView(list);
        BindLighting(list);
        BindPictures(list);
        list.SetIndexBuffer(Pool.AfterIndices.Buffer, IndexFormat.U32);
        _toon.DrawShadows(list);
    }

    /// <summary>Line art over the toon pixels of the frame's light, from the prepass.</summary>
    private void LineArt(CommandList list)
    {
        _toon.UseLineArt(list);
        BindView(list);
        BindLighting(list);
        _toon.DrawLineArt(list, _graph.TextureOf(_gDepth), _graph.TextureOf(_gPrepass), _graph.TextureOf(_gLight), _point, _width, _height, ImageGroup);
    }

    /// <summary>The sky over the pixels nothing was shaded on.</summary>
    private void DrawSky(CommandList list)
    {
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = _graph.TextureOf(_gLight), Load = LoadOp.Keep };
        pass.Depth = new DepthAttachment { Texture = _graph.TextureOf(_gDepth), Load = LoadOp.Keep };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, _width, _height));
        BindView(list);
        BindLighting(list);
        list.SetTexture(SlotExposure, _exposureState, _point);
        _sky.Draw(list);
        list.EndPass();
    }

    private void BoundDecals(CommandList list)
    {
        list.SetPipeline(_boundDecals);
        BindView(list);
        BindLighting(list);
        list.SetTexture(0, _lights.Texture, _point);
        list.SetStorageBuffer(0, _decals.Bounds);
        list.SetStorageBuffer(1, _decals.Groups);
        list.Dispatch((uint)ThreadGroups.For(_decals.VisibleCount, DecalList3D.DecalsPerGroup));
    }

    private void BinByDepth(CommandList list)
    {
        list.SetPipeline(_binDepth);
        BindLighting(list);
        list.SetStorageBuffer(0, _lights.Spheres);
        list.SetStorageBuffer(1, _decals.Bounds);
        list.SetStorageBuffer(2, _decals.Groups);
        list.SetStorageTexture(0, _graph.TextureOf(_gTiles));
        // A group of threads for each bin.
        list.Dispatch(DepthBins);
    }

    private void BinIntoTiles(CommandList list)
    {
        list.SetPipeline(_binTiles);
        BindView(list);
        BindLighting(list);
        list.SetStorageBuffer(0, _lights.Spheres);
        list.SetTexture(0, _pyramid, _point);
        list.SetTexture(1, _graph.TextureOf(_gDepth), _point);
        list.SetTexture(2, _shadows.Coarse, _point);
        list.SetTexture(SlotLights, _lights.Texture, _point);
        list.SetTexture(SlotTables, _tables.Tables, _linear);
        _shadows.BindViews(list);
        list.SetStorageTexture(0, _graph.TextureOf(_gTiles));
        // A group of threads for each tile.
        list.Dispatch(TilesAcross, TilesDown);
    }

    private void BinDecalsIntoTiles(CommandList list)
    {
        list.SetPipeline(_binDecalTiles);
        BindView(list);
        BindLighting(list);
        list.SetStorageBuffer(0, _decals.Bounds);
        list.SetStorageBuffer(1, _decals.Groups);
        list.SetTexture(0, _pyramid, _point);
        list.SetStorageTexture(0, _graph.TextureOf(_gTiles));
        // A group of threads for each tile.
        list.Dispatch(TilesAcross, TilesDown);
    }

    /// <summary>How much of the light from everywhere the figures let through to the opaque surfaces, into its rows of the tiles' texture.</summary>
    private void ShadeByBodies(CommandList list)
    {
        _bodies.Use(list);
        BindView(list);
        BindLighting(list);
        list.SetTexture(0, _graph.TextureOf(_gDepth), _point);
        list.SetTexture(1, _graph.TextureOf(_gPrepass), _point);
        list.SetStorageTexture(0, _graph.TextureOf(_gTiles));
        list.Dispatch(ThreadGroups.For(_width, BodyShade3D.PixelsPerGroup), ThreadGroups.For(_height, BodyShade3D.PixelsPerGroup));
    }

    /// <summary>Temporal antialiasing at the drawn size, or upscaling to the picture's where the world was drawn smaller.</summary>
    private void Temporal(CommandList list)
    {
        list.SetPipeline(_upscaled ? _temporalUpscale : _temporal);
        BindView(list);
        BindLighting(list);
        _post.Bind(list);
        list.SetTexture(0, _graph.TextureOf(_gLight), _point);
        list.SetTexture(1, _graph.TextureOf(_gDepth), _point);
        list.SetTexture(2, _graph.TextureOf(_gPrepass), _point);
        list.SetTexture(3, _history[_parity ^ 1], _linear);
        list.SetTexture(4, _historyDepth[_parity ^ 1], _point);
        list.SetTexture(5, _historyToon[_parity ^ 1], _linear);
        list.SetTexture(SlotExposure, _exposureState, _point);
        list.SetStorageTexture(0, _history[_parity]);
        list.SetStorageTexture(1, _historyDepth[_parity]);
        list.SetStorageTexture(2, _historyToon[_parity]);
        list.Dispatch(ThreadGroups.For(_outWidth, ImageGroup), ThreadGroups.For(_outHeight, ImageGroup));
    }

    /// <summary>The prepass's motion on its own, and the sky's where nothing was drawn, as FSR reads it.</summary>
    private void FsrMotion(CommandList list)
    {
        list.SetPipeline(_fsrMotion);
        BindView(list);
        BindLighting(list);
        list.SetTexture(0, _graph.TextureOf(_gDepth), _point);
        list.SetTexture(1, _graph.TextureOf(_gPrepass), _point);
        list.SetStorageTexture(0, _graph.TextureOf(_gFsrMotion));
        list.Dispatch(ThreadGroups.For(_width, ImageGroup), ThreadGroups.For(_height, ImageGroup));
    }

    /// <summary>The light gathered and upscaled by AMD's FSR 3.1: its motion is from where a pixel was to where it is
    /// in parts of the picture, which FSR wants the other way in drawn pixels.</summary>
    private void Fsr(CommandList list)
    {
        list.Upscale(new UpscaleDesc
        {
            Color = _graph.TextureOf(_gLight), Depth = _graph.TextureOf(_gDepth), Motion = _graph.TextureOf(_gFsrMotion), Output = _graph.TextureOf(_gFsrLight),
            RenderWidth = _width, RenderHeight = _height, JitterX = _camera.Jitter.X, JitterY = _camera.Jitter.Y,
            MotionScaleX = -(float)_width, MotionScaleY = -(float)_height, Sharpness = FsrSharpness, FrameSeconds = _frameSeconds,
            NearPlane = _fsrNear, FarPlane = _fsrFar, VerticalFov = _fsrFov,
            Flags = UpscaleFlags.Hdr | UpscaleFlags.DepthReversed | (_fsrBefore && _temporalFrames > 0 ? UpscaleFlags.None : UpscaleFlags.Reset),
        });
    }

    /// <summary>How much of each pixel the world covers, from temporal antialiasing, into FSR's light.</summary>
    private void FsrCoverage(CommandList list)
    {
        list.SetPipeline(_fsrCoverage);
        list.SetTexture(0, _history[_parity], _point);
        list.SetStorageTexture(0, _graph.TextureOf(_gFsrLight));
        list.Dispatch(ThreadGroups.For(_outWidth, ImageGroup), ThreadGroups.For(_outHeight, ImageGroup));
    }

    /// <summary>The materials' subsurface profiles written again where they changed, into a texture grown to hold them.</summary>
    private void WriteProfiles()
    {
        var profiles = Materials.Profiles;
        if (_profilesRevision == Materials.ProfilesRevision) return;
        _profilesRevision = Materials.ProfilesRevision;
        var width = (uint)BitOperations.RoundUpToPowerOf2((uint)profiles.Count);
        if (_profiles.IsNone || _device.InfoOf(_profiles).Width < width)
        {
            if (!_profiles.IsNone) _device.Destroy(_profiles);
            _profiles = _device.CreateTexture(new TextureDesc { Width = width, Height = 1, Format = Format.Rgba32Float, Usage = Usage.Sampled },
                label: "3D subsurface profiles");
            _profileFloats = new float[width * 4];
        }
        for (var slot = 0; slot < profiles.Count; slot++) profiles[slot].CopyTo(_profileFloats, slot * 4);
        _device.WriteTexture(_profiles, MemoryMarshal.AsBytes(_profileFloats.AsSpan(0, profiles.Count * 4)),
            new TextureRegion(0, 0, 0, 0, (uint)profiles.Count, 1, 1));
    }

    /// <summary>The light under the surfaces gathered as each one's profile spreads it, from the checkerboard the
    /// shading left, and the tiles it is in counted from none.</summary>
    private void Subsurface(CommandList list)
    {
        list.SetPipeline(_subsurfaceReset);
        list.SetStorageBuffer(0, _subsurfaceDraws);
        list.Dispatch(1);
        list.Barrier(_subsurfaceDraws, Access.Storage);
        list.SetPipeline(_subsurface);
        BindView(list);
        BindLighting(list);
        list.SetTexture(0, _graph.TextureOf(_gLight), _point);
        list.SetTexture(1, _graph.TextureOf(_gDepth), _point);
        list.SetTexture(2, _profiles, _point);
        list.SetStorageTexture(0, _graph.TextureOf(_gScattered));
        list.SetStorageBuffer(0, _subsurfaceDraws);
        list.SetStorageBuffer(1, _subsurfaceTiles);
        list.Dispatch(ThreadGroups.For(_width, ImageGroup), ThreadGroups.For(_height, ImageGroup));
    }

    /// <summary>The gathered light drawn back into the frame's over the tiles the subsurface pass listed, where it wrote
    /// a pixel's.</summary>
    private void SubsurfaceBack(CommandList list)
    {
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment { Texture = _graph.TextureOf(_gLight), Load = LoadOp.Keep };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, _width, _height));
        list.SetPipeline(_subsurfaceBack);
        BindView(list);
        list.SetTexture(0, _graph.TextureOf(_gScattered), _point);
        list.SetVertexBuffer(0, _subsurfaceTiles);
        list.DrawIndirect(_subsurfaceDraws);
        list.EndPass();
    }

    /// <summary>The colour pyramid's first level from the frame's light and depth by <paramref name="first"/>: the opaque
    /// frame's for the surfaces drawn after, or the whole frame's for the next frame's screen GI. The GPU makes the others.</summary>
    private void ColourPyramid(CommandList list, Pipeline first)
    {
        list.SetPipeline(first);
        BindView(list);
        BindLighting(list);
        list.SetTexture(0, _graph.TextureOf(_gLight), _point);
        list.SetTexture(1, _graph.TextureOf(_gDepth), _point);
        if (first == _giColourFirst) list.SetTexture(2, _surfaces, _point);
        list.SetTexture(SlotExposure, _exposureState, _point);
        list.SetStorageTexture(0, _colourPyramid, 0);
        var (width, height) = ((_width + 1) / 2, (_height + 1) / 2);
        list.Dispatch(ThreadGroups.For(width, ImageGroup), ThreadGroups.For(height, ImageGroup));
    }

    /// <summary>The colour pyramid's levels past the first, where the picture is large enough to have any.</summary>
    private void ColourLevels(CommandList list)
    {
        if (_device.InfoOf(_colourPyramid).MipLevels > 1) list.GenerateMips(_colourPyramid);
    }

    /// <summary>The surfaces drawn after the opaque ones, as <paramref name="mode"/> says: sorted over the frame's light,
    /// or weighted into the sums of their light or of what they hide, each started empty.</summary>
    private void DrawAfter(CommandList list, TransparentDraws3D.Mode mode)
    {
        var (target, pipeline) = mode switch
        {
            TransparentDraws3D.Mode.Sorted => (_gLight, _lit.Transparent),
            TransparentDraws3D.Mode.Accumulate => (_gAccumulated, _lit.Accumulate),
            _ => (_gRevealed, _lit.Reveal),
        };
        var pass = new PassDesc { ColorCount = 1 };
        pass.Colors[0] = new ColorAttachment
        {
            Texture = _graph.TextureOf(target), Load = mode == TransparentDraws3D.Mode.Sorted ? LoadOp.Keep : LoadOp.Clear,
            ClearColor = mode == TransparentDraws3D.Mode.Reveal ? new Color4(1, 1, 1, 1) : new Color4(0, 0, 0, 0),
        };
        pass.Depth = new DepthAttachment { Texture = _graph.TextureOf(_gDepth), Load = LoadOp.Keep };
        list.BeginPass(pass);
        list.SetViewport(new Viewport(0, 0, _width, _height));
        BindTransparent(list, pipeline);
        if (mode != TransparentDraws3D.Mode.Sorted)
        {
            if (mode == TransparentDraws3D.Mode.Accumulate) _after.Record(list, mode, null, _drawAfterWith);
            else _after.Record(list, mode);
            list.EndPass();
            return;
        }
        // The sprites cut by their alpha first, as the solid surfaces; then the flat things among the sorted surfaces,
        // the farthest first.
        if (_billboards.DrawSolid(list, _characterDecals.Untouched1x1, _linear)) BindTransparent(list, pipeline);
        if (!pipeline.IsNone) _after.Record(list, mode, _drawFlatFartherThan, _drawAfterWith);
        DrawFlatFartherThan(list, float.NegativeInfinity);
        list.EndPass();
    }

    /// <summary>What the surfaces drawn after the opaque ones read, bound with <paramref name="pipeline"/>: again after
    /// a flat thing drawn among them. A frame with no such surfaces may have no pipeline made for them yet.</summary>
    private void BindTransparent(CommandList list, Pipeline pipeline)
    {
        if (!pipeline.IsNone) list.SetPipeline(pipeline);
        BindView(list);
        BindPictures(list);
        BindLights(list, opaque: false);
        list.SetVertexBuffer(0, Pool.Vertices.Buffer);
        list.SetIndexBuffer(Pool.AfterIndices.Buffer, IndexFormat.U32);
        list.SetTexture(SlotColourPyramid, _colourPyramid.IsNone ? _nothing : _colourPyramid, _trilinear);
    }

    /// <summary>The sprites, labels and emitters farther along the view than <paramref name="along"/> not drawn yet, the
    /// farthest first; whether any was drawn.</summary>
    private bool DrawFlatFartherThan(CommandList list, float along)
    {
        var drew = false;
        while (true)
        {
            var (sprite, emitter) = (_billboards.NextAlong, _particles.NextAlong);
            var farthest = MathF.Max(sprite, emitter);
            if (!(farthest > along)) return drew;
            if (sprite >= emitter) _billboards.DrawNext(list, _characterDecals.Untouched1x1, _linear);
            else _particles.DrawNext(list, _characterDecals.Untouched1x1, _linear);
            drew = true;
        }
    }

    /// <summary>The frame's sprites, labels and emitters, gathered where the frame is lit and not a probe's: their
    /// pictures put in the table, and the emitters' blocks written.</summary>
    private void GatherFlat(GameWorld world, Scene3D scene, in Camera3D lens, bool drawn)
    {
        var layers = drawn ? _viewLayers : 0;
        var row = LightList.ViewDepthRow(_camera.View);
        var far = float.IsFinite(lens.Far) ? MathF.Min(lens.Far, FarthestSort) : FarthestSort;
        _particles.Gather(world, scene.Transforms, _camera, world.Time.Alpha, layers, far, Materials, row);
        _billboards.Gather(world, scene.Transforms, _camera, world.Time.Alpha, layers, Materials, row, _viewPictures!);
        _shadows.FrameDepthWanted = _particles.Drawing;
    }

    /// <summary>The "particles" pass: the emitters moved on, lit and sorted.</summary>
    private void RecordParticles(CommandList list) => _particles.Record(list, BindParticleFrame, BindParticleLights);

    private void BindParticleFrame(CommandList list)
    {
        BindView(list);
        BindLighting(list);
    }

    private void BindParticleLights(CommandList list)
    {
        BindFogLights(list);
        _fog.Bind(list);
    }

    /// <summary>The pipeline sprites, labels and particles are drawn with, an instance a quad, blended as
    /// <paramref name="blend"/> says.</summary>
    private Pipeline MakeBillboardDraw(SpriteBlend blend, BillboardRenderer3D.DepthWay depth) =>
        Raster(Materials.Bindless ? "billboards" : "billboards-array", LightFormat,
            depth switch { BillboardRenderer3D.DepthWay.Written => CutInFront, BillboardRenderer3D.DepthWay.None => Everything, _ => InFront }, FlatBlend(blend),
            BillboardRenderer3D.Attributes, stride: BillboardRenderer3D.QuadBytes, step: VertexStep.PerInstance, topology: Topology.TriangleStrip);

    /// <summary>How a flat thing's light meets the frame's: over it, added, taken away, or multiplying it. Alpha adds up as
    /// the sorted surfaces' does, for how reactive a pixel is.</summary>
    private static BlendState FlatBlend(SpriteBlend blend) => blend switch
    {
        SpriteBlend.Additive => new(true, BlendFactor.One, BlendFactor.One, BlendOp.Add, BlendFactor.One, BlendFactor.One, BlendOp.Add),
        SpriteBlend.Subtractive => new(true, BlendFactor.One, BlendFactor.One, BlendOp.ReverseSubtract, BlendFactor.Zero, BlendFactor.One, BlendOp.Add),
        SpriteBlend.Multiply => new(true, BlendFactor.DstColor, BlendFactor.Zero, BlendOp.Add, BlendFactor.Zero, BlendFactor.One, BlendOp.Add),
        _ => Over,
    };
}
