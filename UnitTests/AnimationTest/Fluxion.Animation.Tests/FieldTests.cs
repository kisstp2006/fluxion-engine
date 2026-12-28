// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Graphics;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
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
            NamesOfMembersEitherWay();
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
