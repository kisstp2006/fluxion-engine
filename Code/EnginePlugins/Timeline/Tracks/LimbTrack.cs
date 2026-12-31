// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Plugins.Timeline.Playing;

namespace Fluxion.Plugins.Timeline.Tracks;

/// <summary>What a <see cref="LimbTrack"/> says of its limb.</summary>
public enum LimbPart : byte
{
    /// <summary>Where the end is.</summary>
    Place,
    /// <summary>How the end is turned, in what its place is told in.</summary>
    Turn,
    /// <summary>To which side the elbow or the knee points: a way, as the figure sees it.</summary>
    Joint,
    /// <summary>How much of it all is done: at nought the limb is as the other tracks have it.</summary>
    Weight,
}

/// <summary>
/// Holds the end of a limb at a place: a hand on a rail, a paw on the ground, the tip of a crane at its load. The two bones above it bend for that, once all else is where the other tracks have it, so a hand
/// stays while the body goes on. The end is a bone of the role, a person's by the name that all persons have for it, or without either the role itself, with the two entities that it hangs from.
/// <para>The place has a track of its own, which says whose limb it is. How the end is turned, where the joint points and how much of it is done are tracks beside it that name it
/// (<see cref="PartOf"/>), each only where somebody wants it.</para>
/// <code>
/// "hand":   { "kind": "limb", "role": "Climber", "humanoid": "leftHand", "on": "Ladder", "keys": [ { "time": 0, "value": [0, 1.5, 0] } ] },
/// "let-go": { "kind": "limb", "role": "Climber", "part": "weight", "part_of": "hand", "keys": [ { "time": 1, "value": 1 }, { "time": 1.2, "value": 0 } ] }
/// </code>
/// </summary>
public sealed class LimbTrack : ValueTrack
{
    internal const string KindName = "limb";
    private const string PartField = "part", PartOfField = "part_of";

    /// <summary>By <see cref="LimbPart"/>.</summary>
    private static readonly string[] PartNames = ["place", "turn", "joint", "weight"];

    public override string Kind => KindName;

    public LimbPart Part { get; set; }

    /// <summary>The track of the limb's place, by its id, for a track of another part.</summary>
    public string PartOf { get; set; } = "";

    /// <summary>The bone at the end, by its name in the model.</summary>
    public string Bone { get; set; } = "";
    /// <summary>The same for a person, by the name that such a bone has in all of them.</summary>
    public string Humanoid { get; set; } = "";
    /// <summary>The bone that is the elbow or the knee; empty for a person's own, and for the one that the end hangs from.</summary>
    public string Middle { get; set; } = "";
    /// <summary>The bone that the limb begins with; empty for a person's own, and for the one that the middle hangs from.</summary>
    public string Top { get; set; } = "";

    /// <summary>On what the end is held, by its role: its place is told as seen from that and goes with it. Empty for a place in the scene.</summary>
    public string On { get; set; } = "";
    public string OnBone { get; set; } = "";
    public string OnHumanoid { get; set; } = "";

    /// <summary>What the keys of a part hold.</summary>
    public static ValueKind KindOf(LimbPart part) => part switch
    {
        LimbPart.Turn => ValueKind.Rotation,
        LimbPart.Weight => ValueKind.Number,
        _ => ValueKind.Vector3,
    };

    protected internal override void Read(TimelineObject json)
    {
        if (json.Text(PartField) is { Length: > 0 } part)
        {
            var at = Array.IndexOf(PartNames, part);
            Part = at >= 0 ? (LimbPart)at : throw json.Wrong(PartField, $"must be one of {string.Join(", ", PartNames)}");
        }
        PartOf = json.Text(PartOfField);
        if (Part == LimbPart.Place != (PartOf.Length == 0)) throw json.Wrong(PartOfField, Part == LimbPart.Place ? $"needs '{PartField}'" : $"must name the track of the limb's {PartNames[0]}");
        (Bone, Humanoid, Middle, Top) = (json.Text("bone"), json.Text("humanoid"), json.Text("middle"), json.Text("top"));
        (On, OnBone, OnHumanoid) = (json.Text("on"), json.Text("on_bone"), json.Text("on_humanoid"));
        base.Read(json);
    }

    protected internal override void Write(TimelineWriter json)
    {
        if (Part != LimbPart.Place) json.Text(PartField, PartNames[(int)Part]);
        json.Text(PartOfField, PartOf);
        json.Text("bone", Bone);
        json.Text("humanoid", Humanoid);
        json.Text("middle", Middle);
        json.Text("top", Top);
        json.Text("on", On);
        json.Text("on_bone", OnBone);
        json.Text("on_humanoid", OnHumanoid);
        base.Write(json);
    }

    protected internal override bool NeedsRole => Part == LimbPart.Place;

    internal override IEnumerable<TimelineTrack> PartsIn(Timeline timeline) =>
        Part == LimbPart.Place ? timeline.Tracks.Where(track => track is LimbTrack { IsOff: false } part && part.PartOf == Id) : [];

    protected internal override TrackPlaying? Bind(TrackBinder binder)
    {
        if (Part == LimbPart.Place) return LimbPlaying.Of(this, binder);
        // The track of the place plays it too. What is wrong with its own keys is told here.
        if (binder.Timeline.Timeline.TrackOf(PartOf) is not LimbTrack { Part: LimbPart.Place }) return binder.Refuse($"track '{PartOf}', which it is part of, is not that of a limb's place");
        if (binder.WithKeys(this) is { } played && TrackSource.Of(played, KindOf(Part), out var wrong) is null) binder.Refuse(wrong);
        return null;
    }
}
