// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Playing;
using Fluxion.Plugins.Timeline.Tracks;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>What a <c>.timeline</c> file says is read, written the same again, and told of with its place where it is wrong.</summary>
internal static class FileTests
{
    private const string Hero = "8f0c7a4e-1b2d-4c3e-9f50-a1b2c3d4e5f6", Library = "uid://11111111-2222-4333-8444-555555555555";

    private const string Everything = $$"""
        {
          "fluxion_timeline": 1,
          "length": 12.5,
          "rate": 24,
          "at_end": "put_back",
          "groups": {
            "g1": { "name": "Lámpák", "color": "#ffcc66" },
            "g2": {}
          },
          "markers": {
            "m1": { "at": 2, "name": "the door opens", "length": 1.5, "color": "#80ff00" },
            "m2": { "at": 4 }
          },
          "roles": {
            "hero": { "entity": "{{Hero}}", "name": "Player" },
            "lamp": { "role": "hero", "path": "Hand/Lamp" },
            "door": { "path": "" },
            "guest": {}
          },
          "tracks": {
            "t3k9": { "kind": "property", "role": "lamp", "field": "SpotLight3D.intensity", "keys": [
              { "time": 0, "value": 0 },
              { "time": 1.5, "value": 4, "in": [-0.4, 0] },
              { "time": 2, "value": 1, "ease": "quad_out", "out": [0.25, [1, 0.5]] }
            ] },
            "bone": { "kind": "property", "role": "hero", "off": true, "bone": "hand", "field": "rotation", "update": "discrete", "keys": [
              { "time": 0, "value": [0, 0, 0, 1] }
            ] },
            "face": { "kind": "property", "expression": "blink", "field": "weight", "keys": [] },
            "k4sd": { "kind": "script", "role": "hero", "script": "Door", "field": "speed", "keys": [
              { "time": 0, "value": "fást" }
            ] },
            "a0lm": { "kind": "switch", "role": "lamp", "keys": [
              { "time": 2, "value": false }
            ] },
            "p2vd": { "kind": "clip", "role": "hero", "mask": { "humanoid": ["leftUpperArm"], "bones": [ { "target": "Body", "bone": "tail" } ], "targets": ["Hat"], "below": false }, "blocks": [
              { "id": "b1", "at": 0, "library": "{{Library}}#animations", "clip": "wave", "fade": 0.2 },
              { "id": "b2", "at": 1, "length": 2, "from": 0.5, "speed": 2, "library": "{{Library}}", "clip": "walk", "fade": 0.2, "fade_out": 0 }
            ] },
            "s7wn": { "kind": "sprite", "role": "hero", "blocks": [
              { "id": "b1", "at": 1, "animation": "run" }
            ] },
            "x8qa": { "kind": "sound", "role": "hero", "blocks": [
              { "id": "b1", "at": 2, "length": 3, "sound": "{{Library}}", "bus": "Voice", "volume_db": -6, "loop": true }
            ] },
            "m5rt": { "kind": "event", "marks": [
              { "at": 4, "name": "door_opens", "number": 2, "text": "now", "always": true }
            ] },
            "z1hh": { "kind": "timeline", "blocks": [
              { "id": "b1", "at": 6, "timeline": "{{Library}}", "roles": { "actor": "hero" } }
            ] },
            "c1rv": { "kind": "curve", "name": "flicker", "keys": [
              { "time": 0, "value": 1 },
              { "time": 0.4, "value": 0.2, "ease": "hold" }
            ] },
            "l2mp": { "kind": "property", "role": "lamp", "group": "g1", "field": "SpotLight3D.intensity", "times": 3, "plus": [1, 2], "follows": "c1rv" },
            "n7sh": { "kind": "script", "script": "Door", "field": "way", "over": "times", "noise": { "strength": [1, 0, 0.5], "speed": 2, "roughness": 0.25, "seed": 7 }, "keys": [] },
            "a7gl": { "kind": "property", "field": "Transform3D.rotation", "angles": true, "over": "add", "noise": { "strength": 5 }, "keys": [
              { "time": 0, "value": [0, 540, 0] }
            ] },
            "c4mr": { "kind": "camera", "blocks": [
              { "id": "b1", "at": 0, "camera": "hero" },
              { "id": "b2", "at": 3, "length": 2, "camera": "lamp" }
            ] },
            "f8cs": { "kind": "focus", "role": "hero", "blocks": [
              { "id": "b1", "at": 0, "length": 2, "target": "door", "humanoid": "head", "point": [0, 0.1, 0] },
              { "id": "b2", "at": 1.5, "target": "lamp", "bone": "bulb" }
            ] },
            "l4hd": { "kind": "limb", "role": "hero", "humanoid": "leftHand", "on": "lamp", "on_bone": "bulb", "keys": [
              { "time": 0, "value": [0, 1, 0] }
            ] },
            "l5wt": { "kind": "limb", "role": "hero", "part": "weight", "part_of": "l4hd", "keys": [
              { "time": 0, "value": 1 }
            ] },
            "l6pw": { "kind": "limb", "role": "hero", "bone": "paw", "middle": "shin", "top": "thigh", "keys": [
              { "time": 0, "value": [0, 0, 0] }
            ] },
            "own1": { "kind": "smoke", "role": "hero", "thick":   [1,2 ] }
          }
        }

        """;

    public static void Run()
    {
        Read();
        WrittenAgain();
        Faults();
        InTheirOrder();
        KindsOfOthers();
        MadeInCode();
    }

    private static Timeline Read(string text) => TimelineFile.Read(Bytes(text), "a.timeline");

    private static void Read()
    {
        var read = Read(Everything);
        Check(read is { Length: 12.5f, Rate: 24, AtEnd: TimelineEnd.PutBack }, "its length, its frames and its end");
        Check(read.Roles is [{ Name: "hero", KnownAs: "Player", Path: null }, { Name: "lamp", Under: "hero", Path: "Hand/Lamp" }, { Name: "door", Path: "", Under: "" }, { Name: "guest", Path: null }],
            "its roles, in the file's order");
        Check(read.RoleOf("hero")!.Entity.ToString() == Hero, "a role's entity");
        Check(read.Tracks.Count == 20 && read.Tracks[0].Id == "t3k9" && read.Tracks[^1].Id == "own1", "its tracks, in the file's order");
        Check(read.TrackOf("t3k9") is PropertyTrack { Role: "lamp", Field: "SpotLight3D.intensity", IsOff: false, Steps: false, MovesField: true, Keys: [{ Time: 0, Value: "0" }, _, _] }, "a property track");
        var keys = ((PropertyTrack)read.TrackOf("t3k9")!).Keys;
        Check(keys[1] is { Time: 1.5f, Value: "4", Out: null } && keys[1].In == TimelineHandle.Of(-0.4f, 0) && keys[1].Ease == Ease.Linear, "a key with a handle");
        Check(keys[2].Ease == Ease.QuadOut && keys[2].Out == new TimelineHandle(0.25f, "[1, 0.5]"), "a key with a way of its own");
        Check(read.TrackOf("bone") is PropertyTrack { Bone: "hand", Field: "rotation", IsOff: true, Steps: true, MovesField: false }, "a bone's track that is off");
        Check(read.TrackOf("k4sd") is ScriptTrack { Script: "Door", Field: "speed", Keys: [{ Value: "\"fást\"" }] }, "a script's track");
        Check(read.TrackOf("a0lm") is SwitchTrack { Keys: [{ Time: 2, Value: "false" }] }, "a switch");
        Check(read.TrackOf("p2vd") is ClipTrack { Blocks: [{ Clip: "wave", Fade: 0.2f, FadeOut: 0.2f, Library: Library + "#animations" }, { Id: "b2", At: 1, Length: 2, From: 0.5f, Speed: 2, FadeOut: 0 }] }, "clips");
        Check(((ClipTrack)read.TrackOf("p2vd")!).Mask is { Name: "", Below: false, Humanoid: ["leftUpperArm"], Targets: ["Hat"], Bones: [{ Target: "Body", Bone: "tail" }] }, "what the clips move of the figure");
        Check(read.TrackOf("s7wn") is SpriteTrack { Blocks: [{ Animation: "run", At: 1, Speed: 1 }] }, "sprite animations");
        Check(read.TrackOf("x8qa") is SoundTrack { Blocks: [{ Sound: Library, Bus: "Voice", VolumeDb: -6, Loop: true, Length: 3 }] }, "sounds");
        Check(read.TrackOf("m5rt") is EventTrack { Role: "", Marks: [{ At: 4, Name: "door_opens", Number: 2, Text: "now", Always: true }] }, "marks");
        Check(read.TrackOf("z1hh") is SubTimelineTrack { Blocks: [{ Timeline: Library, At: 6 }] } sub && sub.Blocks[0].Roles["actor"] == "hero", "timelines inside it");
        Check(read.TrackOf("c4mr") is CameraTrack { Role: "", Blocks: [{ At: 0, Length: 0, Camera: "hero" }, { At: 3, Length: 2, Camera: "lamp" }] } cuts && cuts.ShotAt(4) == 1 && cuts.ShotAt(6) == 0, "shots of cameras");
        Check(read.TrackOf("f8cs") is FocusTrack { Role: "hero", Blocks: [{ Target: "door", Humanoid: "head", Bone: "", Point.Y: 0.1f }, { Target: "lamp", Bone: "bulb" }] } focus && focus.At(1.75f) is { To: 1, From: 0, Share: 0.5f }, "what a lens is sharp on");
        Check(read.TrackOf("l4hd") is LimbTrack { Part: LimbPart.Place, Humanoid: "leftHand", On: "lamp", OnBone: "bulb", Keys: [_] }, "a hand that holds something");
        Check(read.TrackOf("l5wt") is LimbTrack { Part: LimbPart.Weight, PartOf: "l4hd", Keys: [{ Value: "1" }] }, "and how firmly");
        Check(read.TrackOf("l6pw") is LimbTrack { Bone: "paw", Middle: "shin", Top: "thigh", On: "" }, "a paw on the ground");
        Check(read.TrackOf("own1") is UnknownTrack { Kind: "smoke", Role: "hero" }, "a track that nobody knows is kept");
        Check(read.Groups is [{ Id: "g1", Name: "Lámpák", Color: "#ffcc66" }, { Id: "g2", Name: "" }] && read.TrackOf("l2mp")!.Group == "g1", "groups, and who is in one");
        Check(read.MarkerOf("the door opens") is { Id: "m1", At: 2, Length: 1.5f } && read.Markers.Count == 2 && read.MarkerOf("nobody") is null, "a marker is found by its name");
        Check(read.TrackOf("c1rv") is CurveTrack { Name: "flicker", Keys: [_, { Ease: Ease.Hold }] }, "a curve that others follow");
        Check(read.TrackOf("l2mp") is PropertyTrack { Follows: "c1rv", Change: { Times: "3", Plus: "[1, 2]" }, Keys: [] }, "one that follows it");
        Check(read.TrackOf("n7sh") is ScriptTrack { Over: TrackOver.Times, Noise: { Strength: "[1, 0, 0.5]", Speed: 2, Roughness: 0.25f, Seed: 7 } }, "a shake");
        Check(read.TrackOf("a7gl") is PropertyTrack { Angles: true, Over: TrackOver.Add, Noise: { Speed: TrackNoise.UsualSpeed, Seed: 0 } }, "and one of a rotation, in degrees");

        Check(Read("""{ "fluxion_timeline": 1, /* a word */ "tracks": { "a": { "kind": "event", "marks": [ { "at": 3, "name": "x" } ] }, }, }""") is { Length: 3, Rate: 30, AtEnd: TimelineEnd.Keep },
            "without a length it is as long as what is in it, and it is read as people write");
        Check(TimelineFile.ReadTrack("t", """{ "kind": "switch", "keys": [ { "time": 1, "value": true } ] }""", "a.timeline") is SwitchTrack { Id: "t", Keys.Count: 1 }, "one track is read alone");
    }

    private static void WrittenAgain()
    {
        var written = Read(Everything).Write();
        Check(written == Everything, "it is written as it stood, each key on a line of its own, and a track that nobody knows to the byte:\n" + written);
        Check(new Timeline().Write() == Read(new Timeline().Write()).Write(), "and an empty one");
    }

    private static string Fault(string text)
    {
        try { Read(text); }
        catch (InvalidDataException fault) { return fault.Message; }
        return "";
    }

    private static string FaultInTrack(string track) => Fault($$"""
        { "fluxion_timeline": 1,
          "tracks": {
            "a": {{track}}
          } }
        """);

    private static void Faults()
    {
        void Says(string fault, params string[] words) => Check(words.All(fault.Contains), $"a fault is said with \"{string.Join("\", \"", words)}\": {fault}");

        Says(Fault("{}"), "a.timeline", "is not a timeline");
        Says(Fault("[]"), "is not a timeline");
        Says(Fault("""{ "fluxion_timeline": 2 }"""), "newer engine");
        Says(Fault("""{ "fluxion_timeline": "one" }"""), "is not a version number");
        Says(Fault("{\n\n  \"fluxion_timeline\" 1 }"), "a.timeline, line 3", "not valid JSON");
        Says(Fault("""{ "fluxion_timeline": 1, "at_end": "stop" }"""), "at_end", "keep, put_back, hold");
        Says(Fault("""{ "fluxion_timeline": 1, "rate": 0 }"""), "rate");
        Says(Fault("""{ "fluxion_timeline": 1, "roles": { "a": { "entity": "here" } } }"""), "roles/a/entity", "is not a UUID");
        Says(Fault($$"""{ "fluxion_timeline": 1, "roles": { "a": { "entity": "{{Hero}}", "path": "b" } } }"""), "roles/a/path");
        Says(Fault("""{ "fluxion_timeline": 1, "roles": { "a": { "role": "b" } } }"""), "roles/a/role");
        Says(FaultInTrack("{ }"), "a.timeline, line 3: tracks/a/kind is missing");
        Says(FaultInTrack("""{ "kind": "curve", "follows": "b", "keys": [ { "time": 0, "value": 1 } ] }"""), "tracks/a/keys cannot be combined with 'follows'");
        Says(FaultInTrack("""{ "kind": "curve", "times": 2 }"""), "tracks/a/times needs 'follows'");
        Says(FaultInTrack("""{ "kind": "curve", "over": "under" }"""), "tracks/a/over must be one of set, add, times");
        Says(FaultInTrack("""{ "kind": "curve", "over": "set", "noise": { "strength": 1 } }"""), "tracks/a/over must be 'add' or 'times'");
        Says(FaultInTrack("""{ "kind": "curve", "noise": { } }"""), "tracks/a/noise/strength is missing");
        Says(FaultInTrack("""{ "kind": "curve", "noise": { "strength": 1, "roughness": 2 } }"""), "tracks/a/noise/roughness", "from 0 to 1");
        Says(FaultInTrack("""{ "kind": "limb", "part": "knee" }"""), "tracks/a/part must be one of place, turn, joint, weight");
        Says(FaultInTrack("""{ "kind": "limb", "part": "turn" }"""), "tracks/a/part_of must name");
        Says(FaultInTrack("""{ "kind": "limb", "part_of": "b" }"""), "tracks/a/part_of needs 'part'");
        Says(Fault("""{ "fluxion_timeline": 1, "groups": { "a": { "color": "reddish" } } }"""), "groups/a/color must be a color");
        Says(Fault("""{ "fluxion_timeline": 1, "markers": { "a": { "name": "b" } } }"""), "markers/a/at is missing");
        Says(FaultInTrack("4"), "line 3: tracks/a must be an object");
        Says(FaultInTrack("""{ "kind": "property", "keys": [] }"""), "tracks/a/field is missing");
        Says(FaultInTrack("""
            { "kind": "property", "field": "Lamp.on", "keys": [
              { "time": 0, "value": 1 },
              { "time": "soon", "value": 1 } ] }
            """), "a.timeline, line 5: tracks/a/keys/1/time must be a number");
        Says(FaultInTrack("""{ "kind": "property", "field": "Lamp.on", "keys": [ { "time": -1, "value": 1 } ] }"""), "tracks/a/keys/0/time", "0 or greater");
        Says(FaultInTrack("""{ "kind": "property", "field": "Lamp.on", "keys": [ { "time": 1 } ] }"""), "tracks/a/keys/0/value is missing");
        Says(FaultInTrack("""{ "kind": "property", "field": "Lamp.on", "keys": [ { "time": 1, "value": 1, "ease": "wild" } ] }"""), "tracks/a/keys/0/ease", "wild");
        Says(FaultInTrack("""{ "kind": "property", "field": "Lamp.on", "keys": [ { "time": 1, "value": 1, "in": 4 } ] }"""), "tracks/a/keys/0/in", "[seconds, value]");
        Says(FaultInTrack("""{ "kind": "switch", "keys": [ { "time": 1, "value": 1 } ] }"""), "tracks/a/keys", "true or false");
        Says(FaultInTrack("""{ "kind": "clip", "blocks": [ { "at": 0, "library": "res://a.anim", "clip": "b" } ] }"""), "tracks/a/blocks/0/library", "uid://");
        Says(FaultInTrack("""{ "kind": "clip", "mask": ["Arm"], "blocks": [] }"""), "tracks/a/mask must be an object");
        Says(FaultInTrack("""{ "kind": "sprite", "blocks": [ { "at": 0, "animation": "b", "speed": 0 } ] }"""), "tracks/a/blocks/0/speed");
        Says(Fault("""{ "fluxion_timeline": 1, "tracks": { "a": { "kind": "event" }, "a": { "kind": "event" } } }"""), "tracks/a is defined twice");
    }

    private static void InTheirOrder()
    {
        var read = Read("""
            { "fluxion_timeline": 1, "tracks": {
              "a": { "kind": "property", "field": "A.b", "keys": [ { "time": 2, "value": 1 }, { "time": 1, "value": 2 }, { "time": 2, "value": 3 }, { "time": 0, "value": 4 } ] },
              "b": { "kind": "event", "marks": [ { "at": 2, "name": "second" }, { "at": 1, "name": "first" } ] } } }
            """);
        Check(((PropertyTrack)read.Tracks[0]).Keys.Select(key => key.Value).SequenceEqual(["4", "2", "1", "3"]), "keys that a merge put anywhere are in the order of their times, two of one time as they stood");
        Check(read.Tracks[1] is EventTrack { Marks: [{ Name: "first" }, { Name: "second" }] }, "and marks");
    }

    /// <summary>A kind of track that a game adds.</summary>
    private sealed class ShakeTrack : TimelineTrack
    {
        protected internal override TrackPlaying? Bind(TrackBinder binder) => null;

        public float Strength;

        public override string Kind => "shake";

        protected internal override void Read(TimelineObject json) => Strength = json.Number("strength", 1);

        protected internal override void Write(TimelineWriter json) => json.Number("strength", Strength, 1);
    }

    private static void KindsOfOthers()
    {
        const string Shaken = """{ "fluxion_timeline": 1, "tracks": { "a": { "kind": "shake", "strength": 3 } } }""";
        Check(Read(Shaken).Tracks[0] is UnknownTrack, "a kind that nobody added yet is not known");
        TimelineTrackKinds.Add("shake", static () => new ShakeTrack());
        Check(Read(Shaken).Tracks[0] is ShakeTrack { Strength: 3 } && TimelineTrackKinds.All.Contains("shake"), "a game's own kind of track is read by it");
        Check(Read(Read(Shaken).Write()).Tracks[0] is ShakeTrack { Strength: 3 }, "and written");
    }

    private static void MadeInCode()
    {
        var made = new Timeline { Length = 1.5f };
        made.Roles.Add(new TimelineRole("lamp") { Path = "Lamp" });
        made.Tracks.Add(new PropertyTrack("Transform3D.position") { Id = "a", Role = "lamp", Keys = { TimelineKey.Of(0, Vector3.Zero), TimelineKey.Of(1.5f, new Vector3(0, 3.25f, -1), Ease.QuadIn) } });
        made.Tracks.Add(new PropertyTrack("Sprite.tint") { Id = "b", Keys = { TimelineKey.Of(0, "#ff\"é"), TimelineKey.Of(1, true), TimelineKey.Of(2, Quaternion.Identity), TimelineKey.Of(3, new Vector2(1, 2)), TimelineKey.Of(4, 0.1f) } });
        var read = Read(made.Write());
        Check(((PropertyTrack)read.Tracks[0]).Keys.SequenceEqual(((PropertyTrack)made.Tracks[0]).Keys), "what is made in code is read again as it was");
        Check(((PropertyTrack)read.Tracks[1]).Keys.SequenceEqual(((PropertyTrack)made.Tracks[1]).Keys), $"with every sort of value: {made.Write()}");
    }
}
