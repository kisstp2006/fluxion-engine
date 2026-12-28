// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Input;
using Fluxion.Platform;
using Fluxion.Plugins.UI;
using Fluxion.Renderer2D;
using Platformer;

namespace Fluxion.Samples.Tests;

/// <summary>The platformer, run from its sign to its door with the keys, with every coin taken on the way; and what makes a jump feel right,
/// measured.</summary>
[Plays("platformer", nameof(Platformer))]
internal static class PlatformerPlay
{
    private const float Close = 0.02f;

    public static void Run(GameApplicationOptions options, string? pictures)
    {
        using (var game = new PlayedGame(options))
        {
            game.Start();
            var player = new Player(game, pictures);
            TheClock(player);
            TheGround(player);
            Jumps(player);
            Kindness(player);
            Boards(player);
            Dangers(player);
            BeingHurt(player);
            TheEnds(player);
            SmallThings(player);
            player.StartAgain();
            TheWholeLevel(player);
            TheCard(player);
            WithAPad(player);
        }
        using var later = new PlayedGame(options);
        later.Start();
        var again = new Player(later, null);
        later.Hold(20, Key.D);
        again.Runner.Body.Stop(again.Door);
        again.Until(() => again.Card.Entity.Get<Popup>().Value.Open, "the door is found again when the game is started again", 120);
        again.Is(again.Card.BestText.Entity.UiText() == "That is your best time!", "and a shorter time is the new best: " + again.Card.BestText.Entity.UiText());
        again.StartAgain();
        later.Hold(20, Key.D);
        later.Frames(120);
        again.Runner.Body.Stop(again.Door);
        again.Until(() => again.Card.Entity.Get<Popup>().Value.Open, "it can be reached once more", 120);
        again.Is(again.Card.BestText.Entity.UiText()!.StartsWith("Best time: 0:0", StringComparison.Ordinal), "a longer one is not: " + again.Card.BestText.Entity.UiText());
        Check.True(Player.Failures.Count == 0, "nothing went wrong: " + string.Join("; ", Player.Failures));
    }

    private static void TheClock(Player player)
    {
        player.Game.Frames(90);
        player.Is(player.Level.TimeText.Entity.UiText() == "0:00.0", "the clock waits for the first step: " + player.Level.TimeText.Entity.UiText());
        player.Game.Hold(30, Key.D);
        player.Is(player.Level.TimeText.Entity.UiText() == "0:00.5", "and goes from there on: " + player.Level.TimeText.Entity.UiText());
        player.GoTo(5.4f);
    }

    /// <summary>Painted with any tile of earth, the ground looks as it does in the scene.</summary>
    private static void TheGround(Player player)
    {
        var map = player.Ground.Entity;
        var used = map.World.Module<TileMaps>().UsedCells(map.Id)!.Value;
        var places = Enumerable.Range(used.X, used.Width).SelectMany(column => Enumerable.Range(used.Y, used.Height).Select(row => (Column: column, Row: row)))
            .Where(place => map.TileAt(place.Column, place.Row) is { IsEmpty: false, Y: < 6 }).ToArray();
        (byte, byte) Looks((int Column, int Row) place) => (map.TileAt(place.Column, place.Row).X, map.TileAt(place.Column, place.Row).Y);
        var before = places.Select(Looks).ToArray();
        foreach (var (column, row) in places) map.PaintTile(column, row, 6, 5);
        map.AddScript(new GroundEdges());
        player.Game.Frames(1);
        player.Is(places.Length > 300 && places.Select(Looks).SequenceEqual(before), $"{places.Length} tiles of earth get their own edges, however they are painted");
    }

    private static void Jumps(Player player)
    {
        var (runner, floor) = (player.Runner, player.Place.Y);
        player.Picture("start");
        var high = player.HighestOf(() => player.Jump(frames: 60));
        player.Is(player.CameraRise < 1, $"and the camera does not go up with it: {player.CameraRise:0.0} px");
        player.Is(MathF.Abs(high - runner.JumpHeight) < Close, $"a jump is as high as it is said, {runner.JumpHeight}: {high:0.000}");
        high = player.HighestOf(() => player.Jump(frames: 1));
        player.Is(high > 0.8f && high < runner.JumpHeight / 2, $"a short press makes a small jump: {high:0.00}");
        player.Is(player.Place.Y == floor, "it comes down where it was");

        player.Down(Key.D);
        var frames = 0;
        while (runner.Body.Velocity.X < runner.Speed && frames++ < 60) player.Game.Frames(1);
        player.Is(MathF.Abs(frames / 60f - runner.SpeedUpTime) < 0.05f, $"it is at its full speed after {frames / 60f:0.00} s");
        player.Picture("running");
        var from = player.Place.X;
        player.Jump(frames: 60);
        var far = player.Place.X - from;
        player.Up(Key.D);
        player.Is(far > WidestSpikes(player) + 1, $"a running jump gets {far:0.0} tiles far, and the widest spikes to jump over have {WidestSpikes(player)}");
        player.Until(() => runner.Body.Velocity.X == 0, "it stops by itself", 20);
        player.GoTo(5.4f);
    }

    /// <summary>How many columns with spikes there are beside each other, but where the platform goes.</summary>
    private static int WidestSpikes(Player player)
    {
        var platform = player.Runner.World.FindScript<Platformer.Platform>()!;
        var (widest, beside) = (0, 0);
        for (var column = 0; column < player.Door.X; column++)
        {
            var hurts = (column < platform.Left - 3 || column > platform.Right + platform.Way.X) && Enumerable.Range(0, player.Ground.Bottom).Any(row => player.Ground.Hurts(column, row));
            beside = hurts ? beside + 1 : 0;
            widest = Math.Max(widest, beside);
        }
        return widest;
    }

    /// <summary>Who presses a little late or a little early jumps all the same.</summary>
    private static void Kindness(Player player)
    {
        foreach (var (late, jumps) in ((int, bool)[])[(4, true), (12, false)])
        {
            player.PutAt(16.5f, 12);
            player.Down(Key.D);
            player.Until(() => !player.Runner.Body.IsOnFloor, "it runs off the edge", 60);
            player.Game.Frames(late - 1);
            player.Down(Key.Space);
            player.Game.Frames(1);
            player.Is(player.Runner.Body.Velocity.Y < 0 == jumps, $"{late} frames after the edge it {(jumps ? "still jumps" : "is too late")}");
            player.Up(Key.Space, Key.D);
            player.Settle();
        }
        foreach (var (early, jumps) in ((float, bool)[])[(0.9f, true), (3, false)])
        {
            player.PutAt(8, 11);
            player.Until(() => player.Place.Y > 15 - early, "it falls", 60);
            player.Down(Key.Space);
            var landed = false;
            player.Until(() => landed |= player.Runner.Body.IsOnFloor, "it lands", 60);
            player.Game.Frames(1);
            player.Is(player.Runner.Body.Velocity.Y < 0 == jumps, $"pressed {early} tiles above the ground it {(jumps ? "jumps when it lands" : "is too early")}");
            player.Up(Key.Space);
            player.Settle();
        }
        player.PutAt(5.4f, 4);
        var fastest = 0f;
        player.Until(() => (fastest = MathF.Max(fastest, player.Runner.Body.Velocity.Y)) > 0 && player.Runner.Body.IsOnFloor, "it falls from high up", 120);
        player.Is(fastest <= player.Runner.MostFallSpeed, $"never faster than it may: {fastest:0.0} tiles a second");
    }

    private static void Boards(Player player)
    {
        var beetle = player.Beetles[0].Entity;
        beetle.Enabled = false;
        player.PutAt(26, 15);
        player.JumpTo(26, 12, "it jumps up through a board and stands on it");
        player.Picture("board");
        player.Press(Key.S);
        player.Settle();
        player.Is(player.Place.Y == 15, "and drops through it: " + player.Place.Y);
        player.Press(Key.S);
        player.Settle();
        player.Is(player.Place.Y == 15, "but not through the ground");
        player.PutAt(19.4f, 14);
        player.Hold(40, Key.A);
        player.Is(player.Runner.Body.HitsWall || player.Place.X is > 18 and < 18.4f, $"a wall stops it: {player.Place.X:0.00}");
        beetle.Enabled = true;
    }

    private static void Dangers(Player player)
    {
        var (game, runner) = (player.Game, player.Runner);
        // Into the spikes, before a flag is raised and after it.
        player.PutAt(32.5f, 15);
        player.Down(Key.D);
        player.Until(() => runner.Life.IsHurt, "spikes hurt", 90);
        game.Frames(4);
        player.Picture("hurt");
        player.Up(Key.D);
        player.Until(() => !runner.Life.IsHurt, "for a moment", 60);
        player.Is(Vector2.Distance(player.Place, new(5.4f, 15)) < 0.1f, "then it is back where it began");
        player.PutAt(38.6f, 15);
        player.GoTo(41);
        player.Is(player.Flags[0].IsUp && !player.Flags[1].IsUp, "the first flag is up");
        game.Frames(40);
        player.Picture("flag");
        player.PutAt(48.5f, 13);
        player.Until(() => runner.Life.IsHurt, "the spikes on the ground hurt too", 60);
        player.Until(() => !runner.Life.IsHurt, "and let go", 60);
        player.Is(Vector2.Distance(player.Place, new(39.4f, 15)) < 0.1f, "and from now on it comes back to the flag");

        // Into a beetle, and onto it.
        var beetle = player.Beetles[0];
        player.PutAt(beetle.Entity.GetScript<Body>()!.Place.X - 2.5f, 15);
        player.Down(Key.D);
        player.Until(() => runner.Life.IsHurt, "who runs into a beetle is hurt", 120);
        player.Up(Key.D);
        player.Until(() => !runner.Life.IsHurt, "for a moment", 60);
        var body = beetle.Entity.GetScript<Body>()!;
        float least = float.MaxValue, most = 0;
        for (var frame = 0; frame < 900; frame++)
        {
            game.Frames(1);
            (least, most) = (MathF.Min(least, body.Place.X), MathF.Max(most, body.Place.X));
        }
        player.Is(least is > 21 and < 22 && most is > 30 and < 31 && body.Place.Y == 15, $"it walks from wall to wall: {least:0.0} to {most:0.0}");
        // Not under the boards.
        player.Until(() => body.Place.X is > 29.5f and < 30.2f, "it walks where nothing is above it", 900);
        player.PutAt(body.Place.X, 12);
        player.Until(() => beetle.IsSquashed, "who comes down on it squashes it", 90);
        var from = player.Place.Y;
        var high = player.HighestOf(() =>
        {
            player.Frames(3);
            player.Picture("squashed");
            player.Settle();
        });
        player.Is(MathF.Abs(high - beetle.BounceHeight) < 0.3f && !runner.Life.IsHurt, $"and is sent up by it: {high:0.0} tiles from {from:0.0}");
        player.StartAgain();
        player.Is(!beetle.IsSquashed && beetle.Picture.Entity.Get<Sprite2D>().Value.Visible && !player.Flags[0].IsUp, "it walks again when the level begins again");
    }

    /// <summary>What is seen and heard when the runner is hurt and put back.</summary>
    private static void BeingHurt(Player player)
    {
        var (game, runner) = (player.Game, player.Runner);
        var picture = runner.World.FindScript<RunnerLook>()!.Entity.Get<AnimatedSprite2D>();
        var (landed, returned) = (0, 0);
        runner.Entity.Connect((Entity _, in Runner.Landed _) => landed++);
        runner.Entity.Connect((Entity _, in Life.Returned _) => returned++);
        player.PutAt(35.5f, 16.5f);
        player.Until(() => runner.Life.IsHurt, "spikes hurt once more", 60);
        var (flashes, wasWhite, before) = (0, false, landed);
        for (var frame = 0; frame < 60 && returned == 0; frame++)
        {
            var isWhite = picture.CurrentName == "hurt" && picture.Value.Frame == 0;
            if (isWhite && !wasWhite) flashes++;
            wasWhite = isWhite;
            if (frame == 22) player.Picture("iris");
            game.Frames(1);
        }
        player.Is(flashes == 1, $"it is white once: {flashes} times");
        player.Is(runner.World.FindScript<Iris>()!.Entity.Get<Sprite2D>().Value.Visible, "the cover is closed when it is put back");
        player.Is(MathF.Abs(player.Camera.X - 960) < 1, $"and the camera is there at once: {player.Camera.X:0}");
        game.Frames(60);
        player.Is(landed == before, "it does not land when it is put back on the ground");
        player.Is(!runner.World.FindScript<Iris>()!.Entity.Get<Sprite2D>().Value.Visible, "soon all is seen again");
    }

    /// <summary>However high it jumps, nobody gets out of the level at its sides.</summary>
    private static void TheEnds(Player player)
    {
        var (runner, height) = (player.Runner, player.Runner.JumpHeight);
        var hurts = 0;
        runner.Entity.Connect((Entity _, in Life.Hurt _) => hurts++);
        runner.JumpHeight = 8;
        foreach (var (column, row, key) in ((float, float, Key)[])[(4, 15, Key.A), (86.4f, 4, Key.D)])
        {
            player.PutAt(column, row);
            player.Down(key);
            player.Jump(frames: 60);
            player.Frames(60);
            player.Up(key);
            player.Is(player.Place.X is > 0.3f and < 87.7f && player.Place.Y < 12 && hurts == 0, $"nobody gets out of the level: {player.Place.X:0.00}, {player.Place.Y:0.00}");
            player.Settle();
        }
        runner.JumpHeight = height;
        ref var camera = ref runner.World.FindScript<FollowCamera>()!.Entity.Get<Camera2D>().Value;
        player.Is((camera.LimitLeft, camera.LimitRight, camera.LimitBottom) == (0, 88 * 96, 19 * 96), $"the camera ends with the ground: {camera.LimitLeft}, {camera.LimitRight}, {camera.LimitBottom}");
        player.StartAgain();
    }

    private static void SmallThings(Player player)
    {
        var (game, runner) = (player.Game, player.Runner);
        player.PutAt(73, 14);
        var highest = player.HighestOf(() => player.Game.Hold(60, Key.D));
        player.Is(highest == 0 && player.Place.X > 75, $"who only runs over the spring board is not thrown: {player.Place.X:0.0}");

        var slid = 0;
        runner.World.FindScript<RunnerLook>()!.Entity.Connect((Entity _, in RunnerLook.Slid _) => slid++);
        player.StartAgain();
        game.Hold(30, Key.D);
        game.Down(Key.A);
        game.Frames(9);
        player.Picture("turning");
        game.Frames(10);
        game.Up(Key.A);
        player.Settle();
        player.Is(slid == 1, $"its feet slide when it turns round: {slid} times");

        player.StartAgain();
        var beetle = player.Beetles[0].Entity.GetScript<Body>()!;
        player.Until(() => beetle.Place.X is > 29.5f and < 30.2f, "the beetle walks where nothing is above it", 900);
        player.PutAt(beetle.Place.X, 12);
        player.Down(Key.Space);
        player.Until(() => player.Beetles[0].IsSquashed, "a beetle is squashed with the key held", 90);
        var high = player.HighestOf(() => player.Until(() => runner.Body.Velocity.Y >= 0, "it is sent up", 60));
        player.Up(Key.Space);
        player.Is(high > player.Beetles[0].BounceHeight + 1, $"and higher so: {high:0.0} tiles");
        player.Settle();

        ref var tune = ref runner.World.FindScript<Music>()!.Entity.Get<Fluxion.Plugins.Audio.AudioPlayer>().Value;
        game.Press(Key.M);
        player.Is(tune.Paused, "M holds the tune");
        game.Press(Key.M);
        player.Is(!tune.Paused, "and lets it go on");
        player.StartAgain();
    }

    /// <summary>All the way with keys alone.</summary>
    private static void TheWholeLevel(Player player)
    {
        var (game, runner) = (player.Game, player.Runner);
        // Until now it was set down here and there, and the camera with it.
        player.Frames(60);
        player.CameraJerk = 0;
        player.GoTo(11);
        player.JumpTo(12.6f, 14, "up the first step");
        player.GoTo(13.8f);
        player.JumpTo(15.6f, 12, "up the second");
        player.JumpTo(16.6f, 12, "to the coin over it");
        player.GoTo(17.6f);
        player.GoTo(20.2f);
        player.JumpOn(player.Beetles[0], "onto the beetle");
        player.GoTo(24.4f);
        player.JumpTo(24.8f, 12, "onto the boards");
        player.GoTo(28.4f);
        player.GoTo(29.5f);
        player.JumpTo(31.5f, 14, "onto the stone");
        player.RunAndJump(33.5f, 38.2f, 15, "over the spikes");
        player.GoTo(41.6f);
        player.JumpTo(42.6f, 12, "onto the next boards");
        player.GoTo(44.5f);
        player.JumpTo(46.6f, 9, "and higher");
        player.GoTo(48.5f);
        player.JumpTo(50.8f, 7, "onto the island");
        player.Picture("island");
        player.GoTo(55.4f);
        player.JumpTo(58.6f, 9, "onto the little one");
        player.GoTo(60.6f);
        player.JumpTo(63.4f, 14, "and to the second flag");
        player.Is(player.Flags[1].IsUp, "which is up");

        // Back over the gap on the platform, for the coins above its way.
        player.GoTo(62.4f);
        var platform = game.State!.World.FindScript<Platformer.Platform>()!;
        player.Until(() => platform.Left > 57.9f && platform.Velocity.X == 0, "the platform comes", 600);
        player.JumpTo(60.4f, 14, "onto the platform");
        player.Is(runner.Body.StandsOn == platform, "it stands on it");
        var beside = player.Place.X - platform.Left;
        player.Until(() => platform.Velocity.X < -1.5f, "it sets out", 300);
        player.Frames(30);
        player.Picture("platform");
        player.Is(MathF.Abs(player.Place.X - platform.Left - beside) < Close, "and is taken along");
        player.GoTo(() => platform.Left + 0.9f);
        foreach (var coin in player.Coins.Where(coin => coin.Entity.Name is "Coin 20" or "Coin 21").Reverse())
        {
            player.Until(() => MathF.Abs(player.Place.X - player.Ground.PlaceOf(coin.Entity).X) < 0.5f, "under a coin", 900);
            player.JumpTo(() => platform.Left + 0.9f, 14, "which it jumps for");
        }
        player.Until(() => platform.Left < 52.1f, "it gets to the other side", 900);
        player.Until(() => platform.Left > 57.9f, "and back", 900);
        player.JumpTo(62.7f, 14, "off the platform");

        player.GoTo(67.8f);
        player.Press(Key.S);
        player.Settle();
        player.Is(player.Place.Y == 17, "through the boards into the hollow");
        player.GoTo(71.4f);
        player.Picture("hollow");
        player.JumpTo(71, 14, "and out of it");
        player.GoTo(73.4f);
        player.Down(Key.D);
        player.Down(Key.Space);
        game.Frames(8);
        player.Up(Key.D, Key.Space);
        var high = player.HighestOf(() => player.SteerUntil(() => player.Place.Y < 7.4f ? 76.5f : 74.6f, () => runner.Body.IsOnFloor && player.Place.Y < 9, "the spring throws it up to the tower"));
        player.Is(high > 5.5f, $"{high:0.0} tiles above the board that it left");
        player.Picture("tower");
        player.JumpTo(77.5f, 7, "onto the stone before the beetle");
        player.JumpOn(player.Beetles[1], "onto the second beetle");
        foreach (var column in (float[])[78.5f, 79.7f, 80.9f])
        {
            player.GoTo(column);
            player.JumpTo(column, 8, "for a coin");
        }
        player.JumpTo(82.5f, 7, "over the last stone");
        player.Is(player.CameraJerk < 6, $"the camera never starts or stops with a jerk: its step from frame to frame changes by {player.CameraJerk:0.0} px at most");
        player.Is(player.Coins.Count(coin => coin.IsTaken) == player.Coins.Count, $"every coin is taken but {string.Join(", ", player.Coins.Where(coin => !coin.IsTaken).Select(coin => coin.Entity.Name))}");
        player.Down(Key.D);
        player.Until(() => runner.IsDone, "it is at the door", 120);
        player.Up(Key.D);
        game.Frames(40);
        player.Picture("door");
        player.Is(player.Level.WayDone > 0.9f, $"and it is evening: {player.Level.WayDone:0.00} of the way");
    }

    private static void TheCard(Player player)
    {
        var (game, level, card) = (player.Game, player.Level, player.Card);
        player.Until(() => card.Entity.Get<Popup>().Value.Open, "the card comes", 120);
        game.Frames(20);
        player.Picture("card");
        player.Is(card.Result.Entity.UiText()!.StartsWith("34 of 34 coins in ", StringComparison.Ordinal), card.Result.Entity.UiText()!);
        player.Is(card.AgainButton.Entity.UiHasFocus(), "its button is the next to press");
        game.Press(Key.Enter);
        game.Frames(3);
        player.Is(!card.Entity.Get<Popup>().Value.Open && !player.Runner.IsDone && player.Coins.All(coin => !coin.IsTaken) && player.Flags.All(flag => !flag.IsUp), "and the level begins again");
        player.Is(level.CoinsText.Entity.UiText() == "0 / 34" && Vector2.Distance(player.Place, new(5.4f, 15)) < 0.1f, "from its beginning");
        game.Frames(1);
        player.Is(player.Camera.X < 1000, $"and the camera is there at once: {player.Camera.X:0}");
    }

    private static void WithAPad(Player player)
    {
        var pads = player.Runner.World.Input.Gamepads;
        void Hold(int frames, params ReadOnlySpan<GamepadButton> buttons)
        {
            var held = new PadReading { Connected = true };
            foreach (var button in buttons) held.Hold(button, true);
            pads.ReadHeadset(held);
            player.Game.Frames(frames);
        }
        Hold(30, GamepadButton.DpadRight);
        player.Is(player.Place.X > 6.5f, $"a gamepad runs too: {player.Place.X:0.0}");
        Hold(12, GamepadButton.A);
        player.Is(!player.Runner.Body.IsOnFloor, "and jumps");
        Hold(40);
        player.Picture("pad");
        Hold(2, GamepadButton.Y);
        player.Is(MathF.Abs(player.Place.X - 5.4f) < 0.2f, "and begins again");
        Hold(40);
        player.Picture("pad-sign");
        player.PutAt(63.7f, 14);
        Hold(120);
        player.Picture("pad-sign-down");
        var sign = player.Runner.World.AllScripts<Sign>().Single(sign => sign.Actions == "down");
        var words = sign.Text.Entity.Text().ToString();
        player.Is(words == "Left Stick Down\nto drop through", "the signs tell of the gamepad: " + words.ReplaceLineEndings(" / "));

    }

    /// <summary>Who holds the keys: it looks where the runner is, and presses what brings it to where it should go.</summary>
    private sealed class Player(PlayedGame game, string? pictures)
    {
        private const float Near = 0.12f;
        private readonly HashSet<Key> _held = [];
        private float _highest;
        private Vector2 _camera, _cameraStep;
        private float _cameraFrom;
        private ulong _frame;
        private int _looks;

        public static List<string> Failures { get; } = [];

        public PlayedGame Game => game;
        private GameWorld World => game.State!.World;
        public Runner Runner { get; } = game.State!.World.FindScript<Runner>()!;
        public Level Level { get; } = game.State!.World.FindScript<Level>()!;
        public EndCard Card { get; } = game.State!.World.FindScript<EndCard>()!;
        public Ground Ground { get; } = game.State!.World.FindScript<Ground>()!;
        public IReadOnlyList<Coin> Coins => World.AllScripts<Coin>();
        public IReadOnlyList<Walker> Beetles => World.AllScripts<Walker>();
        public Flag[] Flags => [.. World.AllScripts<Flag>().OrderBy(flag => Ground.PlaceOf(flag.Entity).X)];
        public Vector2 Door => Ground.PlaceOf(World.FindScript<Door>()!.Entity);
        public Vector2 Place => Runner.Body.Place;
        public Vector2 Camera => World.FindScript<FollowCamera>()!.Entity.Get<Transform2D>().Value.Position;

        /// <summary>How far the camera went up since the last <see cref="HighestOf"/> began, in pixels.</summary>
        public float CameraRise { get; private set; }
        /// <summary>The most by which the camera's step from one frame to the next has changed, in pixels.</summary>
        public float CameraJerk { get; set; }

        public void Picture(string name) => game.Picture(pictures, "platformer-" + name);

        public void Down(params ReadOnlySpan<Key> keys)
        {
            foreach (var key in keys)
                if (_held.Add(key)) game.Down(key);
        }

        public void Up(params ReadOnlySpan<Key> keys)
        {
            foreach (var key in keys)
                if (_held.Remove(key)) game.Up(key);
        }

        public void Press(Key key) => game.Press(key);
        public void Hold(int frames, Key key) => game.Hold(frames, key);

        public void StartAgain()
        {
            game.Press(Key.R);
            Settle();
        }

        /// <summary>Sets it down somewhere, for what is tried there alone.</summary>
        public void PutAt(float column, float row)
        {
            Runner.Body.Stop(new(column, row));
            game.Frames(1);
        }

        public void Settle() => Until(() => Runner.Body.IsOnFloor && Runner.Body.Velocity.X == 0, "it comes to rest", 240);

        public void Jump(int frames)
        {
            // A key that is let go and pressed again within one frame is no new press.
            Frames(1);
            Down(Key.Space);
            Until(() => !Runner.Body.IsOnFloor, "it leaves the ground", 3);
            Frames(frames - 1);
            Up(Key.Space);
            Until(() => Runner.Body.IsOnFloor, "it lands", 120);
        }

        /// <summary>How far up it gets while something is done.</summary>
        public float HighestOf(Action done)
        {
            var from = _highest = Place.Y;
            (_cameraFrom, CameraRise) = (Camera.Y, 0);
            done();
            return from - _highest;
        }

        private void Look()
        {
            _highest = MathF.Min(_highest, Place.Y);
            // Only frames that follow each other are compared.
            var (camera, frame) = (Camera, World.Time.Frame);
            _looks = frame == _frame + 1 ? _looks + 1 : 0;
            CameraRise = MathF.Max(CameraRise, _cameraFrom - camera.Y);
            if (_looks > 1) CameraJerk = MathF.Max(CameraJerk, Vector2.Distance(camera - _camera, _cameraStep));
            (_cameraStep, _camera, _frame) = (camera - _camera, camera, frame);
        }

        public void Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                game.Frames(1);
                Look();
            }
        }

        /// <summary>Runs until something holds. It is noted when it does not within the time.</summary>
        public void Until(Func<bool> holds, string what, int mostFrames)
        {
            for (var frame = 0; frame < mostFrames && !holds(); frame++) Frames(1);
            Is(holds(), what);
        }

        /// <summary>What goes wrong is noted, and the way goes on: so one run tells all of it. The play fails at its end.</summary>
        public void Is(bool holds, string what)
        {
            if (holds) Check.True(true, what);
            else
            {
                Failures.Add(what);
                Console.WriteLine($"BAD   {what} (it is at {Place.X:0.00}, {Place.Y:0.00})");
            }
        }

        public void GoTo(float column) => GoTo(() => column);
        public void GoTo(Func<float> column) => SteerUntil(column, () => Runner.Body.IsOnFloor && MathF.Abs(Place.X - column()) < Near * 2 && MathF.Abs(Runner.Body.Velocity.X) < 1, $"it goes to {column():0.0}");

        public void JumpTo(float column, float row, string what) => JumpTo(() => column, row, what);

        public void JumpTo(Func<float> column, float row, string what)
        {
            Down(Key.Space);
            Steer(column());
            Frames(2);
            SteerUntil(column, () => Runner.Body.IsOnFloor, what);
            Is(MathF.Abs(Place.Y - row) < Close, $"{what}: at {Place.X:0.0}, {Place.Y:0.0}");
            if (MathF.Abs(Place.Y - row) > Close) PutAt(column(), row);
            GoTo(column);
        }

        /// <summary>Runs to the right, and jumps from there without stopping.</summary>
        public void RunAndJump(float from, float to, float row, string what)
        {
            Down(Key.D);
            Until(() => Place.X > from, $"it runs to {from:0.0}", 240);
            JumpTo(to, row, what);
        }

        public void JumpOn(Walker beetle, string what)
        {
            var body = beetle.Entity.GetScript<Body>()!;
            Until(() => MathF.Abs(body.Place.X - Place.X) < 2.2f, "a beetle comes near", 900);
            Down(Key.Space);
            SteerUntil(() => body.Place.X, () => beetle.IsSquashed || Runner.Life.IsHurt, what);
            Is(beetle.IsSquashed && !Runner.Life.IsHurt, "it is squashed");
            Picture(beetle.Entity.Name!.Replace(' ', '-').ToLowerInvariant());
            Settle();
        }

        public void SteerUntil(Func<float> column, Func<bool> isThere, string what)
        {
            Until(() =>
            {
                if (isThere()) return true;
                // The key is held to the top of the jump.
                if (Runner.Body.Velocity.Y >= 0) Up(Key.Space);
                Steer(column());
                return false;
            }, what, 600);
            Up(Key.A, Key.D, Key.Space);
        }

        private void Steer(float column)
        {
            // It lets go in time to stop there.
            var speed = Runner.Body.Velocity.X;
            var stop = Place.X + speed * MathF.Abs(speed) / Runner.Speed * Runner.SlowDownTime / 2;
            if (stop < column - Near / 2) Down(Key.D);
            else Up(Key.D);
            if (stop > column + Near / 2) Down(Key.A);
            else Up(Key.A);
        }
    }
}
