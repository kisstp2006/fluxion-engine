// SPDX-License-Identifier: MIT OR Apache-2.0
// Textures, animation and things attached to other things.
//
// Arrow keys, WASD or a controller's left stick steer the one with the ring round it, or hold the left mouse button
// where it should go; the rest wander. Drag with the right mouse button to look around. F11 fills the screen, Escape
// leaves.
//
// A sprite sheet is one texture and a Region: every creature, eye and shadow comes out of one PNG, so the frame is
// one draw however many there are. An AnimatedSprite2D plays cells of the sheet and writes them into the Sprite
// beside it. A parent is how one thing rides on another: each creature is a body, two eyes, a shadow and a name, and
// only the body is moved. The line in the corner is a child of the camera, which is what a heads-up display is here.
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Platform;
using Fluxion.Renderer2D;

namespace Fluxion.Samples.Creatures;

internal static class Rules
{
    public const float FieldWidth = 640, FieldHeight = 360;
    /// <summary>How many wander about; all of them, and all that hangs off them, are one draw.</summary>
    public const int Herd = 14;
    public const float WalkSpeed = 70, PlayerSpeed = 140;
    /// <summary>How near the edge of the field a creature comes before it turns back.</summary>
    public const float Edge = 20;
    /// <summary>Where a creature may start, in from the field's edge.</summary>
    public const float SpawnInset = 40;
    /// <summary>How far the view may be dragged from the player.</summary>
    public const float PeekReach = 180;
    /// <summary>How much of the field the camera shows across and down.</summary>
    public const float ViewShare = 0.7f;
    /// <summary>How close the pointer's place is before the player stops walking to it.</summary>
    public const float Arrived = 4;
    /// <summary>How fast a let-go drag drifts back.</summary>
    public const float Settle = 4;
    /// <summary>How far a creature leans into its walk.</summary>
    public const float Lean = 0.25f;
    public const float TurnClock = 0.7f, TurnShortest = 1.5f, TurnSpread = 2;
    public const short GroundLayer = -100, ShadowLayer = -2, RingLayer = -1, EyeLayer = 1, NameLayer = 2, HeadingLayer = 50;
    public const float RingSize = 46, ShadowWidth = 30, ShadowHeight = 12, ShadowDrop = 15, EyeSize = 9, EyeSpread = 7, EyeRise = 4, NameRise = 32;
    public const float NameSize = 13, HeadingSize = 15;
    public const float WalkFramesPerSecond = 8;
    public const ulong Seed = 0x5EED;
    public const string AtlasPath = "res://atlas.png";

    public static readonly string[] Names = ["Bo", "Pip", "Ada", "Juno", "Rex", "Momo", "Fig", "Nell", "Otto", "Sage", "Tam", "Wren", "Yuki", "Zed"];
}

internal static class Theme
{
    public static readonly Color Background = Color.Hex(0x101720);
    public static readonly Color Ground = Color.Hex(0x16202B);
    public static readonly Color Shadow = Color.Hexa(0x00000055);
    public static readonly Color Player = Color.Oklch(0.78f, 0.15f, 145);
    public static readonly Color Eye = Color.Hex(0xF2F5F8);
    public static readonly Color Name = Color.Hexa(0xE6E9EFCC);
    public static readonly Color Heading = Color.Hex(0x8FA6BF);
    public const float HerdLightness = 0.7f, HerdChroma = 0.13f;
}

/// <summary>Where a creature is heading, and when it picks somewhere else.</summary>
[Component(Name = "Creatures.Wander", SnakeCaseFields = true)]
public struct Wander
{
    public float Dx, Dy;
    /// <summary>Seconds until it turns.</summary>
    public float UntilTurn;
    /// <summary>A number of its own, so a herd does not turn in step.</summary>
    public float Phase;
}

/// <summary>The one the keys drive.</summary>
[Component(Name = "Creatures.Player", SnakeCaseFields = true)]
public struct Player
{
    public float Speed = Rules.PlayerSpeed;

    public Player() { }
}

/// <summary>A label held in the corner of the screen: a child of the camera, scaled against its zoom.</summary>
[Component(Name = "Creatures.Heading", SnakeCaseFields = true)]
public struct Heading
{
    /// <summary>Pixels in from the corner.</summary>
    public float Margin = 14;

    public Heading() { }
}

/// <summary>What the camera does: follow the player, part of the way each second, and how far it has been dragged
/// away.</summary>
[Component(Name = "Creatures.Follow", SnakeCaseFields = true)]
public struct Follow
{
    public float Stiffness = 6;
    public float PeekX, PeekY;

    public Follow() { }
}

/// <summary>The sheet: four frames of a body squashing and stretching, then an eye, a shadow and a ring, 32 texels
/// square each, white on clear so each sprite's tint is its colour.</summary>
internal static class Atlas
{
    public const uint Columns = 4, Rows = 2, CellSize = 32;
    public const uint BodyFirst = 0, Eye = 4, Shadow = 5, Ring = 6;
    private const int BytesPerPixel = 4;
    private const float Opaque = 255;

    /// <summary>The pixels the sheet is drawn from, for a checkout with no PNG.</summary>
    public static byte[] Draw()
    {
        const int Width = (int)(Columns * CellSize), Height = (int)(Rows * CellSize);
        ReadOnlySpan<float> squashes = [1.0f, 0.92f, 1.0f, 1.08f];
        var pixels = new byte[Width * Height * BytesPerPixel];
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var which = (uint)(y / CellSize * Columns + x / CellSize);
                var cx = x % CellSize + 0.5f - CellSize / 2f;
                var cy = y % CellSize + 0.5f - CellSize / 2f;
                float level = 0, white = 1;
                switch (which)
                {
                    case < Eye:
                        var squash = squashes[(int)which];
                        var across = 13.0f / squash;
                        var down = 13.0f * squash;
                        level = Coverage(1 - MathF.Sqrt(cx / across * (cx / across) + cy / down * (cy / down)), 0.06f);
                        break;
                    case Eye:
                        level = Coverage(1 - MathF.Sqrt(cx * cx + cy * cy) / 7.0f, 0.12f);
                        white = 1 - Coverage(1 - MathF.Sqrt(cx * cx + (cy - 1.5f) * (cy - 1.5f)) / 3.0f, 0.3f);
                        break;
                    case Shadow:
                        level = Coverage(1 - MathF.Sqrt(cx / 14.0f * (cx / 14.0f) + cy / 6.0f * (cy / 6.0f)), 0.45f);
                        break;
                    case Ring:
                        level = Coverage(1 - MathF.Abs(MathF.Sqrt(cx * cx + cy * cy) - 13.5f) / 1.6f, 0.5f);
                        break;
                }
                if (level <= 0) continue;
                var at = (y * Width + x) * BytesPerPixel;
                var shade = (byte)(Math.Clamp(white, 0, 1) * Opaque);
                pixels[at] = pixels[at + 1] = pixels[at + 2] = shade;
                pixels[at + 3] = (byte)(Math.Clamp(level, 0, 1) * Opaque);
            }
        return pixels;
    }

    /// <summary>One inside the shape, nought outside, and a ramp <paramref name="softness"/> wide between.</summary>
    private static float Coverage(float signed, float softness) => Math.Clamp(signed / softness + 0.5f, 0, 1);
}

/// <summary>The herd, the camera and the corner's line.</summary>
public sealed class CreaturesGame : GameState
{
    private const string CameraName = "camera", PlayerName = "player";
    private static readonly AxisBinding SteerX = AxisBinding.Keys(Key.A, Key.D).OrKeys(Key.Left, Key.Right);
    private static readonly AxisBinding SteerY = AxisBinding.Keys(Key.W, Key.S).OrKeys(Key.Up, Key.Down);

    protected override void OnActivated()
    {
        var scene = World.Module<Scene2D>();
        scene.ClearColor = Theme.Background;
        var sheet = LoadSheet(scene);
        var frames = scene.SpriteFrames.AddGrid("creature", sheet, Atlas.Columns, Atlas.Rows,
            new GridAnimation("walk", [Atlas.BodyFirst, Atlas.BodyFirst + 1, Atlas.BodyFirst + 2, Atlas.BodyFirst + 3], Rules.WalkFramesPerSecond));
        // The first font loaded is what every label here is set in.
        scene.Fonts.LoadSystemFont();

        var camera = World.Spawn(Transform2D.At(Rules.FieldWidth / 2, Rules.FieldHeight / 2), Camera2D.AtZoom(1), new Follow());
        camera.Name = CameraName;
        // A line pinned to the camera: where in its space is worked out every frame.
        World.Spawn(new Transform2D { InheritRotation = false }, new Text2D { Size = Rules.HeadingSize, Color = Theme.Heading, Layer = Rules.HeadingLayer }, new Heading())
            .SetParent(camera);

        World.Spawn(Transform2D.At(Rules.FieldWidth / 2, Rules.FieldHeight / 2),
            Sprite.Solid(Theme.Ground, Rules.FieldWidth, Rules.FieldHeight) with { Layer = Rules.GroundLayer });

        var random = new Xoshiro256PlusPlus(Rules.Seed);
        for (var index = 0; index < Rules.Herd; index++)
        {
            var isPlayer = index == 0;
            var angle = random.NextSingle() * MathF.Tau;
            var tint = isPlayer ? Theme.Player : Color.Oklch(Theme.HerdLightness, Theme.HerdChroma, random.NextSingle() * 360);
            var x = Rules.SpawnInset + random.NextSingle() * (Rules.FieldWidth - 2 * Rules.SpawnInset);
            var y = Rules.SpawnInset + random.NextSingle() * (Rules.FieldHeight - 2 * Rules.SpawnInset);
            // Its picture, size and pivot are the walk's to say; each starts somewhere else in it.
            var body = World.Spawn(Transform2D.At(x, y).Interpolated(), new Sprite { Tint = tint }, Walking(frames, random.NextSingle()),
                new Wander { Dx = MathF.Cos(angle), Dy = MathF.Sin(angle), Phase = random.NextSingle() * MathF.Tau });

            if (isPlayer)
            {
                body.Add(new Player());
                body.Name = PlayerName;
                World.Spawn(new Transform2D { InheritRotation = false }, Cell(sheet, Atlas.Ring, tint, Rules.RingSize, Rules.RingSize, Rules.RingLayer)).SetParent(body);
            }
            // The shadow stays flat however much the body leans.
            World.Spawn(new Transform2D { Y = Rules.ShadowDrop, InheritRotation = false },
                Cell(sheet, Atlas.Shadow, Theme.Shadow, Rules.ShadowWidth, Rules.ShadowHeight, Rules.ShadowLayer)).SetParent(body);
            // The eyes turn with it.
            foreach (var side in (ReadOnlySpan<float>)[-Rules.EyeSpread, Rules.EyeSpread])
                World.Spawn(Transform2D.At(side, -Rules.EyeRise), Cell(sheet, Atlas.Eye, Theme.Eye, Rules.EyeSize, Rules.EyeSize, Rules.EyeLayer)).SetParent(body);
            // A name plate that tips over with what it names is one nobody can read.
            var plate = World.Spawn(new Transform2D { Y = -Rules.NameRise, InheritRotation = false },
                new Text2D { Size = Rules.NameSize, Color = Theme.Name, Alignment = TextAlignment.Center, Layer = Rules.NameLayer });
            plate.SetParent(body);
            plate.SetText(Rules.Names[index % Rules.Names.Length]);
        }

        World.AddSystem(new WanderAbout());
        World.AddSystem(new Drive(scene));
        World.AddSystem(new LookAround(this));
        World.AddSystem(new FollowPlayer(scene));
        World.AddSystem(new PinHeading(scene));
    }

    protected override void ProcessInput()
    {
        if (Application.Input.Keyboard.JustPressed(Key.Escape)) Application.RequestQuit();
        if (Application.Input.Keyboard.JustPressed(Key.F11) && Application.Window is { } window)
            window.Fullscreen = new Fullscreen { Kind = window.Fullscreen.Kind == FullscreenKind.Windowed ? FullscreenKind.Borderless : FullscreenKind.Windowed };
    }

    /// <summary>The sheet from the game's files, or drawn here when it is not there.</summary>
    private TextureId LoadSheet(Scene2D scene)
    {
        if (Application.Files.Exists(Rules.AtlasPath)) return scene.Textures.Load(Application.Files, Rules.AtlasPath, TextureFilter.Nearest);
        Console.WriteLine($"could not read {Rules.AtlasPath}; drawing from the generated atlas");
        return scene.Textures.FromPixels(Atlas.Columns * Atlas.CellSize, Atlas.Rows * Atlas.CellSize, Atlas.Draw(), TextureFilter.Nearest, label: "atlas");
    }

    private static Sprite Cell(TextureId sheet, uint cell, Color tint, float width, float height, short layer) => new()
    {
        Texture = sheet, Region = Region.Cell(cell, Atlas.Columns, Atlas.Rows), Tint = tint, Width = width, Height = height, Layer = layer,
    };

    /// <summary>The walk, played from <paramref name="at"/> of the way through it.</summary>
    private static AnimatedSprite2D Walking(SpriteFramesId frames, float at)
    {
        const int WalkFrames = 4;
        var sprite = AnimatedSprite2D.Autoplaying(frames, 0);
        var into = at * WalkFrames;
        sprite.Frame = (int)MathF.Min(MathF.Floor(into), WalkFrames - 1);
        sprite.FrameProgress = into - MathF.Floor(into);
        return sprite;
    }

    /// <summary>Where the middle of a view <paramref name="halfView"/> across can be without showing past either end of
    /// a field <paramref name="field"/> long.</summary>
    private static float InsideField(float at, float halfView, float field) =>
        halfView * 2 >= field ? field / 2 : Math.Clamp(at, halfView, field - halfView);

    /// <summary>Everything that wanders turns now and then, and leans into its walk.</summary>
    [RunIn(Phase.Fixed)]
    internal sealed class WanderAbout : GameSystem
    {
        protected override void Update()
        {
            var delta = Time.Delta;
            var elapsed = (float)Time.Elapsed;
            foreach (var chunk in World.Entities.Query<Transform2D, Wander>())
            {
                var places = chunk.Column<Transform2D>(0);
                var drifts = chunk.Column<Wander>(1);
                for (var row = 0; row < drifts.Length; row++)
                {
                    ref var place = ref places[row];
                    ref var drift = ref drifts[row];
                    drift.UntilTurn -= delta;
                    if (drift.UntilTurn <= 0)
                    {
                        // The phase and the clock: the same picture every run.
                        var angle = MathF.Sin(elapsed * Rules.TurnClock + drift.Phase) * MathF.Tau;
                        drift.Dx = MathF.Cos(angle);
                        drift.Dy = MathF.Sin(angle);
                        drift.UntilTurn = Rules.TurnShortest + MathF.Abs(MathF.Sin(drift.Phase)) * Rules.TurnSpread;
                    }
                    place.X += drift.Dx * Rules.WalkSpeed * delta;
                    place.Y += drift.Dy * Rules.WalkSpeed * delta;
                    // Turned back at the edges, so every creature stays in shot.
                    if (place.X < Rules.Edge || place.X > Rules.FieldWidth - Rules.Edge)
                    {
                        drift.Dx = -drift.Dx;
                        place.X = Math.Clamp(place.X, Rules.Edge, Rules.FieldWidth - Rules.Edge);
                    }
                    if (place.Y < Rules.Edge || place.Y > Rules.FieldHeight - Rules.Edge)
                    {
                        drift.Dy = -drift.Dy;
                        place.Y = Math.Clamp(place.Y, Rules.Edge, Rules.FieldHeight - Rules.Edge);
                    }
                    place.Rotation = drift.Dx * Rules.Lean;
                }
            }
        }
    }

    /// <summary>The keys, a stick or the held pointer drive one creature over its wandering.</summary>
    [RunIn(Phase.Fixed)]
    internal sealed class Drive(Scene2D scene) : GameSystem
    {
        protected override void Update()
        {
            var delta = Time.Delta;
            var keys = new Vector2(Input.AxisOf(SteerX), Input.AxisOf(SteerY));
            var stick = Input.Pads.Any.Stick(StickSide.Left);
            Vector2? target = Input.Mouse.IsDown(MouseButton.Left) ? scene.PointerInWorld : null;
            foreach (var chunk in World.Entities.Query<Transform2D, Wander, Player>())
            {
                var places = chunk.Column<Transform2D>(0);
                var drifts = chunk.Column<Wander>(1);
                var players = chunk.Column<Player>(2);
                for (var row = 0; row < players.Length; row++)
                {
                    ref var place = ref places[row];
                    var heading = keys.LengthSquared() > 0 ? Vector2.Normalize(keys) : stick;
                    if (heading.LengthSquared() == 0 && target is { } at)
                    {
                        var to = at - place.Position;
                        if (to.Length() > Rules.Arrived) heading = Vector2.Normalize(to);
                    }
                    if (heading.LengthSquared() == 0) continue;
                    var facing = Vector2.Normalize(heading);
                    place.X = Math.Clamp(place.X + heading.X * players[row].Speed * delta, Rules.Edge, Rules.FieldWidth - Rules.Edge);
                    place.Y = Math.Clamp(place.Y + heading.Y * players[row].Speed * delta, Rules.Edge, Rules.FieldHeight - Rules.Edge);
                    // The wandering kept pointed the way the player goes, so letting go does not snap it round.
                    drifts[row] = drifts[row] with { Dx = facing.X, Dy = facing.Y, UntilTurn = 1 };
                }
            }
        }
    }

    /// <summary>Drag with the right button to look around, the pointer locked while it is held; let go, and the view
    /// drifts back.</summary>
    [RunIn(Phase.Update)]
    internal sealed class LookAround(CreaturesGame game) : GameSystem
    {
        protected override void Update()
        {
            var dragging = Input.Mouse.IsDown(MouseButton.Right);
            if (game.Application.Window is { } window && dragging != (window.CursorMode == CursorMode.Disabled))
                window.CursorMode = dragging ? CursorMode.Disabled : CursorMode.Normal;
            var camera = World.Find(CameraName);
            if (camera.IsNone || !camera.IsAlive) return;
            ref var follow = ref camera.Get<Follow>().Value;
            if (dragging)
            {
                // The hand goes right and the field with it, so the view goes left.
                var zoom = MathF.Max(camera.Get<Camera2D>().Value.Zoom, float.Epsilon);
                follow.PeekX = Math.Clamp(follow.PeekX - Input.Mouse.Delta.X / zoom, -Rules.PeekReach, Rules.PeekReach);
                follow.PeekY = Math.Clamp(follow.PeekY - Input.Mouse.Delta.Y / zoom, -Rules.PeekReach, Rules.PeekReach);
                return;
            }
            var settle = MathF.Exp(-Rules.Settle * Time.Delta);
            follow.PeekX *= settle;
            follow.PeekY *= settle;
        }
    }

    /// <summary>The camera follows the player part of the way each frame, inside the field, after the frame has
    /// moved it.</summary>
    [RunIn(Phase.Late)]
    internal sealed class FollowPlayer(Scene2D scene) : GameSystem
    {
        protected override void Update()
        {
            var player = World.Find(PlayerName);
            var camera = World.Find(CameraName);
            if (player.IsNone || camera.IsNone) return;
            var lookingAt = player.Get<Transform2D>().Value;
            ref var place = ref camera.Get<Transform2D>().Value;
            ref var follow = ref camera.Get<Follow>().Value;
            float width = scene.Width, height = scene.Height;
            var zoom = MathF.Min(width / (Rules.FieldWidth * Rules.ViewShare), height / (Rules.FieldHeight * Rules.ViewShare));
            camera.Get<Camera2D>().Value.Zoom = zoom;
            var halfViewX = width / (2 * zoom);
            var halfViewY = height / (2 * zoom);
            var wantX = InsideField(lookingAt.X + follow.PeekX, halfViewX, Rules.FieldWidth);
            var wantY = InsideField(lookingAt.Y + follow.PeekY, halfViewY, Rules.FieldHeight);
            // A drag past the field's edge is taken back to it, so dragging the other way answers at once.
            follow.PeekX = wantX - lookingAt.X;
            follow.PeekY = wantY - lookingAt.Y;
            // The same easing at any frame rate.
            var share = 1 - MathF.Exp(-follow.Stiffness * Time.Delta);
            place.X += (wantX - place.X) * share;
            place.Y += (wantY - place.Y) * share;
            place.X = InsideField(place.X, halfViewX, Rules.FieldWidth);
            place.Y = InsideField(place.Y, halfViewY, Rules.FieldHeight);
        }
    }

    /// <summary>What is going on, written into the pinned label, held in the corner at the size it says.</summary>
    [RunIn(Phase.Late), RunAfter(typeof(FollowPlayer))]
    internal sealed class PinHeading(Scene2D scene) : GameSystem
    {
        private const int LineRoom = 64;
        private const float SmallestZoom = 0.0001f;

        protected override void Update()
        {
            var camera = World.Find(CameraName);
            if (camera.IsNone) return;
            var zoom = MathF.Max(camera.Get<Camera2D>().Value.Zoom, SmallestZoom);
            var halfWidth = scene.Width / (2 * zoom);
            var halfHeight = scene.Height / (2 * zoom);
            Span<char> line = stackalloc char[LineRoom];
            line.TryWrite($"{Rules.Herd} creatures  {(uint)Time.FramesPerSecond} fps", out var written);
            foreach (var chunk in World.Entities.Query<Heading, Transform2D>())
            {
                var pins = chunk.Column<Heading>(0);
                var places = chunk.Column<Transform2D>(1);
                var entities = chunk.Entities;
                for (var row = 0; row < pins.Length; row++)
                {
                    World.EntityOf(entities[row]).SetText(line[..written]);
                    var inset = pins[row].Margin / zoom;
                    ref var place = ref places[row];
                    place.X = -halfWidth + inset;
                    place.Y = -halfHeight + inset;
                    place.ScaleX = place.ScaleY = 1 / zoom;
                }
            }
        }
    }
}

/// <summary>xoshiro256++ seeded through SplitMix64, with a float made as <see cref="NextSingle"/> says: the same
/// numbers from the same seed, so the herd stands in the same places on every run.</summary>
internal sealed class Xoshiro256PlusPlus
{
    private ulong _s0, _s1, _s2, _s3;

    public Xoshiro256PlusPlus(ulong seed)
    {
        _s0 = SplitMix(ref seed);
        _s1 = SplitMix(ref seed);
        _s2 = SplitMix(ref seed);
        _s3 = SplitMix(ref seed);
    }

    private static ulong SplitMix(ref ulong state)
    {
        state += 0x9e3779b97f4a7c15;
        var mixed = state;
        mixed = (mixed ^ (mixed >> 30)) * 0xbf58476d1ce4e5b9;
        mixed = (mixed ^ (mixed >> 27)) * 0x94d049bb133111eb;
        return mixed ^ (mixed >> 31);
    }

    public ulong Next()
    {
        var result = BitOperations.RotateLeft(_s0 + _s3, 23) + _s0;
        var shifted = _s1 << 17;
        _s2 ^= _s0;
        _s3 ^= _s1;
        _s1 ^= _s2;
        _s0 ^= _s3;
        _s2 ^= shifted;
        _s3 = BitOperations.RotateLeft(_s3, 45);
        return result;
    }

    /// <summary>From nought up to one: 23 random bits for the mantissa, the rest an exponent biased towards one.</summary>
    public float NextSingle()
    {
        const int MantissaBits = 23, ExponentBias = 126, ExtraZeros = 41;
        var bits = Next();
        var zeros = BitOperations.LeadingZeroCount(bits);
        if (zeros >= ExtraZeros)
        {
            zeros = ExtraZeros + BitOperations.LeadingZeroCount(Next());
            if (zeros == ExtraZeros + 64) zeros += BitOperations.LeadingZeroCount((uint)Next() | 0x7FF);
        }
        var mantissa = (uint)bits & ((1u << MantissaBits) - 1);
        return BitConverter.UInt32BitsToSingle((uint)(ExponentBias - zeros) << MantissaBits | mantissa);
    }
}
