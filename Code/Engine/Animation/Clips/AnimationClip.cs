// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;

namespace Fluxion.Animation.Clips;

/// <summary>Whether a clip ends at its end, goes round again, or goes back and forth.</summary>
public enum LoopMode : byte { None, Repeat, PingPong }

/// <summary>Where play is in something that goes round.</summary>
public static class LoopModes
{
    /// <summary>How far into a round play is that is <paramref name="seconds"/> from its start, through as many rounds as those are: back and forth, a round is twice the
    /// <paramref name="length"/>. Held at its ends for what plays once.</summary>
    public static float InRound(this LoopMode loop, float seconds, float length)
    {
        if (!(length > 0)) return 0;
        if (loop == LoopMode.None) return Math.Clamp(seconds, 0, length);
        var round = loop == LoopMode.PingPong ? length * 2 : length;
        var left = seconds % round;
        return left < 0 ? left + round : left;
    }

    /// <summary>The time shown so far into a round: on its way back in the second half of one back and forth.</summary>
    public static float TimeShown(this LoopMode loop, float inRound, float length) => loop == LoopMode.PingPong && inRound > length ? length * 2 - inRound : inRound;
}

/// <summary>A key of a clip that sends a message as play passes its time: a footstep, the frame a swing hits. Its name
/// and text are kept by their numbers in <see cref="AnimationNames"/>.</summary>
public readonly record struct ClipEvent(float Time, int Name, float Number = 0, int Text = 0)
{
    public static ClipEvent Of(float time, string name, float number = 0, string text = "") =>
        new(time, AnimationNames.Intern(name), number, AnimationNames.Intern(text));

    public string NameText => AnimationNames.TextOf(Name);
    public string TextValue => AnimationNames.TextOf(Text);
}

/// <summary>What is told of each event a clip's play passes.</summary>
public interface IClipEventSink
{
    void Reached(in ClipEvent passed);
}

/// <summary>A named set of tracks, so many seconds long, played once or looped, with events at times of it.</summary>
public sealed class AnimationClip(string name)
{
    /// <summary>The most times that one step goes round for the events: a clip that is next to nothing long is passed more often than anyone can tell.</summary>
    private const int MostRounds = 100;

    public string Name { get; set; } = name;
    /// <summary>Seconds.</summary>
    public float Length { get; set; } = 1;
    public LoopMode Loop { get; set; }
    public List<AnimationTrack> Tracks { get; } = [];
    /// <summary>In the order of their times.</summary>
    public List<ClipEvent> Events { get; } = [];

    /// <summary>Where in the clip its play is <paramref name="seconds"/> after its start, as often as it has gone round by then: what a player shows that has played it for so long.</summary>
    public float TimeAt(float seconds) => Loop.TimeShown(Loop.InRound(seconds, Length), Length);

    /// <summary>Each event play passes going from <paramref name="from"/> to <paramref name="to"/> seconds of it, told
    /// to <paramref name="sink"/> in the order they are passed: both counted on from its start through every time it
    /// went round (twice its length a time back and forth), so a frame that goes round passes what is on either side.
    /// One at <paramref name="from"/> itself is passed only when <paramref name="fromIncluded"/>, as at its start;
    /// played backwards, <paramref name="to"/> is below <paramref name="from"/>.</summary>
    public void EventsPassed<TSink>(float from, float to, bool fromIncluded, ref TSink sink) where TSink : struct, IClipEventSink
    {
        var events = CollectionsMarshal.AsSpan(Events);
        if (events.Length == 0 || from == to || !(Length > 0)) return;
        var forwards = to > from;
        var (low, high) = forwards ? (from, to) : (to, from);
        if (Loop == LoopMode.None)
        {
            low = Math.Clamp(low, 0, Length);
            high = Math.Clamp(high, 0, Length);
        }
        var round = Loop == LoopMode.PingPong ? Length * 2 : Length;
        var first = Loop == LoopMode.None ? 0 : (int)MathF.Floor(low / round);
        var last = Loop == LoopMode.None ? 0 : (int)MathF.Floor(high / round);
        // Back and forth, each event is passed going there, then coming back: the second leg meets them last first.
        var legs = Loop == LoopMode.PingPong ? 2 : 1;
        for (var step = 0; step <= Math.Min((long)last - first, MostRounds); step++)
        {
            var lap = forwards ? first + step : last - step;
            for (var stepLeg = 0; stepLeg < legs; stepLeg++)
            {
                var back = (forwards ? stepLeg : legs - 1 - stepLeg) == 1;
                var ascending = forwards != back;
                for (var at = 0; at < events.Length; at++)
                {
                    ref readonly var passed = ref events[ascending ? at : events.Length - 1 - at];
                    var time = lap * round + (back ? round - passed.Time : passed.Time);
                    if (Passed(time, from, to, fromIncluded)) sink.Reached(passed);
                }
            }
        }
    }

    private static bool Passed(float time, float from, float to, bool fromIncluded) =>
        to > from ? (fromIncluded ? time >= from : time > from) && time <= to : (fromIncluded ? time <= from : time < from) && time >= to;

    /// <summary>The track of <paramref name="target"/>'s <paramref name="property"/>, or null.</summary>
    public AnimationTrack? TrackOf(string target, string property) => BoneTrackOf(target, "", property);

    /// <summary>The track of <paramref name="bone"/> of <paramref name="target"/>'s skeleton, or with no bone the
    /// target's property; null for none.</summary>
    public AnimationTrack? BoneTrackOf(string target, string bone, string property) =>
        Tracks.Find(track => track.Morph.Length == 0 && track.Humanoid.Length == 0 && track.Expression.Length == 0 &&
                             track.Target == target && track.Bone == bone && track.Property == property);

    /// <summary>The track of the weight of the morph called <paramref name="morph"/> of <paramref name="target"/>'s
    /// mesh, or null.</summary>
    public AnimationTrack? MorphTrackOf(string target, string morph) => Tracks.Find(track => track.Target == target && track.Morph == morph);

    /// <summary>The track of one of a person's bones, by VRM's name, of the avatar whose root is
    /// <paramref name="target"/>: its <c>rotation</c>, or the hips' <c>position</c>. Null for none.</summary>
    public AnimationTrack? HumanoidTrackOf(string target, string bone, string property) =>
        Tracks.Find(track => track.Target == target && track.Humanoid == bone && track.Property == property);

    /// <summary>The track of the weight of the expression <paramref name="expression"/> of the avatar whose root is
    /// <paramref name="target"/>, or null.</summary>
    public AnimationTrack? ExpressionTrackOf(string target, string expression) =>
        Tracks.Find(track => track.Target == target && track.Expression == expression);

    public AnimationTrack EnsureTrack(string target, string property) => EnsureBoneTrack(target, "", property);

    public AnimationTrack EnsureBoneTrack(string target, string bone, string property) =>
        BoneTrackOf(target, bone, property) ?? Added(new AnimationTrack(target, property) { Bone = bone });

    public AnimationTrack EnsureMorphTrack(string target, string morph) =>
        MorphTrackOf(target, morph) ?? Added(new AnimationTrack(target, TrackProperties.Weight) { Morph = morph });

    public AnimationTrack EnsureHumanoidTrack(string target, string bone, string property) =>
        HumanoidTrackOf(target, bone, property) ?? Added(new AnimationTrack(target, property) { Humanoid = bone });

    public AnimationTrack EnsureExpressionTrack(string target, string expression) =>
        ExpressionTrackOf(target, expression) ?? Added(new AnimationTrack(target, TrackProperties.Weight) { Expression = expression });

    public void RemoveTrack(int at) => Tracks.RemoveAt(at);

    private AnimationTrack Added(AnimationTrack track)
    {
        Tracks.Add(track);
        return track;
    }

    /// <summary>A copy, its tracks its own.</summary>
    public AnimationClip Copy()
    {
        var copy = new AnimationClip(Name) { Length = Length, Loop = Loop };
        foreach (var track in Tracks) copy.Tracks.Add(track.Copy());
        copy.Events.AddRange(Events);
        return copy;
    }
}

/// <summary>The properties a track of something other than a component names.</summary>
public static class TrackProperties
{
    public const string Weight = "weight";
    public const string Position = "position";
    public const string Rotation = "rotation";
    public const string Scale = "scale";

    /// <summary>The channel a bone's track names; false for none.</summary>
    public static bool TryChannel(string property, out BoneChannel channel)
    {
        channel = property == Rotation ? BoneChannel.Rotation : property == Scale ? BoneChannel.Scale : BoneChannel.Position;
        return property is Position or Rotation or Scale;
    }
}

/// <summary>One of a blend space's clips, and where it is played all the way: along the space's one axis, or across
/// its two.</summary>
public record struct BlendPoint(string Animation, Vector2 At);

/// <summary>Clips of a library played together, each as far as how near a player's blend is to its point; in step,
/// so their feet fall together.</summary>
public sealed class BlendSpace(string name)
{
    /// <summary>The most points a space plays from: those after are passed over.</summary>
    public const int MaxPoints = 32;

    public string Name { get; set; } = name;
    /// <summary>Along one axis, x, or across two.</summary>
    public int Axes { get; set; } = 1;
    public LoopMode Loop { get; set; } = LoopMode.Repeat;
    public List<BlendPoint> Points { get; } = [];

    /// <summary>How far each of its first <paramref name="weights"/>' length of points is played where the blend is
    /// <paramref name="at"/>, all together one: between the two nearest along one axis; across two by each point's
    /// gradient band. Past the last, the last all the way.</summary>
    public void WeightsAt(Vector2 at, Span<float> weights)
    {
        weights.Clear();
        var points = CollectionsMarshal.AsSpan(Points)[..weights.Length];
        if (points.Length == 0) return;
        if (Axes >= 2)
        {
            BandWeights(points, at, weights);
            return;
        }
        int below = -1, above = -1;
        for (var index = 0; index < points.Length; index++)
        {
            var place = points[index].At.X;
            if (place <= at.X && (below < 0 || place > points[below].At.X)) below = index;
            if (place >= at.X && (above < 0 || place < points[above].At.X)) above = index;
        }
        if (below < 0)
        {
            weights[above] = 1;
            return;
        }
        if (above < 0)
        {
            weights[below] = 1;
            return;
        }
        var span = points[above].At.X - points[below].At.X;
        if (below == above || !(span > 0))
        {
            weights[below] = 1;
            return;
        }
        var amount = (at.X - points[below].At.X) / span;
        weights[below] = 1 - amount;
        weights[above] += amount;
    }

    /// <summary>Gradient band weights: each point's the least, over every other point, of how far short of it the
    /// blend is on the way from this one to it; then all made one together. Exact at each point, smooth between.</summary>
    private static void BandWeights(ReadOnlySpan<BlendPoint> points, Vector2 at, Span<float> weights)
    {
        Span<Vector2> places = stackalloc Vector2[points.Length];
        for (var index = 0; index < points.Length; index++) places[index] = points[index].At;
        BandWeights(places, at, weights);
    }

    /// <summary>Gradient band weights of points at <paramref name="points"/>: see the other.</summary>
    internal static void BandWeights(ReadOnlySpan<Vector2> points, Vector2 at, Span<float> weights)
    {
        var total = 0f;
        for (var from = 0; from < points.Length; from++)
        {
            var least = 1f;
            for (var to = 0; to < points.Length; to++)
            {
                if (from == to) continue;
                var way = points[to] - points[from];
                var length = way.LengthSquared();
                if (!(length > 0)) continue;
                var gone = Vector2.Dot(at - points[from], way) / length;
                least = MathF.Min(least, Math.Clamp(1 - gone, 0, 1));
            }
            weights[from] = least;
            total += least;
        }
        if (total > 0)
        {
            foreach (ref var weight in weights) weight /= total;
            return;
        }
        var nearest = 0;
        var best = float.PositiveInfinity;
        for (var index = 0; index < points.Length; index++)
        {
            var distance = Vector2.DistanceSquared(points[index], at);
            if (distance < best)
            {
                best = distance;
                nearest = index;
            }
        }
        weights[nearest] = 1;
    }
}

/// <summary>A bone of a skeleton a mask names: the entity whose skeleton has it, by its path from the player's, and
/// the bone's name.</summary>
public record struct MaskBone(string Target, string Bone);

/// <summary>What a layer moves of what its player poses: a person's bones by VRM's names, a skeleton's bones, and
/// entities by their paths (their properties, morphs and an avatar's expressions), each with all below it unless
/// <see cref="Below"/> is off.</summary>
public sealed class AnimationMask(string name)
{
    public string Name { get; set; } = name;
    public List<string> Humanoid { get; } = [];
    public List<MaskBone> Bones { get; } = [];
    /// <summary>Entities by their paths from the player's: empty for its own.</summary>
    public List<string> Targets { get; } = [];
    /// <summary>Whether what hangs below each is in it too: a bone's bones, an entity's entities and their bones.</summary>
    public bool Below { get; set; } = true;
}

/// <summary>Play passed one of a clip's events: sent to the entity of the player or the animator that played it.</summary>
[Fluxion.Core.Messages.Message]
[GraphNode("The animation comes to a mark", "Animation", Icon = "flag", Words = "event reached marker step sound", IsCommon = true)]
public readonly record struct ClipEventReached(int Name, float Number, int Text)
{
    public string NameText => AnimationNames.TextOf(Name);
    public string TextValue => AnimationNames.TextOf(Text);
}
