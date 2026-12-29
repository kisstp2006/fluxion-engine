// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;

namespace Fluxion.Animation.Players;

/// <summary>What graphs do with the <see cref="AnimationPlayer"/> of a thing: a C# script has the same on the component's handle.</summary>
[ScriptApi(Name = "Animation"), GraphNode("", "Animation", Icon = "film")]
public static class AnimationsOfThings
{
    /// <summary>Plays an animation of the thing's library from its start, faded in over <paramref name="fade"/> seconds; below nought as
    /// long as the player fades by itself.</summary>
    [GraphNode("Play an animation", Words = "clip start walk run move", IsCommon = true)]
    public static void PlayAnimation(this Entity thing, [GraphNode("Animation")] string name, float fade = AnimationPlayer.DefaultFade) => PlayerOf(thing).Play(name, fade);

    /// <summary>Plays an animation when the one that plays now is over.</summary>
    [GraphNode("Play an animation next", Words = "clip queue after then")]
    public static void PlayAnimationNext(this Entity thing, [GraphNode("Animation")] string name) => PlayerOf(thing).Queue(name);

    [GraphNode("Stop the animation", Words = "clip end halt")]
    public static void StopAnimation(this Entity thing) => PlayerOf(thing).Stop();

    /// <summary>Holds the animation where it is; playing none goes on with it.</summary>
    [GraphNode("Hold the animation", Words = "clip pause freeze")]
    public static void PauseAnimation(this Entity thing) => PlayerOf(thing).Pause();

    /// <summary>The name of what plays or played last; an empty one for nothing.</summary>
    [Pure, GraphNode("Animation that plays", Words = "clip current name")]
    public static string CurrentAnimation(this Entity thing) => PlayerOf(thing).CurrentName;

    private static Component<AnimationPlayer> PlayerOf(Entity thing) => thing.Get<AnimationPlayer>();
}
