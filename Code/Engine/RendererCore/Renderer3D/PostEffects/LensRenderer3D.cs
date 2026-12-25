// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>What the tone pass is told of the camera's <see cref="Lens3D"/> (lens.fxs), and the lamps in view that may
/// flare. Nothing is made or written while no camera has one.</summary>
internal sealed class LensRenderer3D(Device device) : IDisposable
{
    private const uint Slot = 3;
    private const int MostLamps = 4;
    /// <summary>How far before a lamp's middle, in metres, the surface that glows for it may be, and in its radii.</summary>
    private const float GlowingWithin = 0.25f, GlowingRadii = 2;
    /// <summary>Farther than anything is, in metres: where a sun is (numbers.fxs, beyond_all).</summary>
    private const float BeyondAll = 1_000_000;

    [InlineArray(MostLamps)]
    private struct Lamps
    {
        private Vector4 _first;
    }

    /// <summary>The uniform block as lens.fxs lays it out.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Block
    {
        public Vector4 Curve, Scale, Strengths, Vignette, Flare, Streak, Parts;
        public Lamps Places, Lights;
    }

    private GpuBuffer _uniform;
    private Block _block;

    /// <summary>Whether the frame's picture is made through a lens that changes it.</summary>
    public bool On { get; private set; }

    /// <summary>Readies the frame: <paramref name="lens"/>, within what it may be, or none.</summary>
    public void Prepare(Lens3D? lens, LightList lights, in CameraView3D camera)
    {
        On = lens is { Any: true };
        if (!On) return;
        var asked = lens!.Value;
        var (red, green, blue) = (asked.Bend(asked.ChromaticAberration), asked.Bend(), asked.Bend(-asked.ChromaticAberration));
        _block = new Block
        {
            Curve = new Vector4(red.Curve, green.Curve, blue.Curve, 0), Scale = new Vector4(red.Scale, green.Scale, blue.Scale, 0),
            Strengths = new Vector4(asked.Vignette, asked.FilmGrain, asked.Sharpen, asked.ChromaticAberration > 0 ? 1 : 0),
            Vignette = new Vector4(asked.VignetteColor.LinearRgb, asked.VignetteReach), Flare = new Vector4(asked.FlareColor.LinearRgb, asked.FlareGhosts),
            Streak = new Vector4(asked.FlareStreakColor.LinearRgb * asked.FlareStreak, 1 / asked.FlareStreakLength), Parts = new Vector4(asked.FlareHalo, asked.FlareRing, 0, 0),
        };
        if (asked.Flare > 0) FindLamps(lights, camera, asked.Flare);
        if (_uniform.IsNone) _uniform = device.CreateBuffer(BufferKind.Uniform, (nuint)Unsafe.SizeOf<Block>(), true, "3D lens");
        device.UpdateBuffer<byte>(_uniform, 0, MemoryMarshal.AsBytes(new ReadOnlySpan<Block>(in _block)));
    }

    public void Bind(CommandList list) => list.SetUniformBuffer(Slot, _uniform, 0, (uint)Unsafe.SizeOf<Block>());

    /// <summary>The lamps on the picture that light the eye the most, each by what a white surface there throws back of its
    /// light, as the sun is measured.</summary>
    private void FindLamps(LightList lights, in CameraView3D camera, float strength)
    {
        for (var index = 0; index < lights.DirectionalCount; index++)
        {
            var (forward, lux) = lights.Sun(index);
            ReadOnlySpan<float> record = lights.Record(true, index);
            Offer(Vector4.Transform(new Vector4(-forward, 0), camera.PlainViewProjection), record.Get(LightTexel.Shape).Z, BeyondAll, lux, camera, strength);
        }
        for (var index = 0; index < lights.BinnedCount; index++)
        {
            ReadOnlySpan<float> record = lights.Record(false, index);
            var (place, way, shape) = (record.Get(LightTexel.Place).AsVector3(), record.Get(LightTexel.Way), record.Get(LightTexel.Shape));
            var toEye = camera.Eye - place;
            var distance = MathF.Max(toEye.Length(), Least.Size);
            var facing = Vector3.Dot(way.AsVector3(), toEye) / distance;
            var (right, up) = (record.Get(LightTexel.Right).AsVector3().Length(), record.Get(LightTexel.Up).AsVector3().Length());
            // Candela toward the eye for one of the record's colour, which is candela for points and spots and nits for areas.
            var (toward, radius) = (uint)way.W switch
            {
                LightList.KindPoint => (1, shape.Z),
                LightList.KindSpot => (Cone(facing * shape.X + shape.Y), shape.Z),
                LightList.KindRectangle => (4 * right * up * MathF.Max(facing, 0), MathF.Min(right, up)),
                LightList.KindDisc => (MathF.PI * right * up * MathF.Max(facing, 0), MathF.Min(right, up)),
                LightList.KindTube => (4 * right * up, MathF.Min(right, up)),
                _ => (0f, 0f),
            };
            var clip = Vector4.Transform(new Vector4(place, 1), camera.PlainViewProjection);
            var along = Vector3.Dot(-toEye, camera.Forward);
            Offer(clip, radius / MathF.Max(along, Least.Size), along - MathF.Max(GlowingRadii * radius, GlowingWithin),
                record.Get(LightTexel.Color).AsVector3() * (toward / (distance * distance)), camera, strength);
        }
    }

    /// <summary>A spot's light from its cone's edge in, as lights.fxs has it.</summary>
    private static float Cone(float inside)
    {
        inside = Math.Clamp(inside, 0, 1);
        return inside * inside * (3 - 2 * inside);
    }

    /// <summary>Keeps a lamp that is on the picture where it is brighter than the dimmest kept: at <paramref name="clip"/>,
    /// <paramref name="size"/> as the tangent of its radius, hidden by surfaces nearer than <paramref name="nearest"/>, and
    /// giving the eye <paramref name="lux"/>.</summary>
    private void Offer(Vector4 clip, float size, float nearest, Vector3 lux, in CameraView3D camera, float strength)
    {
        if (clip.W <= 0) return;
        var (x, y) = (clip.X / clip.W, clip.Y / clip.W);
        var light = lux / MathF.PI;
        if (MathF.Max(MathF.Abs(x), MathF.Abs(y)) > 1 || light.LengthSquared() <= 0) return;
        var dimmest = 0;
        for (var at = 1; at < MostLamps; at++)
            if (_block.Lights[at].AsVector3().LengthSquared() < _block.Lights[dimmest].AsVector3().LengthSquared()) dimmest = at;
        if (light.LengthSquared() <= _block.Lights[dimmest].AsVector3().LengthSquared()) return;
        _block.Lights[dimmest] = new Vector4(light, strength);
        _block.Places[dimmest] = new Vector4(x * 0.5f + 0.5f, 0.5f - y * 0.5f, nearest, size * camera.Projection.M22 * 0.5f);
    }

    public void Dispose()
    {
        if (!_uniform.IsNone) device.Destroy(_uniform);
    }
}
