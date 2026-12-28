// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Input;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Plugins.Physics3D;
using Fluxion.Plugins.UI;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;
using Playground;

namespace Fluxion.Samples.Tests;

/// <summary>The yard of the physics, gone through from stand to stand: each is at rest before it is started, does what it is there for, and
/// is put back as it was.</summary>
[Plays("physics", nameof(Playground))]
internal static class PlaygroundPlay
{
    public static void Run(GameApplicationOptions options, string? pictures)
    {
        using var game = new PlayedGame(options);
        game.Start();
        var player = new Player(game, pictures);
        player.LooksAtAll();
        player.GoesRound();
        // One aims at what is seen, and without pictures nothing is.
        if (pictures is not null) player.Throws();
        player.SetsAllUp();
    }

    private sealed class Player(PlayedGame game, string? pictures)
    {
        private const int Second = 60, FramesToArrive = 90, FramesToRest = 3 * Second, FramesToSetUp = Second;
        /// <summary>What hangs or lies on others sinks by so much, and what is slower than this is at rest.</summary>
        private const float Settles = 0.03f, Rests = 0.05f, StillSettles = 0.4f, LeastTurn = 0.995f;
        /// <summary>How deep under the ground a body may be before it counts as fallen through it.</summary>
        private const float LowestPlace = -0.1f;

        private readonly Dictionary<Entity, Transform3D> _places = [];

        private GameWorld World => game.State!.World;
        private TourCamera Camera => World.FindScript<TourCamera>()!;
        private string Said => Camera.Title.Entity.UiText();
        private Entity Balls => World.FindScript<Thrower>()!.Entity;

        public void LooksAtAll()
        {
            var stands = World.AllScripts<Stand>();
            Check.True(stands.Count == 12 && stands.All(stand => stand is { Title.Length: > 0, About.Length: > 0, Source.Length: > 0 }), $"{stands.Count} stands, and each says what it is");
            foreach (var body in Below(World.FindByName("Stands"))) _places[body] = body.Get<Transform3D>().Value;
            Step(FramesToRest);
            foreach (var stand in stands) IsAsItWas(stand.Entity, "as the game begins");
            game.Picture(pictures, "ph-overview");
        }

        public void GoesRound()
        {
            GoTo(Key.Right, "Dominoes");
            Try("Dominoes", stand =>
            {
                Until(() => Dominoes(stand).All(HasFallen), "all of the dominoes fall", 14, (4.6f, "ph-dominoes"));
                Step(20);
                Check.True(World.FindByName("Stands").FindByName("Dominoes").FindByName("Bell").Get<RigidBody3D>().Value.LinearVelocity.Length() > 0.05f, "and the last one rings the bell");
            });
            GoTo(Key.Right, "Cart");
            Try("Cart", stand =>
            {
                var cart = stand.FindByName("Cart");
                var from = cart.WorldPosition;
                game.Down(Key.W);
                Step(Second);
                var went = cart.WorldPosition - from;
                Check.True(went.X > 1 && MathF.Abs(went.Z) < 0.15f, $"it goes straight ahead: {went.X:0.0} m in a second, {went.Z:0.00} m aside");
                Step(12);
                game.Down(Key.A);
                var farthest = 0f;
                for (var at = 0; at < 4 * Second; at++)
                {
                    Step(1);
                    farthest = MathF.Max(farthest, Vector3.Distance(cart.WorldPosition, from));
                    if (at == 90) game.Picture(pictures, "ph-cart");
                }
                game.Up(Key.A);
                game.Up(Key.W);
                var facing = Vector3.Transform(-Vector3.UnitZ, cart.WorldRotation);
                Check.True(farthest > 1.5f && cart.Up().Y > 0.9f, $"and round the bend, {farthest:0.0} m away; now it looks to {facing.X:0.0}, {facing.Z:0.0}, and is on its wheels");
                Step(Second);
                var speed = cart.Get<RigidBody3D>().Value.LinearVelocity.Length();
                Check.True(speed < 0.1f, $"without a key it stops: {speed:0.00} m/s");
            });
            GoTo(Key.Right, "Pusher");
            Try("Pusher", stand =>
            {
                var peg = stand.FindByName("Peg");
                Walk(peg, stand, (1.2f, 0.85f));
                var plates = stand.FindByName("Plates");
                Check.True(plates.FindByName("Plate 1").GetScript<Plate>()!.IsPressed, "it pushes a crate onto the first plate, whose lamp is lit");
                game.Picture(pictures, "ph-pusher");
            });
            GoTo(Key.Right, "Fast balls");
            Try("Fast balls", stand =>
            {
                Step(12);
                game.Picture(pictures, "ph-fast-balls");
                Step(Second);
                float Place(string name) => stand.ToLocal(stand.FindByName(name).WorldPosition).X;
                Check.True(Place("Ball without") > 1, $"the one ball went through the board: {Place("Ball without"):0.00} m");
                Check.True(Place("Ball with") < 0, $"the other was stopped by it: {Place("Ball with"):0.00} m");
            });
            GoTo(Key.Up, "Bounce and grip");
            Try("Bounce and grip", stand =>
            {
                var balls = Below(stand.FindByName("Balls"));
                Step(30);
                var highest = new float[balls.Count];
                for (var at = 0; at < 2 * Second; at++)
                {
                    Step(1);
                    for (var ball = 0; ball < balls.Count; ball++)
                        if (at > 20) highest[ball] = MathF.Max(highest[ball], balls[ball].WorldPosition.Y);
                    if (at == 40) game.Picture(pictures, "ph-bounce");
                }
                Check.True(highest.Zip(highest.Skip(1)).All(pair => pair.Second > pair.First + 0.05f), "each ball bounces higher than the one before: " + string.Join(", ", highest.Select(high => $"{high:0.00}")));
                var blocks = Below(stand.FindByName("Blocks")).Select(block => Vector3.Distance(block.WorldPosition, stand.ToWorld(_places[block].Position))).ToArray();
                Check.True(blocks[0] > 1.5f && blocks[1] > 1.5f && blocks[2] < 0.05f && blocks[3] < 0.05f, "two blocks slide down, and two stay: " + string.Join(", ", blocks.Select(far => $"{far:0.00}")));
            });
            GoTo(Key.Left, "Spring");
            Try("Spring", stand =>
            {
                var (ball, highest) = (stand.FindByName("Ball"), 0f);
                for (var at = 0; at < 3 * Second; at++)
                {
                    Step(1);
                    highest = MathF.Max(highest, ball.WorldPosition.Y);
                    if (at == 40) game.Picture(pictures, "ph-spring");
                }
                var far = stand.ToLocal(ball.WorldPosition) - stand.ToLocal(stand.FindByName("Basket").WorldPosition);
                Check.True(new Vector2(far.X, far.Z).Length() < 0.45f && far.Y < 0.6f, $"the ball flies {highest:0.0} m high into the basket: {far.X:0.00}, {far.Y:0.00}, {far.Z:0.00} from its middle");
            });
            GoTo(Key.Left, "Rays");
            // The balls go back through the beam on their way up, which is not to leave the gate open.
            var beamed = World.FindByName("Stands").FindByName("Rays").FindByName("Gate").GetScript<Slides>()!;
            game.Press(Key.F);
            Until(() => beamed.IsOpen, "the gate opens once", 4);
            Step(30);
            game.Press(Key.E);
            Step(FramesToSetUp);
            Check.True(!beamed.IsOpen, "it is closed again after the balls went back through its beam");
            Try("Rays", stand =>
            {
                var gate = stand.FindByName("Gate").GetScript<Slides>()!;
                Check.True(!gate.IsOpen, "the gate is closed as long as nothing cuts the beam");
                Until(() => gate.IsOpen, "the ball rolls through the beam, and the gate opens", 4);
                Step(50);
                game.Picture(pictures, "ph-rays");
                Step(2 * Second);
                var down = Enumerable.Range(1, 7).Count(at => stand.ToLocal(stand.FindByName($"Ball {at}").WorldPosition).Z > 1);
                Check.True(down >= 6, $"{down} of seven balls roll down behind it");
                var words = stand.FindByName("Distance").Text().ToString();
                Check.True(words.EndsWith(" m") && float.Parse(words[..^2], System.Globalization.CultureInfo.InvariantCulture) is > 0.5f and <= 2.36f, "the eye says how far it sees: " + words);
            });
            GoTo(Key.Left, "Hinges");
            Try("Hinges", stand =>
            {
                var door = stand.FindByName("Door").Get<Joint3D>();
                var widest = 0f;
                for (var at = 0; at < 2 * Second; at++)
                {
                    Step(1);
                    widest = MathF.Max(widest, MathF.Abs(door.Angle));
                    if (at == 30) game.Picture(pictures, "ph-hinges");
                }
                Check.True(widest > 0.7f, $"the door opens: {float.RadiansToDegrees(widest):0} degrees");
                Until(() => MathF.Abs(door.Angle) < 0.05f, "and its spring closes it", 6);
                var spin = stand.FindByName("Turnstile").Get<Joint3D>().Spin;
                Check.True(spin > 0.9f, $"the motor turns the turnstile: {spin:0.0} radians a second");
            });
            GoTo(Key.Up, "Chain");
            Try("Chain", stand =>
            {
                var bricks = Below(stand).Where(body => body.Name!.Contains("rick")).ToArray();
                Step(74);
                game.Picture(pictures, "ph-chain");
                Step(4 * Second);
                var moved = bricks.Count(brick => Vector3.Distance(stand.ToLocal(brick.WorldPosition), _places[brick].Position) > 0.3f);
                Check.True(moved > 8, $"the ball swings into the wall: {moved} of {bricks.Length} bricks are knocked out of it");
                var stretched = Vector3.Distance(stand.FindByName("Iron ball").WorldPosition, stand.ToWorld(new(-0.45f, 3.3f, -0.3f)));
                Check.True(stretched < 2.7f, $"and the chain holds: {stretched:0.00} m");
            });
            GoTo(Key.Right, "Tower");
            Try("Tower", stand =>
            {
                Step(75);
                game.Picture(pictures, "ph-tower");
                Step(4 * Second);
                var roof = stand.FindByName("Roof").WorldPosition.Y;
                Check.True(roof < 1.6f, $"the tower falls: its roof is {roof:0.0} m high");
            });
            GoTo(Key.Right, "Doll");
            Try("Doll", stand =>
            {
                Step(45);
                game.Picture(pictures, "ph-doll");
                Step(5 * Second);
                var chest = stand.FindByName("Doll").FindByName("Chest");
                var parts = Below(stand.FindByName("Doll"));
                var widest = parts.Max(part => Vector3.Distance(part.WorldPosition, chest.WorldPosition));
                Check.True(chest.WorldPosition.Y < 0.9f && widest < 1.1f, $"the doll lies down below, {chest.WorldPosition.Y:0.0} m high, and is in one piece: {widest:0.0} m");
                Check.True(parts.Max(Speed) < 0.4f, $"and lies still: {parts.Max(Speed):0.00} m/s");
            });
            GoTo(Key.Right, "Fields");
            Try("Fields", stand =>
            {
                Step(4 * Second);
                game.Picture(pictures, "ph-fields");
                float Went(string name) => stand.FindByName(name).WorldPosition.X - stand.ToWorld(_places[stand.FindByName(name)].Position).X;
                var (light, wooden, iron) = (Went("Light ball"), Went("Wooden ball"), Went("Iron ball"));
                Check.True(light > 1.6f && wooden is > 0.25f and < 1.6f && iron < 0.1f, $"the wind moves the light ball {light:0.0} m, the wooden one {wooden:0.0} m, the iron one {iron:0.0} m");
                var floating = Below(stand).Where(body => body.Name!.StartsWith("Floating")).ToArray();
                Check.True(floating.All(body => body.WorldPosition.Y > 0.15f), "what weighs nothing does not fall: " + string.Join(", ", floating.Select(body => $"{body.WorldPosition.Y:0.0}")));
            });
        }

        public void Throws()
        {
            // With the mouse, at the tower.
            GoTo(Key.Left, "Doll");
            GoTo(Key.Left, "Tower");
            Step(FramesToArrive);
            var tower = World.FindByName("Stands").FindByName("Tower");
            var roof = tower.FindByName("Roof");
            game.Point(OnScreen(roof.WorldPosition));
            Step(2);
            var mark = World.FindScript<Aim>()!;
            Check.True(Vector3.Distance(mark.Point, roof.WorldPosition) < 1.2f, "the mark lies on what is below the mouse");
            for (var ball = 0; ball < 3; ball++)
            {
                game.Button(KeyAction.Press);
                Step(Second);
                if (ball == 0) game.Picture(pictures, "ph-aim");
                game.Button(KeyAction.Release);
                Step(14);
                if (ball == 0) game.Picture(pictures, "ph-throw");
                Step(Second);
            }
            Step(2 * Second);
            Check.True(Vector3.Distance(roof.WorldPosition, tower.ToWorld(_places[roof].Position)) > 0.1f,
                $"three hard throws move its roof: {Vector3.Distance(roof.WorldPosition, tower.ToWorld(_places[roof].Position)):0.0} m");

            // Who drags the mouse looks round, and throws nothing.
            var thrown = Thrown();
            game.Button(KeyAction.Press);
            for (var at = 1; at <= 10; at++) game.Point(new Vector2(640 + 12 * at, 360));
            game.Button(KeyAction.Release);
            Step(10);
            Check.True(Thrown() == thrown, $"a drag throws nothing: {thrown} balls are out, then {Thrown()}");
            game.Press(Key.E);
            Step(FramesToSetUp);
            Check.True(Thrown() == 0, "the balls are back on their rack");
            IsAsItWas(tower, "after it was hit");

            // With a controller.
            var held = new PadReading { Connected = true };
            held.Hold(GamepadButton.A, true);
            Pad(held, 2);
            Pad(new PadReading { Connected = true }, 2 * Second);
            Check.True(Vector3.Distance(tower.FindByName("Iron ball").WorldPosition, tower.ToWorld(_places[tower.FindByName("Iron ball")].Position)) > 0.5f, "A on a controller starts it");
            held = new PadReading { Connected = true };
            held.Push(GamepadAxis.RightTrigger, 1);
            Pad(held, 30);
            Pad(new PadReading { Connected = true }, 30);
            Check.True(Thrown() == 1, "its trigger throws a ball");
            held = new PadReading { Connected = true };
            held.Hold(GamepadButton.X, true);
            Pad(held, 2);
            Pad(new PadReading { Connected = true }, FramesToSetUp);
            Check.True(Thrown() == 0, "and X sets it up again");
            IsAsItWas(tower, "after X");
        }

        public void SetsAllUp()
        {
            foreach (var experiment in World.AllScripts<Experiment>()) experiment.Begin();
            Step(3 * Second);
            game.Press(Key.Space);
            Step(FramesToArrive);
            Check.True(Said == Camera.Overview, "all of the yard is seen again: " + Said);
            game.Picture(pictures, "ph-all-moving");
            game.Press(Key.E);
            Step(FramesToSetUp + FramesToRest);
            foreach (var stand in World.AllScripts<Stand>()) IsAsItWas(stand.Entity, "after all was set up at once");
        }

        /// <summary>Goes to a stand by a key, starts it, looks at what it does and sets it up again.</summary>
        private void Try(string name, Action<Entity> look)
        {
            var stand = World.FindByName("Stands").FindByName(name);
            Step(FramesToArrive);
            game.Picture(pictures, "ph-still-" + name.ToLowerInvariant().Replace(' ', '-'));
            game.Press(Key.F);
            look(stand);
            game.Press(Key.E);
            Step(FramesToSetUp);
            IsAsItWas(stand, "as soon as it is set up again", StillSettles);
            Step(FramesToRest);
            IsAsItWas(stand, "three seconds later");
        }

        private void GoTo(Key key, string name)
        {
            game.Press(key);
            Check.True(Said == name, $"the camera goes to {name}: {Said}");
        }

        /// <summary>Runs frames, in none of which a body may fall through the floor.</summary>
        private void Step(int frames)
        {
            for (var frame = 0; frame < frames; frame++)
            {
                game.Frames(1);
                foreach (var body in _places.Keys)
                    if (body.WorldPosition.Y < LowestPlace) throw new InvalidOperationException($"{body.Name} fell through the floor of {body.Parent.Name}: {body.WorldPosition}");
            }
        }

        private void Until(Func<bool> holds, string what, float seconds, (float After, string Name)? picture = null)
        {
            var frame = 0;
            while (!holds() && frame++ < seconds * Second)
            {
                Step(1);
                if (picture is var (after, name) && frame == (int)(after * Second)) game.Picture(pictures, name);
            }
            Check.True(holds(), $"{what}, after {frame / (float)Second:0.0} s");
        }

        private void IsAsItWas(Entity stand, string when, float rests = Rests)
        {
            var bodies = Below(stand);
            var (moved, turned, fastest) = (0f, 1f, 0f);
            var worst = "";
            foreach (var body in bodies)
            {
                var (now, first) = (body.Get<Transform3D>().Value, _places[body]);
                var far = Vector3.Distance(now.Position, first.Position);
                var turn = MathF.Abs(Quaternion.Dot(now.Rotation, first.Rotation));
                if (far > moved || turn < turned || Speed(body) > fastest) worst = body.Name;
                (moved, turned, fastest) = (MathF.Max(moved, far), MathF.Min(turned, turn), MathF.Max(fastest, Speed(body)));
            }
            Check.True(moved < Settles && turned > LeastTurn && fastest < rests, $"{stand.Name} is as it was {when}: at most {moved * 1000:0} mm away, {float.RadiansToDegrees(2 * MathF.Acos(MathF.Min(turned, 1))):0.0} degrees turned, {fastest:0.000} m/s fast ({worst})");
        }

        /// <summary>Walks the figure by its keys to one place of its stand after the other.</summary>
        private void Walk(Entity peg, Entity stand, params ReadOnlySpan<(float X, float Z)> places)
        {
            foreach (var (x, z) in places)
            {
                var frame = 0;
                while (frame++ < 6 * Second)
                {
                    var way = stand.ToWorld(new(x, 0, z)) - peg.WorldPosition with { Y = 0 };
                    if (way.Length() < 0.12f) break;
                    foreach (var (key, along) in ((Key, float)[])[(Key.A, -way.X), (Key.D, way.X), (Key.W, -way.Z), (Key.S, way.Z)])
                        if (along > 0.06f) game.Down(key);
                        else game.Up(key);
                    Step(1);
                }
                foreach (var key in (Key[])[Key.A, Key.D, Key.W, Key.S]) game.Up(key);
            }
            Step(20);
        }

        private Vector2 OnScreen(Vector3 place)
        {
            var camera = Camera.Entity;
            var seen = camera.ToLocal(place);
            var size = World.Module<Scene3D>().SeenSize;
            var scale = size.Y / 2 / MathF.Tan(camera.Get<Camera3D>().Value.FieldOfView / 2);
            return size / 2 + new Vector2(seen.X, -seen.Y) / -seen.Z * scale;
        }

        private void Pad(PadReading reading, int frames)
        {
            for (var frame = 0; frame < frames; frame++)
            {
                game.Input.Gamepads.ReadHeadset(reading);
                Step(1);
            }
        }

        private int Thrown() => Below(Balls).Count(ball => ball.Get<RigidBody3D>().Value.Kind == BodyKind3D.Dynamic);

        private static List<Entity> Dominoes(Entity stand) => [.. Below(stand).Where(body => body.Name!.StartsWith("Domino "))];
        private static bool HasFallen(Entity body) => body.Up().Y < 0.8f;
        private static float Speed(Entity body) => body.TryGet<RigidBody3D>(out var rigid) ? rigid.Value.LinearVelocity.Length() : 0;

        /// <summary>All bodies below something in the scene's tree that move.</summary>
        private static List<Entity> Below(Entity parent)
        {
            var bodies = new List<Entity>();
            foreach (var child in parent.Children)
            {
                if (child.TryGet<RigidBody3D>(out var body) && body.Value.Kind != BodyKind3D.Static || child.Has<CharacterBody3D>()) bodies.Add(child);
                bodies.AddRange(Below(child));
            }
            return bodies;
        }
    }

    private static Vector3 Up(this Entity entity) => Vector3.Transform(Vector3.UnitY, entity.WorldRotation);
}
