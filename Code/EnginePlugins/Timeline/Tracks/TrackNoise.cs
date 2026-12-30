// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Timeline.Tracks;

/// <summary>A shake or a flicker in place of values that somebody keyed: it always lies over what is there (<see cref="ValueTrack.Over"/>), and says the same at the same time,
/// however often and in whatever order it is asked. The keys of its track, or of the one that it follows, are how strong it is along the way; with none it is as strong all along.</summary>
/// <param name="Strength">How far it goes to either side, as the JSON of a number or of one for each part of the value: of a rotation in degrees about each axis, and of a track that
/// multiplies as a share, 0.3 for a third brighter and darker.</param>
public sealed record TrackNoise(string Strength)
{
    public const float UsualSpeed = 4, UsualRoughness = 0.5f;

    /// <summary>How often in a second it goes another way, about.</summary>
    public float Speed { get; init; } = UsualSpeed;

    /// <summary>How much there is of what is small and quick in it: nought for one calm wave, and one for as much of the quick as of the slow.</summary>
    public float Roughness { get; init; } = UsualRoughness;

    /// <summary>Another number is another shake.</summary>
    public int Seed { get; init; }

    internal static TrackNoise Read(TimelineObject json)
    {
        var read = new TrackNoise(json.Json("strength"))
        {
            Speed = json.Number("speed", UsualSpeed), Roughness = json.Number("roughness", UsualRoughness), Seed = (int)json.Number("seed"),
        };
        if (read.Speed < 0) throw json.Wrong("speed", "must be 0 or greater");
        return read.Roughness is >= 0 and <= 1 ? read : throw json.Wrong("roughness", "must be a number from 0 to 1");
    }

    internal void Write(TimelineWriter json)
    {
        json.Json("strength", Strength);
        json.Number("speed", Speed, UsualSpeed);
        json.Number("roughness", Roughness, UsualRoughness);
        json.Number("seed", Seed);
    }
}
