// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Messages;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer2D;

/// <summary>A set of animations in the library: none is none. A scene names it by its <c>.frames</c> file's
/// <c>uid://</c>.</summary>
public struct SpriteFramesId : IEquatable<SpriteFramesId>, ISceneNamed<SpriteFramesId>
{
    public uint Index;

    public SpriteFramesId(uint index) => Index = index;

    public static SpriteFramesId None => default;
    public readonly bool IsNone => Index == 0;
    public readonly bool Equals(SpriteFramesId other) => Index == other.Index;
    public override readonly bool Equals(object? other) => other is SpriteFramesId id && Equals(id);
    public override readonly int GetHashCode() => (int)Index;
    public static bool operator ==(SpriteFramesId left, SpriteFramesId right) => left.Index == right.Index;
    public static bool operator !=(SpriteFramesId left, SpriteFramesId right) => left.Index != right.Index;

    static bool ISceneNamed<SpriteFramesId>.NamesAsset => true;

    static SpriteFramesId ISceneNamed<SpriteFramesId>.Read(SceneReader reader, ref Utf8JsonReader json, string key)
    {
        var asset = Graphics2D.AssetIn(reader, ref json, key);
        return asset.IsNone ? None : Graphics2D.Of(reader, key).SpriteFrames.LoadNamed(asset);
    }

    static void ISceneNamed<SpriteFramesId>.Write(SceneWriter writer, SpriteFramesId frames) =>
        writer.AssetValue(Graphics2D.Of(writer.World)?.SpriteFrames.AssetOf(frames) ?? AssetId.None);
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

    /// <summary>The point of the region, in its texels, that stands on the sprite's transform whatever size the frame has: figures of
    /// uneven sizes do not jump then. Without one it is the middle, or the corner, as <see cref="AnimatedSprite2D.Centered"/> says.</summary>
    public Vector2? Foot { get; init; }
}

/// <summary>A named run of frames at a speed in frames a second.</summary>
public sealed class SpriteAnimation(string name, float speed = SpriteAnimation.DefaultSpeed, AnimationLoop loop = AnimationLoop.Linear)
{
    public const float DefaultSpeed = 5;
    public string Name { get; } = name;
    public float Speed { get; set; } = speed;
    public AnimationLoop Loop { get; set; } = loop;
    public List<SpriteFrame> Frames { get; } = [];

    /// <summary>How long one pass through its frames takes; nought where it has none, or no speed.</summary>
    public float Seconds => MathF.Abs(Speed) is > 0 and < float.PositiveInfinity and var speed ? (float)(AllLengths() / speed) : 0;

    /// <summary>The frame it shows <paramref name="seconds"/> after its start, and how far through that one it is, from nought to one: what an <see cref="AnimatedSprite2D"/> shows
    /// that has played it for so long. Right when one frame ends, it is at the end of that one.</summary>
    public (int Frame, float Progress) At(float seconds)
    {
        // Counted in lengths of frames, as the speed is.
        var passed = (double)seconds * Math.Abs(Speed);
        if (Frames.Count == 0 || !(passed > 0) || !double.IsFinite(passed)) return (0, 0);
        var isBackwards = Speed < 0;
        var all = AllLengths();
        if (Loop == AnimationLoop.None) return isBackwards ? (0, 0) : FrameAfter(passed, isBackwards);
        if (Loop == AnimationLoop.Linear) return FrameAfter(IntoRound(passed, all), isBackwards);

        // Back and forth: once through all, then back without the last and forth without the first, as either end is shown once at a turn.
        var (first, last) = (Frames[0].Length, Frames[^1].Length);
        if (isBackwards) passed += first;
        if (passed <= all || Frames.Count == 1) return FrameAfter(passed, false);
        var back = all - last;
        var into = IntoRound(passed - all, back + all - first);
        return into <= back ? FrameAfter(last + into, true) : FrameAfter(first + into - back, false);
    }

    private static double IntoRound(double passed, double round) => passed % round is > 0 and var into ? into : round;

    private double AllLengths()
    {
        var all = 0.0;
        foreach (var frame in Frames) all += frame.Length;
        return all;
    }

    /// <summary>Where play is once so much has passed since the first frame's start, or backwards since the last one's end; the last it comes to where more has.</summary>
    private (int Frame, float Progress) FrameAfter(double passed, bool isBackwards)
    {
        for (var gone = 0; gone < Frames.Count; gone++)
        {
            var frame = isBackwards ? Frames.Count - 1 - gone : gone;
            var length = Frames[frame].Length;
            if (passed <= length) return (frame, (float)(isBackwards ? 1 - passed / length : passed / length));
            passed -= length;
        }
        return isBackwards ? (0, 0) : (Frames.Count - 1, 1);
    }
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
public sealed partial class SpriteFramesLibrary
{
    private readonly Textures2D _textures;
    private readonly GameFiles _files;
    private readonly List<SpriteFrames?> _held = [null];
    private readonly Dictionary<AssetId, SpriteFramesId> _byAsset = [];
    private readonly Dictionary<SpriteFramesId, AssetId> _assets = [];

    internal SpriteFramesLibrary(Textures2D textures, GameFiles files) => (_textures, _files) = (textures, files);

    /// <summary>The animations of a <c>.frames</c> file: read once, shared after that by every sprite that plays them.</summary>
    public SpriteFramesId Load(AssetId asset)
    {
        if (_byAsset.TryGetValue(asset, out var held)) return held;
        var path = _files.Assets.PathOf(asset) ?? throw new FileNotFoundException($"no sprite frames have the id {asset}");
        return Share(SpriteFramesFile.Read(_files.ReadBytes(path), path, _textures), asset);
    }

    /// <summary>Whether a scene that names the file needs its pictures decoded: not where it is held already.</summary>
    internal bool IsWantedAhead(string path) => !_files.Assets.TryFindId(path, out var asset) || !_byAsset.ContainsKey(asset);

    /// <summary>Writes the animations as a <c>.frames</c> file at <paramref name="path"/>, which takes one where the game
    /// may write: <c>user://</c>, or a project being edited.</summary>
    public void Save(SpriteFramesId frames, string path) =>
        _files.WriteBytes(path, SpriteFramesFile.Write(Get(frames) ?? throw new ArgumentException("no such sprite frames", nameof(frames)), _textures));

    /// <summary>The animations a scene names. A file that cannot be had is said once, plays nothing, and keeps its name
    /// for the scene to be saved with.</summary>
    internal SpriteFramesId LoadNamed(AssetId asset)
    {
        try
        {
            return Load(asset);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException or FormatException)
        {
            Log.Warning($"a scene's sprite frames cannot be had ({failed.Message}): they play nothing");
            return Share(new SpriteFrames(asset.ToString()), asset);
        }
    }

    private SpriteFramesId Share(SpriteFrames frames, AssetId asset)
    {
        var made = Add(frames);
        _assets[made] = asset;
        return _byAsset[asset] = made;
    }

    /// <summary>The asset the animations were read from: none for those made in code.</summary>
    public AssetId AssetOf(SpriteFramesId frames) => _assets.GetValueOrDefault(frames);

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

/// <summary>Plays an animation of its <see cref="SpriteFrames"/> in the <see cref="Sprite2D"/> beside it, writing the
/// sprite's texture, region, mirroring, size and pivot every frame; its tint, layer, order and blend stay the
/// sprite's. Played at <see cref="Speed"/> times the animation's speed, backwards below nought.</summary>
[Component(Name = "AnimatedSprite2D", SnakeCaseFields = true)]
[GraphNode("Animated sprite", "Animation", Icon = "film", Words = "frames flipbook")]
public struct AnimatedSprite2D
{
    /// <summary>No animation.</summary>
    public const short NoAnimation = -1;

    public SpriteFramesId SpriteFrames;
    /// <summary>The animation's place among its frames' animations.</summary>
    public short Animation;
    /// <summary>What it plays by itself when the game first runs it; none plays nothing.</summary>
    public short Autoplay = NoAnimation;
    /// <summary>Its middle on the transform, rather than its top left corner; a frame with a <see cref="SpriteFrame.Foot"/> stands on that.</summary>
    public bool Centered = true;
    /// <summary>Moves the picture from where <see cref="Centered"/> puts it, in texels.</summary>
    public Vector2 Offset;
    [SavedAs("flip_h")] public bool FlipX;
    [SavedAs("flip_v")] public bool FlipY;
    public int Frame;
    /// <summary>How far through the frame it is, from nought to one.</summary>
    public float FrameProgress;
    [SavedAs("speed_scale")] public float Speed = 1;
    public bool Playing;
    /// <summary><see cref="Play"/>'s own speed, turned round by a ping-pong.</summary>
    [Browsable(false)] public float CustomSpeed = 1;
    /// <summary>Whether its autoplay is behind it: started, or passed over for what the game played first.</summary>
    [Browsable(false)] public bool Started;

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
        Started = true;
        CustomSpeed = customSpeed;
        if (wanted != Animation)
        {
            Animation = wanted;
            if (fromEnd) (Frame, FrameProgress) = (Math.Max(frameCount - 1, 0), 1);
            else (Frame, FrameProgress) = (0, 0);
            return;
        }
        var backwards = float.IsNegative(Speed * CustomSpeed);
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

    /// <summary><see cref="Speed"/> times <see cref="Play"/>'s speed while it plays, nought while it does not.</summary>
    public readonly float PlayingSpeed => Playing ? Speed * CustomSpeed : 0;

    /// <summary>An animation of an <see cref="AnimatedSprite2D"/> reached its end with no loop.</summary>
    [GraphNode("The sprite's animation is over", "Animation", Icon = "film", Words = "finished ended frames", IsCommon = true)]
    [Message] public readonly record struct Finished;

    /// <summary>An animation of an <see cref="AnimatedSprite2D"/> went round again.</summary>
    [GraphNode("The sprite's animation goes round again", "Animation", Icon = "film", Words = "looped frames")]
    [Message] public readonly record struct Looped;

    /// <summary>An <see cref="AnimatedSprite2D"/> moved on to another frame.</summary>
    [GraphNode("The sprite moves on to another picture", "Animation", Icon = "film", Words = "frame changed step sound")]
    [Message] public readonly record struct FrameChanged;
}

/// <summary>An animated sprite's operations by the names of its animations, on the component's handle.
/// <code>
/// var hero = entity.Get&lt;AnimatedSprite2D&gt;();
/// hero.Play("run");
/// </code></summary>
public static class AnimatedSprite2DComponents
{
    private static SpriteFrames? FramesOf(Component<AnimatedSprite2D> sprite) =>
        Graphics2D.Of(sprite.Entity.World)?.SpriteFrames.Get(sprite.Value.SpriteFrames);

    extension(Component<AnimatedSprite2D> sprite)
    {
        /// <summary>Plays the animation called <paramref name="name"/> at <paramref name="speed"/> times its speed,
        /// backwards below nought, from its last frame with <paramref name="fromEnd"/>; one it plays already goes on.
        /// A name its frames have not throws.</summary>
        public void Play(string name, float speed = 1, bool fromEnd = false)
        {
            var frames = FramesOf(sprite);
            var place = frames?.IndexOf(name) ?? -1;
            if (place < 0) throw new KeyNotFoundException($"the sprite has no animation called {name}");
            sprite.Value.Play((short)place, speed, fromEnd, frames!.Animations[place].Frames.Count);
        }

        /// <summary>Goes on with the animation it has, from the frame it is on.</summary>
        public void Resume() => sprite.Value.Playing = !sprite.Value.SpriteFrames.IsNone;

        public void Pause() => sprite.Value.Pause();

        /// <summary>Stops, on the first frame.</summary>
        public void Stop() => sprite.Value.Stop();

        public bool IsPlaying => sprite.Value.Playing;

        /// <summary>The animation it has, by its name: empty for none.</summary>
        public string CurrentName => FramesOf(sprite)?.At(sprite.Value.Animation)?.Name ?? "";
    }
}

/// <summary>Plays the sprite animations, before the game's frame and before the animations that set a sprite's own.</summary>
[RunIn(Phase.Update, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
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
        var running = new RunningEntities(World);
        foreach (var chunk in World.Entities.Query<AnimatedSprite2D>())
        {
            var sprites = chunk.Column<AnimatedSprite2D>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < sprites.Length; row++)
            {
                ref var sprite = ref sprites[row];
                var delta = running.Has(entities[row]) ? Time.Delta : 0;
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
            if (said == SaidFinished) World.Messages.Send(entity, new AnimatedSprite2D.Finished());
            else if (said == SaidLooped) World.Messages.Send(entity, new AnimatedSprite2D.Looped());
            else World.Messages.Send(entity, new AnimatedSprite2D.FrameChanged());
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
            var speed = (double)animation.Speed * sprite.Speed * sprite.CustomSpeed;
            if (speed == 0 || !double.IsFinite(speed)) return;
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
                PlayOn(ref sprite, 1 - (double)sprite.FrameProgress, 1);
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
                PlayOn(ref sprite, sprite.FrameProgress, 0);
            }

            // Through the frame that is shown now, which may last longer than the one before it: to its end, exactly, where the time is enough.
            void PlayOn(ref AnimatedSprite2D now, double left, float end)
            {
                var pace = Math.Abs(speed) / frames[Math.Clamp(now.Frame, 0, last)].Length;
                var needed = left / pace;
                now.FrameProgress = needed <= remaining ? end : (float)(now.FrameProgress + Math.Sign(speed) * remaining * pace);
                remaining = Math.Max(remaining - needed, 0);
            }
        }
    }
}

/// <summary>Writes each animated sprite's frame into its <see cref="Sprite2D"/>, after the game's frame.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineLast, Pause = PauseBehavior.Always)]
[RunsStill]
public sealed class ShowAnimatedSprites2D : GameSystem
{
    private Scene2D _scene = null!;

    protected override void OnAdded() => _scene = World.ModuleOrAdd<Scene2D>();

    protected override void Update()
    {
        if (_scene.Library is not { } library) return;
        foreach (var chunk in World.Entities.Query<AnimatedSprite2D, Sprite2D>())
        {
            var animated = chunk.Column<AnimatedSprite2D>(0);
            var drawn = chunk.Column<Sprite2D>(1);
            for (var row = 0; row < animated.Length; row++)
            {
                ref readonly var sprite = ref animated[row];
                ref var shown = ref drawn[row];
                var animation = library.SpriteFrames.Get(sprite.SpriteFrames)?.At(sprite.Animation);
                if (animation is not { Frames.Count: > 0 })
                {
                    shown.Texture = TextureId.None;
                    shown.Region = new Region(0, 0, 0, 0);
                    shown.Width = shown.Height = 0;
                    continue;
                }
                // Another animation may have been given it since, which has fewer.
                var frame = animation.Frames[Math.Clamp(sprite.Frame, 0, animation.Frames.Count - 1)];
                var (textureWidth, textureHeight) = library.Textures.SizeOf(frame.Texture);
                var width = frame.Width > 0 ? frame.Width : textureWidth;
                var height = frame.Height > 0 ? frame.Height : textureHeight;
                shown.Texture = frame.Texture;
                shown.Region = Region.FromPixels(frame.Width > 0 ? frame.X : 0, frame.Height > 0 ? frame.Y : 0, width, height, textureWidth, textureHeight);
                shown.FlipX = sprite.FlipX;
                shown.FlipY = sprite.FlipY;
                shown.Width = width;
                shown.Height = height;
                var middle = sprite.Centered ? 0.5f : 0;
                var pivot = frame.Foot is { } foot && width > 0 && height > 0
                    ? new Vector2((sprite.FlipX ? width - foot.X : foot.X) / width, (sprite.FlipY ? height - foot.Y : foot.Y) / height) : new Vector2(middle);
                shown.PivotX = width > 0 ? pivot.X - sprite.Offset.X / width : middle;
                shown.PivotY = height > 0 ? pivot.Y - sprite.Offset.Y / height : middle;
            }
        }
    }
}
