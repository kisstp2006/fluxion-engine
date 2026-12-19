// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>Where the light changed this frame, for the probes there to follow it faster than their hysteresis lets
/// them: round what moved, came or went in the distance field, round a light that changed (everywhere for a sun), and
/// everywhere when the sky did. A probe cannot tell this from its own rays: a few of them that meet a small bright
/// patch, sunlight through a window, make its light scatter from frame to frame as much as a door shut would, and
/// followed faster it keeps too little of that patch's light.</summary>
internal sealed class ProbeStir3D
{
    /// <summary>What the probes round a change keep of their last light while it changes, eased back to the hysteresis
    /// elsewhere over so many frames after it stops; and what a probe lit again after it missed a turn keeps.</summary>
    public const float Hysteresis = 0.85f;
    public const int Frames = 30;
    /// <summary>How far past what moved its probes are stirred, as much as it is large, and at least, in metres.</summary>
    private const float Reach = 1, LeastReach = 2;
    private const float Everywhere = 1e30f;

    private readonly Dictionary<EntityId, (int Print, Vector3 Low, Vector3 High, uint Seen)> _lights = [];
    private readonly List<EntityId> _gone = [];
    private uint _frame;
    private int _skyPrint;
    private int _frames;
    private Vector3 _low = new(float.MaxValue), _high = new(float.MinValue);

    public void Update(GameWorld world, DistanceFields3D fields)
    {
        _frame++;
        var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        void Grow(Vector3 from, Vector3 to)
        {
            low = Vector3.Min(low, from);
            high = Vector3.Max(high, to);
        }
        if (fields.MovedLow.X <= fields.MovedHigh.X)
        {
            var margin = MathF.Max(MathF.Max(fields.MovedHigh.X - fields.MovedLow.X, MathF.Max(fields.MovedHigh.Y - fields.MovedLow.Y,
                fields.MovedHigh.Z - fields.MovedLow.Z)) * Reach, LeastReach);
            Grow(fields.MovedLow - new Vector3(margin), fields.MovedHigh + new Vector3(margin));
        }
        var transforms = world.ModuleOrAdd<Transforms3D>();
        var alpha = world.Time.Alpha;
        var everywhere = new Vector3(Everywhere);
        void Look<T>(float range, T light, EntityId entity, in Transform3D local) where T : struct
        {
            if (!transforms.TryResolve(entity, local, alpha, out var at)) return;
            var print = new HashCode();
            print.AddBytes(MemoryMarshal.AsBytes(new ReadOnlySpan<T>(ref light)));
            print.Add(at.Position);
            print.Add(at.Rotation);
            var (from, to) = range < 0 ? (-everywhere, everywhere) : (at.Position - new Vector3(range), at.Position + new Vector3(range));
            ref var seen = ref CollectionsMarshal.GetValueRefOrAddDefault(_lights, entity, out var known);
            var printed = print.ToHashCode();
            if (!known || seen.Print != printed)
            {
                if (known) Grow(seen.Low, seen.High);
                Grow(from, to);
            }
            seen = (printed, from, to, _frame);
        }
        foreach (var chunk in world.Entities.Query<Transform3D, DirectionalLight3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var lights = chunk.Column<DirectionalLight3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < lights.Length; row++) Look(-1, lights[row], entities[row], places[row]);
        }
        foreach (var chunk in world.Entities.Query<Transform3D, PointLight3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var lights = chunk.Column<PointLight3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < lights.Length; row++) Look(lights[row].Range, lights[row], entities[row], places[row]);
        }
        foreach (var chunk in world.Entities.Query<Transform3D, SpotLight3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var lights = chunk.Column<SpotLight3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < lights.Length; row++) Look(lights[row].Range, lights[row], entities[row], places[row]);
        }
        foreach (var chunk in world.Entities.Query<Transform3D, AreaLight3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var lights = chunk.Column<AreaLight3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < lights.Length; row++)
                Look(lights[row].Range + MathF.Max(lights[row].Width, lights[row].Height), lights[row], entities[row], places[row]);
        }
        // A light gone darkens where it lit.
        foreach (var (entity, seen) in _lights)
            if (seen.Seen != _frame)
            {
                Grow(seen.Low, seen.High);
                _gone.Add(entity);
            }
        foreach (var entity in _gone) _lights.Remove(entity);
        _gone.Clear();
        var sky = new HashCode();
        foreach (var chunk in world.Entities.Query<Environment3D>())
            foreach (var environment in chunk.Column<Environment3D>(0)) sky.AddBytes(MemoryMarshal.AsBytes(new ReadOnlySpan<Environment3D>(in environment)));
        foreach (var chunk in world.Entities.Query<Sky3D>())
            foreach (var air in chunk.Column<Sky3D>(0)) sky.AddBytes(MemoryMarshal.AsBytes(new ReadOnlySpan<Sky3D>(in air)));
        var skyPrint = sky.ToHashCode();
        if (skyPrint != _skyPrint) Grow(-everywhere, everywhere);
        _skyPrint = skyPrint;
        if (low.X <= high.X)
        {
            if (_frames == 0) (_low, _high) = (low, high);
            else (_low, _high) = (Vector3.Min(_low, low), Vector3.Max(_high, high));
            _frames = Frames;
        }
        else if (_frames > 0 && --_frames == 0) (_low, _high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
    }

    /// <summary>The frames the stirred box has left, and the box, for the tests to look into.</summary>
    internal (int Frames, Vector3 Low, Vector3 High) Stirred => (_frames, _low, _high);

    /// <summary>The block's stirred box, what the probes in it keep of their last light against
    /// <paramref name="hysteresis"/> elsewhere, and what a probe that missed a turn keeps.</summary>
    public void Fill(ref GiBlock block, float hysteresis)
    {
        var eased = MathF.Min(float.Lerp(hysteresis, Hysteresis, _frames / (float)Frames), hysteresis);
        block.StirLow = new Vector4(Vector3.Clamp(_low, new Vector3(-Everywhere), new Vector3(Everywhere)), eased);
        block.StirHigh = new Vector4(Vector3.Clamp(_high, new Vector3(-Everywhere), new Vector3(Everywhere)), Hysteresis);
    }
}
