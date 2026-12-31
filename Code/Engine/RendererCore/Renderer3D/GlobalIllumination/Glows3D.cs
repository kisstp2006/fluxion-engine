// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Core.Threading;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>A part of something that glows, as gi-glows.fxs's GlowPart has it.</summary>
[StructLayout(LayoutKind.Sequential)]
internal record struct GpuGlow
{
    /// <summary>Its middle in the world (xyz) and how round it is (w).</summary>
    public Vector4 Place;
    /// <summary>Each axis of its mesh in the world (xyz), and how much of its area shows from that way (w).</summary>
    public Vector4 AlongX, AlongY, AlongZ;
    /// <summary>How much of its area shows from the other way along each (xyz), and the area a part of its instance has on
    /// average (w).</summary>
    public Vector4 Against;
    /// <summary>Four places on its material's pictures.</summary>
    public Vector4 FirstUvs, SecondUvs;
    /// <summary>Its material, the instance it is of, and nought.</summary>
    public uint Material, Instance, UnusedX, UnusedY;
}

/// <summary>What glows in the distance field, taken apart into small parts that each probe asks for their light. A probe's
/// 64 rays seldom meet a row of bulbs or a thin ring, and a coarse field's voxels do not hold them at all, so what such
/// things give would be lost, or come and go. What is large the rays find better: each probe weighs the two by how much
/// of its view a part takes (gi-glows.fxs), and none of the light counts twice.</summary>
internal sealed class Glows3D(Device device) : IDisposable
{
    /// <summary>The most parts at once, as gi-probe-glow.fxs has room for: of more, the brightest seen from the eye.</summary>
    public const int Most = 512;
    /// <summary>How far the eye goes before what is brightest from it is chosen again, in metres.</summary>
    private const float ChosenAgainAfter = 1;
    /// <summary>The shapes kept before they are all made again: things whose scale never stops changing leave theirs behind.</summary>
    private const int MostShapes = 2048;
    /// <summary>The steps of a scale two instances share a shape within.</summary>
    private const float ScaleSteps = 256;

    private readonly record struct Glowing(int Slot, int Parts, float Brightness);

    private readonly Dictionary<(Mesh3D Mesh, int Surface, Vector3 Scale), GlowShape3D> _shapes = [];
    /// <summary>The shapes being made on other threads, as a level opened brings dozens at once: until one is there, only the
    /// probes' rays find what glows.</summary>
    private readonly Dictionary<(Mesh3D Mesh, int Surface, Vector3 Scale), Task<GlowShape3D>> _making = [];
    private readonly List<Glowing> _glowing = [];
    private readonly List<int> _marked = [];
    /// <summary>A bit for each slot in the field that has a surface that glows.</summary>
    private ulong[] _glows = [];
    /// <summary>What each material gave off when last asked, and which give off otherwise since.</summary>
    private (Vector3 Emission, Cull3D Cull)[] _given = [];
    private bool[] _relit = [];
    /// <summary>How many times its light of before each material gives off.</summary>
    private Dimming3D.Change[] _dimmed = [];
    private Vector3 _chosenFrom;
    private bool _tooMany;

    /// <summary>The box of the world round what glows otherwise than the frame before, as a lamp switched does: low above high
    /// if nothing does.</summary>
    public Vector3 RelitLow { get; private set; }
    public Vector3 RelitHigh { get; private set; }
    /// <summary>How many times its light of the frame before what glows gives off.</summary>
    public Dimming3D.Change Dimmed { get; private set; } = Dimming3D.Change.None;
    /// <summary>The parts asked for.</summary>
    public GpuList<GpuGlow> Parts { get; } = new(device, "3D glows", Most);

    /// <summary>Chooses the parts again where an instance that glows is among the slots <paramref name="changed"/> or was, where
    /// what a material gives off changed, or, where there are more than can be asked for, the eye has gone on; and marks each
    /// instance chosen with its parts' area. Every slot is looked at when <paramref name="everything"/> is new.</summary>
    public void Update(DistanceFields3D fields, GpuScene scene, GeometryPool pool, MaterialTable materials, Vector3 eye, List<int> changed, bool everything)
    {
        (RelitLow, RelitHigh) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        everything |= Relit(materials);
        var again = TakeMade() | everything;
        if (_glows.Length < SlotBits.LongsFor(scene.Count)) Array.Resize(ref _glows, SlotBits.LongsFor(scene.Count * 2));
        Dimmed = Dimming3D.Change.None;
        if (everything)
        {
            Array.Clear(_glows);
            for (var slot = 0; slot < scene.Count; slot++) _glows.Set(slot, HasGlow(fields, scene, pool, slot));
        }
        else
        {
            var others = false;
            foreach (var slot in changed)
            {
                var glows = HasGlow(fields, scene, pool, slot);
                again |= glows || _glows.Has(slot);
                others |= glows != _glows.Has(slot);
                _glows.Set(slot, glows);
            }
            if (others) Dimmed = Dimming3D.Change.Unknown;
            else if (_glows.AsSpan().ContainsAnyExcept(0UL)) Dimmed = Dimming3D.Change.Same;
        }
        if (!again && !(_tooMany && Vector3.Distance(eye, _chosenFrom) > ChosenAgainAfter)) return;
        _chosenFrom = eye;
        foreach (var slot in _marked) Mark(fields, slot, 0);
        _marked.Clear();
        _glowing.Clear();
        Parts.Clear();
        var asked = 0;
        foreach (var slot in _glows.On())
            if (Look(fields, scene, pool, slot, eye) is { Parts: > 0 } found)
            {
                _glowing.Add(found);
                asked += found.Parts;
            }
        _tooMany = asked > Most;
        if (_tooMany) _glowing.Sort(static (one, other) => other.Brightness.CompareTo(one.Brightness));
        foreach (var glowing in _glowing)
            if (Parts.Count + glowing.Parts <= Most) Add(fields, scene, pool, glowing);
    }

    /// <summary>Whether what any material gives off, or from which sides, is other than when last asked; which give off
    /// otherwise is kept, but for those new.</summary>
    private bool Relit(MaterialTable materials)
    {
        var known = _given.Length;
        var changed = materials.MaterialCount != known;
        if (changed)
        {
            Array.Resize(ref _given, materials.MaterialCount);
            Array.Resize(ref _relit, materials.MaterialCount);
            Array.Resize(ref _dimmed, materials.MaterialCount);
        }
        for (var at = 0; at < _given.Length; at++)
        {
            var material = materials.At(at);
            var given = (material.Emission, material.Cull);
            _relit[at] = material.Emission != _given[at].Emission && at < known;
            _dimmed[at] = _relit[at] ? Dimming3D.Change.Of(_given[at].Emission, material.Emission) : Dimming3D.Change.Same;
            changed |= given != _given[at];
            _given[at] = given;
        }
        return changed;
    }


    /// <summary>Whether a slot is in the field and any of its surfaces glows; the box of what is relit grows round it where one
    /// is.</summary>
    private bool HasGlow(DistanceFields3D fields, GpuScene scene, GeometryPool pool, int slot)
    {
        if (!fields.Takes(slot)) return false;
        ref var instance = ref scene.Instances[slot];
        var glows = false;
        for (var surface = 0; surface < pool.Entries[(int)instance.Mesh]!.Mesh.Surfaces.Length; surface++)
        {
            var material = MaterialOf(fields, instance, surface);
            var isGlowing = Color.Luminance(_given[material].Emission) > 0;
            glows |= isGlowing;
            if (isGlowing || _relit[material]) Dimmed = Dimmed.With(_dimmed[material]);
            if (!_relit[material]) continue;
            RelitLow = Vector3.Min(RelitLow, fields.KeptBox(slot).Low);
            RelitHigh = Vector3.Max(RelitHigh, fields.KeptBox(slot).High);
        }
        return glows;
    }

    private static Vector3 ScaleOf(in Matrix4x4 world)
    {
        var scale = new Vector3(new Vector3(world.M11, world.M12, world.M13).Length(), new Vector3(world.M21, world.M22, world.M23).Length(),
            new Vector3(world.M31, world.M32, world.M33).Length());
        return Vector3.Max(Vector3.Round(scale * ScaleSteps), Vector3.One) / ScaleSteps;
    }

    /// <summary>Puts the shapes made since the last frame with the rest; whether there were any.</summary>
    private bool TakeMade()
    {
        var any = false;
        foreach (var (of, shape) in _making)
        {
            if (!shape.IsCompleted) continue;
            Keep(of, shape.GetAwaiter().GetResult());
            _making.Remove(of);
            any = true;
        }
        return any;
    }

    private GlowShape3D Keep((Mesh3D, int, Vector3) of, GlowShape3D shape)
    {
        if (_shapes.Count >= MostShapes) _shapes.Clear();
        return _shapes[of] = shape;
    }

    /// <summary>The shape of a mesh's surface at a scale; one without parts until it is made.</summary>
    private GlowShape3D ShapeOf(Mesh3D mesh, int surface, Vector3 scale)
    {
        var of = (mesh, surface, scale);
        if (_shapes.TryGetValue(of, out var shape)) return shape;
        if (SceneRenderer3D.Repeatable) return Keep(of, GlowShape3D.Of(mesh, surface, scale));
        if (!_making.ContainsKey(of)) _making.Add(of, BackgroundWork.Run(() => GlowShape3D.Of(mesh, surface, scale)));
        return NotMade;
    }

    private static readonly GlowShape3D NotMade = new();

    private static int MaterialOf(DistanceFields3D fields, in GpuInstance instance, int surface) =>
        instance.Material != GpuConstants.NoMaterial ? (int)instance.Material : fields.MaterialOf((int)instance.Mesh, surface);

    /// <summary>How many parts what glows of an instance has, and how bright it is from the eye.</summary>
    private Glowing Look(DistanceFields3D fields, GpuScene scene, GeometryPool pool, int slot, Vector3 eye)
    {
        ref var instance = ref scene.Instances[slot];
        var mesh = pool.Entries[(int)instance.Mesh]!.Mesh;
        var (parts, power) = (0, 0f);
        var scale = Vector3.Zero;
        for (var surface = 0; surface < mesh.Surfaces.Length; surface++)
        {
            var material = MaterialOf(fields, instance, surface);
            var emission = Color.Luminance(_given[material].Emission);
            if (!(emission > 0)) continue;
            if (scale == Vector3.Zero) scale = ScaleOf(DistanceFields3D.MatrixOf(instance.WorldX, instance.WorldY, instance.WorldZ));
            var shape = ShapeOf(mesh, surface, scale);
            parts += shape.Parts.Length;
            power += shape.Area * emission;
        }
        if (parts == 0) return default;
        var (low, high) = fields.KeptBox(slot);
        var apart = MathF.Max(Vector3.DistanceSquared(eye, Vector3.Clamp(eye, low, high)), 1);
        return new Glowing(slot, parts, power / apart);
    }

    private void Add(DistanceFields3D fields, GpuScene scene, GeometryPool pool, in Glowing glowing)
    {
        ref var instance = ref scene.Instances[glowing.Slot];
        var mesh = pool.Entries[(int)instance.Mesh]!.Mesh;
        var world = DistanceFields3D.MatrixOf(instance.WorldX, instance.WorldY, instance.WorldZ);
        var scale = ScaleOf(world);
        // The shapes are scaled already: the rest of the matrix turns, mirrors and moves.
        var placed = Matrix4x4.CreateScale(Vector3.One / scale) * world;
        var (first, area) = (Parts.Count, 0f);
        for (var surface = 0; surface < mesh.Surfaces.Length; surface++)
        {
            var material = MaterialOf(fields, instance, surface);
            if (!(Color.Luminance(_given[material].Emission) > 0)) continue;
            var shape = ShapeOf(mesh, surface, scale);
            // It glows on the sides it shows.
            var cull = _given[material].Cull;
            var (front, back) = (cull == Cull3D.Front ? 0 : 1, cull == Cull3D.Back ? 0 : 1);
            var each = shape.Area / Math.Max(shape.Parts.Length, 1);
            area += shape.Area * (front + back);
            foreach (var part in shape.Parts)
            {
                var along = (part.Along * front + part.Against * back) * each;
                var against = (part.Against * front + part.Along * back) * each;
                Parts.Add(new GpuGlow
                {
                    Place = new Vector4(Vector3.Transform(part.Middle, placed), part.Round),
                    AlongX = new Vector4(placed.M11, placed.M12, placed.M13, along.X), AlongY = new Vector4(placed.M21, placed.M22, placed.M23, along.Y),
                    AlongZ = new Vector4(placed.M31, placed.M32, placed.M33, along.Z), Against = new Vector4(against, 0),
                    FirstUvs = part.FirstUvs, SecondUvs = part.SecondUvs, Material = (uint)material, Instance = (uint)glowing.Slot,
                });
            }
        }
        var mean = area / (Parts.Count - first);
        for (var part = first; part < Parts.Count; part++) Parts[part].Against.W = mean;
        Mark(fields, glowing.Slot, mean);
        _marked.Add(glowing.Slot);
    }

    private static void Mark(DistanceFields3D fields, int slot, float area)
    {
        if (slot >= fields.Instances.Count) return;
        ref var instance = ref fields.Instances[slot];
        if (instance.GlowArea == area) return;
        instance.GlowArea = area;
        fields.Instances.Changed(slot, 1);
    }

    public void Dispose() => Parts.Dispose();
}
