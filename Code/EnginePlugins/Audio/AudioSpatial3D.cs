// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Spatial;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Audio;

/// <summary>Beside an <see cref="AudioPlayer"/> and a <c>Transform3D</c>: the player is quieter the farther it is
/// from the listener, and panned to the side it is on.</summary>
[Component(Name = "AudioSpatial3D", SnakeCaseFields = true)]
public struct AudioSpatial3D
{
    /// <summary>The least <see cref="UnitSize"/> is taken to be, in metres.</summary>
    private const float LeastUnitSize = 0.01f;
    /// <summary>How much of <see cref="MaxDistance"/>, at its end, the sound fades to nothing over.</summary>
    private const float FadingPart = 0.1f;
    /// <summary>Nearer than this to the listener, in metres, it is on neither side.</summary>
    private const float LeastDistance = 1e-4f;

    /// <summary>Within this many metres it is heard as loud as it is; at twice as many half as loud, and so on.</summary>
    [Unit("m")] public float UnitSize = 10;
    /// <summary>Past this many metres it is not heard at all, fading out over the last tenth of them; 0 is no
    /// limit.</summary>
    [Unit("m")] public float MaxDistance;
    /// <summary>How far to the side it is panned, from none to all the way.</summary>
    [Range(0, 1)] public float Panning = 1;

    public AudioSpatial3D() { }

    /// <summary>How loud it is heard <paramref name="distance"/> metres away, from nought to one.</summary>
    public readonly float GainAt(float distance)
    {
        var unit = MathF.Max(UnitSize, LeastUnitSize);
        if (MaxDistance <= 0) return unit / MathF.Max(distance, unit);
        if (distance >= MaxDistance) return 0;
        unit = MathF.Min(unit, MaxDistance);
        return unit / MathF.Max(distance, unit) * MathF.Min((MaxDistance - distance) / (MaxDistance * FadingPart), 1);
    }

    /// <summary>How loud, and how far to the side from -1 on the left to 1 on the right, a sound at
    /// <paramref name="at"/> is heard by <paramref name="listener"/>.</summary>
    public readonly (float Gain, float Pan) HeardFrom(in Transform3D listener, Vector3 at)
    {
        var offset = at - listener.Position;
        var distance = offset.Length();
        var side = distance > LeastDistance ? Math.Clamp(Vector3.Dot(offset, listener.Right) / distance, -1, 1) : 0;
        return (GainAt(distance), side * Math.Clamp(Panning, 0, 1));
    }
}

/// <summary>Where the sounds in the 3D world are heard from, beside a <c>Transform3D</c>: the first found that is
/// current. With none, the current 3D camera.</summary>
[Component(Name = "AudioListener3D", SnakeCaseFields = true)]
public struct AudioListener3D
{
    public bool Current = true;

    public AudioListener3D() { }
}
