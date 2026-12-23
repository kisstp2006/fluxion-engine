// SPDX-License-Identifier: MIT OR Apache-2.0
// A game: two paddles, a ball, and a scoreboard made of the same sprites as everything else.
//
// W and S on the left, up and down on the right, F11 to fill the screen, Escape to leave. The ball serves itself a
// moment after each point, or at once with space. A controller each works too: the left stick or the d-pad moves a
// bat, A serves and Start begins again.
//
// The game's components are the game's: the engine knows Transform2D and Sprite, which the renderer reads, and
// nothing about paddles. Movement is in the fixed phase, so the ball bounces the same on every machine, and the
// moving things are interpolated between their last two steps. The camera fits the field to the window, so resizing
// changes how much of the screen the game takes and never how it plays.
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Platform;
using Fluxion.Renderer2D;
using Timer = Fluxion.Core.Time.Timer;

namespace Fluxion.Samples.Pong;

/// <summary>The rules. Nothing is in pixels: the camera decides how many of those a unit is.</summary>
internal static class Rules
{
    public const float FieldWidth = 640, FieldHeight = 360;
    public const float PaddleWidth = 10, PaddleHeight = 64, PaddleInset = 28, PaddleSpeed = 300;
    public const float BallSize = 10;
    /// <summary>How much faster the ball gets on every return, and how fast it may end up.</summary>
    public const float SpeedUp = 1.06f, BallStartSpeed = 240, BallMaxSpeed = 620;
    /// <summary>How steep a serve is, and the steepest a return off a bat's edge is, against its speed.</summary>
    public const float ServeSlope = 0.35f, ReturnSlope = 0.75f;
    public const byte WinningScore = 9;
    /// <summary>How long the ball sits in the middle before serving itself.</summary>
    public const float ServePause = 1.2f;
    public const float NetTop = 12, NetGap = 26, NetWidth = 3, NetHeight = 14;
    public const float PipSize = 9, PipGap = 14, PipMiddleGap = 30, PipTop = 26;
    public const short NetLayer = -10, BallLayer = 10;
    /// <summary>How fast a won game pulses, and how far towards the winner's colour.</summary>
    public const float PulseSpeed = 6, PulseShare = 0.25f;
}

internal static class Theme
{
    public static readonly Color Background = Color.Hex(0x0B0E14);
    public static readonly Color Ink = Color.Hex(0xE6E9EF);
    public static readonly Color Left = Color.Oklch(0.72f, 0.15f, 250);
    public static readonly Color Right = Color.Oklch(0.74f, 0.15f, 35);
    public static readonly Color Net = Color.Hexa(0xE6E9EF22);
}

/// <summary>Units a second.</summary>
[Component(Name = "Pong.Velocity", SnakeCaseFields = true)]
public struct Velocity
{
    public float X, Y;
}

/// <summary>A bat, and its controls: keys, and the stick and d-pad of one controller.</summary>
[Component(Name = "Pong.Paddle", SnakeCaseFields = true)]
public struct Paddle
{
    public AxisBinding Move;
    public float Speed = Rules.PaddleSpeed;

    public Paddle(AxisBinding move) => Move = move;
}

/// <summary>There is one; its speed grows through a rally.</summary>
[Component(Name = "Pong.Ball", SnakeCaseFields = true)]
public struct Ball
{
    public float Speed = Rules.BallStartSpeed;
    /// <summary>Which way the next serve goes: 1 right, -1 left.</summary>
    public float Towards = 1;

    public Ball() { }
}

/// <summary>The whole of the game's state, on one entity.</summary>
[Component(Name = "Pong.Score", SnakeCaseFields = true)]
public struct Score
{
    public byte Left, Right;
    /// <summary>Nought while the game is on; 1 or 2 once somebody has won.</summary>
    public byte Winner;
}

/// <summary>One square of a scoreboard: the point it stands for, and whose, 1 left and 2 right.</summary>
[Component(Name = "Pong.Pip", SnakeCaseFields = true)]
public struct Pip
{
    public byte Index, Side;
}

/// <summary>The table set, and the rules run.</summary>
public sealed class PongGame : GameState
{
    private const byte LeftSide = 1, RightSide = 2;
    private const byte LeftPad = 0, RightPad = 1;
    private Entity _score;

    internal ref Score Score => ref _score.Get<Score>().Value;

    protected override void OnActivated()
    {
        var scene = World.Module<Scene2D>();
        scene.ClearColor = Theme.Background;
        World.Spawn(Transform2D.At(Rules.FieldWidth / 2, Rules.FieldHeight / 2), Camera2D.Fitting(Rules.FieldWidth, Rules.FieldHeight));

        // The net: sprites with no texture, the white texel tinted.
        for (var y = Rules.NetTop; y < Rules.FieldHeight; y += Rules.NetGap)
            World.Spawn(Transform2D.At(Rules.FieldWidth / 2, y), Sprite2D.Solid(Theme.Net, Rules.NetWidth, Rules.NetHeight) with { SortLayer = Rules.NetLayer });

        World.Spawn(Transform2D.At(Rules.PaddleInset, Rules.FieldHeight / 2).Interpolated(),
            Sprite2D.Solid(Theme.Left, Rules.PaddleWidth, Rules.PaddleHeight), new Velocity(), new Paddle(AxisBinding.Keys(Key.W, Key.S).WithPadY(LeftPad)));
        World.Spawn(Transform2D.At(Rules.FieldWidth - Rules.PaddleInset, Rules.FieldHeight / 2).Interpolated(),
            Sprite2D.Solid(Theme.Right, Rules.PaddleWidth, Rules.PaddleHeight), new Velocity(), new Paddle(AxisBinding.Keys(Key.Up, Key.Down).WithPadY(RightPad)));

        var ball = World.Spawn(Transform2D.At(Rules.FieldWidth / 2, Rules.FieldHeight / 2).Interpolated(),
            Sprite2D.Solid(Theme.Ink, Rules.BallSize, Rules.BallSize) with { SortLayer = Rules.BallLayer }, new Velocity(), new Ball(),
            new Timer { WaitTime = Rules.ServePause, OneShot = true, Autostart = true, Clock = TimerClock.Fixed });
        ball.Connect((Entity _, in Timer.Timeout _) => Serve());

        _score = World.Spawn(new Score());

        // The scoreboard, spawned once and hidden: showing a pip is a byte, not a move between archetypes.
        for (byte index = 0; index < Rules.WinningScore; index++)
        {
            World.Spawn(Transform2D.At(Rules.FieldWidth / 2 - Rules.PipMiddleGap - index * Rules.PipGap, Rules.PipTop),
                Sprite2D.Solid(Theme.Left, Rules.PipSize, Rules.PipSize) with { Visible = false }, new Pip { Index = index, Side = LeftSide });
            World.Spawn(Transform2D.At(Rules.FieldWidth / 2 + Rules.PipMiddleGap + index * Rules.PipGap, Rules.PipTop),
                Sprite2D.Solid(Theme.Right, Rules.PipSize, Rules.PipSize) with { Visible = false }, new Pip { Index = index, Side = RightSide });
        }

        World.AddSystem(new ReadKeys(this));
        World.AddSystem(new DrivePaddles());
        World.AddSystem(new MoveBall(this));
        World.AddSystem(new ShowScore(this));
        World.AddSystem(new Celebrate(this));
    }

    /// <summary>Escape leaves and F11 fills the screen.</summary>
    protected override void ProcessInput()
    {
        if (Application.Input.Keyboard.JustPressed(Key.Escape)) Application.RequestQuit();
        if (Application.Input.Keyboard.JustPressed(Key.F11) && Application.Window is { } window)
            window.Fullscreen = new Fullscreen { Kind = window.Fullscreen.Kind == FullscreenKind.Windowed ? FullscreenKind.Borderless : FullscreenKind.Windowed };
    }

    /// <summary>The ball goes, never quite flat: what its pause's timeout does.</summary>
    internal void Serve()
    {
        foreach (var chunk in World.Entities.Query<Ball, Velocity>())
        {
            var balls = chunk.Column<Ball>(0);
            var speeds = chunk.Column<Velocity>(1);
            for (var row = 0; row < balls.Length; row++)
                speeds[row] = new Velocity { X = balls[row].Speed * balls[row].Towards, Y = balls[row].Speed * Rules.ServeSlope * balls[row].Towards };
        }
    }

    /// <summary>The ball back in the middle, waiting to be served <paramref name="towards"/> a side.</summary>
    internal void ResetBall(float towards)
    {
        foreach (var chunk in World.Entities.Query<Transform2D, Velocity, Ball, Timer>())
        {
            var places = chunk.Column<Transform2D>(0);
            var speeds = chunk.Column<Velocity>(1);
            var balls = chunk.Column<Ball>(2);
            var waits = chunk.Column<Timer>(3);
            for (var row = 0; row < balls.Length; row++)
            {
                places[row] = Transform2D.At(Rules.FieldWidth / 2, Rules.FieldHeight / 2).Interpolated();
                speeds[row] = default;
                balls[row] = new Ball { Towards = towards == 0 ? balls[row].Towards : towards };
                waits[row].Start();
            }
        }
    }

    /// <summary>A point to <paramref name="side"/>, and the game to whoever reaches the winning score.</summary>
    internal void Award(byte side)
    {
        ref var score = ref Score;
        if (score.Winner != 0) return;
        if (side == LeftSide) score.Left++;
        else score.Right++;
        if (score.Left >= Rules.WinningScore) score.Winner = LeftSide;
        if (score.Right >= Rules.WinningScore) score.Winner = RightSide;
    }

    /// <summary>Space serves and R starts again, as A and Start do on any controller.</summary>
    [RunIn(Phase.Input)]
    internal sealed class ReadKeys(PongGame game) : GameSystem
    {
        protected override void Update()
        {
            var pads = Input.Gamepads.Any;
            if (Input.Keyboard.JustPressed(Key.R) || pads.JustPressed(GamepadButton.Start))
            {
                game.Score = default;
                game.ResetBall(1);
            }
            if (!Input.Keyboard.JustPressed(Key.Space) && !pads.JustPressed(GamepadButton.A)) return;
            var serve = false;
            foreach (var chunk in World.Entities.Query<Ball, Timer>())
                foreach (ref var wait in chunk.Column<Timer>(1))
                {
                    if (wait.IsStopped) continue;
                    wait.Stop();
                    serve = true;
                }
            if (serve) game.Serve();
        }
    }

    /// <summary>The controls into speeds and the speeds into places, in fixed steps.</summary>
    [RunIn(Phase.Fixed)]
    internal sealed class DrivePaddles : GameSystem
    {
        protected override void Update()
        {
            foreach (var chunk in World.Entities.Query<Transform2D, Velocity, Paddle>())
            {
                var places = chunk.Column<Transform2D>(0);
                var speeds = chunk.Column<Velocity>(1);
                var paddles = chunk.Column<Paddle>(2);
                for (var row = 0; row < paddles.Length; row++)
                {
                    speeds[row].Y = Input.AxisOf(paddles[row].Move) * paddles[row].Speed;
                    places[row].Y = Math.Clamp(places[row].Y + speeds[row].Y * Time.Delta, Rules.PaddleHeight / 2, Rules.FieldHeight - Rules.PaddleHeight / 2);
                }
            }
        }
    }

    /// <summary>The ball moved, bounced, and a point given away when it goes past a bat.</summary>
    [RunIn(Phase.Fixed)]
    internal sealed class MoveBall(PongGame game) : GameSystem
    {
        private const int MostBats = 4;
        private readonly Vector2[] _bats = new Vector2[MostBats];

        protected override void Update()
        {
            // The bats first: one query at a time over a world that is written to.
            var batCount = 0;
            foreach (var chunk in World.Entities.Query<Transform2D, Paddle>())
                foreach (ref readonly var place in chunk.Column<Transform2D>(0))
                    if (batCount < MostBats) _bats[batCount++] = place.Position;

            var delta = Time.Delta;
            byte scored = 0;
            foreach (var chunk in World.Entities.Query<Transform2D, Velocity, Ball, Timer>())
            {
                var places = chunk.Column<Transform2D>(0);
                var speeds = chunk.Column<Velocity>(1);
                var balls = chunk.Column<Ball>(2);
                var waits = chunk.Column<Timer>(3);
                for (var row = 0; row < balls.Length; row++)
                {
                    if (!waits[row].IsStopped) continue;
                    ref var place = ref places[row];
                    ref var speed = ref speeds[row];
                    place.X += speed.X * delta;
                    place.Y += speed.Y * delta;
                    const float Half = Rules.BallSize / 2;
                    if (place.Y < Half && speed.Y < 0) (place.Y, speed.Y) = (Half, -speed.Y);
                    if (place.Y > Rules.FieldHeight - Half && speed.Y > 0) (place.Y, speed.Y) = (Rules.FieldHeight - Half, -speed.Y);
                    foreach (var bat in _bats.AsSpan(0, batCount))
                    {
                        if (MathF.Abs(place.X - bat.X) >= (Rules.PaddleWidth + Rules.BallSize) / 2 || MathF.Abs(place.Y - bat.Y) >= (Rules.PaddleHeight + Rules.BallSize) / 2) continue;
                        // Only a ball heading into the bat turns, or one that clips a corner is caught inside it.
                        var headingIn = (bat.X < Rules.FieldWidth / 2 && speed.X < 0) || (bat.X > Rules.FieldWidth / 2 && speed.X > 0);
                        if (!headingIn) continue;
                        // Where it hit decides where it goes: the middle flat, the edges at an angle.
                        var offset = (place.Y - bat.Y) / (Rules.PaddleHeight / 2);
                        ref var ball = ref balls[row];
                        ball.Speed = MathF.Min(ball.Speed * Rules.SpeedUp, Rules.BallMaxSpeed);
                        speed.X = speed.X < 0 ? ball.Speed : -ball.Speed;
                        speed.Y = Math.Clamp(offset, -1, 1) * ball.Speed * Rules.ReturnSlope;
                        place.X = speed.X > 0 ? bat.X + Rules.PaddleWidth / 2 + Half : bat.X - Rules.PaddleWidth / 2 - Half;
                    }
                    if (place.X < -Rules.BallSize) scored = RightSide;
                    if (place.X > Rules.FieldWidth + Rules.BallSize) scored = LeftSide;
                }
            }
            if (scored == 0) return;
            game.Award(scored);
            // Served towards whoever lost the point.
            game.ResetBall(scored == LeftSide ? -1 : 1);
        }
    }

    /// <summary>One pip a point.</summary>
    [RunIn(Phase.Update)]
    internal sealed class ShowScore(PongGame game) : GameSystem
    {
        protected override void Update()
        {
            var score = game.Score;
            foreach (var chunk in World.Entities.Query<Sprite2D, Pip>())
            {
                var sprites = chunk.Column<Sprite2D>(0);
                var pips = chunk.Column<Pip>(1);
                for (var row = 0; row < pips.Length; row++)
                    sprites[row].Visible = pips[row].Index < (pips[row].Side == LeftSide ? score.Left : score.Right);
            }
        }
    }

    /// <summary>A won game pulses the winner's colour.</summary>
    [RunIn(Phase.Update)]
    internal sealed class Celebrate(PongGame game) : GameSystem
    {
        private Scene2D _scene = null!;

        protected override void OnAdded() => _scene = World.Module<Scene2D>();

        protected override void Update()
        {
            var winner = game.Score.Winner;
            if (winner == 0) return;
            var pulse = 0.5f + 0.5f * MathF.Sin((float)Time.Elapsed * Rules.PulseSpeed);
            var won = winner == LeftSide ? Theme.Left : Theme.Right;
            _scene.ClearColor = Color.Mix(Theme.Background, won.WithAlpha(1), pulse * Rules.PulseShare);
        }
    }
}
