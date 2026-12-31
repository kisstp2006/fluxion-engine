// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Renderer2D;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Shows a track's sprite animations at the times of the timeline, in place of what the sprite plays by itself, which waits meanwhile.</summary>
internal sealed class SpritePlaying : TrackPlaying
{
    /// <summary>What of an animated sprite the track writes.</summary>
    private readonly record struct Shown(short Animation, int Frame, float Progress, bool IsPlaying, bool HasStarted)
    {
        public static Shown Of(in AnimatedSprite2D sprite) => new(sprite.Animation, sprite.Frame, sprite.FrameProgress, sprite.Playing, sprite.Started);

        public void Give(ref AnimatedSprite2D sprite) =>
            (sprite.Animation, sprite.Frame, sprite.FrameProgress, sprite.Playing, sprite.Started) = (Animation, Frame, Progress, IsPlaying, HasStarted);
    }

    private readonly GameWorld _world;
    private readonly EntityId _entity;
    private readonly SpriteTrack _track;
    private readonly Graphics2D _graphics;
    private readonly SpriteFrames _frames;
    private readonly SpriteFramesId _framesId;
    /// <summary>Each block's animation, by its place among the frames', or none.</summary>
    private readonly short[] _animations;
    /// <summary>The sprite's picture, which a still world makes of the animated one: given back with it.</summary>
    private Sprite2D? _picture;
    private readonly bool _isStill;
    private Shown _under, _laid;
    private bool _isLaid;

    private SpritePlaying(TrackBinder binder, SpriteTrack track, Graphics2D graphics, SpriteFramesId framesId, SpriteFrames frames)
    {
        (_world, _entity, _isStill, _track, _graphics, _framesId, _frames) = (binder.World, binder.Entity, binder.IsStill, track, graphics, framesId, frames);
        _animations = [.. track.Blocks.Select(block => (short)frames.IndexOf(block.Animation))];
    }

    public static TrackPlaying? Of(SpriteTrack track, TrackBinder binder)
    {
        if (track.Blocks.Count == 0) return binder.Refuse("the track has no animations");
        if (!binder.Application.Plugins.TryGetService<Graphics2D>(out var graphics)) return binder.Refuse("the Renderer2D plugin is not enabled");
        ref var sprite = ref binder.World.Entities.FindEvenDisabled<AnimatedSprite2D>(binder.Entity);
        if (Unsafe.IsNullRef(ref sprite)) return binder.Refuse("the entity has no AnimatedSprite2D component");
        if (graphics.SpriteFrames.Get(sprite.SpriteFrames) is not { } frames) return binder.Refuse("the sprite has no loaded frames");
        var made = new SpritePlaying(binder, track, graphics, sprite.SpriteFrames, frames);
        var missing = Array.IndexOf(made._animations, AnimatedSprite2D.NoAnimation);
        if (missing >= 0) binder.Refuse($"the sprite has no animation '{track.Blocks[missing].Animation}'");
        return made;
    }

    private ref AnimatedSprite2D Sprite => ref _world.Entities.FindEvenDisabled<AnimatedSprite2D>(_entity);

    public override bool StillFits
    {
        get
        {
            ref var sprite = ref Sprite;
            return !Unsafe.IsNullRef(ref sprite) && sprite.SpriteFrames == _framesId && _graphics.SpriteFrames.Get(_framesId) == _frames;
        }
    }

    public override bool CanMove(IReadOnlySet<EntityId> things, bool hasBones) => false;

    public override void Lay(in TimelineMoment moment)
    {
        ref var sprite = ref Sprite;
        if (Unsafe.IsNullRef(ref sprite) || FindShown(moment.Time) is not { } shown) return;
        _under = Shown.Of(sprite);
        shown.Give(ref sprite);
        (_laid, _isLaid) = (shown, true);
        if (!_isStill) return;
        ref var picture = ref _world.Entities.FindEvenDisabled<Sprite2D>(_entity);
        if (!Unsafe.IsNullRef(ref picture)) _picture = picture;
    }

    /// <summary>What the last block that has begun and is not over shows; null for none.</summary>
    private Shown? FindShown(float time)
    {
        for (var at = _animations.Length - 1; at >= 0; at--)
        {
            var block = _track.Blocks[at];
            if (time < block.At || _frames.At(_animations[at]) is not { } animation) continue;
            if (time > block.At + block.LengthOf(animation.Seconds)) continue;
            var (frame, progress) = animation.At(block.Inside(time));
            return new Shown(_animations[at], frame, progress, IsPlaying: false, HasStarted: true);
        }
        return null;
    }

    public override void Lift()
    {
        if (!_isLaid) return;
        _isLaid = false;
        ref var sprite = ref Sprite;
        if (!Unsafe.IsNullRef(ref sprite) && Shown.Of(sprite) == _laid) _under.Give(ref sprite);
        if (_picture is not { } before) return;
        _picture = null;
        ref var picture = ref _world.Entities.FindEvenDisabled<Sprite2D>(_entity);
        if (!Unsafe.IsNullRef(ref picture)) picture = before;
    }

    public override string? ValueOf(EntityId entity, string part, string field) =>
        _isLaid && entity == _entity && part == "AnimatedSprite2D" && field is "animation" or "frame" or "frame_progress" or "playing" ? "" : null;

    public override void Leave() => (_isLaid, _picture) = (false, null);
}
