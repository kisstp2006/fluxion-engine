// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Spatial;

namespace Fluxion.Renderer3D;

/// <summary>A box no living particle of a <see cref="Particles3D"/> emitter is outside of, worked out from its settings
/// alone, for the particles are on the GPU. One let go of stays behind an emitter that moves, so the box holds
/// everywhere the emitter was while those alive may have been let go of: a box for the time since it was last begun
/// again, and the one before it, each at least a lifetime long.</summary>
internal struct ParticleBounds3D
{
    private static readonly (Vector3 Low, Vector3 High) Nowhere = (new(float.PositiveInfinity), new(float.NegativeInfinity));

    private (Vector3 Low, Vector3 High) _latest, _before;
    private double _since;
    private float _lifetime;

    /// <summary>Holds nothing: every particle was let go of at <paramref name="now"/>, in the seconds they were moved by.</summary>
    public void Clear(double now) => (_latest, _before, _since, _lifetime) = (Nowhere, Nowhere, now, 0);

    /// <summary>The emitter is at <paramref name="placed"/> at <paramref name="now"/>, in the seconds its particles were moved
    /// by: those of a renderer that skips frames grow old more slowly than the emitter does.</summary>
    public void Add(in Particles3D settings, in Transform3D placed, double now)
    {
        if (now - _since >= _lifetime) (_before, _latest, _since) = (_latest, Nowhere, now);
        // One let go of before the settings changed lives as long as they said then.
        _lifetime = Math.Max(_lifetime, settings.Lifetime);
        var reach = new Vector3(Reach(settings, placed.Scale));
        _latest = (Vector3.Min(_latest.Low, placed.Position - reach), Vector3.Max(_latest.High, placed.Position + reach));
    }

    /// <summary>Its corners.</summary>
    public readonly (Vector3 Low, Vector3 High) Box => (Vector3.Min(_latest.Low, _before.Low), Vector3.Max(_latest.High, _before.High));

    /// <summary>Whether all of it is on the far side of one of <paramref name="planes"/> (<see cref="CameraView3D.Planes"/>).
    /// A box of no size anybody could say is outside of none.</summary>
    public readonly bool Outside(ReadOnlySpan<Vector4> planes)
    {
        var (low, high) = Box;
        foreach (var plane in planes)
        {
            var farthest = new Vector3(plane.X > 0 ? high.X : low.X, plane.Y > 0 ? high.Y : low.Y, plane.Z > 0 ? high.Z : low.Z);
            if (Vector3.Dot(new Vector3(plane.X, plane.Y, plane.Z), farthest) + plane.W < 0) return true;
        }
        return false;
    }

    /// <summary>How far from the emitter a particle's quad may be: where it starts, how far its speed and all that pulls
    /// at it take it in a lifetime (particles.fxs), and its corner.</summary>
    private static float Reach(in Particles3D settings, Vector3 scale)
    {
        var widest = Math.Max(Math.Max(Math.Abs(scale.X), Math.Abs(scale.Y)), Math.Abs(scale.Z));
        var start = settings.EmissionShape switch
        {
            EmissionShape3D.Point => 0,
            EmissionShape3D.Box => settings.EmissionExtents.Length(),
            _ => Math.Abs(settings.EmissionRadius),
        };
        var speed = Largest(settings.SpeedMin, settings.SpeedMax);
        var pull = settings.Gravity.Length() + Largest(settings.LinearAccelMin, settings.LinearAccelMax)
            + Largest(settings.RadialAccelMin, settings.RadialAccelMax) + Largest(settings.TangentialAccelMin, settings.TangentialAccelMax);
        var lifetime = Math.Max(settings.Lifetime, Particles3DMath.LeastLifetime);
        // Moved a step at a time by the speed at the step's end, one goes up to twice what half of the pull's square says.
        var travelled = (speed + pull * lifetime) * lifetime;
        var size = Math.Abs(settings.Size) * Largest(settings.ScaleMin, settings.ScaleMax) * Math.Max(1, Math.Abs(settings.ScaleEnd));
        var stretched = settings.AlignToVelocity ? Math.Abs(settings.Stretch) * (speed + pull * lifetime) : 0;
        // In the emitter's own space, its scale is that of the way they go as well.
        return start * widest + travelled * (settings.LocalCoords ? widest : 1) + size + stretched;
    }

    private static float Largest(float least, float most) => Math.Max(Math.Abs(least), Math.Abs(most));
}
