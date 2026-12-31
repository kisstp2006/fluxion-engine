// SPDX-License-Identifier: MIT OR Apache-2.0
// Where an entity is in the world whatever it hangs from, the scripts of a world by
// their type, and the files of a scene made ready while another plays.
using System.Numerics;
using Fluxion.Core.Memory;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Renderer2D;

internal static partial class Program
{
    private static void PlacesInTheWorld()
    {
        using var world = TestWorld();
        bool near(Vector3 one, Vector3 other) => Vector3.Distance(one, other) < Tolerance * 10;
        // A quarter turn to the left, twice as large, ten to the right.
        var parent = world.Spawn(new Transform3D { Position = new Vector3(10, 0, 0), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), Scale = new Vector3(2) });
        var child = world.Spawn(Transform3D.At(0, 1, -3));
        child.SetParent(parent);
        Check(near(child.WorldPosition, new Vector3(4, 2, 0)) && near(child.WorldPlace.Scale, new Vector3(2)), $"a child's place in the world: {child.WorldPosition}");
        Check(near(child.ToWorld(-Vector3.UnitZ), new Vector3(2, 2, 0)) && near(child.ToLocal(new Vector3(2, 2, 0)), -Vector3.UnitZ), "a point of its own space and back");
        child.WorldPosition = new Vector3(0, 5, 0);
        Check(near(child.WorldPosition, new Vector3(0, 5, 0)) && near(child.Get<Transform3D>().Value.Position, new Vector3(0, 2.5f, -5)), "put somewhere in the world, through its parent");
        child.LookAt(new Vector3(0, 5, 9));
        Check(near(child.WorldPlace.Forward, Vector3.UnitZ) && near(child.WorldPosition, new Vector3(0, 5, 0)) && near(child.WorldPlace.Scale, new Vector3(2)), "turned to a point of the world, staying where it is");
        child.WorldRotation = Quaternion.Identity;
        Check(near(child.WorldPlace.Forward, -Vector3.UnitZ), "and turned in the world");
        Check(Throws<InvalidOperationException>(() => _ = world.Spawn().WorldPosition), "an entity with no place says so");

        // Its place alone is asked for by a shorter way, which has to come to the same, uneven scales and all.
        Entity at = default, flat = default;
        for (var link = 1; link <= 12; link++)
        {
            var (inner, innerFlat) = (world.Spawn(new Transform3D { Position = new(link, 0.3f * link, -1), RotationDegrees = new(10 * link, 25, link), Scale = new(1, 1 + 0.1f * link, 0.7f) }),
                                      world.Spawn(new Transform2D { Position = new(link, 7), Rotation = 0.4f * link, ScaleX = 1.2f, ScaleY = 0.9f }));
            if (link == 6) (inner, innerFlat) = (world.Spawn(), world.Spawn());
            if (link > 1)
            {
                inner.SetParent(at);
                innerFlat.SetParent(flat);
            }
            (at, flat) = (inner, innerFlat);
            if (link == 6) continue;
            Check(at.WorldPosition == at.WorldPlace.Position, $"a place alone is that of the whole transform, {link} deep: {at.WorldPosition}, {at.WorldPlace.Position}");
            Check(world.ModuleOrAdd<Transforms2D>().TryWorldTransform(flat.Id, out var whole) && flat.PlaceIn2D() == whole.Position, $"and in 2D: {flat.PlaceIn2D()}, {whole.Position}");
        }
    }

    private static unsafe void TextsOfCalls()
    {
        foreach (var text in (string[])["player", "", "játékosok 🎈 és mások", new string('a', 300), new string('é', 300), "the end is not plain: ő"])
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(text);
            fixed (byte* at = bytes)
            {
                var given = new ApiText(at, (nuint)bytes.Length);
                void* argument = &given;
                var args = &argument;
                Check(new ApiArgs(args).Chars(0).SequenceEqual(text) && new ApiArgs(args).Text(0) == text, $"a text comes to a call as it was given: {text}");
            }
        }
    }

    private static void MemoryForAWhile()
    {
        var numbers = new WorkMemory<int>(5);
        for (var at = 0; at < numbers.Length; at++) numbers[at] = at * at;
        Check(numbers.AsSpan().SequenceEqual([0, 1, 4, 9, 16]) && numbers.AsSpan(3, 2).SequenceEqual([9, 16]), "work memory holds what was written, whole and in part");
        Check(Throws<ArgumentOutOfRangeException>(() => numbers[5] = 0) && Throws<ArgumentOutOfRangeException>(() => numbers[-1] = 0), "and nothing past its ends");
        numbers.Dispose();
        numbers.Dispose();
        Check(numbers.Length == 0 && numbers.AsSpan().IsEmpty && Throws<ArgumentOutOfRangeException>(() => numbers[0] = 0), "let go of twice it is empty");
        using var none = new WorkMemory<int>(0);
        Check(none.AsSpan().IsEmpty, "none of it is none");
    }

    private static void ScriptsByType()
    {
        using var world = TestWorld();
        Check(world.FindScript<FramesOnly>() is null && world.AllScripts<FramesOnly>().Count == 0, "a world with no scripts has none of a type");
        var second = world.Spawn();
        var first = world.Spawn().AddScript<FramesOnly>();
        var other = world.Spawn().AddScript(new Throwing());
        var later = second.AddScript<FramesOnly>();
        Check(world.FindScript<FramesOnly>() == first && world.AllScripts<FramesOnly>().SequenceEqual([first, later]), "found by their type, in the order they were added");
        Check(world.AllScripts<Script>().Count == 3 && world.FindScript<Throwing>() == other, "and by the type they are made from");
        first.Entity.Despawn();
        Check(world.FindScript<FramesOnly>() == later && world.AllScripts<FramesOnly>().Count == 1, "one whose entity died is none");
    }

    private sealed class SlowReadier : ISceneReadier
    {
        public int Asked, LetGo;
        private SceneContents? _scene;

        public float Ready(SceneContents scene, TimeSpan time)
        {
            if (_scene != scene) scene.WhenLetGo(() => LetGo++);
            _scene = scene;
            return scene.AllRead ? Math.Min(++Asked / 2f, 1) : 0;
        }
    }

    /// <summary>What a component's field holds says what a file is read as where its ending does not, as a picture in 3D is another one than in 2D: it is read
    /// before the scene opens, and not by the game's thread as the component is made.</summary>
    private static void FilesOfFieldsReadAhead()
    {
        var project = ProjectWith("fields-ahead", """{ "fluxion_project": 2 }""");
        File.WriteAllText(Path.Combine(project, "note.txt"), "a note");
        File.WriteAllText(Path.Combine(project, "next.scene"), """{ "fluxion_scene": 3, "entities": [ { "Noted": { "note": "res://note.txt" } }, { "Noted": { "note": "res://none.odd" } } ] }""");
        using var application = new GameApplication(Headless(project, NewFolder("fields-ahead-player")));
        application.SetState(new Jumping());
        var preload = application.Preload("res://next.scene");
        for (var frame = 0; frame < 1000 && !preload.Finished; frame++)
        {
            application.RunFrame();
            Thread.Sleep(1);
        }
        Check(preload.Finished && application.Resources.LoadedFrom<TextResource>(["res://note.txt"]).Single().Text == "a note", "a file is read ahead as what the field that names it holds");
        Check(!application.Resources.HoldsAny<TextResource>(static text => text.Text != "a note"), "and one that is no such file is not");
        preload.LetGo();
    }

    private static void ScenesMadeReady()
    {
        var project = ProjectWith("preload", """{ "fluxion_project": 2 }""");
        File.WriteAllText(Path.Combine(project, "note.txt"), "a note");
        File.WriteAllText(Path.Combine(project, "next.scene"), """{ "fluxion_scene": 3, "entities": [ { "name": "res://note.txt" } ] }""");
        using var application = new GameApplication(Headless(project, NewFolder("preload-player")));
        application.Resources.AddKind<TextResource>(".txt");
        var readier = new SlowReadier();
        application.SceneReadiers.Add(readier);
        application.SetState(new Jumping());
        var preload = application.Preload("res://next.scene");
        Check(preload is { Finished: false, Error: null }, "on its way");
        var progress = 0f;
        for (var frame = 0; frame < 1000 && !preload.Finished; frame++)
        {
            application.RunFrame();
            Check(preload.Progress >= progress, "its progress only grows");
            progress = preload.Progress;
            Thread.Sleep(1);
        }
        Check(preload is { Finished: true, Progress: 1 } && readier.Asked == 2, $"read and taken in, a little a frame: {readier.Asked}");
        Check(application.Resources.LoadedFrom<TextResource>(["res://note.txt"]).Single().Text == "a note" && application.State!.World.Roots.Count == 0,
              "its files are here, and nothing of it is in the world");
        var used = application.Resources.Load<TextResource>("res://note.txt");
        Check(readier.LetGo == 0, "whoever readies it may hold what it needs meanwhile");
        preload.LetGo();
        preload.LetGo();
        Check(readier.LetGo == 1, "and is told once to let go of it");
        Check(application.Resources.Get(used) is { Text: "a note" }, "let go, a file somebody uses stays");
        application.Resources.Release(used);
        Check(!application.Resources.LoadedFrom<TextResource>(["res://note.txt"]).Any(), "and goes with the last who does");
        var turnedBack = application.Preload("res://next.scene");
        turnedBack.LetGo();
        for (var frame = 0; frame < 3; frame++) application.RunFrame();
        Check(turnedBack is { Finished: true, Error: null } && !application.Resources.LoadedFrom<TextResource>(["res://note.txt"]).Any(), "one let go on its way is not waited for");
        var missing = application.Preload("res://none.scene");
        Check(missing is { Finished: true, Error: not null }, "a scene that is not there says so");
    }
}

/// <summary>A component that names a file by the type of its field alone.</summary>
[Component(Name = "Noted", SnakeCaseFields = true)]
internal struct Noted
{
    public Handle<TextResource> Note;
}
