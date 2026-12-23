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
    private Vector3[] _emissions = [];
    private bool[] _relit = [];
    private Vector3 _chosenFrom;
    private bool _tooMany;

    /// <summary>The box of the world round what glows otherwise than the frame before, as a lamp switched does: low above high
    /// if nothing does.</summary>
    public Vector3 RelitLow { get; private set; }
    public Vector3 RelitHigh { get; private set; }
    /// <summary>The parts asked for.</summary>
    public GpuList<GpuGlow> Parts { get; } = new(device, "3D glows", Most);

    /// <summary>Chooses the parts again where an instance or a material's glow <paramref name="changed"/>, or, where there are
    /// more than can be asked for, the eye has gone on; and marks each instance chosen with its parts' area.</summary>
    public void Update(DistanceFields3D fields, GpuScene scene, GeometryPool pool, MaterialTable materials, Vector3 eye, bool changed)
    {
        (RelitLow, RelitHigh) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        changed |= Relit(materials);
        changed |= TakeMade();
        if (!changed && !(_tooMany && Vector3.Distance(eye, _chosenFrom) > ChosenAgainAfter)) return;
        _chosenFrom = eye;
        foreach (var slot in _marked) Mark(fields, slot, 0);
        _marked.Clear();
        _glowing.Clear();
        Parts.Clear();
        var asked = 0;
        for (var slot = 0; slot < scene.Count; slot++)
            if (fields.Takes(slot) && Look(fields, scene, pool, materials, slot, eye) is { Parts: > 0 } found)
            {
                _glowing.Add(found);
                asked += found.Parts;
            }
        _tooMany = asked > Most;
        if (_tooMany) _glowing.Sort(static (one, other) => other.Brightness.CompareTo(one.Brightness));
        foreach (var glowing in _glowing)
            if (Parts.Count + glowing.Parts <= Most) Add(fields, scene, pool, materials, glowing);
    }

    /// <summary>Whether what any material gives off is other than when last asked; which do is kept, but for those new.</summary>
    private bool Relit(MaterialTable materials)
    {
        var known = _emissions.Length;
        var relit = materials.MaterialCount != known;
        if (relit)
        {
            Array.Resize(ref _emissions, materials.MaterialCount);
            Array.Resize(ref _relit, materials.MaterialCount);
        }
        for (var material = 0; material < _emissions.Length; material++)
        {
            var emission = materials.At(material).Emission;
            _relit[material] = emission != _emissions[material] && material < known;
            relit |= emission != _emissions[material];
            _emissions[material] = emission;
        }
        return relit;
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
    private Glowing Look(DistanceFields3D fields, GpuScene scene, GeometryPool pool, MaterialTable materials, int slot, Vector3 eye)
    {
        ref var instance = ref scene.Instances[slot];
        var mesh = pool.Entries[(int)instance.Mesh]!.Mesh;
        var (parts, power) = (0, 0f);
        var scale = Vector3.Zero;
        for (var surface = 0; surface < mesh.Surfaces.Length; surface++)
        {
            var material = MaterialOf(fields, instance, surface);
            if (_relit[material])
            {
                RelitLow = Vector3.Min(RelitLow, fields.KeptBox(slot).Low);
                RelitHigh = Vector3.Max(RelitHigh, fields.KeptBox(slot).High);
            }
            var emission = Color.Luminance(_emissions[material]);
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

    private void Add(DistanceFields3D fields, GpuScene scene, GeometryPool pool, MaterialTable materials, in Glowing glowing)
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
            if (!(Color.Luminance(_emissions[material]) > 0)) continue;
            var shape = ShapeOf(mesh, surface, scale);
            // What shows both its faces glows on both.
            var bothSides = materials.At(material).DoubleSided;
            var each = shape.Area / Math.Max(shape.Parts.Length, 1);
            area += shape.Area * (bothSides ? 2 : 1);
            foreach (var part in shape.Parts)
            {
                var along = (bothSides ? part.Along + part.Against : part.Along) * each;
                var against = (bothSides ? part.Along + part.Against : part.Against) * each;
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
