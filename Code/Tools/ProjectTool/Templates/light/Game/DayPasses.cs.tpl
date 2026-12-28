namespace {{Namespace}};

using Fluxion.Renderer3D;

/// <summary>Lets the day go by over the whole scene while its stand is seen with it, and else has the sun go back to where it was. A day of the middle of
/// August, for a place that is as far north as its latitude says; the house looks to the south.</summary>
public sealed class DayPasses : Script
{
    private const float HoursOfADay = 24, Noon = 12;

    /// <summary>The sun, which shines along its -z.</summary>
    public Entity Sun;
    /// <summary>What time it is in the rest of the tour.</summary>
    [Range(0, 24), Unit("h")] public float Usual = 20.9f;
    /// <summary>How many hours go by in a second by day.</summary>
    [Range(0, 5), Unit("h")] public float Pace = 0.55f;
    /// <summary>How many times as fast the night goes by.</summary>
    [Range(1, 20)] public float NightPace = 5;
    /// <summary>How many hours it goes back in a second.</summary>
    [Range(1, 50), Unit("h")] public float WayBack = 14;
    /// <summary>How far north the place is.</summary>
    [Range(-1.57, 1.57), Unit("°")] public float Latitude = float.DegreesToRadians(60);
    /// <summary>How far north of the equator the sun is on that day.</summary>
    [Range(-0.41, 0.41), Unit("°")] public float Declination = float.DegreesToRadians(15);

    /// <summary>What time it is now, in hours.</summary>
    public float Hour { get; private set; }

    private float _pace;

    protected override void OnStart() => Hour = Usual;

    protected override void OnUpdate(float delta)
    {
        // How far the usual time is ahead, or behind, by the shorter way.
        var toUsual = MathF.IEEERemainder(Usual - Hour, HoursOfADay);
        var isPassing = Entity.GetScript<Stand>()!.IsSeen && Entity.GetScript<Comparison>()!.IsWith;
        var wanted = !isPassing ? Math.Clamp(toUsual * 4, -WayBack, WayBack) : ToSun(Hour).Y < 0 ? Pace * NightPace : Pace;
        _pace = float.Lerp(_pace, wanted, 1 - MathF.Exp(-6 * delta));
        Hour = (Hour + _pace * delta + HoursOfADay) % HoursOfADay;
        var toSun = ToSun(Hour);
        Sun.Get<Transform3D>().Value.Rotation = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, -toSun, Vector3.UnitY));
    }

    /// <summary>Where the sun is at an hour: east is +x, and south +z.</summary>
    private Vector3 ToSun(float hour)
    {
        var (sineOfHour, cosineOfHour) = MathF.SinCos((hour - Noon) * MathF.Tau / HoursOfADay);
        var (sineNorth, cosineNorth) = MathF.SinCos(Latitude);
        var (sineSun, cosineSun) = MathF.SinCos(Declination);
        return new(-cosineSun * sineOfHour, sineNorth * sineSun + cosineNorth * cosineSun * cosineOfHour, sineNorth * cosineSun * cosineOfHour - cosineNorth * sineSun);
    }
}
