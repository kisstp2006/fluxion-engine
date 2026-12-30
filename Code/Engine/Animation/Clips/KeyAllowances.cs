// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Evaluation;

namespace Fluxion.Animation.Clips;

/// <summary>How far a value may be from what it was, where many keys are made few.</summary>
/// <param name="Least">What it may always be off: in what the keys hold, and of a rotation in degrees.</param>
/// <param name="Share">What it may be off beside that, as a share of what it is just then: 0.01 for a hundredth.</param>
public readonly record struct KeyAllowance(float Least, float Share = 0);

/// <summary>How far each kind of value may be off, as people see it: by what the code says that a field is measured in. As they stand here nobody sees that anything is another.</summary>
public sealed record KeyAllowances
{
    /// <summary>Beside its share of what it is just then, a light that is nearly out may be off by this share of its strongest.</summary>
    private const float ShareOfStrongest = 0.02f;

    /// <summary>A place or a length in space, in metres.</summary>
    public float Place { get; init; } = 0.0005f;
    /// <summary>A place on the screen, in pixels.</summary>
    public float Pixels { get; init; } = 0.05f;
    /// <summary>An angle, in degrees, also of a field that holds it in radians.</summary>
    public float Angle { get; init; } = 0.02f;
    /// <summary>A scale, as a share of it.</summary>
    public float Scale { get; init; } = 0.001f;
    /// <summary>How strong a light is, as a share of it.</summary>
    public float Light { get; init; } = 0.01f;
    /// <summary>How bright a camera sees it, in stops.</summary>
    public float Stops { get; init; } = 0.005f;
    /// <summary>All else, as a share of it.</summary>
    public float Other { get; init; } = 0.01f;

    /// <summary>The same, so many times as near: for what a camera hangs on, whose every movement the whole picture makes.</summary>
    public KeyAllowances Nearer(float times) => new()
    {
        Place = Place / times, Pixels = Pixels / times, Angle = Angle / times, Scale = Scale / times, Light = Light / times, Stops = Stops / times, Other = Other / times,
    };

    /// <summary>What a track of a clip may be off.</summary>
    public KeyAllowance Of(AnimationTrack track)
    {
        if (track.MovesProperty) return Of(track, PropertyField.Resolve(track.Property)?.Unit, track.Property.EndsWith(TrackProperties.Scale, StringComparison.Ordinal));
        return Of(track, track.Property == TrackProperties.Position ? "m" : null, track.Property == TrackProperties.Scale);
    }

    /// <summary>What a track may be off that moves a field of a unit, as <see cref="Core.Scripting.UnitAttribute"/> has it.</summary>
    /// <param name="unit">Null where nobody says one.</param>
    public KeyAllowance Of(AnimationTrack track, string? unit, bool isScale)
    {
        var kind = track.Keys.Count > 0 ? track.Keys[0].Value.Kind : ValueKind.None;
        if (kind == ValueKind.Rotation || track.Angles) return new(Angle);
        return unit switch
        {
            "m" => new(Place),
            "px" or "dp" => new(Pixels),
            "°" => new(float.DegreesToRadians(Angle)),
            "EV" => new(Stops),
            "lm" or "lx" or "cd/m²" => OfShare(Light),
            _ => OfShare(isScale ? Scale : Other),
        };

        KeyAllowance OfShare(float share)
        {
            var strongest = 0f;
            foreach (var key in track.Keys) strongest = MathF.Max(strongest, key.Value.Data.Length());
            return new(share * ShareOfStrongest * strongest, share);
        }
    }
}
