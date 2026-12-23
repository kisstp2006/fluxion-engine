// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>Where the light changed of late, for the probes there to follow it faster than their hysteresis lets them:
/// round what moved, came or went in the distance field, round a light that changed (everywhere for a sun) or what glows, and
/// everywhere when the sky did. Each light has a box of its own, and so have the field, what glows and the sky. What changed just now
/// every probe in its box follows; what goes on changing, a flashlight in a shaking hand or a fan, only those whose own
/// rays, sent the same way twice, tell that it reaches them (gi-probe-blend.fxs), so that the others keep their light
/// still.</summary>
internal sealed class ProbeStir3D
{
    /// <summary>What the probes round a change keep of their last light while it changes, eased back to the hysteresis
    /// elsewhere over so many frames after it stops; and what a probe lit again after it missed a turn keeps.</summary>
    public const float Hysteresis = 0.85f;
    public const int Frames = 30;
    /// <summary>What they keep of it as what glows is switched: most of a room's light is what its walls hand round, which would
    /// linger long after the glow that it was of.</summary>
    private const float SwitchedHysteresis = 0.7f;
    /// <summary>The frames after a change before they are eased back: a room's walls hand the light round for so long.</summary>
    private const int Settling = 60;
    /// <summary>The frames without a change after which one that went on is taken to have ended.</summary>
    private const int StillFrames = 3;
    /// <summary>How far past what moved its probes are stirred, as much as it is large, and at least, in metres.</summary>
    private const float Reach = 1, LeastReach = 2;
    /// <summary>How far round what glows otherwise its probes are stirred, in metres: about as far as it lights a room.</summary>
    private const float GlowReach = 10;
    private const float Everywhere = 1e18f;
    /// <summary>The boxes the shaders are given: more changes than that at once share them.</summary>
    private const int MostBoxes = 4;

    /// <summary>A box of the world, low above high for none.</summary>
    internal struct Box()
    {
        public Vector3 Low = new(float.MaxValue), High = new(float.MinValue);

        public Box(Vector3 low, Vector3 high) : this() => (Low, High) = (low, high);

        public readonly bool IsNone => Low.X > High.X;
        public readonly float Across => IsNone ? 0 : (High - Low).Length();
        public readonly Box With(in Box other) => new(Vector3.Min(Low, other.Low), Vector3.Max(High, other.High));

        public readonly bool HoldsMiddleOf(in Box other)
        {
            var middle = (other.Low + other.High) / 2;
            return middle.X >= Low.X && middle.Y >= Low.Y && middle.Z >= Low.Z && middle.X <= High.X && middle.Y <= High.Y && middle.Z <= High.Z;
        }
    }

    /// <summary>One thing that changes the light: where it did over the last frames, for how long it has gone on, and how
    /// long ago it last did.</summary>
    private sealed class Change(float beginning = Hysteresis)
    {
        private Box _lately = new(), _before = new();
        private int _gathered, _lasted;
        private int _ago = Settling + Frames + 1;

        public bool IsOver => _ago > Settling + Frames;
        public Box Where => _lately.With(_before);

        public void Happens(in Box box)
        {
            if (box.IsNone) return;
            // Somewhere it did not reach before: something new, whatever else went on.
            if (IsOver || !Where.HoldsMiddleOf(box)) _lasted = 0;
            _lately = _lately.With(box);
            _ago = 0;
        }

        /// <summary>A frame ends: the places it changed longest ago are let go of.</summary>
        public void Pass()
        {
            if (IsOver) return;
            _ago++;
            _lasted++;
            if (++_gathered < Frames && !IsOver) return;
            (_before, _lately, _gathered) = (IsOver ? new Box() : _lately, new Box(), 0);
        }

        /// <summary>What the probes there keep of their last light, against <paramref name="hysteresis"/> elsewhere.</summary>
        public float Keep(float hysteresis) => MathF.Min(_lasted < Frames ? beginning : float.Lerp(Hysteresis, hysteresis, MathF.Max(_ago - Settling, 0) / (float)Frames), hysteresis);

        /// <summary>How surely every probe there is to follow it, whatever its rays tell: wholly as it begins and once it has
        /// ended, less and less while it goes on.</summary>
        public float Sure => _ago >= StillFrames ? 1 : Math.Clamp(2 - _lasted / (float)Frames, 0, 1);
    }

    private sealed class Light
    {
        public readonly Change Change = new();
        public int Print;
        public Box Where;
        public uint Seen;
    }

    private readonly Dictionary<EntityId, Light> _lights = [];
    private readonly List<EntityId> _gone = [];
    private readonly Change _field = new(), _glow = new(SwitchedHysteresis), _sky = new();
    private readonly (Box Where, float Keep, float Sure)[] _boxes = new (Box, float, float)[MostBoxes];
    private int _boxCount;
    private uint _frame;
    private int _skyPrint;

    public void Update(GameWorld world, DistanceFields3D fields)
    {
        _frame++;
        _field.Pass();
        _glow.Pass();
        _sky.Pass();
        foreach (var light in _lights.Values) light.Change.Pass();
        var moved = new Box(fields.MovedLow, fields.MovedHigh);
        if (!moved.IsNone)
        {
            var size = moved.High - moved.Low;
            var margin = new Vector3(MathF.Max(MathF.Max(size.X, MathF.Max(size.Y, size.Z)) * Reach, LeastReach));
            _field.Happens(new Box(moved.Low - margin, moved.High + margin));
        }
        var relit = new Box(fields.Glows.RelitLow, fields.Glows.RelitHigh);
        if (!relit.IsNone) _glow.Happens(new Box(relit.Low - new Vector3(GlowReach), relit.High + new Vector3(GlowReach)));
        LookAtLights(world);
        var sky = new HashCode();
        foreach (var chunk in world.Entities.Query<Environment3D>())
            foreach (var environment in chunk.Column<Environment3D>(0)) sky.AddBytes(MemoryMarshal.AsBytes(new ReadOnlySpan<Environment3D>(in environment)));
        foreach (var chunk in world.Entities.Query<Sky3D>())
            foreach (var air in chunk.Column<Sky3D>(0)) sky.AddBytes(MemoryMarshal.AsBytes(new ReadOnlySpan<Sky3D>(in air)));
        var skyPrint = sky.ToHashCode();
        if (skyPrint != _skyPrint) _sky.Happens(Whole);
        _skyPrint = skyPrint;
    }

    private static Box Whole => new(new Vector3(-Everywhere), new Vector3(Everywhere));

    private void LookAtLights(GameWorld world)
    {
        foreach (var chunk in world.Entities.Query<Transform3D, DirectionalLight3D>())
        {
            var lights = chunk.Column<DirectionalLight3D>(1);
            for (var row = 0; row < lights.Length; row++) Look(world, null, lights[row], chunk.Entities[row], chunk.Column<Transform3D>(0)[row]);
        }
        foreach (var chunk in world.Entities.Query<Transform3D, PointLight3D>())
        {
            var lights = chunk.Column<PointLight3D>(1);
            for (var row = 0; row < lights.Length; row++) Look(world, lights[row].Range, lights[row], chunk.Entities[row], chunk.Column<Transform3D>(0)[row]);
        }
        foreach (var chunk in world.Entities.Query<Transform3D, SpotLight3D>())
        {
            var lights = chunk.Column<SpotLight3D>(1);
            for (var row = 0; row < lights.Length; row++) Look(world, lights[row].Range, lights[row], chunk.Entities[row], chunk.Column<Transform3D>(0)[row]);
        }
        foreach (var chunk in world.Entities.Query<Transform3D, AreaLight3D>())
        {
            var lights = chunk.Column<AreaLight3D>(1);
            for (var row = 0; row < lights.Length; row++)
                Look(world, lights[row].Range + MathF.Max(lights[row].Width, lights[row].Height), lights[row], chunk.Entities[row], chunk.Column<Transform3D>(0)[row]);
        }
        foreach (var (entity, light) in _lights)
        {
            if (light.Seen == _frame) continue;
            // One gone darkens where it lit, and is forgotten once that has settled.
            if (light.Seen == _frame - 1) light.Change.Happens(light.Where);
            else if (light.Change.IsOver) _gone.Add(entity);
        }
        foreach (var entity in _gone) _lights.Remove(entity);
        _gone.Clear();
    }

    /// <summary>Whether a light, reaching so far (everywhere for a sun), is as it was the frame before.</summary>
    private void Look<T>(GameWorld world, float? range, T settings, EntityId entity, in Transform3D local) where T : struct
    {
        if (!world.ModuleOrAdd<Transforms3D>().TryResolve(entity, local, world.Time.Alpha, out var at)) return;
        var hash = new HashCode();
        hash.AddBytes(MemoryMarshal.AsBytes(new ReadOnlySpan<T>(ref settings)));
        hash.Add(at.Position);
        hash.Add(at.Rotation);
        var print = hash.ToHashCode();
        var where = range is { } reach ? new Box(at.Position - new Vector3(reach), at.Position + new Vector3(reach)) : Whole;
        if (!_lights.TryGetValue(entity, out var light)) _lights[entity] = light = new Light { Where = where, Print = ~print };
        if (light.Print != print) light.Change.Happens(where.With(light.Where));
        (light.Print, light.Where, light.Seen) = (print, where, _frame);
    }

    /// <summary>The boxes the shaders were given last, for the tests to look into.</summary>
    internal ReadOnlySpan<(Box Where, float Keep, float Sure)> Stirred => _boxes.AsSpan(0, _boxCount);

    /// <summary>The block's stirred boxes, each with what the probes in it keep of their last light against
    /// <paramref name="hysteresis"/> elsewhere and how surely they are to; and what a probe that missed a turn keeps.</summary>
    public void Fill(ref GiBlock block, float hysteresis)
    {
        _boxCount = 0;
        Take(_field, hysteresis);
        Take(_glow, hysteresis);
        Take(_sky, hysteresis);
        foreach (var light in _lights.Values) Take(light.Change, hysteresis);
        for (var at = 0; at < MostBoxes; at++)
        {
            var (where, keep, sure) = at < _boxCount ? _boxes[at] : (new Box(), hysteresis, 0);
            block.StirLow[at] = new Vector4(Vector3.Clamp(where.Low, new Vector3(-Everywhere), new Vector3(Everywhere)), keep);
            block.StirHigh[at] = new Vector4(Vector3.Clamp(where.High, new Vector3(-Everywhere), new Vector3(Everywhere)), sure);
        }
        block.Stir = new Vector4(_boxCount, Hysteresis, 0, 0);
    }

    private void Take(Change change, float hysteresis)
    {
        if (change.IsOver) return;
        var (where, keep, sure) = (change.Where, change.Keep(hysteresis), change.Sure);
        if (_boxCount < MostBoxes)
        {
            _boxes[_boxCount++] = (where, keep, sure);
            return;
        }
        // No box left: it shares the one that grows least by it.
        var (chosen, least) = (0, float.MaxValue);
        for (var at = 0; at < MostBoxes; at++)
        {
            var grown = _boxes[at].Where.With(where).Across - _boxes[at].Where.Across;
            if (grown < least) (chosen, least) = (at, grown);
        }
        ref var box = ref _boxes[chosen];
        box = (box.Where.With(where), MathF.Min(box.Keep, keep), MathF.Max(box.Sure, sure));
    }
}
