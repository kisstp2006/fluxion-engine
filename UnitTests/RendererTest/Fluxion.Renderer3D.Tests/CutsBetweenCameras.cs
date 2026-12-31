// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

/// <summary>Cuts from one camera to another. What the frames before gathered, for antialiasing, light, fog and exposure, was of another view: the first picture after a cut is the same
/// whatever was seen before it. And a lens that is sharp on a thing, wherever that goes.</summary>
static class CutsBetweenCameras
{
    private const int Gathering = 30;
    /// <summary>In metres: the larger, the more is blurred that is not where the lens is sharp.</summary>
    private const float LargeSensor = 0.1f;
    private const float FrameSeconds = 1f / 60, RoomSize = 6, BetweenRooms = 200, Glowing = 40;
    /// <summary>How far a channel may be from what it would be, of 255: what rounding does.</summary>
    private const int Rounding = 2;
    /// <summary>The same for two pictures whose dots of noise are not the same.</summary>
    private const int Alike = 8;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        Traces(graphics, files, path, check);
        Focus(graphics, files, path, check);
    }

    private static void Traces(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        byte[] FirstAfter(int from)
        {
            using var stage = Lighting.Lit(graphics, files, path, out var environment, frameSeconds: FrameSeconds);
            ref var air = ref environment.Get<Environment3D>().Value;
            (air.Fog, air.FogDensity, air.AmbientIntensity) = (true, 0.01f, 0);
            stage.World.Spawn(new GlobalIllumination3D());
            stage.Camera.Get<Exposure3D>().Value = new Exposure3D();
            Vector3[] glows = [new(1, 0.02f, 0.02f), new(0.3f, 0.3f, 0.3f), new(0.02f, 0.02f, 1)];
            var cameras = new Entity[glows.Length];
            var wall = stage.Colour("wall", new Vector4(0.6f, 0.6f, 0.6f, 1));
            for (var room = 0; room < glows.Length; room++)
            {
                var middle = new Vector3((room - 1) * BetweenRooms, 0, 0);
                var glow = stage.Resources.Add($"glow{room}", new Material { Name = $"glow{room}", Color = new Vector4(0, 0, 0, 1), Emission = glows[room] * (room == 1 ? 1 : Glowing) });
                stage.Place(stage.Mesh($"back{room}", Mesh3D.Box(new Vector3(RoomSize, RoomSize, 0.2f), wall)), middle + new Vector3(0, 0, -RoomSize / 2));
                stage.Place(stage.Mesh($"box{room}", Mesh3D.Box(Vector3.One, glow)), middle);
                cameras[room] = stage.World.Spawn(new Transform3D { Position = middle + new Vector3(0, 0, 5) }, stage.Lens, new Exposure3D());
            }
            var cuts = stage.World.ModuleOrAdd<CameraCuts>();
            cuts.CutTo(cameras[from].Id);
            stage.Draw(Gathering);
            cuts.CutTo(cameras[1].Id);
            return stage.Draw();
        }

        // What is compiled beside the frames the first time is there from then on.
        _ = FirstAfter(0);
        var (afterRed, afterBlue) = (FirstAfter(0), FirstAfter(2));
        var (most, least) = (0, int.MaxValue);
        for (var at = 0; at < afterRed.Length; at++) most = Math.Max(most, Math.Abs(afterRed[at] - afterBlue[at]));
        var middle = Pictures.At(afterRed, graphics.Width, ((int)graphics.Width / 2, (int)graphics.Height / 2));
        least = Math.Min(middle.R, Math.Min(middle.G, middle.B));
        check(least > 40, $"{path}: what is seen after a cut is there in the first picture {middle}");
        check(most <= Rounding, $"{path}: the first picture after a cut has nothing of the view before it (a channel is {most} of 255 off)");
    }

    /// <summary>Two walls of fine stripes, one near and one far: the one that is the target is sharp, though the number of the lens is far from both.</summary>
    private static void Focus(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lighting.Lit(graphics, files, path, out _, frameSeconds: FrameSeconds);
        stage.Camera.Get<Camera3D>().Value.Aperture = 1;
        stage.Camera.Add(new DepthOfField3D { FocusDistance = 0.5f, SensorHeight = LargeSensor, MaxBlur = 0.05f });
        var white = stage.Resources.Add("white", new Material { Name = "white", Color = Vector4.One, Unlit = true });
        var bar = stage.Mesh("bar", Mesh3D.Box(new Vector3(0.05f, 2, 0.05f), white));
        Entity Bars(float x, float z)
        {
            var row = stage.World.Spawn(Transform3D.At(x, 0, z));
            for (var at = -4; at <= 4; at++) stage.Place(bar, new Vector3(at * 0.1f, 0, 0)).SetParent(row);
            return row;
        }
        var (near, far) = (Bars(-0.7f, 2.5f), Bars(2.5f, -5));

        // How much light and dark there is beside each other across a row.
        float SharpAt(byte[] picture, Entity row)
        {
            var middle = row.Get<Transform3D>().Value.Position;
            var (from, to) = (stage.PixelOf(middle + new Vector3(-0.3f, 0, 0)), stage.PixelOf(middle + new Vector3(0.3f, 0, 0)));
            var (least, most) = (255, 0);
            for (var x = from.X; x <= to.X; x++)
            {
                var light = Pictures.At(picture, graphics.Width, (x, from.Y)).G;
                (least, most) = (Math.Min(least, light), Math.Max(most, light));
            }
            return most - least;
        }

        (float Near, float Far) Sharp(Entity target, Vector3 point = default)
        {
            ref var focus = ref stage.Camera.Get<DepthOfField3D>().Value;
            (focus.Target, focus.TargetPoint) = (target.Id, point);
            var picture = stage.Draw(Gathering);
            return (SharpAt(picture, near), SharpAt(picture, far));
        }
        var (atNear, atFar, beside) = (Sharp(near), Sharp(far), Sharp(near, new Vector3(0, 0, -7.5f)));
        check(atNear.Near > 1.5f * atNear.Far, $"{path}: a lens whose target is near is sharp there {atNear}");
        check(atFar.Far > 1.5f * atFar.Near, $"{path}: and with a far one there {atFar}");
        check(Math.Abs(beside.Far - atFar.Far) <= Alike && Math.Abs(beside.Near - atFar.Near) <= Alike, $"{path}: a place beside the target counts {beside}, as one there does {atFar}");
        var (nearPlace, farPlace) = (near.Get<Transform3D>(), far.Get<Transform3D>());
        (nearPlace.Value.Position, farPlace.Value.Position) = (farPlace.Value.Position, nearPlace.Value.Position);
        var moved = Sharp(far);
        check(moved.Far > 1.5f * moved.Near, $"{path}: and the lens goes along with it {moved}");
    }
}
