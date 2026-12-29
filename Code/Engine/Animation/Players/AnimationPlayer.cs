// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Core.Messages;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Animation.Players;

/// <summary>What <see cref="AnimationPlayer.Play"/>, <see cref="AnimationPlayer.Stop"/> and
/// <see cref="AnimationPlayer.Seek"/> asked the players' pass for.</summary>
public enum PlayerRequest : byte { None, Play, Stop, Seek }

/// <summary>
/// Plays the clips and blend spaces of a library on its entity and the ones under it, each by its place in the
/// library, clips first. A track's target is found from the player's entity by its path; a player with
/// <see cref="Over"/> is a layer of the player there, its tracks found from that one's entity and its pose put on
/// that one's, the lowest <see cref="Order"/> first. A change from one clip to another fades over
/// <see cref="DefaultBlend"/> seconds, or what <see cref="Play"/> says. Each frame, before the game's systems, every
/// player moves on and every group whose pose changed is posed, on the job threads.
/// </summary>
[Component(Name = "AnimationPlayer", SnakeCaseFields = true)]
[GraphNode("Animation player", "Animation", Icon = "film", Words = "clip play")]
public struct AnimationPlayer
{
    /// <summary>No clip: <see cref="Play"/> with it goes on with what it played.</summary>
    public const short NoAnimation = -1;
    /// <summary>A clip asked for by a name its library has not.</summary>
    public const short UnknownAnimation = -2;
    /// <summary>Where <see cref="PlayBackwards"/> starts: the clip's end, known only once the pass finds it.</summary>
    public const float FromTheEnd = -1;
    /// <summary>A <see cref="Blend"/> that asks for <see cref="DefaultBlend"/>.</summary>
    public const float DefaultFade = -1;

    /// <summary>The clips it plays: an <c>.anim</c> library, or a model's <c>#animations</c>.</summary>
    public Handle<AnimationLibrary> Library;
    /// <summary>What it starts with the first time the game runs its entity; none for nothing.</summary>
    public short Autoplay = NoAnimation;
    /// <summary>Faster above one, slower below.</summary>
    public float Speed = 1;
    /// <summary>Held where it is while on.</summary>
    public bool Paused;
    /// <summary>What it plays, or played last.</summary>
    [Result] public short Current = NoAnimation;
    /// <summary>Whether it is playing now: the pass's.</summary>
    [Result] public bool Playing;
    /// <summary>Seconds into what it plays, in its own time: a blend space's go from nought to one.</summary>
    [Result] public float Position;
    [Browsable(false)] public PlayerRequest Request;
    [Browsable(false)] public short Wanted = NoAnimation;
    [Browsable(false)] public float From;
    /// <summary>What plays once what it plays has finished: <see cref="Queue"/>.</summary>
    [Result] public short Next = NoAnimation;
    /// <summary>Whether the pass has looked at it yet, and so at <see cref="Autoplay"/>.</summary>
    [Browsable(false)] public bool Started;
    /// <summary>Played from its end toward its start: <see cref="PlayBackwards"/>.</summary>
    [Result] public bool Backwards;
    /// <summary>How long a change from one clip to another fades, in seconds, where <see cref="Play"/> does not say;
    /// nought cuts straight to it.</summary>
    public float DefaultBlend;
    /// <summary>What <see cref="Play"/> asked the fade to take; below nought, <see cref="DefaultBlend"/>.</summary>
    [Browsable(false)] public float Blend = DefaultFade;
    /// <summary>While a change fades: what it played before, where in it it is, and how long the fade has gone and
    /// takes.</summary>
    [Browsable(false)] public short Fading = NoAnimation;
    [Browsable(false)] public float FadingPosition;
    [Browsable(false)] public float Fade;
    [Browsable(false)] public float FadeLength;
    /// <summary>Where in a blend space it plays: along its one axis, or across its two.</summary>
    public float BlendX;
    public float BlendY;
    /// <summary>The player this one is a layer of; none for one that poses its own.</summary>
    public EntityId Over;
    /// <summary>How far a layer shows over what is under it, from nought to one.</summary>
    public float Weight = 1;
    public LayerMode Mode;
    /// <summary>The mask of its library a layer moves only what is in, by its place; none for all it moves.</summary>
    public short Mask = NoAnimation;
    /// <summary>A layer's place among those over the same player: the lowest first, each over those before it.</summary>
    public int Order;
    /// <summary>Whether a layer showed at the last pass: what a change fades from.</summary>
    [Browsable(false)] public bool Shown;
    /// <summary>What it was last posed with, its blend, weight, mode, mask, what it plays over and its order, as one
    /// number: a change to any poses its group again though nothing plays. Nought before its first pass.</summary>
    [Browsable(false)] public ulong PosedLook;
    /// <summary>Whether what it plays started since it last moved on: an event at its start is passed as it moves off
    /// it.</summary>
    [Browsable(false)] public bool Fresh;

    public AnimationPlayer() { }

    /// <summary>A player of <paramref name="library"/>.</summary>
    public static AnimationPlayer Of(Handle<AnimationLibrary> library) => new() { Library = library };

    /// <summary>A layer over the player on <paramref name="over"/>, of <paramref name="library"/>.</summary>
    public static AnimationPlayer LayerOf(EntityId over, Handle<AnimationLibrary> library) => new() { Library = library, Over = over };

    /// <summary>Plays <paramref name="animation"/> from its start at the next pass, fading in over
    /// <paramref name="blend"/> seconds from what it plays; <see cref="DefaultBlend"/> where that is below nought.
    /// With <see cref="NoAnimation"/> what it played last goes on from where it was, after <see cref="Pause"/>.</summary>
    public void Play(short animation, float blend = DefaultFade)
    {
        Paused = false;
        Blend = blend;
        if (animation == NoAnimation)
        {
            if (Playing || Request == PlayerRequest.Play) return;
            Request = PlayerRequest.Play;
            Wanted = Current;
            From = Position;
            Playing = true;
            return;
        }
        Request = PlayerRequest.Play;
        Wanted = animation;
        From = 0;
        Backwards = false;
        Playing = true;
    }

    /// <summary>Plays <paramref name="animation"/> from its end toward its start, at the next pass.</summary>
    public void PlayBackwards(short animation)
    {
        Play(animation);
        From = FromTheEnd;
        Backwards = true;
    }

    /// <summary>Held where it is; <see cref="Play"/> with no clip goes on from there.</summary>
    public void Pause() => Paused = true;

    /// <summary>Whether it plays now: not stopped, finished or paused.</summary>
    public readonly bool IsPlaying => Playing && !Paused;

    /// <summary>Forgets what <see cref="Queue"/> asked for.</summary>
    public void ClearQueue() => Next = NoAnimation;

    /// <summary>Stops, back at the start, saying nothing.</summary>
    public void Stop()
    {
        Request = PlayerRequest.Stop;
        Playing = false;
    }

    /// <summary>To <paramref name="seconds"/> into what it plays, posed there at the next pass whether it plays or
    /// not.</summary>
    public void Seek(float seconds)
    {
        From = MathF.Max(seconds, 0);
        if (Request != PlayerRequest.Play) Request = PlayerRequest.Seek;
    }

    /// <summary>Plays <paramref name="animation"/> once what it plays has finished, at once when it plays nothing,
    /// fading in over <see cref="DefaultBlend"/>.</summary>
    public void Queue(short animation)
    {
        if (!Playing && Request != PlayerRequest.Play) Play(animation);
        else Next = animation;
    }

    /// <summary>Where in a blend space it plays.</summary>
    public void SetBlend(float x, float y = 0) => (BlendX, BlendY) = (x, y);

    /// <summary>What it is posed with but where it is in what it plays, as one number: never nought.</summary>
    internal readonly ulong Look() =>
        (ulong)(uint)HashCode.Combine(BlendX, BlendY, Weight, Mode, Mask, Over, Order) << 1 | 1;

    /// <summary>A player began a clip or space: from <see cref="AnimationPlayer.Play"/>, or the next of its queue.</summary>
    [GraphNode("An animation begins", "Animation", Icon = "film", Words = "started clip")]
    [Message] public readonly record struct AnimationStarted(short Animation);

    /// <summary>A player's clip that does not loop got to its end (its start, played backwards) and stopped there.</summary>
    [GraphNode("An animation is over", "Animation", Icon = "film", Words = "finished ended clip", IsCommon = true)]
    [Message] public readonly record struct AnimationFinished(short Animation);
}

