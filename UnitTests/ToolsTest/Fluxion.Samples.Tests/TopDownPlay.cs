// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Input;
using Fluxion.Core.Scripting;
using Fluxion.Platform;
using Fluxion.Plugins.UI;
using Fluxion.Renderer2D;
using TopDown;

namespace Fluxion.Samples.Tests;

/// <summary>The arena, played by a simple rule: keep away from the nearest critter and shoot at it. Before that each kind of critter, the ways round the walls,
/// the dash, the chain and what is left behind are tried one by one.</summary>
[Plays("top-down", nameof(TopDown))]
internal static class TopDownPlay
{
    private const int FramesASecond = 60;

    public static void Run(GameApplicationOptions options, string? pictures)
    {
        int best;
        var complaints = Log.WarningCount + Log.ErrorCount;
        using (var game = new PlayedGame(options))
        {
            game.Start();
            var player = new Player(game, pictures);
            TheFirstWave(player);
            TheWayRoundWalls(player);
            KeepingApart(player);
            TheOthers(player);
            NothingShootsThroughAWall(player);
            TheDash(player);
            TheChain(player);
            LeftBehind(player);
            best = Rounds(player);
            WithAPad(player);
        }
        using var later = new PlayedGame(options);
        later.Start();
        var again = new Player(later, null);
        again.BeBroken();
        again.Is(again.Card.BestText.Entity.UiText() == $"Your best: {best:N0}", "the best round is kept when the game is closed: " + again.Card.BestText.Entity.UiText());
        again.Is(Log.WarningCount + Log.ErrorCount == complaints, "and nothing was complained of");
    }

    private static void TheFirstWave(Player player)
    {
        player.Picture("start");
        player.Is(player.Waves.Number == 0 && player.Critters.Count == 0, "it is quiet at first");
        player.Until(() => player.Waves.Number == 1, "the first wave comes", 4);
        player.Is(player.World.FindScript<Announcer>()!.Kept.Entity.UiText() == "Wave 1", "and its number stays to be read");
        var warning = 0;
        player.Until(() =>
        {
            if (player.Hatches.Any(hatch => hatch.IsWarning) && ++warning == FramesASecond / 2) player.Picture("wave");
            return player.Critters.Count > 0;
        }, "a critter climbs out", 4);
        player.Is(warning >= FramesASecond, $"and a hatch warned {warning / (float)FramesASecond:0.0} s before");
        player.Wait(0.3f);
        player.Picture("hatch");
        player.Is(player.Critters[0].Climbed is > 0 and < 1, "it takes its time to climb");
    }

    /// <summary>One that is put behind a wall comes round it, and the ways are worked out anew only when the machine is on another tile.</summary>
    private static void TheWayRoundWalls(Player player)
    {
        player.Quiet();
        player.PutAt(8.5f, 5.5f);
        player.Frames(2);
        var worked = player.Ways.TimesWorkedOut;
        var mouse = player.LetOut(player.Waves.Mouse, 4.5f, 4.5f);
        player.Is(!mouse.SeesMachine, "a wall is between a mouse and the machine");
        var length = player.Ways.LengthFrom(mouse.Place);
        var (straight, gone, last) = (mouse.ToMachine.Length(), 0f, mouse.Place);
        var frames = 0;
        while (mouse.ToMachine.Length() > mouse.Touch && frames++ < 8 * FramesASecond)
        {
            player.Frames(1);
            (gone, last) = (gone + Vector2.Distance(last, mouse.Place) / player.Arena.TileSize, mouse.Place);
            var (column, row) = player.Arena.CellOf(mouse.Place);
            if (player.Arena.IsWall(column, row)) throw new InvalidOperationException("the mouse is in a wall");
            if (frames == 60) player.Picture("round-a-wall");
        }
        player.Is(mouse.ToMachine.Length() <= mouse.Touch && gone > straight * 1.3f, $"it goes round it: {gone:0.0} tiles, where {straight:0.0} would be straight through and {length:0.0} is the way");
        player.Is(player.Ways.TimesWorkedOut == worked, "the ways are not worked out again while the machine stays on its tile");
        player.Hold(20, Key.D);
        player.Is(player.Ways.TimesWorkedOut > worked && player.Ways.TimesWorkedOut < worked + 5, $"but when it comes to another: {player.Ways.TimesWorkedOut - worked} times");
        var reached = Enumerable.Range(0, player.Arena.Cells.Height).SelectMany(row => Enumerable.Range(0, player.Arena.Cells.Width).Select(column => (Column: column, Row: row)))
            .Where(tile => player.Arena.IsFree(tile.Column, tile.Row)).ToArray();
        player.Is(reached.Length > 300 && reached.All(tile => float.IsFinite(player.Ways.LengthFrom(tile))), $"and a way leads from each of the {reached.Length} free tiles");
    }

    private static void KeepingApart(Player player)
    {
        player.Quiet();
        player.PutAt(15, 13);
        for (var at = 0; at < 8; at++) player.LetOut(player.Waves.Mouse, 24 + at % 3 * 0.1f, 8 + at * 0.1f);
        player.Wait(1);
        var places = player.Critters.Select(critter => critter.Place / player.Arena.TileSize).ToArray();
        var nearest = places.SelectMany((one, at) => places.Skip(at + 1).Select(other => Vector2.Distance(one, other))).Min();
        player.Is(nearest > 0.42f, $"eight mice out of one place keep apart: {nearest:0.00} tiles at the least");
        player.Picture("apart");
    }

    private static void TheOthers(Player player)
    {
        player.Quiet();
        player.PutAt(15, 13);
        var toad = player.LetOut(player.Waves.Toad, 22.5f, 9.5f);
        var hearts = player.Life.Left;
        var nearest = float.MaxValue;
        player.Until(() => { nearest = MathF.Min(nearest, toad.ToMachine.Length()); return player.Life.Left < hearts; }, "a toad spits at the machine, and that hurts", 8);
        player.Is(nearest > toad.StayAway - 1, $"it came no nearer than {nearest:0.0} tiles");
        player.Wait(0.1f);
        player.Picture("hurt");

        player.Quiet();
        var tortoise = player.LetOut(player.Waves.Tortoise, 20, 13);
        var life = tortoise.Entity.GetScript<Life>()!;
        player.AimAt(tortoise);
        player.Shoot(true);
        player.Until(() => life.Left == life.Most / 2, "a tortoise stands several hits", 5);
        player.Picture("tortoise");
        player.Until(() => !tortoise.Entity.IsAlive, "and then falls apart", 5, () => { if (tortoise.Entity.IsAlive) player.AimAt(tortoise); });
        player.Shoot(false);
        player.Wait(0.12f);
        player.Picture("bits");
    }

    /// <summary>The barrel is longer than the machine is wide, so where that stands at a wall its end is behind it.</summary>
    private static void NothingShootsThroughAWall(Player player)
    {
        player.Quiet();
        var (column, row) = Enumerable.Range(2, player.Arena.Cells.Height - 4).SelectMany(row => Enumerable.Range(2, player.Arena.Cells.Width - 4).Select(column => (Column: column, Row: row)))
            .First(tile => player.Arena.IsFree(tile.Column, tile.Row) && player.Arena.IsWall(tile.Column + 1, tile.Row) && player.Arena.IsFree(tile.Column + 2, tile.Row));
        player.PutAt(column + 0.55f, row + 0.5f);
        var behind = player.LetOut(player.Waves.Tortoise, column + 2.5f, row + 0.5f);
        var life = behind.Entity.GetScript<Life>()!;
        for (var frame = 0; frame < FramesASecond; frame++)
        {
            player.PutAt(column + 0.55f, row + 0.5f);
            player.AimAt(behind);
            player.Shoot(true);
            player.Frames(1);
        }
        player.Shoot(false);
        player.Is(life.Left == life.Most, $"a second of shots at a wall hurts nobody behind it: {life.Left} of {life.Most}");

        player.Quiet();
        player.PutAt(15, 13);
        var near = player.LetOut(player.Waves.Tortoise, 15.5f, 13).Entity.GetScript<Life>()!;
        player.AimAt(near.Entity.GetScript<Critter>()!);
        player.Shoot(true);
        player.Until(() => near.Left < near.Most, "but one that touches the machine is hit", 1);
        player.Shoot(false);
    }

    private static void TheDash(Player player)
    {
        player.Quiet();
        player.PutAt(18, 12.5f);
        player.Frames(5);
        for (var at = 0; at < 3; at++) player.LetOut(player.Waves.Tortoise, 20, 11.5f + at);
        player.Frames(10);
        var (from, hearts) = (player.Place.X, player.Life.Left);
        player.Down(Key.D);
        player.Down(Key.Space);
        player.Frames(5);
        player.Up(Key.Space);
        player.Picture("dash");
        player.Frames(7);
        player.Up(Key.D);
        var far = player.Place.X - from;
        player.Is(MathF.Abs(far - player.Machine.DashLength) < 0.5f && far > 2.5f, $"a dash gets {far:0.0} tiles far");
        player.Is(player.Life.Left == hearts, "through three critters, and none hurts it");
        player.Is(player.Machine.Rested < 0.5f, "then it rests");
        player.Wait(0.4f);
        player.Is(player.Place.X - from < far + 1.2f, $"and it has rolled {player.Place.X - from - far:0.0} tiles more");
        player.Down(Key.Space);
        player.Frames(2);
        player.Up(Key.Space);
        player.Is(!player.Machine.IsDashing, "and cannot dash again at once");
        player.Until(() => player.Machine.Rested == 1, "but soon", 2);
    }

    private static void TheChain(Player player)
    {
        player.Quiet();
        player.StartAgain();
        var score = player.Score;
        for (var hit = 0; hit < score.HitsForMore - 1; hit++) score.CountHit();
        player.Is(score.Times == 1, "a short chain counts nothing more");
        score.CountHit();
        score.CountPoints(10, player.Machine.Place);
        player.Is(score.Times == 2 && score.Points == 20 && score.PointsText.Entity.UiText() == "20", $"after {score.HitsForMore} hits a critter counts twice: {score.PointsText.Entity.UiText()}");
        player.Wait(score.ChainTime + 0.1f);
        player.Is(score.Times == 1, "without hits the chain is lost");
        player.StartAgain();
    }

    private static void LeftBehind(Player player)
    {
        player.Quiet();
        player.PutAt(15, 13);
        player.Frames(2);
        player.Life.Lose(2, Vector2.UnitX);
        var hearts = player.Life.Left;
        player.LeaveBehind(player.Drops.Heart, 17.5f, 13);
        player.LeaveBehind(player.Drops.Bolt, 18.5f, 13);
        player.Wait(0.5f);
        player.Picture("left-behind");
        player.Hold(24, Key.D);
        player.Until(() => player.Life.Left == hearts + 1, "a heart that lies there makes the machine whole again", 3);
        player.Until(() => player.Gun.StrongLeft > 0, "and a bolt its shots stronger", 3);
        player.AimAt(player.LetOut(player.Waves.Tortoise, 25, 12));
        player.Shoot(true);
        player.Wait(0.4f);
        player.Is(player.World.AllScripts<Shot>().Count(shot => shot.Entity.IsActive && shot.StoppedBy == 5) >= 2 * player.Gun.StrongShots, "three fly at once");
        player.Picture("stronger");
        player.Shoot(false);
    }

    /// <summary>Whole rounds, to the end.</summary>
    /// <returns>The most points of them.</returns>
    private static int Rounds(Player player)
    {
        var best = 0;
        foreach (var seed in (ulong[])[1, 2])
        {
            player.StartAgain();
            Randomness.Seed(seed);
            player.PlayRound(seed == 1);
            var (points, wave, seconds) = (player.Score.Points, player.Waves.Number, player.Round.Seconds);
            player.Is(wave >= 3 && points > 300 && seconds > 45, $"a round of {seconds:0} s ends in wave {wave} with {points:N0} points");
            player.Until(() => player.Card.Entity.Get<Popup>().Value.Open, "and the card comes", 4);
            player.Wait(0.4f);
            if (seed == 1) player.Picture("card");
            player.Is(player.Score.Times == 1, "the chain is lost with the machine");
            player.Is(player.Card.PointsText.Entity.UiText() == $"{points:N0}" && player.Score.Points == points, player.Card.Result.Entity.UiText()!);
            player.Is(player.Card.BestText.Entity.UiText() == (points > best ? "That is your best round!" : $"Your best: {best:N0}"), player.Card.BestText.Entity.UiText()!);
            best = Math.Max(best, points);
        }
        player.Is(player.Card.AgainButton.Entity.UiHasFocus(), "its button is the next to press");
        player.Game.Press(Key.Enter);
        player.Frames(3);
        player.Is(!player.Card.Entity.Get<Popup>().Value.Open && player.Score.Points == 0 && player.Waves.Number == 0 && player.Critters.Count == 0 && player.Life.Left == player.Life.Most, "and a new round begins");
        player.Until(() => player.Waves.Number == 1, "with its first wave", 4);
        return best;
    }

    private static void WithAPad(Player player)
    {
        player.Quiet();
        player.PutAt(15, 13);
        player.Frames(2);
        void Hold(int frames, Vector2 left, Vector2 right, params ReadOnlySpan<GamepadButton> buttons)
        {
            var held = new PadReading { Connected = true };
            foreach (var (axis, value) in ((GamepadAxis, float)[])[(GamepadAxis.LeftX, left.X), (GamepadAxis.LeftY, left.Y), (GamepadAxis.RightX, right.X), (GamepadAxis.RightY, right.Y)]) held.Push(axis, value);
            foreach (var button in buttons) held.Hold(button, true);
            player.World.Input.Gamepads.ReadHeadset(held);
            player.Frames(frames);
        }
        var from = player.Place;
        Hold(20, new(-1, 0), new(0, -1));
        player.Is(player.Place.X < from.X - 0.8f && player.Aim.Shoots && Vector2.Distance(player.Aim.Way, -Vector2.UnitY) < 0.1f, "with a gamepad it moves with one stick, and aims and shoots with the other");
        player.Picture("pad");
        Hold(3, new(-1, 0), default, GamepadButton.A);
        player.Is(player.Machine.IsDashing && !player.Aim.Shoots, "and dashes with a button");
        Hold(1, default, default);
    }

    /// <summary>Who holds the mouse and the keys.</summary>
    private sealed class Player(PlayedGame game, string? pictures)
    {
        /// <summary>How far ahead it thinks when it looks for a place to go to, in tiles.</summary>
        private const float Ahead = 1.6f;
        private static readonly (Key Key, Vector2 Way)[] Keys = [(Key.W, -Vector2.UnitY), (Key.S, Vector2.UnitY), (Key.A, -Vector2.UnitX), (Key.D, Vector2.UnitX)];

        private readonly HashSet<Key> _held = [];
        private bool _shoots;

        public PlayedGame Game => game;
        public GameWorld World => game.State!.World;
        public Machine Machine { get; } = game.State!.World.FindScript<Machine>()!;
        public Life Life => Machine.Entity.GetScript<Life>()!;
        public Gun Gun => Machine.Entity.GetScript<Gun>()!;
        public Aim Aim => Machine.Entity.GetScript<Aim>()!;
        public Arena Arena => World.FindScript<Arena>()!;
        public WayField Ways => World.FindScript<WayField>()!;
        public Waves Waves => World.FindScript<Waves>()!;
        public Drops Drops => World.FindScript<Drops>()!;
        public Score Score => World.FindScript<Score>()!;
        public Round Round => World.FindScript<Round>()!;
        public EndCard Card => World.FindScript<EndCard>()!;
        public IReadOnlyList<Hatch> Hatches => World.AllScripts<Hatch>();
        public IReadOnlyList<Critter> Critters => World.AllScripts<Critter>();
        /// <summary>Where the machine is, in tiles.</summary>
        public Vector2 Place => Machine.Place / Arena.TileSize;

        public void Is(bool holds, string what) => Check.True(holds, what);
        public void Picture(string name) => game.Picture(pictures, "top-down-" + name);
        public void Frames(int count) => game.Frames(count);
        public void Wait(float seconds) => game.Frames((int)(seconds * FramesASecond));
        public void Hold(int frames, Key key) => game.Hold(frames, key);
        public void Down(Key key) => game.Down(key);
        public void Up(Key key) => game.Up(key);

        public void Until(Func<bool> holds, string what, float seconds, Action? meanwhile = null) =>
            game.Until(() => { if (holds()) return true; meanwhile?.Invoke(); return false; }, what, (int)(seconds * FramesASecond));

        public void StartAgain()
        {
            Round.StartAgain();
            Frames(1);
        }

        /// <summary>No critters, and none that come by themselves.</summary>
        public void Quiet()
        {
            StartAgain();
            Waves.Enabled = false;
        }

        public void PutAt(float column, float row)
        {
            Machine.Entity.Get<Transform2D>().Value.Position = new Vector2(column, row) * Arena.TileSize;
            Machine.Entity.Get<Plugins.Physics2D.RigidBody2D>().Value.LinearVelocity = Vector2.Zero;
        }

        public Critter LetOut(Core.Assets.AssetId kind, float column, float row)
        {
            Waves.LetOut(kind, new Vector2(column, row) * Arena.TileSize);
            Frames(1);
            return Critters[^1];
        }

        public void LeaveBehind(Core.Assets.AssetId what, float column, float row) =>
            game.State!.Spawn(what.ToString(), Drops.Entity).Get<Transform2D>().Value.Position = new Vector2(column, row) * Arena.TileSize;

        /// <summary>Points at it, which takes a frame.</summary>
        public void AimAt(Critter critter) => game.Point(World.Module<Scene2D>().View.ToScreen(critter.Place - new Vector2(0, Aim.Height)));

        public void Shoot(bool shoots)
        {
            if (shoots == _shoots) return;
            _shoots = shoots;
            game.Button(shoots ? KeyAction.Press : KeyAction.Release);
        }

        /// <summary>Has all hearts taken and waits for the card.</summary>
        public void BeBroken()
        {
            Life.Lose(Life.Most, Vector2.UnitX);
            Until(() => Card.Entity.Get<Popup>().Value.Open, "the card comes", 4);
        }

        /// <summary>Keeps away from the nearest and shoots at it, until the machine is broken.</summary>
        public void PlayRound(bool takesPictures)
        {
            const int Most = 12 * 60 * FramesASecond;
            Waves.Enabled = true;
            for (var frame = 0; !Life.IsOver; frame++)
            {
                if (frame > Most) throw new InvalidOperationException("the round does not end");
                Move(WhereTo());
                // The nearest that can be seen, but one goes on at the same for a while: no one looks round in no time.
                if (frame % 12 == 0 && Critters.Where(critter => critter.SeesMachine && critter.ToMachine.Length() < 9).MinBy(critter => critter.ToMachine.Length()) is { } nearest) _target = nearest;
                var sees = _target is not null && _target.Entity.IsAlive;
                Shoot(sees);
                if (Critters.Count(critter => critter.ToMachine.Length() < 1.3f) > 1 && Machine.Rested == 1) game.Press(Key.Space);
                if (sees && _target!.Entity.IsAlive) AimAt(_target);
                else Frames(1);
                if (takesPictures && frame % 1200 == 1000 && frame < 16000) Picture($"round-{frame / FramesASecond:000}s");
            }
            Move(Vector2.Zero);
            Shoot(false);
        }

        private Critter? _target;

        /// <summary>The way that leads farthest from all critters and all spit, and not into a wall or a corner.</summary>
        private Vector2 WhereTo()
        {
            var spits = World.AllScripts<Shot>().Where(shot => shot.Entity.IsActive && shot.StoppedBy == 3).Select(shot => shot.Entity.Get<Transform2D>().Value.Position / Arena.TileSize).ToArray();
            float Worth(Vector2 way)
            {
                var to = Place + way * Ahead;
                if (way != Vector2.Zero && !Arena.CanSee(Machine.Place, to * Arena.TileSize)) return float.MinValue;
                var (column, row) = Arena.CellOf(to * Arena.TileSize);
                if (!Arena.IsFree(column, row)) return float.MinValue;
                var worth = -0.12f * Vector2.Distance(to, new(14.5f, 11.5f));
                foreach (var critter in Critters) worth -= 3 / MathF.Max(Vector2.Distance(to, critter.Place / Arena.TileSize), 0.2f);
                foreach (var spit in spits) worth -= 1.2f / MathF.Max(Vector2.Distance(to, spit), 0.2f);
                foreach (var thing in Drops.Entity.Children) worth += 5 / (1 + Vector2.Distance(to, thing.Get<Transform2D>().Value.Position / Arena.TileSize));
                return worth;
            }
            return Enumerable.Range(0, 9).Select(at => at == 8 ? Vector2.Zero : new(MathF.Cos(at * MathF.PI / 4), MathF.Sin(at * MathF.PI / 4))).MaxBy(Worth);
        }

        private void Move(Vector2 way)
        {
            foreach (var (key, its) in Keys)
            {
                var wanted = Vector2.Dot(way, its) > 0.3f;
                if (wanted && _held.Add(key)) game.Down(key);
                else if (!wanted && _held.Remove(key)) game.Up(key);
            }
        }
    }
}
