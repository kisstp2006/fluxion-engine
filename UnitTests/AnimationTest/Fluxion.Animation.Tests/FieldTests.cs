// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests
{
    /// <summary>The fields that tracks name: a component's of whatever name, each of the kind its code gives it, and nothing written into one that does not take it.</summary>
    internal static class FieldTests
    {
        private const string Gauge = "Fluxion.Animation.Tests.Fields.Gauge";

        public static void Run()
        {
            ComponentsInANamespaceAreFound();
            NewerCodeAndLaterCodeAreFound();
            KindsAreThoseOfTheCode();
            WhatIsNoNumberIsRefused();
            OnlyWhatFitsIsWritten();
            KeysAreReadForTheirField();
            AKeyTakesWhatASceneHas();
            AColorOfThreeNumbersIsSolid();
            WhatDoesNotFitIsToldOf();
            NamesOfMembersEitherWay();
            BytesAreKeptAndGivenBack();
            AFieldIsGivenByItsTextInAScene();
        }

        private static Span<byte> BytesOf<T>(ref T value) where T : unmanaged => MemoryMarshal.AsBytes(new Span<T>(ref value));

        private static ValueKind KindOf(string field) => PropertyField.Resolve($"{Gauge}.{field}")?.Kind ?? ValueKind.None;

        private static void ComponentsInANamespaceAreFound()
        {
            Check(SceneComponents.Find(Gauge) is not null, "a component with no name of its own has its namespace in it");
            Check(PropertyField.Resolve($"{Gauge}.Value") is { Kind: ValueKind.Number, Component.Name: Gauge }, "and a track finds its fields");
            Check(KindOf("Inner.Lean.X") == ValueKind.Number, "also parts of parts");
            // One component's name with a dot after it may start another's.
            Check(PropertyField.Resolve("Fluxion.Animation.Tests.Fields.Gauge.More.Amount") is { Component.Name: "Fluxion.Animation.Tests.Fields.Gauge.More" }, "a component whose name goes on from another's");
            Check(PropertyField.Resolve("Fluxion.Animation.Value") is null && PropertyField.Resolve(Gauge) is null, "no name but a component's");
            var (_, world) = Apps.QuarterSecondApp();
            var it = world.Spawn(new Fields.Gauge());
            Check(PropertyField.Resolve($"{Gauge}.Value")!.Write(world.Entities, it.Id, TrackValue.Of(3f)) && it.Get<Fields.Gauge>().Value.Value == 3, "and moves them");
        }

        /// <summary>Hot reload hands in a newer type under the same name, whose fields may lie elsewhere, and a plugin that is loaded later brings names nobody knew.</summary>
        private static void NewerCodeAndLaterCodeAreFound()
        {
            static void HandIn<T>(string name) where T : unmanaged =>
                SceneComponents.Add<T>(name, default, static (SceneReader _, ref Utf8JsonReader _, ref T _) => false, static (SceneWriter _, in T _, in T _) => { }, null,
                    new SceneField("value", "Value", typeof(float), FieldHints.None));
            const string Reloaded = "TestsOwnReloaded";
            Check(PropertyField.Resolve($"{Reloaded}.value") is null, "nobody knows it yet");
            HandIn<Fields.Older>(Reloaded);
            var older = PropertyField.Resolve($"{Reloaded}.value");
            Check(older?.Component.Type == typeof(Fields.Older), "found once it has come, though it was looked for before");
            Check(ReferenceEquals(older, PropertyField.Resolve($"{Reloaded}.value")), "and kept");
            HandIn<Fields.Newer>(Reloaded);
            var newer = PropertyField.Resolve($"{Reloaded}.value");
            Check(newer?.Component.Type == typeof(Fields.Newer), "newer code's component takes the older's place");
            var (_, world) = Apps.QuarterSecondApp();
            var it = world.Spawn(new Fields.Newer { Before = 1 });
            newer!.Write(world.Entities, it.Id, TrackValue.Of(5f));
            Check(it.Get<Fields.Newer>().Value is { Before: 1, Value: 5 }, "its field at its new place");
        }

        private static void KindsAreThoseOfTheCode()
        {
            Check(KindOf("Turn") == ValueKind.Rotation, "a rotation");
            Check(KindOf("Margins") == ValueKind.Vector4, "four numbers that are no rotation");
            Check(KindOf("Tint") == ValueKind.Color, "a colour, whatever its parts are spelt like");
            Check(KindOf("Inner.Lean") == ValueKind.Rotation && KindOf("Inner.Edges") == ValueKind.Vector4, "the same inside a struct of the game's");
            Check(KindOf("Inner.Turns[1]") == ValueKind.Rotation, "and in a list of them");
            Check(KindOf("Parts[1].Lean") == ValueKind.Rotation && KindOf("Parts[1].Edges") == ValueKind.Vector4, "and in a list of structs");
            Check(KindOf("x,y,z,w") == ValueKind.Rotation, "a rotation saved as four numbers");
            Check(KindOf("Value,Inner.Much") == ValueKind.Vector2 && KindOf("Value,Inner.Much,x,y") == ValueKind.Vector4, "numbers taken together");
            Check(KindOf("Value,Inner.Much,x,y,z") == ValueKind.None, "but no more than four");
            Check(PropertyField.Resolve("Transform3D.rotation")!.Kind == ValueKind.Rotation && PropertyField.Resolve("Appearance.modulate")!.Kind == ValueKind.Color, "the engine's own as before");

            var (_, world) = Apps.QuarterSecondApp();
            var it = world.Spawn(new Fields.Gauge());
            var margins = PropertyField.Resolve($"{Gauge}.Margins")!;
            margins.Write(world.Entities, it.Id, TrackValue.Of(new Vector4(10, 20, 30, 40)));
            Check(margins.TryRead(world.Entities, it.Id, out var read) && read == TrackValue.Of(new Vector4(10, 20, 30, 40)), "read back as they were written");
            Check(TrackValue.Lerp(TrackValue.Of(Vector4.Zero), read, 0.5f).Data == new Vector4(5, 10, 15, 20), "half way is half of each");
            Check(Pose.Added(read, TrackValue.Of(new Vector4(2)), default, 0.5f).Data == new Vector4(11, 21, 31, 41), "and added to as other vectors are");
        }

        /// <summary>A float cannot hold every handle or set of layers, and half a handle is another resource.</summary>
        private static void WhatIsNoNumberIsRefused()
        {
            foreach (var field in (string[])["Bones", "Bones.index", "Bones.Index", "Bones.generation", "Inner.Held", "Inner.Held.Index", "Shown", "Shown.Number", "Layers", "Inner.Mask", "Parts[0].Mask", "Friend"])
                Check(KindOf(field) == ValueKind.None, $"{field} is no number to move");
            foreach (var engines in (string[])["Sprite2D.texture.index", "Sprite2D.render_layers", "Camera3D.cull_mask", "Skeleton3D.skeleton.index"])
                Check(PropertyField.Resolve(engines) is null, $"{engines} is no number to move");
            Check(KindOf("Count") == ValueKind.Number && KindOf("On") == ValueKind.Flag && KindOf("Mix") == ValueKind.Name, "other whole numbers, flags and members move");
        }

        private static void OnlyWhatFitsIsWritten()
        {
            var (_, world) = Apps.QuarterSecondApp();
            var start = new Fields.Gauge { Value = 1, Margins = new(1, 2, 3, 4), Turn = Quaternion.Identity, Tint = new Color(1, 1, 1), Mix = Fields.Mixing.Add, Count = 7, On = true };
            var it = world.Spawn(start);
            bool Writes(string field, TrackValue value)
            {
                it.Get<Fields.Gauge>().Value = start;
                var written = PropertyField.Resolve($"{Gauge}.{field}")!.Write(world.Entities, it.Id, value);
                if (!written) Check(BytesOf(ref it.Get<Fields.Gauge>().Value).SequenceEqual(BytesOf(ref start)), $"a {value.Kind} refused by {field} changes nothing");
                return written;
            }
            var (color, turn, four) = (TrackValue.OfColor(new Vector4(0.5f)), TrackValue.Of(Quaternion.CreateFromYawPitchRoll(1, 0, 0)), TrackValue.Of(new Vector4(5)));
            Check(!Writes("Turn", color) && !Writes("Turn", four) && Writes("Turn", turn), "a rotation takes a rotation alone");
            Check(!Writes("Tint", turn) && Writes("Tint", color) && Writes("Tint", four), "a colour takes no rotation");
            Check(Writes("Margins", four) && Writes("Margins", color) && Writes("Margins", turn), "four numbers take any four");
            Check(!Writes("Mix", color) && Writes("Mix", TrackValue.OfName("Multiply")) && Writes("Mix", TrackValue.Of(2f)) && !Writes("Mix", TrackValue.OfName("Nowhere")), "a member takes its name or its number");
            Check(!Writes("Value", TrackValue.Of(Vector3.One)) && !Writes("Value", TrackValue.OfName("Add")) && Writes("Value", TrackValue.Of(2f)) && Writes("Value", TrackValue.Of(true)), "a number takes no vector and no name");
            Check(Writes("On", TrackValue.Of(0f)) && !it.Get<Fields.Gauge>().Value.On && !Writes("On", color), "a flag takes a number, as clips have had them");
            Check(!Writes("Value,Inner.Much", TrackValue.Of(1f)), "two numbers take no one");
            Check(!Writes("Value", default), "and none takes nothing");
        }

        private const string KeysText = """
            { "fluxion_animation": 1, "animations": [ { "name": "all", "length": 1, "tracks": [
              { "target": "", "property": "Fluxion.Animation.Tests.Fields.Gauge.Mix", "keys": [ { "time": 0, "value": "Add" }, { "time": 0.25, "value": "Face" }, { "time": 0.5, "value": "Bad" }, { "time": 0.75, "value": "multiply" } ] },
              { "target": "", "property": "Fluxion.Animation.Tests.Fields.Gauge.Turn", "keys": [ { "time": 0, "value": [0, 0, 0, 1] }, { "time": 1, "value": { "x": 0, "y": 1, "z": 0, "w": 0 } } ] },
              { "target": "", "property": "Fluxion.Animation.Tests.Fields.Gauge.Margins", "keys": [ { "time": 0, "value": [1, 2, 3, 4] }, { "time": 1, "value": { "x": 5, "y": 6, "z": 7, "w": 8 } } ] },
              { "target": "", "property": "Fluxion.Animation.Tests.Fields.Gauge.Tint", "keys": [ { "time": 0, "value": "ff0000" }, { "time": 1, "value": "#00ff00" } ] },
              { "target": "", "property": "Fluxion.Animation.Tests.Fields.Gauge.On", "keys": [ { "time": 0, "value": 1 }, { "time": 1, "value": false } ] },
              { "target": "", "property": "Unknown.mode", "keys": [ { "time": 0, "value": "Add" }, { "time": 1, "value": "#ff0000" } ] },
              { "target": "Rig", "bone": "Arm", "property": "rotation", "keys": [ { "time": 0, "value": [0, 0, 0, 1] } ] },
              { "target": "Body", "humanoid": "hips", "property": "rotation", "keys": [ { "time": 0, "value": [0, 0, 0, 1] } ] }
            ] } ] }
            """;

        private static void KeysAreReadForTheirField()
        {
            var library = AnimationFile.Read(KeysText, "keys.anim");
            var again = AnimationFile.Read(AnimationFile.Write(library), "again.anim");
            foreach (var clip in (AnimationClip[])[library.Clips[0], again.Clips[0]])
            {
                TrackValue[] Values(int track) => [.. clip.Tracks[track].Keys.Select(static key => key.Value)];
                Check(Values(0).Select(static value => value.Kind == ValueKind.Name ? value.Name : $"{value.Kind}").SequenceEqual(["Add", "Face", "Bad", "multiply"]), "members whose names read as colours are names");
                Check(Values(1).All(static value => value.Kind == ValueKind.Rotation) && Values(1)[0].Rotation == Quaternion.Identity, "a rotation as a scene writes it is one");
                Check(Values(2).SequenceEqual([TrackValue.Of(new Vector4(1, 2, 3, 4)), TrackValue.Of(new Vector4(5, 6, 7, 8))]), "four numbers are four numbers however they are written");
                Check(Values(3).SequenceEqual([TrackValue.OfColor(new Vector4(1, 0, 0, 1)), TrackValue.OfColor(new Vector4(0, 1, 0, 1))]), "a colour's text is a colour with or without its mark");
                Check(Values(4)[0].Number == 1 && !Values(4)[1].Flag, "a flag may be a number");
                Check(Values(5) is [{ Kind: ValueKind.Name, Name: "Add" }, { Kind: ValueKind.Color }], "of a field nobody knows only a marked text is a colour, and what may be a name is kept");
                Check(Values(6)[0].Kind == ValueKind.Rotation && Values(7)[0].Kind == ValueKind.Rotation, "a bone's turn too");
            }
        }

        /// <summary>A scene has a component's vectors as objects and a script's as lists: either is a key's value as it stands there.</summary>
        private static void AKeyTakesWhatASceneHas()
        {
            var (_, world) = Apps.QuarterSecondApp();
            var turn = Quaternion.CreateFromYawPitchRoll(0.3f, 0.2f, 0.1f);
            var it = world.Spawn(new Transform3D { Position = new(1, 2, 3), Rotation = turn, Scale = new(4, 5, 6) }, new Appearance { Modulate = new Color(0.1f, 0.2f, 0.3f, 0.4f) },
                new Fields.Gauge { Value = 7, Margins = new(1, 2, 3, 4), Turn = turn, Tint = new Color(0.5f, 0.6f, 0.7f, 0.8f), Mix = Fields.Mixing.SlowlyOver, On = true });
            foreach (var property in (string[])["Transform3D.position", "Transform3D.rotation", "Transform3D.scale", "Appearance.modulate", $"{Gauge}.Value", $"{Gauge}.Margins", $"{Gauge}.Turn", $"{Gauge}.Tint", $"{Gauge}.Mix", $"{Gauge}.On"])
            {
                var field = PropertyField.Resolve(property)!;
                field.TryRead(world.Entities, it.Id, out var there);
                using var scene = JsonDocument.Parse(SceneParts.Get(it, field.Component.Name)!);
                var text = scene.RootElement.GetProperty(property[(property.LastIndexOf('.') + 1)..]);
                Check(AnimationFile.ValueOf(text, field.Kind) is { } value && value.Kind == field.Kind, $"{property} of a scene, {text}, is a {field.Kind}");
                field.Write(world.Entities, it.Id, AnimationFile.ValueOf(text, field.Kind)!.Value);
                Check(field.TryRead(world.Entities, it.Id, out var after) && after == there, $"{property} is {after} by it, and was {there}");
            }
            using var parts = JsonDocument.Parse("""{ "short": { "x": 1, "y": 2 }, "list": [1, 2, 3] }""");
            Check(AnimationFile.ValueOf(parts.RootElement.GetProperty("short"), ValueKind.Vector3) is null, "one with a part missing is none");
            Check(AnimationFile.ValueOf(parts.RootElement.GetProperty("list"), ValueKind.Vector3) == TrackValue.Of(new Vector3(1, 2, 3)), "a list as before");
        }

        /// <summary>A track of one key, as its library is read.</summary>
        private static AnimationTrack TrackOf(string field, string key, string more = "") =>
            AnimationFile.Read($$"""{ "fluxion_animation": 1, "animations": [ { "name": "one", "tracks": [ { "target": "", "property": "{{Gauge}}.{{field}}", "keys": [ { "time": 0, "value": {{key}}{{more}} } ] } ] } ] }""", $"{field}.anim").Clips[0].Tracks[0];

        private static void AColorOfThreeNumbersIsSolid()
        {
            var (_, world) = Apps.QuarterSecondApp();
            var it = world.Spawn(new Fields.Gauge());
            var track = TrackOf("Tint", "[1, 0.5, 0.2]", ", \"out\": [0.1, 1, 2, 3]");
            Check(track.Keys[0].Value == TrackValue.OfColor(new Vector4(1, 0.5f, 0.2f, 1)), "a colour of three numbers is one, and solid: " + track.Keys[0].Value);
            Check(PropertyField.Resolve(track.Property)!.Write(world.Entities, it.Id, track.Keys[0].Value) && it.Get<Fields.Gauge>().Value.Tint == new Color(1, 0.5f, 0.2f), "and moves its field");
            Check(track.HandlesOf(track.Keys[0]).Out is { Time: 0.1f } handle && handle.Value == new Vector4(1, 2, 3, 0), "a handle of three leaves how solid it is alone");
            Check(TrackOf("Tint", "[1, 0.5, 0.2, 0]").Keys[0].Value.Data.W == 0, "one of four is as it says");
        }

        private sealed class Heard(List<string> said) : LogWriter
        {
            public override void Write(in LogEntry entry) => said.Add(entry.Text);
        }

        private static void WhatDoesNotFitIsToldOf()
        {
            var said = new List<string>();
            var heard = new Heard(said);
            Log.AddWriter(heard);
            foreach (var (field, key) in ((string, string)[])[("Tint", "[1, 1, 1]"), ("Tint", "\"#ffcc66\""), ("Margins", "\"#ffcc66\""), ("Value", "true"), ("On", "1"), ("Mix", "2"), ("Turn", "[0, 0, 0, 1]"), ("Nothing", "[1, 2]")]) TrackOf(field, key);
            Check(said.Count == 0, "what fits is not told of: " + string.Join("; ", said));
            TrackOf("Value", "\"#ffcc66\"");
            TrackOf("Turn", "[1, 2, 3]");
            Log.RemoveWriter(heard);
            Check(said is [var color, var turn] && color.Contains("Value.anim") && color.Contains("Color") && turn.Contains("Turn"), "what does not is, with its file: " + string.Join("; ", said));
        }

        private static void NamesOfMembersEitherWay()
        {
            var (_, world) = Apps.QuarterSecondApp();
            var it = world.Spawn(new Fields.Gauge());
            var mix = PropertyField.Resolve($"{Gauge}.Mix")!;
            foreach (var (text, member) in ((string, Fields.Mixing)[])[("SlowlyOver", Fields.Mixing.SlowlyOver), ("Add", Fields.Mixing.Add), ("slowly_over", Fields.Mixing.SlowlyOver), ("bad", Fields.Mixing.Bad)])
            {
                Check(mix.Write(world.Entities, it.Id, TrackValue.OfName(text)) && it.Get<Fields.Gauge>().Value.Mix == member, $"{text} is a member as code or a scene spells it");
                var name = TrackValue.OfName(text);
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var time = 0; time < 100; time++) mix.Write(world.Entities, it.Id, name);
                Check(GC.GetAllocatedBytesForCurrentThread() == before, "and writing it leaves no garbage");
            }
        }

        /// <summary>What a field held before something moved it goes back bit for bit, whatever is in it.</summary>
        private static void BytesAreKeptAndGivenBack()
        {
            var (application, world) = Apps.QuarterSecondApp();
            var friend = world.Spawn();
            var start = new Fields.Gauge
            {
                Value = BitConverter.Int32BitsToSingle(0x7FC12345), Margins = new(1, 2, 3, 4), Turn = new Quaternion(9, 9, 9, 9), Mix = Fields.Mixing.Face, Layers = 0x89ABCDEF, Count = int.MaxValue, On = true,
                Friend = friend.Id, Bones = application.Resources.Add("bones", new Skeleton([new Bone("Hips")])),
            };
            (start.Inner.Mask, start.Inner.Lean) = (0xFFFFFFFF, Quaternion.Identity);
            var it = world.Spawn(start);
            foreach (var (path, size) in ((string, int)[])[("Value", 4), ("Margins", 16), ("Turn", 16), ("Mix", 1), ("Layers", 4), ("Count", 4), ("On", 1), ("Friend", 8), ("Bones", 8), ("Inner.Mask", 4),
                ("Inner.Held", 8), ("Inner", Unsafe.SizeOf<Fields.Part>()), ("Parts[1].Turns", 32), ("Value,Count", 8)])
            {
                var field = PropertyField.ResolveWhole($"{Gauge}.{path}")!;
                Check(field.Size == size, $"{path} is {size} bytes: {field.Size}");
                it.Get<Fields.Gauge>().Value = start;
                var kept = new byte[field.Size];
                Check(field.KeepBytes(world.Entities, it.Id, kept), $"{path} is kept");
                byte[] others = [.. kept.Select(static part => (byte)(part ^ 1))];
                Check(field.GiveBytes(world.Entities, it.Id, others), $"{path} is given another");
                Check(!BytesOf(ref it.Get<Fields.Gauge>().Value).SequenceEqual(BytesOf(ref start)), $"{path} is another");
                Check(field.GiveBytes(world.Entities, it.Id, kept) && BytesOf(ref it.Get<Fields.Gauge>().Value).SequenceEqual(BytesOf(ref start)), $"{path} is back, and nothing else was touched");
            }
            Check(PropertyField.ResolveWhole($"{Gauge}.Bones.Index") is null && PropertyField.ResolveWhole($"{Gauge}.Nothing") is null && PropertyField.ResolveWhole("Text2D.text") is null, "no half of a name, nothing that is not there or lies elsewhere");

            // One that moves has bytes too, and one that is whole does not move.
            var x = PropertyField.Resolve("Transform2D.x,y")!;
            var whole = PropertyField.ResolveWhole($"{Gauge}.Value")!;
            Check(x.Size == 8 && whole is { Kind: ValueKind.None } && !whole.Takes(ValueKind.None) && !whole.Takes(ValueKind.Number), "a field that is moved, and one that is only given");
            Check(!whole.Write(world.Entities, it.Id, default) && !whole.TryRead(world.Entities, it.Id, out _), "which takes no value");

            // Switched off it is there all the same, and what is put back is right once it is on.
            world.Entities.SetEnabled<Fields.Gauge>(it.Id, false);
            var count = PropertyField.Resolve($"{Gauge}.Count")!;
            var number = 12;
            Span<byte> four = stackalloc byte[4];
            Check(count.KeepBytes(world.Entities, it.Id, four) && MemoryMarshal.Read<int>(four) == int.MaxValue && count.GiveBytes(world.Entities, it.Id, BytesOf(ref number)), "of a component that is off");
            world.Entities.SetEnabled<Fields.Gauge>(it.Id, true);
            Check(it.Get<Fields.Gauge>().Value.Count == 12, "given while it was off");
            Check(!count.KeepBytes(world.Entities, friend.Id, four) && !count.GiveBytes(world.Entities, friend.Id, four), "an entity with no such component has none");
            it.Despawn();
            Check(!count.KeepBytes(world.Entities, it.Id, four) && !count.GiveBytes(world.Entities, it.Id, four), "nor one that is gone");
            var isTold = false;
            try
            {
                count.KeepBytes(world.Entities, friend.Id, four[..2]);
            }
            catch (ArgumentException)
            {
                isTold = true;
            }
            Check(isTold, "too little room is told");
        }

        private static void AFieldIsGivenByItsTextInAScene()
        {
            var (application, world) = Apps.QuarterSecondApp();
            File.WriteAllText(Path.Combine(Apps.ProjectFolder, "given.anim"), """{ "fluxion_animation": 1, "animations": [ { "name": "given", "length": 1, "tracks": [] } ] }""");
            var id = application.Files.Assets.EnsureId("res://given.anim");
            var options = new SceneLoadOptions { Files = application.Files, Resources = application.Resources };
            var it = world.Spawn(new Players.AnimationPlayer(), new Fields.Gauge());
            var before = world.Entities.Count;
            var held = new HeldResources();
            var library = PropertyField.ResolveWhole("AnimationPlayer.library")!;
            var given = library.BytesOf(world, $"\"{id}\"", options, held);
            Check(world.Entities.Count == before, "nothing is left in the world by it");
            Check(library.GiveBytes(world.Entities, it.Id, given), "given");
            var handle = it.Get<Players.AnimationPlayer>().Value.Library;
            Check(application.Resources.Get(handle)?.Clips[0].Name == "given" && it.Get<Players.AnimationPlayer>().Value.Speed == 1, "the resource that a scene would have there, and nothing else is changed");
            Check(library.BytesOf(world, "null", options, held).All(static part => part == 0), "none");
            held.LetGo();
            Check(application.Resources.Get(handle) is null, "and gone once it is let go of");

            Check(PropertyField.ResolveWhole($"{Gauge}.Mix")!.BytesOf(world, "\"slowly_over\"", options, held) is [(byte)Fields.Mixing.SlowlyOver], "any field by the text that a scene has");
            Check(MemoryMarshal.Read<Quaternion>(PropertyField.ResolveWhole($"{Gauge}.Inner.Lean")!.BytesOf(world, """{ "X": 0, "Y": 1, "Z": 0, "W": 0 }""", options, held)) == new Quaternion(0, 1, 0, 0), "also one inside another");
            foreach (var (path, text) in ((string, string)[])[("Mix", "\"nowhere\""), ("Turn", "true"), ("Parts[1].Lean", """{ "Y": 1 }"""), ("Value,Count", "1")])
            {
                var isTold = false;
                try
                {
                    PropertyField.ResolveWhole($"{Gauge}.{path}")!.BytesOf(world, text, options, held);
                }
                catch (Exception wrong) when (wrong is SceneException or ArgumentException)
                {
                    isTold = true;
                }
                Check(isTold && world.Entities.Count == before, $"{path} by {text} is told, and leaves nothing in the world");
            }
        }
    }
}

namespace Fluxion.Animation.Tests.Fields
{
    public enum Mixing : byte { Add, Multiply, Face, Bad, SlowlyOver }

    [InlineArray(2)]
    public struct TwoTurns
    {
        private Quaternion _first;
    }

    [InlineArray(2)]
    public struct TwoParts
    {
        private Part _first;
    }

    public struct Part
    {
        public float Much;
        public Quaternion Lean;
        public Vector4 Edges;
        [LayersOf(LayerKind.Render2D)] public uint Mask;
        public Handle<Skeleton> Held;
        public TwoTurns Turns;
    }

    /// <summary>A game's component with a field of every kind, some of them inside others.</summary>
    [Component]
    public struct Gauge
    {
        public float Value;
        public Vector4 Margins;
        public Quaternion Turn;
        public Color Tint;
        public Mixing Mix;
        public Handle<Skeleton> Bones;
        public BoneName Shown;
        [LayersOf(LayerKind.Render2D)] public uint Layers;
        public EntityId Friend;
        public int Count;
        public bool On;
        public Part Inner;
        public TwoParts Parts;
        [SavedAs("x", "y", "z", "w")] public Quaternion Flat;

        /// <summary>Its name is the one around it and more.</summary>
        [Component]
        public struct More
        {
            public float Amount;
        }
    }

    [Component(Name = "TestsOwnOlder", SnakeCaseFields = true)]
    public struct Older
    {
        public float Value;
    }

    [Component(Name = "TestsOwnNewer", SnakeCaseFields = true)]
    public struct Newer
    {
        public double Before;
        public float Value;
    }
}
