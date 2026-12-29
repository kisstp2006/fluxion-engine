// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;

namespace Fluxion.Renderer2D;

/// <summary>What graphs do with the <see cref="AnimatedSprite2D"/> of a thing: a C# script has the same on the component's handle.</summary>
[ScriptApi(Name = "Sprites"), GraphNode("", "Animation", Icon = "picture")]
public static class SpritesOfThings
{
    /// <summary>Plays an animation of the sprite, <paramref name="speed"/> times as fast, backwards below nought. One that it plays already goes on.</summary>
    [GraphNode("Play a sprite's animation", Words = "frames flipbook walk run start", IsCommon = true)]
    public static void PlaySprite(this Entity thing, [GraphNode("Animation")] string name, float speed = 1) => SpriteOf(thing).Play(name, speed);

    /// <summary>Stops, on the first frame.</summary>
    [GraphNode("Stop a sprite's animation", Words = "frames flipbook halt")]
    public static void StopSprite(this Entity thing) => SpriteOf(thing).Stop();

    /// <summary>The name of the animation it has; an empty one for none.</summary>
    [Pure, GraphNode("Sprite's animation", Words = "frames current name")]
    public static string SpriteAnimation(this Entity thing) => SpriteOf(thing).CurrentName;

    private static Component<AnimatedSprite2D> SpriteOf(Entity thing) => thing.Get<AnimatedSprite2D>();
}
