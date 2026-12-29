// SPDX-License-Identifier: MIT OR Apache-2.0
// Where an entity is in the world whatever it hangs from, the scripts of a world by
// their type, and the files of a scene made ready while another plays.
using System.Numerics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;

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
