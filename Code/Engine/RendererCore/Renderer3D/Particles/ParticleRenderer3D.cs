// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The <see cref="Particles3D"/> emitters' particles on the GPU. Each emitter has a buffer of them, its places
/// then the ring its bursts go into, grown by copying where a burst needs more room. Each frame of the world the
/// "particles" pass moves them on as <see cref="Particles3DWorld"/> worked out (particles-move.fxs); and every frame
/// drawn it lights those mixed by alpha as the air is lit (particles-light.fxs) and sorts them from the farthest
/// (particles-keys.fxs, particles-sort-local.fxs, particles-sort-step.fxs), then makes them into the quads they are drawn
/// as (particles-expand.fxs). The transparent pass draws each emitter among the see-through surfaces by how far away it
/// is, as the sprites are drawn (billboards.fxs).</summary>
internal sealed class ParticleRenderer3D : IDisposable
{
    /// <summary>The uniform slots the particle shaders read: the emitter's block, and the view's or a sort step's.</summary>
    public const uint EmitterSlot = 4, SecondSlot = 6;
    /// <summary>A uniform slot's bytes in the buffer: an emitter's block fits.</summary>
    private const int SlotBytes = 512;
    private const uint Group = 64, SortGroupPairs = 1024;
    private const uint ParticleBytes = 80, LightBytes = 16, PairBytes = 8;
    private const int FirstSlots = 16;
    /// <summary>What the window's first edge is for a frame that starts every place's latest start, however long ago:
    /// before every share of the first cycle.</summary>
    private const float LongAgo = -1;
    private const uint ShapeMask = 7, LocalFlag = 8, OneShotFlag = 16, ClearFlag = 32, AlongVelocityFlag = 64, UnshadedFlag = 128;
    private const uint SortedFlag = 65536, NoDepthTestFlag = 262144;
    private const int ScaleCurveShift = 8, ColourCurveShift = 10, BillboardShift = 12, BlendShift = 14;

    /// <summary>A particle as particles.fxs's Particle lays it out.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Particle
    {
        public Vector4 Place, Velocity, Turning, Tint, Pushes;

        public readonly bool Alive => Place.W < Velocity.W;
    }

    /// <summary>particles.fxs's ParticleEmitter block.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct EmitterBlock
    {
        public Vector4 X, Y, Z, Turn, Window, Cycle, Shape, Direction, Gravity, LinearRadial, TangentialDamping, Turning, Scales;
        public Vector4 Colour, ColourRandom, ColourEnd, Frames, Stretch;
        public uint Places, Seed, CycleBase, Flags, Capacity, BurstFirst, BurstCount, BurstSerial, ToCycle;
    }

    /// <summary>particles-draw-body.fxs's ParticleView block.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ViewBlock
    {
        public Vector4 Right, Up;
    }

    /// <summary>particles-sort.fxs's ParticleSort block.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct SortBlock
    {
        public uint Count, Run, Apart;
        public float Far;
    }

    /// <summary>An emitter's buffers, and what this renderer did with them last.</summary>
    private sealed class Held
    {
        public GpuBuffer Particles, Light, Order, Quads;
        public uint Capacity, Places, Pairs, Generation, BurstSerial;
        public ulong Frame = ulong.MaxValue;
        public ParticleBounds3D Bounds;
        /// <summary>The seconds its particles were moved by here since they were last cleared.</summary>
        public double Aged;
        public bool Seen, Drawn;
    }

    /// <summary>An emitter this frame: its buffers, its block's slot, how it is drawn, and its sort's slots.</summary>
    private struct Frame
    {
        public Held Held;
        public GpuBuffer Grown;
        public int Slot, FirstSortSlot, SortSlots;
        public float Depth;
        public bool Moves, Lit, Sorted, Drawn, NoDepthTest;
        public SpriteBlend Blend;
    }

    private readonly Device _device;
    private readonly Pipeline _move, _light, _keys, _sortStep, _sortLocal, _copy, _expand;
    private readonly Pipeline[] _draws = new Pipeline[8];
    private readonly Func<SpriteBlend, BillboardRenderer3D.DepthWay, Pipeline> _makeDraw;
    private readonly Dictionary<EntityId, Held> _held = [];
    private readonly List<EntityId> _gone = [];
    private readonly List<GpuBuffer> _retired = [], _retiring = [];
    private Frame[] _frames = new Frame[FirstSlots];
    private byte[] _bytes = new byte[FirstSlots * SlotBytes];
    private GpuBuffer _uniforms, _noOrder, _noLight;
    private int _slotCapacity, _slots, _next;
    private float _far;

    public ParticleRenderer3D(Device device, ShaderLibrary3D shaders, Func<SpriteBlend, BillboardRenderer3D.DepthWay, Pipeline> makeDraw)
    {
        _device = device;
        _makeDraw = makeDraw;
        using var halfMade = new HalfMade(this);
        _move = shaders.CreateCompute("particles-move");
        _light = shaders.CreateCompute("particles-light");
        _keys = shaders.CreateCompute("particles-keys");
        _sortStep = shaders.CreateCompute("particles-sort-step");
        _sortLocal = shaders.CreateCompute("particles-sort-local");
        _copy = shaders.CreateCompute("particles-copy");
        _expand = shaders.CreateCompute("particles-expand");
        _noOrder = device.CreateBuffer<uint>(BufferKind.Storage, [uint.MaxValue, uint.MaxValue], false, label: "3D particles, no order");
        _noLight = device.CreateBuffer<Vector4>(BufferKind.Storage, [Vector4.One], false, label: "3D particles, no light");
        halfMade.IsWhole();
    }

    /// <summary>The emitters this frame.</summary>
    public int Count { get; private set; }

    /// <summary>Whether some emitter is drawn this frame.</summary>
    public bool Drawing { get; private set; }

    /// <summary>Whether some emitter drawn this frame is lit, through the lights' moment shadows.</summary>
    public bool Lighting { get; private set; }

    /// <summary>The emitters of <paramref name="world"/> worked out for a frame seen through <paramref name="camera"/>,
    /// drawing <paramref name="layers"/>, its farthest depth <paramref name="far"/>: each one's block written, its
    /// buffers made or grown, and its sort's steps laid out. Their pictures are put in <paramref name="materials"/>'
    /// table.</summary>
    public void Gather(GameWorld world, Transforms3D transforms, in CameraView3D camera, float alpha, uint layers, float far, MaterialTable materials,
                       Vector4 depthRow)
    {
        foreach (var buffer in _retired) _device.Destroy(buffer);
        _retired.Clear();
        _retired.AddRange(_retiring);
        _retiring.Clear();
        (Count, Drawing, Lighting, _slots, _next, _far) = (0, false, false, 1, 0, Math.Max(far, 1));
        foreach (var held in _held.Values) held.Seen = false;
        var simulation = world.ModuleOrAdd<Particles3DWorld>();
        simulation.Advance();
        var emitters = simulation.Emitters;
        Span<Vector4> planes = stackalloc Vector4[CameraView3D.FrustumPlanes];
        CameraView3D.Planes(camera.PlainViewProjection, planes);
        Write(0, new ViewBlock
        {
            Right = new Vector4(camera.View.M11, camera.View.M21, camera.View.M31, 0),
            Up = new Vector4(camera.View.M12, camera.View.M22, camera.View.M32, 0),
        });
        foreach (var chunk in world.Entities.Query<Transform3D, Particles3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var all = chunk.Column<Particles3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < all.Length; row++)
            {
                if (!emitters.TryGetValue(entities[row], out var emitter) || emitter.Places == 0) continue;
                if (!transforms.TryResolve(entities[row], places[row], alpha, out var placed)) placed = places[row];
                Add(emitter, all[row], placed, layers, materials, depthRow, planes);
            }
        }
        foreach (var (entity, held) in _held)
            if (!held.Seen) _gone.Add(entity);
        foreach (var entity in _gone)
        {
            var held = _held[entity];
            _retiring.Add(held.Particles);
            _retiring.Add(held.Light);
            _retiring.Add(held.Quads);
            if (!held.Order.IsNone) _retiring.Add(held.Order);
            _held.Remove(entity);
        }
        _gone.Clear();
        _frames.AsSpan(0, Count).Sort(static (first, second) => second.Depth.CompareTo(first.Depth));
        SkipUndrawn();
    }

    private void Add(Particles3DWorld.Emitter emitter, in Particles3D settings, in Transform3D placed, uint layers, MaterialTable materials, Vector4 depthRow,
                     ReadOnlySpan<Vector4> planes)
    {
        if (!_held.TryGetValue(emitter.Entity, out var held)) _held[emitter.Entity] = held = new Held();
        held.Seen = true;
        var capacity = emitter.Places + emitter.BurstRoom;
        var grown = default(GpuBuffer);
        var clear = held.Generation != emitter.Generation || held.Places != emitter.Places || held.Particles.IsNone;
        if (held.Capacity != capacity || held.Particles.IsNone)
        {
            var made = _device.CreateBuffer(BufferKind.Storage, capacity * ParticleBytes, false, "3D particles");
            if (!held.Particles.IsNone)
            {
                // Grown only: the particles there are copied over.
                if (!clear) grown = held.Particles;
                else _retiring.Add(held.Particles);
                _retiring.Add(held.Light);
                _retiring.Add(held.Quads);
            }
            (held.Particles, held.Light, held.Capacity) = (made, _device.CreateBuffer(BufferKind.Storage, capacity * LightBytes, false, "3D particles' light"), capacity);
            held.Quads = _device.CreateBuffer(BufferKind.Vertex, capacity * BillboardRenderer3D.QuadBytes, false, "3D particles' quads", BufferUsage.Storage);
            clear |= grown.IsNone;
        }
        var sorted = settings.Blend == SpriteBlend.Alpha;
        var pairs = sorted ? BitOperations.RoundUpToPowerOf2(capacity) : 0;
        if (pairs != held.Pairs)
        {
            if (!held.Order.IsNone) _retiring.Add(held.Order);
            held.Order = pairs > 0 ? _device.CreateBuffer(BufferKind.Storage, pairs * PairBytes, false, "3D particles' order") : default(GpuBuffer);
            held.Pairs = pairs;
        }
        var moves = held.Frame != emitter.Frame || clear;
        if (held.Generation != emitter.Generation) held.BurstSerial = 0;
        (held.Places, held.Generation, held.Frame) = (emitter.Places, emitter.Generation, emitter.Frame);
        var lifetime = Math.Max(settings.Lifetime, Particles3DMath.LeastLifetime);
        // Each edge of the window a whole cycle since the run began and seconds into it, so its seconds stay small, and
        // the edge two frames share is the same to both; the first edge counts from the cycle it falls in.
        var spawns = moves && emitter.SpawnTo > emitter.SpawnFrom;
        var (fromCycle, fromSeconds) = spawns && double.IsFinite(emitter.SpawnFrom) ? Split(emitter.SpawnFrom - emitter.CycleStart, lifetime) : (0, LongAgo);
        var (toCycle, toSeconds) = spawns ? Split(emitter.SpawnTo - emitter.CycleStart, lifetime) : (0, 0);
        var cycleBase = (uint)fromCycle;
        var window = new Vector4(fromSeconds, toSeconds, 0, moves ? emitter.Moved : 0);
        var bursts = moves ? emitter.Bursts : 0;
        var flags = (uint)settings.EmissionShape & ShapeMask;
        if (settings.LocalCoords) flags |= LocalFlag;
        if (settings.OneShot) flags |= OneShotFlag;
        if (clear) flags |= ClearFlag;
        if (settings.AlignToVelocity) flags |= AlongVelocityFlag;
        if (settings.Unshaded) flags |= UnshadedFlag;
        if (sorted) flags |= SortedFlag;
        if (settings.NoDepthTest) flags |= NoDepthTestFlag;
        flags |= (uint)settings.ScaleCurve << ScaleCurveShift | (uint)settings.ColorCurve << ColourCurveShift;
        flags |= (uint)settings.Billboard << BillboardShift | (uint)settings.Blend << BlendShift;
        var world = placed.Matrix;
        var picture = materials.CodeOf(settings.Picture);
        var slot = _slots++;
        Write(slot, new EmitterBlock
        {
            X = new Vector4(world.M11, world.M21, world.M31, world.M41),
            Y = new Vector4(world.M12, world.M22, world.M32, world.M42),
            Z = new Vector4(world.M13, world.M23, world.M33, world.M43),
            Turn = new Vector4(placed.Rotation.X, placed.Rotation.Y, placed.Rotation.Z, placed.Rotation.W),
            Window = window,
            Cycle = new Vector4(lifetime, lifetime * (1 - Math.Clamp(settings.Explosiveness, 0, 1)), settings.Randomness, settings.Spread),
            Shape = new Vector4(settings.EmissionRadius, settings.EmissionExtents.X, settings.EmissionExtents.Y, settings.EmissionExtents.Z),
            Direction = new Vector4(settings.Direction, settings.MinSpeed),
            Gravity = new Vector4(settings.Gravity, settings.MaxSpeed),
            LinearRadial = new Vector4(settings.MinLinearAccel, settings.MaxLinearAccel, settings.MinRadialAccel, settings.MaxRadialAccel),
            TangentialDamping = new Vector4(settings.MinTangentialAccel, settings.MaxTangentialAccel, settings.MinDamping, settings.MaxDamping),
            Turning = new Vector4(settings.MinAngle, settings.MaxAngle, settings.MinSpin, settings.MaxSpin),
            Scales = new Vector4(settings.MinScale, settings.MaxScale, settings.ScaleEnd, settings.Size),
            Colour = settings.Color.Linear, ColourRandom = settings.ColorRandom.Linear, ColourEnd = settings.ColorEnd.Linear,
            Frames = new Vector4(settings.FramesAcross, settings.FramesDown, settings.FrameSpeed, settings.SoftDistance),
            Stretch = new Vector4(settings.Stretch, picture, 0, 0),
            Places = emitter.Places, Seed = emitter.Seed, CycleBase = cycleBase, Flags = flags, Capacity = capacity,
            BurstFirst = emitter.BurstFirst, BurstCount = bursts, BurstSerial = held.BurstSerial, ToCycle = (uint)(toCycle - fromCycle),
        });
        held.BurstSerial += bursts;
        if (clear) held.Bounds.Clear(held.Aged = 0);
        if (moves) held.Aged += emitter.Moved;
        held.Bounds.Add(settings, placed, held.Aged);
        // One out of view is only moved on.
        var drawn = held.Drawn = (settings.RenderLayers & layers) != 0 && !held.Bounds.Outside(planes);
        var frame = new Frame
        {
            Held = held, Grown = grown, Slot = slot, Moves = moves, Drawn = drawn, Blend = settings.Blend, NoDepthTest = settings.NoDepthTest,
            Lit = drawn && settings.Blend == SpriteBlend.Alpha && !settings.Unshaded, Sorted = drawn && sorted,
            Depth = Vector3.Dot(new Vector3(depthRow.X, depthRow.Y, depthRow.Z), placed.Position) + depthRow.W,
        };
        if (frame.Sorted) (frame.FirstSortSlot, frame.SortSlots) = LaySort(pairs);
        Drawing |= drawn;
        Lighting |= frame.Lit;
        if (Count == _frames.Length) Array.Resize(ref _frames, _frames.Length * 2);
        _frames[Count++] = frame;
    }

    /// <summary>A time since the run began as a whole cycle and seconds into it, the same for the same time.</summary>
    private static (long Cycle, float Seconds) Split(double seconds, float lifetime)
    {
        if (seconds <= 0) return (0, (float)seconds);
        var cycle = Math.Floor(seconds / lifetime);
        var into = (float)(seconds - cycle * lifetime);
        return into >= lifetime ? ((long)cycle + 1, 0) : ((long)cycle, into);
    }

    /// <summary>The slots of a sort of <paramref name="pairs"/> pairs, in the order they run: the groups' own sort of
    /// their runs, then for each longer run the steps too far apart for a group, and a group's finishing of the
    /// rest.</summary>
    private (int First, int Count) LaySort(uint pairs)
    {
        var first = _slots;
        Write(_slots++, new SortBlock { Count = pairs, Far = _far });
        for (var run = SortGroupPairs * 2; run <= pairs; run <<= 1)
        {
            for (var apart = run >> 1; apart >= SortGroupPairs; apart >>= 1) Write(_slots++, new SortBlock { Count = pairs, Run = run, Apart = apart, Far = _far });
            Write(_slots++, new SortBlock { Count = pairs, Run = run, Far = _far });
        }
        return (first, _slots - first);
    }

    /// <summary>A colour in linear light, its alpha as it is.</summary>
    private void Write<T>(int slot, in T block) where T : unmanaged
    {
        if ((slot + 1) * SlotBytes > _bytes.Length) Array.Resize(ref _bytes, Math.Max(_bytes.Length * 2, (slot + 1) * SlotBytes));
        MemoryMarshal.Write(_bytes.AsSpan(slot * SlotBytes, Unsafe.SizeOf<T>()), in block);
    }

    /// <summary>The frame's blocks to the GPU, before its passes run.</summary>
    public void Upload()
    {
        if (Count == 0) return;
        if (_slots > _slotCapacity)
        {
            if (!_uniforms.IsNone) _device.Destroy(_uniforms);
            _slotCapacity = (int)BitOperations.RoundUpToPowerOf2((uint)_slots);
            _uniforms = _device.CreateBuffer(BufferKind.Uniform, (uint)(_slotCapacity * SlotBytes), true, "3D particles' blocks");
        }
        _device.UpdateBuffer<byte>(_uniforms, 0, _bytes.AsSpan(0, _slots * SlotBytes));
    }

    private uint Offset(int slot) => (uint)(slot * SlotBytes);

    /// <summary>The "particles" pass: every emitter grown, moved, lit, sorted and made into quads.
    /// <paramref name="bindFrame"/> binds the view and lighting blocks, <paramref name="bindLights"/> what the fog's cells
    /// are lit with. The buffers the shaders read and write stay open to them, a barrier between one dispatch and the next
    /// that reads what it wrote; the quads alone are read as vertices.</summary>
    public void Record(CommandList list, Action<CommandList> bindFrame, Action<CommandList> bindLights)
    {
        // A buffer begins read: those made since the last frame are opened to the shaders.
        list.Barrier(_noOrder, Access.Storage);
        list.Barrier(_noLight, Access.Storage);
        for (var at = 0; at < Count; at++)
        {
            ref var frame = ref _frames[at];
            var held = frame.Held;
            list.Barrier(held.Particles, Access.Storage);
            list.Barrier(held.Light, Access.Storage);
            if (!held.Order.IsNone) list.Barrier(held.Order, Access.Storage);
            if (!frame.Grown.IsNone)
            {
                list.SetPipeline(_copy);
                list.SetUniformBuffer(EmitterSlot, _uniforms, Offset(frame.Slot), SlotBytes);
                list.SetStorageBuffer(0, held.Particles);
                list.SetStorageBuffer(1, frame.Grown);
                list.Dispatch(Groups(held.Capacity));
                list.Barrier(held.Particles, Access.Storage);
                _retiring.Add(frame.Grown);
                frame.Grown = default(GpuBuffer);
            }
            if (frame.Moves)
            {
                list.SetPipeline(_move);
                list.SetUniformBuffer(EmitterSlot, _uniforms, Offset(frame.Slot), SlotBytes);
                list.SetStorageBuffer(0, held.Particles);
                list.Dispatch(Groups(held.Capacity));
                list.Barrier(held.Particles, Access.Storage);
            }
            if (frame.Lit)
            {
                list.SetPipeline(_light);
                bindFrame(list);
                bindLights(list);
                list.SetUniformBuffer(EmitterSlot, _uniforms, Offset(frame.Slot), SlotBytes);
                list.SetStorageBuffer(1, held.Particles);
                list.SetStorageBuffer(2, held.Light);
                list.Dispatch(Groups(held.Capacity));
                list.Barrier(held.Light, Access.Storage);
            }
            if (frame.Sorted) Sort(list, frame, bindFrame);
            if (frame.Drawn) Expand(list, frame, bindFrame);
        }
    }

    /// <summary>The emitter's particles made into the quads they are drawn as, in their order.</summary>
    private void Expand(CommandList list, in Frame frame, Action<CommandList> bindFrame)
    {
        var held = frame.Held;
        list.Barrier(held.Quads, Access.Storage);
        list.SetPipeline(_expand);
        bindFrame(list);
        list.SetUniformBuffer(EmitterSlot, _uniforms, Offset(frame.Slot), SlotBytes);
        list.SetUniformBuffer(SecondSlot, _uniforms, 0, SlotBytes);
        list.SetStorageBuffer(0, held.Particles);
        list.SetStorageBuffer(1, frame.Sorted ? held.Order : _noOrder);
        list.SetStorageBuffer(2, frame.Lit ? held.Light : _noLight);
        list.SetStorageBuffer(3, held.Quads);
        list.Dispatch(Groups(held.Capacity));
        list.Barrier(held.Quads, Access.Read);
    }

    private void Sort(CommandList list, in Frame frame, Action<CommandList> bindFrame)
    {
        var held = frame.Held;
        list.SetPipeline(_keys);
        bindFrame(list);
        list.SetUniformBuffer(EmitterSlot, _uniforms, Offset(frame.Slot), SlotBytes);
        list.SetUniformBuffer(SecondSlot, _uniforms, Offset(frame.FirstSortSlot), SlotBytes);
        list.SetStorageBuffer(0, held.Particles);
        list.SetStorageBuffer(1, held.Order);
        list.Dispatch(Groups(held.Pairs));
        list.Barrier(held.Order, Access.Storage);
        var groups = ThreadGroups.For(held.Pairs, SortGroupPairs);
        for (var slot = frame.FirstSortSlot; slot < frame.FirstSortSlot + frame.SortSlots; slot++)
        {
            var apart = MemoryMarshal.Read<SortBlock>(_bytes.AsSpan(slot * SlotBytes)).Apart;
            list.SetPipeline(apart == 0 ? _sortLocal : _sortStep);
            list.SetUniformBuffer(SecondSlot, _uniforms, Offset(slot), SlotBytes);
            list.SetStorageBuffer(1, held.Order);
            list.Dispatch(apart == 0 ? groups : Groups(held.Pairs));
            list.Barrier(held.Order, Access.Storage);
        }
    }

    private static uint Groups(uint threads) => Math.Max(ThreadGroups.For(threads, Group), 1);

    /// <summary>How far along the view the next emitter drawn and not drawn yet is; negative infinity for none.</summary>
    public float NextAlong => _next < Count ? _frames[_next].Depth : float.NegativeInfinity;

    /// <summary>The next emitter, the farthest not drawn yet, inside the transparent pass, an instance a quad;
    /// <paramref name="blank"/> stands for the font atlas the quads do not read.</summary>
    public void DrawNext(CommandList list, Texture blank, Sampler linear)
    {
        ref readonly var frame = ref _frames[_next++];
        SkipUndrawn();
        list.SetPipeline(DrawOf(frame.Blend, frame.NoDepthTest));
        list.SetVertexBuffer(0, frame.Held.Quads);
        list.SetTexture(BillboardRenderer3D.GlyphSlot, blank, linear);
        list.Draw(BillboardRenderer3D.QuadVertices, frame.Held.Capacity);
    }

    private void SkipUndrawn()
    {
        while (_next < Count && !_frames[_next].Drawn) _next++;
    }

    private Pipeline DrawOf(SpriteBlend blend, bool noDepthTest)
    {
        var index = (int)blend * 2 + (noDepthTest ? 1 : 0);
        if (_draws[index].IsNone) _draws[index] = _makeDraw(blend, noDepthTest ? BillboardRenderer3D.DepthWay.None : BillboardRenderer3D.DepthWay.Tested);
        return _draws[index];
    }

    /// <summary>The particles of <paramref name="entity"/>'s emitter as the GPU holds them now: for the tests.</summary>
    internal Particle[] Read(EntityId entity)
    {
        if (!_held.TryGetValue(entity, out var held) || held.Particles.IsNone) return [];
        var particles = new Particle[held.Capacity];
        _device.ReadBuffer<Particle>(held.Particles, 0, particles);
        return particles;
    }

    /// <summary>The box <paramref name="entity"/>'s particles are in, and whether the last frame drew them: for the tests.</summary>
    internal ((Vector3 Low, Vector3 High) Box, bool Drawn) SeenOf(EntityId entity) => (_held[entity].Bounds.Box, _held[entity].Drawn);

    public void Dispose()
    {
        foreach (var held in _held.Values)
        {
            _device.Destroy(held.Particles);
            _device.Destroy(held.Light);
            _device.Destroy(held.Quads);
            if (!held.Order.IsNone) _device.Destroy(held.Order);
        }
        foreach (var buffer in _retired) _device.Destroy(buffer);
        foreach (var buffer in _retiring) _device.Destroy(buffer);
        foreach (var pipeline in _draws)
            if (!pipeline.IsNone) _device.Destroy(pipeline);
        foreach (var pipeline in (ReadOnlySpan<Pipeline>)[_move, _light, _keys, _sortStep, _sortLocal, _copy, _expand]) _device.Destroy(pipeline);
        if (!_uniforms.IsNone) _device.Destroy(_uniforms);
        _device.Destroy(_noOrder);
        _device.Destroy(_noLight);
    }
}

/// <summary>What the particles' cycle on the CPU and their shaders on the GPU agree on.</summary>
internal static class Particles3DMath
{
    /// <summary>The shortest lifetime a particle has, in seconds.</summary>
    public const float LeastLifetime = 0.001f;
    /// <summary>The fewest particles a burst ring holds, once there is one.</summary>
    public const uint LeastBurstRoom = 64;

    /// <summary>When place <paramref name="place"/> of <paramref name="places"/> starts its particle in a cycle,
    /// spread over the cycle as much as <paramref name="explosiveness"/> leaves.</summary>
    public static double StartOf(uint place, uint places, float lifetime, float explosiveness) =>
        (double)place / places * (lifetime * (1 - Math.Clamp(explosiveness, 0, 1)));
}
