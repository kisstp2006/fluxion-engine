// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Platform;
using Fluxion.Plugins.Physics3D;
using Fluxion.Plugins.UI;
using Fluxion.Renderer3D;
using ThirdPerson;

namespace Fluxion.Samples.Tests;

/// <summary>The island of lights, played to its end by somebody who runs from place to place and jumps where it has to: all lights can be
/// reached and brought, what moves carries the figure, a fall ends where it began, no hollow holds it, and nothing is between the camera and
/// the figure.</summary>
[Plays("third-person", nameof(ThirdPerson))]
internal static class ThirdPersonPlay
{
    private const int All = 8;
    /// <summary>What the camera has to stay out of: the layer of the colliders that are no small things.</summary>
    private const uint Walls = 1;

    public static void Run(GameApplicationOptions options, string? pictures)
    {
        using var game = new PlayedGame(options);
        game.Start();
        var player = new Player(game, pictures);
        player.LooksRound();
        player.FallsAndComesBack();
        player.FindsTheLights();
        player.BringsThem();
        player.SeesTheEvening();
        player.BeginsAgain();
        player.GetsOutOfHollows();
    }

    private sealed class Player(PlayedGame game, string? pictures)
    {
        private const float Near = 0.4f;

        private GameWorld World => game.State!.World;
        private Hero Hero => World.FindScript<Hero>()!;
        private Vector3 Place => Hero.Entity.Get<Transform3D>().Value.Position;
        private CharacterBody3D Body => Hero.Entity.Get<CharacterBody3D>().Value;
        private string Found => World.FindScript<LightCount>()!.Number.Entity.UiText();
        private string Hint => World.FindScript<Hints>()!.Text.Entity.UiText();

        private int _seen;
        private readonly List<string> _hidden = [];
        private float _hurry;

        public void LooksRound()
        {
            Check.True(Body.OnFloor && World.AllScripts<LostLight>().Count == All && Found == "0 / 8", $"the figure stands on the island, and {All} lights are lost");
            Check.True(Hint.Contains("W A S D") && Hint.Contains("Space"), $"it is told how to play: {Hint}");
            game.Frames(60);
            game.Picture(pictures, "start");
            var arm = World.FindScript<CameraArm>()!;
            var camera = arm.Entity.Get<Transform3D>();
            var before = camera.Value.Forward;
            Hold("look_right", 30);
            Check.True(Vector3.Dot(before, camera.Value.Right) < -0.5f, "the right stick turns the camera round the figure");
            Hold("look_left", 30);
            game.Point(new(400, 0));
            Check.True(Vector3.Dot(before, camera.Value.Right) < -0.5f, "so does the mouse");
            game.Point(Vector2.Zero);
            var far = arm.Distance;
            game.Wheel(3);
            Check.True(arm.Distance < 0.8f * far, $"and its wheel brings it nearer: from {far:0.0} m to {arm.Distance:0.0} m");
            game.Wheel(-3);

            var from = Place;
            Hold("forward", 40);
            var went = Place - from;
            Check.True(went.Length() > 2.5f && Vector3.Dot(Vector3.Normalize(went), before) > 0.9f, $"it runs where the camera looks: {went.Length():0.0} m");
            var floor = Place.Y;
            var highest = floor;
            game.Input.Actions["jump"].Press();
            for (var frame = 0; frame < 60; frame++)
            {
                Step();
                highest = MathF.Max(highest, Place.Y);
            }
            game.Input.Actions["jump"].Release();
            Check.True(MathF.Abs(highest - floor - Hero.JumpHeight) < 0.12f && Body.OnFloor, $"it jumps as high as it says: {highest - floor:0.00} m");
        }

        public void FallsAndComesBack()
        {
            Go((0, 15), (-1, 18));
            var last = Place;
            var fell = 0;
            Steer(new(0, 0, 1));
            while (Place.Y > World.FindScript<SafeGround>()!.Lowest && fell++ < 400) Step();
            Steer(default);
            game.Until(() => Body.OnFloor, "it comes back when it falls from the island", 200);
            Check.True(Vector3.Distance(Place, last) < 3 && Place.Y > -1, $"and that near where it fell: {Vector3.Distance(Place, last):0.0} m");
            var looks = Hero.Entity.Get<Transform3D>().Value.Forward;
            Check.True(Vector3.Dot(looks, -Place) > 0, "it looks at the island again");
            game.Frames(60);
            Check.True(Hint.StartsWith($"{All} lights"), $"then it is told what there is to do: {Hint}");
        }

        public void FindsTheLights()
        {
            // The first lies on the way. Whatever it hung from, it comes along: here from a raft that moves.
            var first = World.FindByName("Lights").FindByName("Light 1");
            var lay = first.WorldPosition;
            first.SetParent(World.FindByName("Moving things").FindByName("Raft"));
            first.WorldPosition = lay;
            first.GetScript<LostLight>()!.Touch(Hero.Entity);
            Expect(1, "on a raft");

            // Over three rocks.
            Go((-2.2f, 10.6f), (-4.4f, 11.6f));
            Check.True(Vector3.Distance(first.WorldPosition, Place) < 3, $"the light follows, {Vector3.Distance(first.WorldPosition, Place):0.0} m behind");
            Jump((-6.6f, 12.2f));
            Jump((-9.1f, 12.7f));
            Jump((-9, 11.3f));
            Expect(2, "on the rocks");
            game.Picture(pictures, "rocks");

            // The spring throws it onto the balcony of the mill.
            Go((-12.6f, 7), (-14.3f, 5.4f));
            Jump((-14.3f, 3.6f), until: () => Body.Velocity.Y > 10);
            Go((-14.5f, 1.3f), (-12.9f, 0), (-12.8f, -1.6f));
            Check.True(Place.Y > 3.8f, $"the spring throws it onto the balcony: {Place.Y:0.0} m");
            Expect(3, "on the balcony of the mill");
            game.Picture(pictures, "mill");

            // Up with the lift, behind the mill.
            Go((-11.4f, -4.4f), (-13.4f, -10.6f));
            Ride("Lift", new(-14.8f, -13), standsAt: 0, leavesAt: 1);
            Go((-18, -13), (-23, -13.4f));
            Expect(4, "on the high islet");
            game.Picture(pictures, "high");
            Go((-18, -12), (-13, -9));
            Check.True(Place.Y < 0.5f, "one can jump down from there");

            // Between the mill and the hill, over the bridge, with the raft to the far islet, and over the beam that turns.
            Go((-15, -7), (-13.4f, -4.8f), (-12.55f, -1.8f), (-12.4f, 0.8f), (-11.6f, 5), (-7.6f, 6.6f), (-4, 9.6f), (2.4f, 9.6f), (7, 6.4f), (13, 4), (18.4f, 3), (27.5f, 3), (32.6f, 4.2f));
            Expect(5, "behind the bridge");
            game.Picture(pictures, "bridge");
            Go((30.9f, 0.2f));
            Ride("Raft", new(30.9f, -2.75f), standsAt: 0, leavesAt: 1);
            Go((30.9f, -14), (32.2f, -18));
            Expect(6, "on the far islet");
            Go((27, -16.4f));
            var beam = World.FindByName("Moving things").FindByName("Turning beam");
            float Across() => MathF.Abs(Vector3.Transform(Vector3.UnitZ, beam.Get<Transform3D>().Value.Rotation).X);
            game.Until(() => Across() < 0.05f, "the beam comes round");
            Go((21.7f, -16.35f));
            Expect(7, "over the turning beam");
            var stood = Place;
            var looked = Hero.Entity.Get<Transform3D>().Value.Forward;
            game.Frames(60);
            Check.True(Vector3.Distance(stood, Place) < 0.4f && Vector3.Dot(looked, Hero.Entity.Get<Transform3D>().Value.Forward) < 0.97f, "the beam turns it as well");
            game.Until(() => Across() > 0.3f, "the beam goes on");
            game.Until(() => Across() < 0.05f, "and comes round again");
            game.Picture(pictures, "beam");
            Go((18.2f, -16.35f));
            Jump((13.4f, -15.4f));
            Check.True(Place.Y is > -0.5f and < 0.6f, "from the beam it jumps back to the island");
        }

        public void BringsThem()
        {
            // Up the steps and the slope: the space round the tower's foot takes what it carries.
            Go((16.4f, -11.5f), (17.4f, -5), (17, 0), (13.2f, 3.8f), (7, 6.4f), (0, 9.6f), (-3, 9.4f));
            var landings = 0;
            World.FindScript<Gait>()!.Entity.Connect((Entity _, in Gait.Landed _) => landings++);
            Go((-3, 2), (-3, 9.4f), (-3, 2));
            Check.True(landings == 0, $"it runs up and down the steps without a hop: {landings} landings");
            Go((0.4f, 0.6f), (3.6f, 0.2f), (4, -6.4f));
            Check.True(Place.Y > 4.8f, $"steps and a slope lead to the tower: {Place.Y:0.0} m");
            game.Picture(pictures, "tower");
            var tower = 0;
            World.FindScript<LampTower>()!.Entity.Connect((Entity _, in LampTower.Got got) => tower = got.Count);
            var isLit = false;
            World.FindScript<LampTower>()!.Entity.Connect((Entity _, in LampTower.Lit _) => isLit = true);
            game.Until(() => tower == All - 1, "the tower takes the seven lights it brings", 500);

            // From ledge to ledge round the tower, up to its gallery.
            var ledges = Enumerable.Range(1, 8).Select(number => World.FindByName("Tower").FindByName($"Ledge {number}")).ToArray();
            Go((7.6f, -7));
            foreach (var ledge in ledges)
            {
                World.Module<Transforms3D>().TryWorldTransform(ledge.Id, out var at);
                var end = at.Position + Vector3.Transform(new Vector3(0, 0, 1.6f), at.Rotation);
                Jump((end.X, end.Z));
                Check.True(MathF.Abs(Place.Y - at.Position.Y) < 0.1f, $"{ledge.Name}: {Place.Y - 5:0.0} m up the tower");
            }
            Jump((4, -9.1f));
            Expect(8, "on the gallery");
            game.Until(() => isLit, "the tower shines once it has them all", 400);
            Check.True(_hidden.Count == 0, $"nothing was between the camera and the figure in {_seen} frames: {string.Join("; ", _hidden)}");
        }

        public void SeesTheEvening()
        {
            game.Frames(480);
            game.Picture(pictures, "lit");
            var journey = World.FindScript<Journey>()!;
            game.Until(() => journey.Card.Value.Open, "the card comes up", 900);
            game.Frames(40);
            game.Picture(pictures, "card");
            Check.True(World.FindScript<Evening>()!.Eye.Value.Ev100 < 11 && !game.Input.Mouse.Locked, "it is evening, and the player has the mouse");
            var flames = World.AllScripts<Flame>();
            Check.True(flames.Count == 9 && flames.All(flame => flame.Entity.Enabled), $"{flames.Count} flames are lit: the lanterns' and the tower's");

            for (var frame = 0; frame < 150; frame++)
            {
                if (frame % 15 == 0) game.Press(Key.Space);
                game.Frames(1);
            }
            Check.True(journey.Card.Value.Open && Found == $"{All} / {All}", "who goes on jumping does not press a button of the card");
            game.Frames(70);
            Check.True(journey.FirstButton.Entity.UiHasFocus(), "once the keys are left alone, its first button is chosen");

            game.Click(World.FindByName("Interface").FindByName("Stay"));
            game.Frames(300);
            var away = Vector3.Distance(World.FindScript<CameraArm>()!.Entity.WorldPosition, Place);
            Check.True(!journey.Card.Value.Open && away < 12 && Hint.StartsWith('R'), $"it can stay, and is told how to begin again: {Hint}");
            Go((4, -5.5f), (4, -1));
            game.Picture(pictures, "evening");
        }

        public void BeginsAgain()
        {
            game.Press(Key.R);
            game.Until(() => Found == "0 / 8", "it begins again", 90);
            game.Frames(20);
            Check.True(Vector3.Distance(Place, new(0, 0, 15)) < 0.5f && game.Input.Mouse.Locked, "where it began");
        }

        /// <summary>Between two rocks, and between the mill and the hill, the ground is narrow: it is pushed into there from all sides, and has to come out.</summary>
        public void GetsOutOfHollows()
        {
            const int sides = 12;
            foreach (var (where, x, z) in (ReadOnlySpan<(string, float, float)>)[("the rocks", -7.3f, 10.9f), ("the mill and the hill", -12.5f, -2)])
            {
                var hollow = new Vector3(x, 0, z);
                var longest = 0;
                for (var side = 0; side < sides; side++)
                {
                    var (sine, cosine) = MathF.SinCos(MathF.Tau * side / sides);
                    Hero.Entity.Get<Transform3D>().Value.Position = hollow + new Vector3(2.2f * cosine, 4, 2.2f * sine);
                    var frames = 0;
                    for (; frames < 120; frames++) Push(frames, hollow - Place);
                    var from = Place;
                    for (frames = 0; frames < 600 && Vector3.Distance(from, Place) < 1.5f; frames++) Push(frames, new(cosine, 0, sine));
                    longest = Math.Max(longest, frames);
                }
                Steer(default);
                game.Input.Actions["jump"].Release();
                Check.True(longest < 300, $"it gets out from between {where}: after {longest / 60f:0.0} s at the most");
            }

            void Push(int frame, Vector3 way)
            {
                Steer(Vector3.Normalize(way with { Y = 0 }));
                if (frame % 40 == 10) game.Input.Actions["jump"].Press();
                if (frame % 40 == 30) game.Input.Actions["jump"].Release();
                game.Frames(1);
            }
        }

        private void Expect(int count, string where)
        {
            for (var frame = 0; frame < 30 && Found != $"{count} / {All}"; frame++) Step();
            Check.True(Found == $"{count} / {All}", $"the light {where} is found: {Found}, at {Place}");
        }

        /// <summary>Stands on something that moves until it is where it is left, and says whether it was carried.</summary>
        private void Ride(string name, Vector2 middle, float standsAt, float leavesAt)
        {
            var platform = World.FindByName("Moving things").FindByName(name).GetScript<Shuttle>()!;
            game.Until(() => platform.Share == standsAt, $"the {name.ToLowerInvariant()} comes");
            Go((middle.X, middle.Y));
            Vector3 Aside() => Place - platform.Entity.Get<Transform3D>().Value.Position;
            var before = Aside();
            var from = Place;
            game.Frames(100);
            game.Picture(pictures, name.ToLowerInvariant());
            game.Until(() => platform.Share == leavesAt, $"the {name.ToLowerInvariant()} arrives");
            Check.True(Vector3.Distance(before, Aside()) < 0.12f, $"it is carried {Vector3.Distance(from, Place):0.0} m, and slips {Vector3.Distance(before, Aside()):0.000} m");
        }

        /// <summary>Runs from place to place.</summary>
        private void Go(params ReadOnlySpan<(float X, float Z)> places)
        {
            foreach (var place in places) Reach(new(place.X, place.Z), jumps: false, null);
            Stop();
        }

        /// <summary>Jumps toward a place at once, and stops there.</summary>
        private void Jump((float X, float Z) place, Func<bool>? until = null)
        {
            Reach(new(place.X, place.Z), jumps: true, until);
            Stop();
            for (var frame = 0; frame < 90 && !Body.OnFloor && until is null; frame++) Step();
        }

        private void Reach(Vector2 place, bool jumps, Func<bool>? until)
        {
            Vector2 Left() => place - new Vector2(Place.X, Place.Z);
            var started = Place;
            if (jumps) game.Input.Actions["jump"].Press();
            for (var frame = 0; until?.Invoke() != true && (Left().Length() > Near || until is not null); frame++)
            {
                if (frame > 900) throw new InvalidOperationException($"it does not get from {started} to {place}: it is at {Place}");
                var left = Left();
                // It slows down where it is to stop, as a player does with the stick.
                _hurry = Math.Clamp(left.Length() / 0.9f, 0.3f, 1);
                Steer(new Vector3(left.X, 0, left.Y) * _hurry / MathF.Max(left.Length(), 0.001f));
                Step();
            }
            game.Input.Actions["jump"].Release();
        }

        private void Stop()
        {
            Steer(default);
            for (var frame = 0; frame < 12; frame++) Step();
        }

        private void Hold(string action, int frames)
        {
            game.Input.Actions[action].Press();
            game.Frames(frames);
            game.Input.Actions[action].Release();
            game.Frames(1);
        }

        /// <summary>Pushes the stick so that the figure goes a way in the world.</summary>
        private void Steer(Vector3 way)
        {
            var camera = World.FindScript<CameraArm>()!.Entity.Get<Transform3D>().Value;
            var ahead = Vector3.Normalize(camera.Forward with { Y = 0 });
            foreach (var (action, share) in ((string, float)[])[("forward", Vector3.Dot(way, ahead)), ("back", -Vector3.Dot(way, ahead)), ("right", Vector3.Dot(way, camera.Right)), ("left", -Vector3.Dot(way, camera.Right))])
                if (share > 0.01f) game.Input.Actions[action].Press(share);
                else game.Input.Actions[action].Release();
        }

        /// <summary>A frame, after which nothing may be between the camera and the figure.</summary>
        private void Step()
        {
            game.Frames(1);
            var arm = World.FindScript<CameraArm>()!;
            if (Place.Y < -2) return;
            _seen++;
            if (World.Module<PhysicsWorld3D>().CastRay(Place + new Vector3(0, arm.Middle, 0), arm.Entity.Get<Transform3D>().Value.Position, Walls) is { } wall) _hidden.Add($"{World.Tree.NameOf(wall.Collider)} with it at {Place}");
        }
    }
}
