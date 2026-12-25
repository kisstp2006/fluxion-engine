// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.Spatial;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Audio;

/// <summary>How a sound gets quieter with the distance it is heard from.</summary>
public enum SoundFalloff : byte
{
    /// <summary>As sound does where nothing holds it: at twice the distance half as loud. It fades out over the last tenth of the way to the
    /// most, where there is one.</summary>
    Inverse,
    /// <summary>By as much each metre, down to nothing at the most: how loud it is says how near it is.</summary>
    Linear,
    /// <summary>Not at all: as loud all the way, and fading out over the last tenth of it.</summary>
    None,
    /// <summary>As a curve of its own says.</summary>
    Curve,
}

/// <summary>How loud a sound is from where it is to as far as it is heard, at points an even way apart: 1 is as loud as it is. Between two
/// it goes evenly from one to the other.</summary>
[InlineArray(Points)]
public struct FalloffCurve
{
    public const int Points = 8;
    private float _first;

    /// <summary>From as loud as it is to nothing, by as much each metre: what a curve starts as.</summary>
    internal static FalloffCurve Straight
    {
        get
        {
            var curve = new FalloffCurve();
            for (var point = 0; point < Points; point++) curve[point] = 1 - point / (Points - 1f);
            return curve;
        }
    }

    /// <summary>How loud it is <paramref name="part"/> of the way, from nought to one.</summary>
    internal readonly float At(float part)
    {
        var place = part * (Points - 1);
        var point = Math.Clamp((int)place, 0, Points - 2);
        return float.Lerp(this[point], this[point + 1], place - point);
    }
}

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

    /// <summary>How it gets quieter on its way to <see cref="MaxDistance"/>. With no such limit only <see cref="SoundFalloff.Inverse"/> does.</summary>
    public SoundFalloff Falloff;
    /// <summary>Within this many metres it is heard as loud as it is, and from there on quieter.</summary>
    [Unit("m"), UsedWhen(nameof(Falloff), nameof(SoundFalloff.Inverse), nameof(SoundFalloff.Linear))] public float UnitSize = 10;
    /// <summary>Past this many metres it is not heard at all; 0 is no limit.</summary>
    [Unit("m")] public float MaxDistance;
    /// <summary>How loud it is at even steps from where it is to <see cref="MaxDistance"/>.</summary>
    [Range(0, 1), UsedWhen(nameof(Falloff), nameof(SoundFalloff.Curve))] public FalloffCurve Curve = FalloffCurve.Straight;
    /// <summary>How far to the side it is panned, from none to all the way.</summary>
    [Range(0, 1)] public float Panning = 1;

    public AudioSpatial3D() { }

    /// <summary>How loud it is heard <paramref name="distance"/> metres away, from nought to one.</summary>
    public readonly float GainAt(float distance)
    {
        var unit = MathF.Max(UnitSize, LeastUnitSize);
        if (MaxDistance <= 0) return Falloff == SoundFalloff.Inverse ? unit / MathF.Max(distance, unit) : 1;
        if (distance >= MaxDistance) return 0;
        unit = MathF.Min(unit, MaxDistance);
        var fading = MathF.Min((MaxDistance - distance) / (MaxDistance * FadingPart), 1);
        return Falloff switch
        {
            SoundFalloff.Linear => distance <= unit ? 1 : (MaxDistance - distance) / (MaxDistance - unit),
            SoundFalloff.None => fading,
            SoundFalloff.Curve => MathF.Max(Curve.At(distance / MaxDistance), 0),
            _ => unit / MathF.Max(distance, unit) * fading,
        };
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
