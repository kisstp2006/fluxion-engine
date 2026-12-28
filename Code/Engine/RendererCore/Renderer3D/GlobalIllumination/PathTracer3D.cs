// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>Follows the paths a camera's <see cref="PathTracing3D"/> asks for (path-trace.fxs) and shows what they have
/// gathered in place of the frame's light (path-trace-show.fxs). The world's triangles are kept where they are in the
/// world, in one <see cref="TriangleTree3D"/> made on the CPU again when an instance moves or bends; the gathering begins
/// again with it, and when the camera, the lights or the materials change. A graphics card that follows rays itself is given
/// the world as its own structures instead (<see cref="RayScene3D"/>).</summary>
internal sealed class PathTracer3D : IDisposable
{
    /// <summary>A triangle as rays meet it: a corner and the ways to the two others.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Triangle
    {
        public Vector3 Corner;
        public uint Material;
        public Vector3 ToSecond;
        public uint Flags;
        public Vector3 ToThird;
        public uint Unused;
    }

    /// <summary>What a triangle is shaded with: its corners' normals, folded, and their places on its pictures.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Look
    {
        public uint FirstNormal, SecondNormal, ThirdNormal;
        public Vector2 First, Second, Third;
    }

    /// <summary>A dispatch's rows and which of each pixel's paths it follows, and the picture (path-trace.fxs, PathTracing).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Block
    {
        public uint FirstRow, Rows, Path, Bounces;
        public uint Width, Height, Lights, Paths;
    }

    /// <summary>The shader that follows rays by the card, which only a card with ray queries runs.</summary>
    public const string ByCardShader = "path-trace-hardware";
    private const int Corners = 3;
    private const uint ImageGroup = 8, BlockStride = 256, ShownBytes = 16;
    /// <summary>The rows a dispatch works on: a card that takes too long over one is taken for dead.</summary>
    private const uint RowsAtOnce = 64;
    /// <summary>The most dispatches a frame has.</summary>
    private const int MostPieces = 64;
    /// <summary>Where the show pass's numbers are, after the dispatches': path-trace-show.fxs's ShownPaths.</summary>
    private const uint ShownAt = MostPieces * BlockStride;
    /// <summary>A triangle seen from both sides, whatever its material says (path-trace.fxs's traced_both_sides).</summary>
    private const uint BackSeen = 1, FrontHidden = 2;
    private const uint NodesSlot = 0, TrianglesSlot = 1, LooksSlot = 2, SumsSlot = 4;

    private readonly Device _device;
    private readonly ShaderLibrary3D _shaders;
    private readonly bool _bindless;
    private readonly GpuBuffer _blocks;
    private readonly byte[] _blockBytes = new byte[MostPieces * BlockStride];
    private readonly bool _hasRays;
    /// <summary>The world as the card's own ray tracing meets it, while paths are followed by it.</summary>
    private RayScene3D? _rays;
    private Pipeline _trace, _traceByCard, _show;
    private GpuBuffer _nodes, _triangles, _looks, _sums;
    private GraphResource _gNodes, _gTriangles, _gLooks, _gSums;
    private int _tracePass, _showPass, _pieces;
    private uint _width, _height, _row;
    private bool _shows, _gathered, _byCard;
    /// <summary>The materials' <see cref="MaterialTable.MeetingRevision"/> the world was gathered with.</summary>
    private int _meeting;
    /// <summary>What the light gathered so far was gathered of, and what this frame's would be.</summary>
    private byte[] _seen = [];
    private readonly List<byte> _now = [];

    public PathTracer3D(Device device, ShaderLibrary3D shaders, bool bindless)
    {
        (_device, _shaders, _bindless) = (device, shaders, bindless);
        _hasRays = bindless && (device.Caps.Features & Features.RayQueries) != 0;
        _blocks = device.CreateBuffer(BufferKind.Uniform, ShownAt + BlockStride, true, "3D path tracing");
        // Until there is a world to trace: a box of nothing.
        _nodes = Kept<TriangleTree3D.Node>([], "nodes");
        _triangles = Kept<Triangle>([], "triangles");
        _looks = Kept<Look>([], "looks");
        _sums = Sums(1);
    }

    /// <summary>Binds what the paths' surfaces are lit with: the view and lighting blocks, the materials, the lights, their
    /// tables, the exposure and the sky. Set by the renderer that owns it.</summary>
    public Action<CommandList>? BindShading;
    public Func<Texture>? LightOf;

    /// <summary>Whether the graphics card itself followed the last frame's rays.</summary>
    public bool ByCard => _byCard && _shows;

    /// <summary>The paths each pixel's light is gathered from so far.</summary>
    public int Gathered { get; private set; }

    private GpuBuffer Sums(uint pixels) =>
        _device.CreateBuffer(BufferKind.Storage, (nuint)(pixels * Marshal.SizeOf<Vector4>()), false, "3D path tracing sums");

    /// <summary>Its passes, after all else that writes <paramref name="light"/>.</summary>
    public void Build(RenderGraph graph, GraphResource light, GraphResource exposure, GraphResource sky)
    {
        (_gNodes, _gTriangles) = (graph.Import(_nodes, "path tracing nodes"), graph.Import(_triangles, "path tracing triangles"));
        (_gLooks, _gSums) = (graph.Import(_looks, "path tracing looks"), graph.Import(_sums, "path tracing sums"));
        _tracePass = graph.AddPass("trace paths", Trace).Reads(exposure).Reads(sky).Binds(_gNodes).Binds(_gTriangles).Binds(_gLooks).Writes(_gSums).Index;
        _showPass = graph.AddPass("show traced paths", Show).Reads(exposure).Binds(_gSums).Writes(light).Index;
    }

    /// <summary>Readies the frame's part of the paths <paramref name="asked"/> for; null where the camera asks for none.
    /// <paramref name="frame"/> is all else the picture hangs on: the gathering begins again when it changes.</summary>
    public void Update(in PathTracing3D? asked, GameWorld world, GpuScene scene, MaterialTable materials, LightList lights,
                       uint width, uint height, ReadOnlySpan<byte> frame, RenderGraph graph)
    {
        _shows = asked is not null;
        _pieces = 0;
        if (asked is not { } settings)
        {
            // What moves meanwhile is not followed: the world is gathered afresh when paths are asked for again.
            (Gathered, _row, _seen, _gathered) = (0, 0, [], false);
            LetRaysGo();
            return;
        }
        var byCard = _hasRays && settings.HardwareRays;
        if (byCard) _rays ??= new RayScene3D(_device);
        else LetRaysGo();
        if (byCard != _byCard) (_byCard, _gathered) = (byCard, false);
        if (byCard && _traceByCard.IsNone) _traceByCard = _shaders.CreateCompute(ByCardShader);
        else if (!byCard && _trace.IsNone) _trace = _shaders.CreateCompute(_bindless ? "path-trace" : "path-trace-array");
        if (_show.IsNone) _show = _shaders.CreateCompute("path-trace-show");
        if (!_gathered || materials.MeetingRevision != _meeting || scene.MovedThisFrame.Count > 0 || scene.RestyledThisFrame.Count > 0 || scene.BendsThisFrame)
        {
            if (byCard) _rays!.Gather(world, scene, materials);
            else Gather(world, scene, materials, graph);
            (_gathered, _meeting) = (true, materials.MeetingRevision);
            _seen = [];
        }
        if (width != _width || height != _height)
        {
            (_width, _height) = (width, height);
            _device.Destroy(_sums);
            _sums = Sums(width * height);
            graph.Replace(_gSums, _sums);
            _seen = [];
        }
        _now.Clear();
        _now.AddRange(frame);
        for (var light = 0; light < lights.DirectionalCount + lights.BinnedCount; light++) _now.AddRange(MemoryMarshal.AsBytes(lights.Uploaded(light)));
        _now.AddRange(MemoryMarshal.AsBytes<int>([materials.WrittenRevision, (int)BouncesOf(settings)]));
        if (!CollectionsMarshal.AsSpan(_now).SequenceEqual(_seen)) (Gathered, _row, _seen) = (0, 0, [.. _now]);
        Plan(settings, (uint)(lights.DirectionalCount + lights.BinnedCount));
        if (byCard && _pieces > 0) _rays!.Ready();
    }

    /// <summary>The card's structures take much of its memory: none is kept that no path is followed through.</summary>
    private void LetRaysGo()
    {
        _rays?.Dispose();
        _rays = null;
    }

    /// <summary>How many surfaces a path goes by: as asked, no fewer than none and no more than there can be.</summary>
    internal static uint BouncesOf(in PathTracing3D settings) => (uint)Math.Clamp(settings.Bounces, 0, PathTracing3D.MostBounces);

    /// <summary>The frame's dispatches: bands of rows from where the last frame's ended, one path a pixel each.</summary>
    private void Plan(in PathTracing3D settings, uint lights)
    {
        var left = Math.Max(settings.PathsAFrame, 1);
        while (Gathered < settings.Samples && left > 0 && _pieces < MostPieces)
        {
            var rows = Math.Min(RowsAtOnce, _height - _row);
            var block = new Block
            {
                FirstRow = _row, Rows = rows, Path = (uint)Gathered, Bounces = BouncesOf(settings),
                Width = _width, Height = _height, Lights = lights,
            };
            MemoryMarshal.Write(_blockBytes.AsSpan((int)(_pieces++ * BlockStride)), in block);
            left -= (int)(rows * _width);
            _row += rows;
            if (_row < _height) continue;
            _row = 0;
            Gathered++;
        }
        if (_pieces > 0) _device.UpdateBuffer<byte>(_blocks, 0, _blockBytes.AsSpan(0, (int)(_pieces * BlockStride)));
        _device.UpdateBuffer<uint>(_blocks, ShownAt, [_row, (uint)Gathered, 0, 0]);
    }

    public void Enable(RenderGraph graph)
    {
        graph.SetEnabled(_tracePass, _pieces > 0);
        graph.SetEnabled(_showPass, _shows);
    }

    /// <summary>The triangles of every instance that is drawn, where they are in the world, and their tree.</summary>
    private void Gather(GameWorld world, GpuScene scene, MaterialTable materials, RenderGraph graph)
    {
        world.TryGetModule<Deformations3D>(out var deformations);
        var corners = new List<Vector3>();
        var triangles = new List<Triangle>();
        var looks = new List<Look>();
        for (var slot = 0; slot < scene.Count; slot++)
        {
            if (scene.MeshOf(slot) is not { } mesh || scene.Instances[slot].Layers == 0) continue;
            ref readonly var instance = ref scene.Instances[slot];
            var bent = deformations?.Find(scene.EntityAt(slot));
            var (positions, normals) = InWorld(mesh, scene.WorldAt(slot), bent);
            // A mirrored instance's triangles wind the other way: turned back, so that their fronts are fronts.
            var (second, third) = (instance.Flags & (uint)InstanceFlags.Mirrored) != 0 ? (2, 1) : (1, 2);
            for (var surfaceAt = 0; surfaceAt < mesh.Surfaces.Length; surfaceAt++)
            {
                var surface = mesh.Surfaces[surfaceAt];
                var number = scene.MaterialAt(slot, surfaceAt);
                var material = materials.At((int)number);
                var flags = (material.ShowsBack ? BackSeen : 0) | (material.ShowsFront ? 0 : FrontHidden);
                for (var at = surface.FirstIndex; at < surface.FirstIndex + surface.IndexCount; at += Corners)
                {
                    var (a, b, c) = ((int)mesh.Indices[at], (int)mesh.Indices[at + second], (int)mesh.Indices[at + third]);
                    corners.AddRange([positions[a], positions[b], positions[c]]);
                    triangles.Add(new Triangle { Corner = positions[a], Material = number, ToSecond = positions[b] - positions[a], Flags = flags, ToThird = positions[c] - positions[a] });
                    looks.Add(new Look
                    {
                        FirstNormal = GeometryPool.PackedNormal(normals[a]), SecondNormal = GeometryPool.PackedNormal(normals[b]), ThirdNormal = GeometryPool.PackedNormal(normals[c]),
                        First = mesh.Uvs[a], Second = mesh.Uvs[b], Third = mesh.Uvs[c],
                    });
                }
            }
        }
        var tree = new TriangleTree3D([.. corners]);
        foreach (var buffer in (ReadOnlySpan<GpuBuffer>)[_nodes, _triangles, _looks]) _device.Destroy(buffer);
        _nodes = Kept(tree.Nodes, "nodes");
        _triangles = Kept<Triangle>([.. tree.Order.Select(triangle => triangles[triangle])], "triangles");
        _looks = Kept<Look>([.. tree.Order.Select(triangle => looks[triangle])], "looks");
        graph.Replace(_gNodes, _nodes);
        graph.Replace(_gTriangles, _triangles);
        graph.Replace(_gLooks, _looks);
    }

    /// <summary>A buffer of <paramref name="items"/>; of one that is nought where there are none, for there to be one to bind.</summary>
    private GpuBuffer Kept<T>(ReadOnlySpan<T> items, string what) where T : unmanaged =>
        _device.CreateBuffer(BufferKind.Storage, items.IsEmpty ? new T[1] : items, label: $"3D path tracing {what}");

    /// <summary>A mesh's vertices and normals in the world, moved by its morphs and then its bones as skin.fxs moves
    /// them.</summary>
    internal static (Vector3[] Positions, Vector3[] Normals) InWorld(Mesh3D mesh, Matrix4x4 toWorld, Deformations3D.Entry? bent)
    {
        var positions = (Vector3[])mesh.Positions.Clone();
        var normals = (Vector3[])mesh.Normals.Clone();
        for (var morph = 0; morph < Math.Min(bent?.WeightCount ?? 0, mesh.MorphCount); morph++)
        {
            var weight = bent!.Weights[morph];
            if (weight == 0) continue;
            foreach (var delta in mesh.Morphs![morph])
            {
                positions[delta.Vertex] += delta.Position * weight;
                normals[delta.Vertex] += delta.Normal * weight;
            }
        }
        var skinned = mesh.Skinned && bent is { BoneCount: > 0 };
        Parallel.For(0, positions.Length, vertex =>
        {
            var matrix = skinned ? Bones(mesh, vertex, bent!) * toWorld : toWorld;
            positions[vertex] = Vector3.Transform(positions[vertex], matrix);
            // Normals turn by the inverse's transpose, so that they stand upright on a surface stretched one way.
            normals[vertex] = Matrix4x4.Invert(matrix, out var inverse)
                ? Vector3.Normalize(Vector3.TransformNormal(normals[vertex], Matrix4x4.Transpose(inverse)))
                : normals[vertex];
        });
        return (positions, normals);
    }

    private static Matrix4x4 Bones(Mesh3D mesh, int vertex, Deformations3D.Entry bent)
    {
        const int JointsPerVertex = 4;
        var weights = mesh.Weights![vertex];
        var sum = default(Matrix4x4);
        var total = 0f;
        for (var joint = 0; joint < JointsPerVertex; joint++)
        {
            var bone = mesh.Joints![vertex * JointsPerVertex + joint];
            if (weights[joint] <= 0 || bone >= bent.BoneCount) continue;
            sum += bent.Bones[bone] * weights[joint];
            total += weights[joint];
        }
        return total > 0 ? sum * (1 / total) : Matrix4x4.Identity;
    }

    private void Trace(CommandList list)
    {
        if (_byCard) _rays!.Build(list);
        for (var piece = 0; piece < _pieces; piece++)
        {
            // A pixel's next path adds to what the one before has left there.
            if (piece > 0 && MemoryMarshal.Read<Block>(_blockBytes.AsSpan((int)(piece * BlockStride))).FirstRow == 0) list.Barrier(_sums, Access.Storage);
            list.SetPipeline(_byCard ? _traceByCard : _trace);
            BindShading?.Invoke(list);
            list.SetUniformBuffer(1, _blocks, (uint)piece * BlockStride, (uint)Marshal.SizeOf<Block>());
            if (_byCard) _rays!.Bind(list);
            else
            {
                list.SetStorageBuffer(NodesSlot, _nodes);
                list.SetStorageBuffer(TrianglesSlot, _triangles);
                list.SetStorageBuffer(LooksSlot, _looks);
            }
            list.SetStorageBuffer(SumsSlot, _sums);
            list.Dispatch(ThreadGroups.For(_width, ImageGroup), ThreadGroups.For(RowsAtOnce, ImageGroup));
        }
        if (_byCard) _rays!.Shrink(list);
    }

    private void Show(CommandList list)
    {
        list.SetPipeline(_show);
        BindShading?.Invoke(list);
        list.SetUniformBuffer(1, _blocks, ShownAt, ShownBytes);
        list.SetStorageBuffer(SumsSlot, _sums);
        list.SetStorageTexture(0, LightOf!());
        list.Dispatch(ThreadGroups.For(_width, ImageGroup), ThreadGroups.For(_height, ImageGroup));
    }

    public void Dispose()
    {
        _rays?.Dispose();
        foreach (var buffer in (ReadOnlySpan<GpuBuffer>)[_blocks, _nodes, _triangles, _looks, _sums]) _device.Destroy(buffer);
        foreach (var pipeline in (ReadOnlySpan<Pipeline>)[_trace, _traceByCard, _show])
            if (!pipeline.IsNone) _device.Destroy(pipeline);
    }
}
