// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer2D;

/// <summary>A set of animations in the library: none is none.</summary>
public struct SpriteFramesId : IEquatable<SpriteFramesId>
{
    public uint Index;

    public SpriteFramesId(uint index) => Index = index;

    public static SpriteFramesId None => default;
    public readonly bool IsNone => Index == 0;
    public readonly bool Equals(SpriteFramesId other) => Index == other.Index;
    public override readonly bool Equals(object? other) => other is SpriteFramesId id && Equals(id);
    public override readonly int GetHashCode() => (int)Index;
}

/// <summary>What an animation does after its last frame.</summary>
public enum AnimationLoop : byte
{
    /// <summary>Back to the first.</summary>
    Linear,
    /// <summary>Back through them the other way.</summary>
    PingPong,
    /// <summary>Stays on the last and stops.</summary>
    None,
}

/// <summary>One frame: a region of a texture in texels, a nought size for the whole texture, shown for
/// <see cref="Duration"/> frames of its animation's speed.</summary>
public readonly record struct SpriteFrame(TextureId Texture, float X, float Y, float Width, float Height, float Duration = 1)
{
    /// <summary>How long it shows; a duration that is not a positive number is one.</summary>
    public float Length => Duration > 0 && float.IsFinite(Duration) ? Duration : 1;
}

/// <summary>A named run of frames at a speed in frames a second.</summary>
public sealed class SpriteAnimation(string name, float speed = SpriteAnimation.DefaultSpeed, AnimationLoop loop = AnimationLoop.Linear)
{
    public const float DefaultSpeed = 5;
    public string Name { get; } = name;
    public float Speed { get; set; } = speed;
    public AnimationLoop Loop { get; set; } = loop;
    public List<SpriteFrame> Frames { get; } = [];
}

/// <summary>An animation of cells of a grid, counted across and then down.</summary>
public readonly record struct GridAnimation(string Name, uint[] Cells, float Speed = SpriteAnimation.DefaultSpeed, AnimationLoop Loop = AnimationLoop.Linear);

/// <summary>Animations that share a source: what an <see cref="AnimatedSprite2D"/> plays.</summary>
public sealed class SpriteFrames(string source)
{
    public string Source { get; } = source;
    public List<SpriteAnimation> Animations { get; } = [];

    /// <summary>Its place among <see cref="Animations"/>, -1 for none of that name.</summary>
    public int IndexOf(string name) => Animations.FindIndex(animation => animation.Name == name);

    public SpriteAnimation? At(int index) => (uint)index < (uint)Animations.Count ? Animations[index] : null;
}

/// <summary>The 2D world's sprite frames.</summary>
public sealed class SpriteFramesLibrary
{
    private readonly Textures2D _textures;
    private readonly List<SpriteFrames?> _held = [null];

    internal SpriteFramesLibrary(Textures2D textures) => _textures = textures;

    public SpriteFramesId Add(SpriteFrames frames)
    {
        _held.Add(frames);
        return new((uint)(_held.Count - 1));
    }

    public SpriteFrames? Get(SpriteFramesId frames) => frames.Index < (uint)_held.Count ? _held[(int)frames.Index] : null;

    /// <summary>Animations of the cells of <paramref name="sheet"/>, cut into a grid <paramref name="columns"/> by
    /// <paramref name="rows"/>.</summary>
    public SpriteFramesId AddGrid(string source, TextureId sheet, uint columns, uint rows, params ReadOnlySpan<GridAnimation> animations)
    {
        var (width, height) = _textures.SizeOf(sheet);
        var across = Math.Max(columns, 1);
        var down = Math.Max(rows, 1);
        var cellWidth = (float)width / across;
        var cellHeight = (float)height / down;
        var frames = new SpriteFrames(source);
        foreach (var grid in animations)
        {
            var animation = new SpriteAnimation(grid.Name, grid.Speed, grid.Loop);
            foreach (var cell in grid.Cells)
                animation.Frames.Add(new SpriteFrame(sheet, cell % across * cellWidth, cell / across % down * cellHeight, cellWidth, cellHeight));
            frames.Animations.Add(animation);
        }
        return Add(frames);
    }
}

/// <summary>Plays an animation of its <see cref="SpriteFrames"/> in the <see cref="Sprite"/> beside it, writing the
/// sprite's texture, region, mirroring, size and pivot every frame; its tint, layer, order and blend stay the
/// sprite's. Played at <see cref="SpeedScale"/> times the animation's speed, backwards below nought.</summary>
[Component(Name = "AnimatedSprite2D", SnakeCaseFields = true)]
public struct AnimatedSprite2D
{
    /// <summary>No animation.</summary>
    public const short NoAnimation = -1;

    public SpriteFramesId SpriteFrames;
    /// <summary>The animation's place among its frames' animations.</summary>
    public short Animation;
    /// <summary>What it plays by itself when the game first runs it; none plays nothing.</summary>
    public short Autoplay = NoAnimation;
    /// <summary>Its middle on the transform, rather than its top left corner.</summary>
    public bool Centered = true;
    /// <summary>Moves the picture from where <see cref="Centered"/> puts it, in texels.</summary>
    public Vector2 Offset;
    public bool FlipH, FlipV;
    public int Frame;
    /// <summary>How far through the frame it is, from nought to one.</summary>
    public float FrameProgress;
    public float SpeedScale = 1;
    public bool Playing;
    /// <summary><see cref="Play"/>'s own speed, turned round by a ping-pong.</summary>
    public float CustomSpeed = 1;
    /// <summary>Whether its autoplay has been started.</summary>
    public bool Started;

    public AnimatedSprite2D() { }

    /// <summary>One that plays <paramref name="animation"/> of <paramref name="frames"/> once the game runs it.</summary>
    public static AnimatedSprite2D Autoplaying(SpriteFramesId frames, short animation) =>
        new() { SpriteFrames = frames, Animation = animation, Autoplay = animation };

    /// <summary>Plays <paramref name="animation"/>, or the one it has for <see cref="NoAnimation"/>, at
    /// <paramref name="customSpeed"/> times its speed, from its end with <paramref name="fromEnd"/>.</summary>
    public void Play(short animation = NoAnimation, float customSpeed = 1, bool fromEnd = false, int frameCount = -1)
    {
        if (SpriteFrames.IsNone) return;
        var wanted = animation == NoAnimation ? Animation : animation;
        Playing = true;
        CustomSpeed = customSpeed;
        if (wanted != Animation)
        {
            Animation = wanted;
            if (fromEnd) (Frame, FrameProgress) = (Math.Max(frameCount - 1, 0), 1);
            else (Frame, FrameProgress) = (0, 0);
            return;
        }
        var backwards = float.IsNegative(SpeedScale * CustomSpeed);
        if (fromEnd && backwards && Frame == 0 && FrameProgress <= 0) (Frame, FrameProgress) = (Math.Max(frameCount - 1, 0), 1);
        else if (!fromEnd && !backwards && frameCount >= 0 && Frame == Math.Max(frameCount - 1, 0) && FrameProgress >= 1) (Frame, FrameProgress) = (0, 0);
    }

    public void Pause() => Playing = false;

    public void Stop()
    {
        Playing = false;
        CustomSpeed = 1;
        (Frame, FrameProgress) = (0, 0);
    }

    /// <summary><see cref="SpeedScale"/> times <see cref="Play"/>'s speed while it plays, nought while it does not.</summary>
    public readonly float PlayingSpeed => Playing ? SpeedScale * CustomSpeed : 0;
}

/// <summary>An animation of an <see cref="AnimatedSprite2D"/> reached its end with no loop.</summary>
public readonly record struct AnimationFinished;

/// <summary>An animation of an <see cref="AnimatedSprite2D"/> went round again.</summary>
public readonly record struct AnimationLooped;

/// <summary>An <see cref="AnimatedSprite2D"/> moved on to another frame.</summary>
public readonly record struct FrameChanged;

/// <summary>Plays the sprite animations, before the game's frame and before the animations that set a sprite's own.</summary>
[RunIn(Phase.Update, Band = SystemBand.EngineFirst)]
[RunBefore(typeof(AnimatingSystem))]
public sealed class AnimateSprites2D : GameSystem
{
    private Scene2D _scene = null!;
    private readonly List<(EntityId Entity, byte Said)> _said = [];
    private const byte SaidFinished = 0, SaidLooped = 1, SaidFrame = 2;

    protected override void OnAdded() => _scene = World.ModuleOrAdd<Scene2D>();

    protected override void Update()
    {
        if (_scene.Library is not { } library) return;
        var delta = Time.Delta;
        foreach (var chunk in World.Entities.Query<AnimatedSprite2D>())
        {
            var sprites = chunk.Column<AnimatedSprite2D>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < sprites.Length; row++)
            {
                ref var sprite = ref sprites[row];
                var animation = library.SpriteFrames.Get(sprite.SpriteFrames)?.At(sprite.Animation);
                var count = animation?.Frames.Count ?? -1;
                if (count >= 0 && sprite.Frame > Math.Max(count - 1, 0)) sprite.Frame = Math.Max(count - 1, 0);
                if (!sprite.Started && delta > 0)
                {
                    sprite.Started = true;
                    if (sprite.Autoplay != AnimatedSprite2D.NoAnimation && library.SpriteFrames.Get(sprite.SpriteFrames)?.At(sprite.Autoplay) is { } autoplay)
                    {
                        sprite.Play(sprite.Autoplay, 1, false, autoplay.Frames.Count);
                        animation = autoplay;
                        count = autoplay.Frames.Count;
                    }
                }
                if (count == 0) sprite.Playing = false;
                if (sprite.Playing && animation is not null && delta > 0) Advance(entities[row], ref sprite, animation, delta);
            }
        }
        foreach (var (entity, said) in _said)
        {
            if (said == SaidFinished) World.Messages.Send(entity, new AnimationFinished());
            else if (said == SaidLooped) World.Messages.Send(entity, new AnimationLooped());
            else World.Messages.Send(entity, new FrameChanged());
        }
        _said.Clear();
    }

    private void Advance(EntityId entity, ref AnimatedSprite2D sprite, SpriteAnimation animation, float delta)
    {
        var frames = animation.Frames;
        var count = frames.Count;
        if (count == 0) return;
        var last = count - 1;
        double remaining = delta;
        for (var steps = 0; remaining > 0; steps++)
        {
            if (steps > count) return;
            var shown = frames[Math.Clamp(sprite.Frame, 0, last)];
            var speed = (double)animation.Speed * sprite.SpeedScale * sprite.CustomSpeed / shown.Length;
            if (speed == 0 || !double.IsFinite(speed)) return;
            var pace = Math.Abs(speed);
            if (!double.IsNegative(speed))
            {
                if (sprite.FrameProgress >= 1)
                {
                    if (sprite.Frame >= last)
                    {
                        switch (animation.Loop)
                        {
                            case AnimationLoop.Linear:
                                sprite.Frame = 0;
                                _said.Add((entity, SaidLooped));
                                break;
                            case AnimationLoop.PingPong:
                                sprite.CustomSpeed = -sprite.CustomSpeed;
                                sprite.FrameProgress = 0;
                                _said.Add((entity, SaidLooped));
                                continue;
                            default:
                                sprite.Frame = last;
                                sprite.Pause();
                                _said.Add((entity, SaidFinished));
                                return;
                        }
                    }
                    else sprite.Frame++;
                    sprite.FrameProgress = 0;
                    _said.Add((entity, SaidFrame));
                }
                var taken = Math.Min((1 - (double)sprite.FrameProgress) / pace, remaining);
                sprite.FrameProgress = (float)(sprite.FrameProgress + taken * pace);
                remaining -= taken;
            }
            else
            {
                if (sprite.FrameProgress <= 0)
                {
                    if (sprite.Frame <= 0)
                    {
                        switch (animation.Loop)
                        {
                            case AnimationLoop.Linear:
                                sprite.Frame = last;
                                _said.Add((entity, SaidLooped));
                                break;
                            case AnimationLoop.PingPong:
                                sprite.CustomSpeed = -sprite.CustomSpeed;
                                sprite.FrameProgress = 1;
                                _said.Add((entity, SaidLooped));
                                continue;
                            default:
                                sprite.Frame = 0;
                                sprite.Pause();
                                _said.Add((entity, SaidFinished));
                                return;
                        }
                    }
                    else sprite.Frame--;
                    sprite.FrameProgress = 1;
                    _said.Add((entity, SaidFrame));
                }
                var taken = Math.Min(sprite.FrameProgress / pace, remaining);
                sprite.FrameProgress = (float)(sprite.FrameProgress - taken * pace);
                remaining -= taken;
            }
        }
    }
}

/// <summary>Writes each animated sprite's frame into its <see cref="Sprite"/>, after the game's frame.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineLast)]
public sealed class ShowAnimatedSprites2D : GameSystem
{
    private Scene2D _scene = null!;

    protected override void OnAdded() => _scene = World.ModuleOrAdd<Scene2D>();

    protected override void Update()
    {
        if (_scene.Library is not { } library) return;
        foreach (var chunk in World.Entities.Query<AnimatedSprite2D, Sprite>())
        {
            var animated = chunk.Column<AnimatedSprite2D>(0);
            var drawn = chunk.Column<Sprite>(1);
            for (var row = 0; row < animated.Length; row++)
            {
                ref readonly var sprite = ref animated[row];
                ref var shown = ref drawn[row];
                var animation = library.SpriteFrames.Get(sprite.SpriteFrames)?.At(sprite.Animation);
                if (animation is null || (uint)sprite.Frame >= (uint)animation.Frames.Count)
                {
                    shown.Texture = TextureId.None;
                    shown.Region = new Region(0, 0, 0, 0);
                    shown.Width = shown.Height = 0;
                    continue;
                }
                var frame = animation.Frames[sprite.Frame];
                var (textureWidth, textureHeight) = library.Textures.SizeOf(frame.Texture);
                var width = frame.Width > 0 ? frame.Width : textureWidth;
                var height = frame.Height > 0 ? frame.Height : textureHeight;
                shown.Texture = frame.Texture;
                shown.Region = Region.FromPixels(frame.Width > 0 ? frame.X : 0, frame.Height > 0 ? frame.Y : 0, width, height, textureWidth, textureHeight);
                shown.FlipH = sprite.FlipH;
                shown.FlipV = sprite.FlipV;
                shown.Width = width;
                shown.Height = height;
                var middle = sprite.Centered ? 0.5f : 0;
                shown.PivotX = width > 0 ? middle - sprite.Offset.X / width : middle;
                shown.PivotY = height > 0 ? middle - sprite.Offset.Y / height : middle;
            }
        }
    }
}
