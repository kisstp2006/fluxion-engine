// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;
using Fluxion.Rhi;
using static Particles;

/// <summary>Pictures drawn for views, shown in the 3D world: a second camera's on a sprite, a 2D world's on a mesh, and
/// the pointer meeting that mesh where its UVs put it on the picture.</summary>
static class Views
{
    /// <summary>The pictures' side in pixels, and the screen's quad's in metres.</summary>
    private const uint Side = 64;
    private const float ScreenSize = 2;
    /// <summary>How far the pointer may land from where it should on the picture, in its pixels.</summary>
    private const float PointerTolerance = 1.5f;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        Action<GraphicsDevice, GameFiles, GeometryPath3D, Action<bool, string>>[] parts = [ToolLooks, CameraOnSprite, CamerasThatComeLater, CameraThatSmears, CamerasThatTakeTurns, PassesNamedByPicture, WorldOnMesh];
        foreach (var part in parts)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            part(graphics, files, path, check);
            Console.WriteLine($"  {path}, {part.Method.Name}: {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s");
        }
    }

    /// <summary>A tool that flies about a running world: the picture is as from a camera there, and the world is told only of its own
    /// camera, whose exposure and lens the picture keeps.</summary>
    private static void ToolLooks(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path, out _);
        Wall(stage, WallColour, -3);
        var box = stage.Place(stage.Mesh("red box", Mesh3D.Box(new Vector3(40, 40, 1), Unlit(stage, "red", new Vector3(1, 0, 0)))), new Vector3(0, 0, 80));
        var seen = stage.World.ModuleOrAdd<Viewpoint3D>();
        var own = Middle(stage, Draw(stage, 3), Vector3.Zero);
        check(Limit.AtMost(Vector3.Distance(own, WallColour), 0.02), $"{path}: the world's camera shows the wall {Said(own)}");
        seen.Tool = new ToolView3D(new Transform3D { Position = new Vector3(0, 0, 60), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) }, FieldOfView: 0.8f);
        var shown = Middle(stage, Draw(stage, 3), Vector3.Zero);
        check(Limit.AtMost(Vector3.Distance(shown, new Vector3(1, 0, 0)), 0.02), $"{path}: a tool that looks from elsewhere has the picture show the red box, as bright as through the camera {Said(shown)}");
        check(seen.TryFind(out var viewer) && viewer.Position == new Vector3(0, 0, 5) && stage.Camera.Get<Camera3D>().Value.FieldOfView == stage.Lens.FieldOfView,
              $"{path}: and the world is told of its own camera alone");
        check(stage.Scene.Seen is { } picture && Vector3.Distance(picture.Eye, new Vector3(0, 0, 60)) < 1e-3f, $"{path}: what is shown can be asked, to pick in it");
        PicturedThings(stage, box, path, check);
        seen.Tool = null;
        own = Middle(stage, Draw(stage, 3), Vector3.Zero);
        check(Limit.AtMost(Vector3.Distance(own, WallColour), 0.02), $"{path}: and the picture goes back to the camera {Said(own)}");
    }

    /// <summary>What a tool finds in the picture that it looks at, of which a box fills all.</summary>
    private static void PicturedThings(Stage stage, Entity box, GeometryPath3D path, Action<bool, string> check)
    {
        var things = new PictureThings3D(stage.Scene, new Picker3D(stage.Resources));
        var (size, met, edges) = (stage.Scene.SeenSize, new List<SeenThing>(), new List<(Vector2 From, Vector2 To)>());
        things.Ready(size / 2).Wait();
        things.At(size / 2, met);
        check(met is [{ Thing: var thing, Distance: var distance }] && thing == box && MathF.Abs(distance - 19.5f) < 0.2f, $"{path}: what is in the picture's middle is found there, as far away as it is: {met.Count}");
        things.EdgesOf(box, edges);
        var front = edges.Where(edge => MathF.Abs(edge.From.Y - edge.To.Y) < 0.01f).Select(edge => MathF.Abs(edge.From.X - edge.To.X)).DefaultIfEmpty().Max();
        // 40 metres at 19.5, seen 0.8 radians high.
        var wanted = 40 / (2 * 19.5f * MathF.Tan(0.4f)) * size.Y;
        check(edges.Count == 12 && MathF.Abs(front - wanted) < 0.5f, $"{path}: its twelve edges are where it is drawn: {front} pixels, and {wanted} wanted");
        var holder = stage.World.Spawn(Transform3D.At(0, 0, 0));
        box.SetParent(holder);
        edges.Clear();
        things.EdgesOf(holder, edges);
        check(edges.Count == 12, $"{path}: one that has nothing to see is framed by what hangs from it");
        box.SetParent(Entity.None);
        holder.Despawn();
        // From within it, half of its edges lie behind the camera, and no line is drawn there.
        var around = stage.Place(stage.Mesh("around", Mesh3D.Box(new Vector3(200, 200, 200), Unlit(stage, "around", new Vector3(0, 0, 1)))), new Vector3(0, 0, 60));
        edges.Clear();
        things.EdgesOf(around, edges);
        check(edges.Count == 8 && edges.All(edge => float.IsFinite(edge.From.X) && float.IsFinite(edge.To.X)), $"{path}: of what is all round the camera only the part before it is framed: {edges.Count}");
        around.Despawn();
    }

    /// <summary>A second camera, behind the first and looking away from it at a red box, drawing into a picture of its
    /// own, which a sprite before the wall shows: red where the sprite is, the wall around it, and the box nowhere
    /// else, the first camera seeing none of it. Resting, it goes on showing the box after that is gone.</summary>
    private static void CameraOnSprite(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path, out _);
        Wall(stage, WallColour, -3);
        var box = stage.Place(stage.Mesh("red box", Mesh3D.Box(new Vector3(40, 40, 1), Unlit(stage, "red", new Vector3(1, 0, 0)))), new Vector3(0, 0, 80));
        var camera = stage.World.Spawn(new Transform3D { Position = new Vector3(0, 0, 60), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) },
            new Camera3D(), RenderView3D.Of(Side, Side), Exposure3D.At(MathF.Log2(1 / 1.2f)));
        stage.World.Spawn(Transform3D.At(0, 0, 0), new Sprite3D { PixelSize = 1f / Side, Billboard = Billboard3D.Enabled }, new ViewTexture { View = camera.Id });
        var picture = Draw(stage, 3);
        check(graphics.Views.TryGet(camera, out var drawn) && drawn.Width == Side, $"{path}: a camera with a render view draws a picture of its own");
        var shown = Middle(stage, picture, Vector3.Zero);
        check(Limit.Above(shown.X, 0.3) && Limit.Below(shown.Y, shown.X / 4) && Limit.Below(shown.Z, shown.X / 4),
              $"{path}: and a sprite showing it shows what it sees, the red box {Said(shown)}");
        var beside = Middle(stage, picture, new Vector3(1.5f, 0, 0));
        check(Limit.AtMost(Vector3.Distance(beside, WallColour), 0.02), $"{path}: and the wall beside it, the main camera seeing no box {Said(beside)}");
        camera.Get<RenderView3D>().Value.Enabled = false;
        box.Despawn();
        shown = Middle(stage, Draw(stage, 3), Vector3.Zero);
        check(Limit.Above(shown.X, 0.3) && Limit.Below(shown.Y, shown.X / 4), $"{path}: a view that rests shows the last picture it drew {Said(shown)}");
        camera.Remove<RenderView3D>();
        Draw(stage, 1);
        check(!graphics.Views.TryGet(camera, out _), $"{path}: and lets it go with its component");
    }

    /// <summary>Two cameras with pictures of their own that come into a world that is shown already: each gets its picture within a few frames, and no
    /// frame waits for what draws it, where a graphics card draws.</summary>
    private static void CamerasThatComeLater(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int MostFrames = 2000, Tolerated = 60;
        using var stage = Dark(graphics, files, path, out _);
        Wall(stage, WallColour, -3);
        Draw(stage, 3);
        SceneRenderer3D.Repeatable = false;
        try
        {
            Entity[] cameras = [Camera(), Camera()];
            var (frames, longest) = (0, 0.0);
            while (frames++ < MostFrames && !cameras.All(camera => graphics.Views.TryGet(camera, out _)))
            {
                var began = System.Diagnostics.Stopwatch.GetTimestamp();
                stage.Draw(1);
                longest = Math.Max(longest, System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds);
            }
            check(frames > 1 && frames < MostFrames, $"{path}: two cameras that came later draw their pictures, after {frames} frames");
            if (!TestRun.IsInSoftware(graphics)) check(Limit.AtMost(longest, Tolerated), $"{path}: and none of the frames meanwhile was long ({longest:0.0} ms)");
            Console.WriteLine($"  {path}: two cameras that came later took {frames} frames, the longest {longest:0.0} ms");
            var resting = Camera();
            resting.Get<RenderView3D>().Value.Enabled = false;
            var waited = 0;
            while (waited++ < MostFrames && !stage.Renderer.IsNextViewReady) stage.Draw(1);
            check(waited < MostFrames, $"{path}: what draws a camera's picture is made while the camera still rests");
            resting.Get<RenderView3D>().Value.Enabled = true;
            stage.Draw(1);
            check(graphics.Views.TryGet(resting, out _), $"{path}: and its first picture is there in the frame it is turned on");
        }
        finally
        {
            SceneRenderer3D.Repeatable = true;
        }

        Entity Camera() => stage.World.Spawn(new Transform3D(), new Camera3D(), RenderView3D.Of(Side, Side));
    }

    /// <summary>A camera's view of a box that turns from red to green in one frame: at once where none of the last picture
    /// stays, and where half stays, half red in the next picture, a quarter in the one after, and none in the end. The first
    /// picture it draws has nothing under it to stay.</summary>
    private static void CameraThatSmears(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float half = 0.5f;
        const int settling = 12, rounding = 3;
        using var stage = Dark(graphics, files, path, out _);
        var paint = Unlit(stage, "changing", Vector3.UnitX);
        stage.Place(stage.Mesh("box", Mesh3D.Box(new Vector3(40, 40, 1), paint)), new Vector3(0, 0, 80));
        var camera = stage.World.Spawn(new Transform3D { Position = new Vector3(0, 0, 60), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) },
            new Camera3D(), RenderView3D.Of(Side, Side) with { Persistence = half }, Exposure3D.At(MathF.Log2(1 / 1.2f)));

        (int Red, int Green) See(int frames)
        {
            Draw(stage, frames);
            if (!graphics.Views.TryGet(camera, out var view)) return default;
            var seen = new byte[Side * Side * 4];
            graphics.Device.ReadTexture(view.Texture, seen);
            var middle = (int)(Side / 2 * Side + Side / 2) * 4;
            return (seen[middle], seen[middle + 1]);
        }

        void Turn(Vector3 color)
        {
            var material = stage.Resources.Get(paint)!;
            material.Color = new Vector4(color, 1);
            material.Changed();
        }

        var first = See(1);
        var red = See(settling);
        check(Math.Abs(first.Red - red.Red) <= rounding && Limit.Above(red.Red, 100) && red.Green == 0,
              $"{path}: a camera that keeps half of its last picture has nothing to keep in its first ({first}, then {red})");
        Turn(Vector3.UnitY);
        var (next, after, settled) = (See(1), See(1), See(settling));
        check(Limit.AtMost(Math.Abs(next.Red - red.Red * half), rounding) && Limit.Above(next.Green, rounding),
              $"{path}: what it saw stays by half in its next picture {next}");
        check(Limit.AtMost(Math.Abs(after.Red - red.Red * half * half), rounding), $"{path}: by a quarter in the one after {after}");
        check(settled.Red <= rounding && Limit.AtMost(Math.Abs(settled.Green - red.Red), rounding), $"{path}: and not at all in the end {settled}");
        camera.Get<RenderView3D>().Value.Persistence = 0;
        See(1);
        Turn(Vector3.UnitX);
        next = See(1);
        check(next.Green == 0 && Limit.AtMost(Math.Abs(next.Red - red.Red), rounding), $"{path}: one that keeps nothing shows only what it sees {next}");
    }

    /// <summary>Two cameras that draw twenty pictures a second, for a fifth of a second of sixty frames each: they draw as many as
    /// they are to, never both in one frame, and a picture stays shown until the next. One with no rate again draws every
    /// frame.</summary>
    private static void CamerasThatTakeTurns(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int cameraCount = 2, frames = 12, picturesPerSecond = 20, wanted = 4;
        using var stage = Dark(graphics, files, path, out _);
        var cameras = Enumerable.Range(0, cameraCount).Select(_ => stage.World.Spawn(Transform3D.At(0, 0, 60), new Camera3D(),
            RenderView3D.Of(Side, Side) with { PicturesPerSecond = picturesPerSecond })).ToArray();
        // Their first pictures, which each draws as soon as it can.
        Draw(stage, cameraCount + 1);
        var (drawn, shown, together) = (new int[cameras.Length], new Texture[cameras.Length], 0);
        for (var frame = -1; frame < frames; frame++)
        {
            Draw(stage, 1);
            var now = 0;
            for (var index = 0; index < cameras.Length; index++)
            {
                check(graphics.Views.TryGet(cameras[index], out var view), $"{path}: a camera between two pictures shows its last");
                if (frame >= 0 && view.Texture != shown[index])
                {
                    drawn[index]++;
                    now++;
                }
                shown[index] = view.Texture;
            }
            together = Math.Max(together, now);
        }
        check(drawn.All(count => Math.Abs(count - wanted) <= 1),
              $"{path}: cameras draw as many pictures a second as they are to: {string.Join(", ", drawn)}");
        check(together == 1, $"{path}: and take turns, never two of them in one frame: {together}");
        cameras[0].Get<RenderView3D>().Value.PicturesPerSecond = 0;
        for (var frame = 0; frame < 2; frame++)
        {
            Draw(stage, 1);
            graphics.Views.TryGet(cameras[0], out var view);
            check(view.Texture != shown[0], $"{path}: one with no rate of its own draws every frame");
            shown[0] = view.Texture;
        }
    }

    /// <summary>A report of what the passes take on the card tells the main picture's and a camera's apart, and goes on once the camera is gone.</summary>
    private static void PassesNamedByPicture(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const string ofMain = "shade", ofCamera = "camera picture: shade";
        const int mostFrames = 600, framesAfter = 4;
        using var stage = Dark(graphics, files, path, out _);
        var camera = stage.World.Spawn(Transform3D.At(0, 0, 60), new Camera3D(), RenderView3D.Of(Side, Side));
        FrameParts.Begin();
        try
        {
            var frame = 0;
            for (; frame < mostFrames && !(Told(ofMain) && Told(ofCamera)); frame++) Draw(stage, 1);
            check(frame < mostFrames, $"{path}: the main picture's passes are told by their names and a camera's by the camera's");
            camera.Despawn();
            Draw(stage, framesAfter);
        }
        finally
        {
            FrameParts.End();
            FrameParts.OfFrame.Clear();
        }

        static bool Told(string pass) => FrameParts.OfCard.Any(told => told.Pass == pass);
    }

    /// <summary>A 2D world's picture, green on its left and blue on its right, on a quad beside it: green on the quad's
    /// left and blue on its right; the pointer over the quad's left meets the picture a quarter across and half down,
    /// and off the quad meets nothing.</summary>
    private static void WorldOnMesh(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path, out _);
        Wall(stage, WallColour, -3);
        var texels = new byte[Side * Side * 4];
        for (var at = 0; at < texels.Length; at += 4)
        {
            var left = at / 4 % Side < Side / 2;
            (texels[at], texels[at + 1], texels[at + 2], texels[at + 3]) = (0, left ? (byte)255 : (byte)0, left ? (byte)0 : (byte)255, 255);
        }
        var drawn = graphics.Device.CreateTexture(new TextureDesc { Width = Side, Height = Side, Format = GraphicsDevice.ColorFormat, Usage = Usage.Sampled },
            texels, "2D world picture test");
        try
        {
            var screen = Quad(stage, "screen", default, Vector3.Zero, ScreenSize);
            // A nit of the screen's white, which the stage's exposure shows as one.
            screen.Add(new RenderView2D { Width = Side, Height = Side, Intensity = 1 / Fluxion.Renderer3D.WorldScreens3D.WhiteNits });
            graphics.Views.Publish(screen, drawn, Side, Side);
            var picture = Draw(stage, 3);
            var (left, right) = (Middle(stage, picture, new Vector3(-ScreenSize / 4, 0, 0)), Middle(stage, picture, new Vector3(ScreenSize / 4, 0, 0)));
            check(Limit.Above(left.Y, 0.5) && Limit.Below(left.Y, 1.5) && Limit.Below(left.X, 0.05) && Limit.Below(left.Z, 0.05),
                  $"{path}: a 2D world on a mesh gives off its picture's light, green on its left {Said(left)}");
            check(Limit.Above(right.Z, 0.5) && Limit.Below(right.Z, 1.5) && Limit.Below(right.X, 0.05) && Limit.Below(right.Y, 0.05),
                  $"{path}: and blue on its right {Said(right)}");
            var scene = stage.World.ModuleOrAdd<Scene3D>();
            var pointers = stage.World.ModuleOrAdd<World2DPointers>();
            var (x, y) = stage.PixelOf(new Vector3(-ScreenSize / 4, 0, 0));
            stage.Renderer.PointScreens(stage.World, scene, new Vector2(x + 0.5f, y + 0.5f));
            var met = pointers.TryGet(screen.Id, out var at);
            check(met && MathF.Abs(at.X - Side / 4f) < PointerTolerance && MathF.Abs(at.Y - Side / 2f) < PointerTolerance,
                  $"{path}: the pointer over its left meets the picture a quarter across and half down: {met}, {at}");
            (x, y) = stage.PixelOf(new Vector3(ScreenSize, 0, 0));
            stage.Renderer.PointScreens(stage.World, scene, new Vector2(x, y));
            check(!pointers.TryGet(screen.Id, out _), $"{path}: and off it meets nothing");
            graphics.Views.Forget(screen);
        }
        finally
        {
            graphics.Device.Destroy(drawn);
        }
    }
}
