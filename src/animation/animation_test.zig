// SPDX-License-Identifier: MIT OR Apache-2.0

//! Animation players and animated sprites, headless: a quarter of a second
//! a frame.

const std = @import("std");
const testing = std.testing;

const ecs = @import("fluxion_ecs");
const math = @import("fluxion_math");

const App = @import("../App.zig");
const animation = @import("animation.zig");
const components = @import("../scene/components.zig");
const inherited = @import("../scene/inherited.zig");
const scene = @import("../scene/scene.zig");
const script = @import("../script/script.zig");
const skeleton_table = @import("../render/skeleton.zig");

const AnimationPlayer = animation.AnimationPlayer;
const Transform2D = components.Transform2D;
const Transform3D = components.Transform3D;
const Appearance = inherited.Appearance;

const quarterSecondApp = @import("../test_helpers.zig").quarterSecondApp;

const library_text =
    \\{ "fluxion_animation": 1, "animations": [
    \\  { "name": "fade", "length": 1, "tracks": [
    \\    { "target": "", "property": "Appearance.modulate.a", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 1 } ] },
    \\    { "target": "Child", "property": "Transform2D.x,y", "keys": [ { "time": 0, "value": [0, 0] }, { "time": 1, "value": [100, 50] } ] } ] },
    \\  { "name": "spin", "length": 1, "loop": "repeat", "tracks": [
    \\    { "target": "Child", "property": "Transform2D.rotation", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 4 } ] } ] },
    \\  { "name": "bob", "length": 1, "loop": "ping_pong", "tracks": [
    \\    { "target": "Child", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 10 } ] } ] },
    \\  { "name": "blink", "length": 1, "tracks": [
    \\    { "target": "", "property": "Appearance.visible", "update": "discrete",
    \\      "keys": [ { "time": 0, "value": true }, { "time": 0.5, "value": false } ] } ] } ] }
;

const Heard = struct {
    var started: usize = 0;
    var finished: usize = 0;
    var last: [32]u8 = @splat(0);
    var last_len: usize = 0;

    fn reset() void {
        started = 0;
        finished = 0;
        last_len = 0;
    }

    fn start(_: *App, _: struct { name: []const u8 }) !void {
        started += 1;
    }

    fn done(_: *App, args: struct { name: []const u8 }) !void {
        finished += 1;
        last_len = @min(args.name.len, last.len);
        @memcpy(last[0..last_len], args.name[0..last_len]);
    }
};

/// A player on a root with an `Appearance`, over a child called `Child`.
fn rigged(app: *App) !struct { root: ecs.Entity, child: ecs.Entity } {
    const library = try app.addAnimations("ui.anim", library_text);
    const root = try app.world.spawnWith(.{ Transform2D.at(0, 0), Appearance{}, AnimationPlayer{ .library = library } });
    const child = try app.world.spawnWith(.{ Transform2D.at(0, 0), components.Parent.of(root) });
    try app.setName(child, "Child");
    try app.signal(root, AnimationPlayer, .animation_started).connectFn(Heard.start, .{});
    try app.signal(root, AnimationPlayer, .animation_finished).connectFn(Heard.done, .{});
    return .{ .root = root, .child = child };
}

test "a player plays an animation on its entity and the one under it, and says when it starts and finishes" {
    const app = try quarterSecondApp();
    defer app.destroy();
    Heard.reset();
    const it = try rigged(app);
    app.world.get(it.root, AnimationPlayer).?.play("fade", -1);
    _ = try app.step();
    try testing.expectEqual(@as(usize, 1), Heard.started);
    try testing.expectApproxEqAbs(@as(f32, 0.25), app.world.get(it.root, Appearance).?.modulate.a, 0.001);
    try testing.expectApproxEqAbs(@as(f32, 25), app.world.get(it.child, Transform2D).?.x, 0.001);
    try testing.expectApproxEqAbs(@as(f32, 12.5), app.world.get(it.child, Transform2D).?.y, 0.001);

    for (0..3) |_| _ = try app.step();
    const player = app.world.get(it.root, AnimationPlayer).?;
    try testing.expect(!player.playing);
    try testing.expectEqualStrings("fade", player.currentName());
    try testing.expectEqual(@as(f32, 1), app.world.get(it.root, Appearance).?.modulate.a);
    try testing.expectEqual(@as(usize, 1), Heard.finished);
    try testing.expectEqualStrings("fade", Heard.last[0..Heard.last_len]);
}

test "a looping animation goes round, one going back and forth comes back, and a queued one follows" {
    const app = try quarterSecondApp();
    defer app.destroy();
    Heard.reset();
    const it = try rigged(app);
    const player = app.world.get(it.root, AnimationPlayer).?;
    player.play("spin", -1);
    for (0..5) |_| _ = try app.step();
    // A second and a quarter in: a quarter round again.
    try testing.expectApproxEqAbs(@as(f32, 1), app.world.get(it.child, Transform2D).?.rotation, 0.001);
    try testing.expectEqual(@as(usize, 0), Heard.finished);

    app.world.get(it.root, AnimationPlayer).?.play("bob", -1);
    for (0..6) |_| _ = try app.step();
    // A second and a half: half way back.
    try testing.expectApproxEqAbs(@as(f32, 5), app.world.get(it.child, Transform2D).?.y, 0.001);

    app.world.get(it.root, AnimationPlayer).?.play("fade", -1);
    app.world.get(it.root, AnimationPlayer).?.queue("blink");
    for (0..4) |_| _ = try app.step();
    try testing.expectEqualStrings("blink", app.world.get(it.root, AnimationPlayer).?.currentName());
    try testing.expect(app.world.get(it.root, AnimationPlayer).?.playing);
}

test "a player starts by itself, holds while paused, and is posed where a seek puts it" {
    const app = try quarterSecondApp();
    defer app.destroy();
    Heard.reset();
    const it = try rigged(app);
    app.world.get(it.root, AnimationPlayer).?.setAutoplay("blink");
    _ = try app.step();
    try testing.expect(app.world.get(it.root, Appearance).?.visible);
    _ = try app.step();
    // A discrete track jumps: half a second in, hidden.
    try testing.expect(!app.world.get(it.root, Appearance).?.visible);

    app.world.get(it.root, AnimationPlayer).?.seek(0.25);
    app.world.get(it.root, AnimationPlayer).?.paused = true;
    _ = try app.step();
    try testing.expect(app.world.get(it.root, Appearance).?.visible);
    try testing.expectEqual(@as(f32, 0.25), app.world.get(it.root, AnimationPlayer).?.position);

    // An editor poses one with no player, as it scrubs.
    const library = app.animation_libraries.get(app.findAnimations("ui.anim").?).?;
    try animation.pose(app, it.root, library.find("fade").?, 0.5);
    try testing.expectApproxEqAbs(@as(f32, 50), app.world.get(it.child, Transform2D).?.x, 0.001);
}

test "a player plays backwards from the end, pauses and goes on, forgets its queue, and says what its library has" {
    const app = try quarterSecondApp();
    defer app.destroy();
    Heard.reset();
    const it = try rigged(app);
    app.world.get(it.root, AnimationPlayer).?.playBackwards("fade");
    _ = try app.step();
    // From the end, a quarter back.
    try testing.expectApproxEqAbs(@as(f32, 0.75), app.world.get(it.root, AnimationPlayer).?.position, 0.001);
    try testing.expectApproxEqAbs(@as(f32, 75), app.world.get(it.child, Transform2D).?.x, 0.001);

    // Paused, it holds; played with no name, it goes on from there.
    app.world.get(it.root, AnimationPlayer).?.pause();
    try testing.expect(!app.world.get(it.root, AnimationPlayer).?.isPlaying());
    _ = try app.step();
    try testing.expectApproxEqAbs(@as(f32, 0.75), app.world.get(it.root, AnimationPlayer).?.position, 0.001);
    app.world.get(it.root, AnimationPlayer).?.play("", -1);
    try testing.expect(app.world.get(it.root, AnimationPlayer).?.isPlaying());
    for (0..3) |_| _ = try app.step();
    // Back at the start, and finished there.
    try testing.expectEqual(@as(f32, 0), app.world.get(it.root, AnimationPlayer).?.position);
    try testing.expectEqual(@as(f32, 0), app.world.get(it.child, Transform2D).?.x);
    try testing.expectEqual(@as(usize, 1), Heard.finished);

    // A queue forgotten is not played.
    app.world.get(it.root, AnimationPlayer).?.play("fade", -1);
    app.world.get(it.root, AnimationPlayer).?.queue("blink");
    app.world.get(it.root, AnimationPlayer).?.clearQueue();
    for (0..5) |_| _ = try app.step();
    try testing.expectEqualStrings("fade", app.world.get(it.root, AnimationPlayer).?.currentName());

    const names = try app.animationNames(it.root);
    try testing.expectEqual(@as(usize, 4), names.len);
    try testing.expectEqualStrings("spin", names[1]);
    try testing.expect(app.hasAnimation(it.root, "bob") and !app.hasAnimation(it.root, "walk"));
    try testing.expectEqual(@as(f32, 1), app.animationLength(it.root, "fade"));
    try testing.expectEqual(@as(f32, 0), app.animationLength(it.child, "fade"));
}

test "a scene writes a player's library as its file, and an animation from Flux" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    try tmp.dir.writeFile(testing.io, .{ .sub_path = "ui.anim", .data = library_text });
    var buffer: [128]u8 = undefined;
    const root_dir = try std.mem.print(&buffer, ".zig-cache/tmp/{s}", .{tmp.sub_path});
    const app = try App.create(testing.allocator, .{ .headless = true, .io = testing.io, .root = root_dir, .fixed_delta = 0.25 });
    defer app.destroy();
    app.time.source = .{ .fixed = 0.25 };
    try app.useScripts(.{});

    const library = try app.loadAnimations("res://ui.anim");
    const handle = try app.addScript("fader.flux",
        \\var finished = "";
        \\fn done(name: string) { finished = name; }
        \\struct Fader {
        \\    fn ready(self) {
        \\        const player = self.entity.get(AnimationPlayer);
        \\        player.animation_finished.connect(done);
        \\        player.play("fade");
        \\    }
        \\}
    );
    var player: AnimationPlayer = .{ .library = library };
    player.setAutoplay("blink");
    const root = try app.world.spawnWith(.{ Transform2D.at(0, 0), Appearance{}, player });
    const child = try app.world.spawnWith(.{ Transform2D.at(0, 0), components.Parent.of(root) });
    try app.setName(child, "Child");

    const written = try scene.write(app, testing.allocator, .{});
    defer testing.allocator.free(written);
    try testing.expect(std.mem.find(u8, written, "\"library\": \"res://ui.anim\"") != null);
    try testing.expect(std.mem.find(u8, written, "\"autoplay\": \"blink\"") != null);

    try app.world.add(root, script.Script.of(handle));
    for (0..6) |_| _ = try app.step();
    const scripts = app.scripts.?;
    try testing.expectEqual(@as(usize, 0), scripts.failures);
    const said = scripts.vm.get(scripts.moduleOf(handle).?, "finished").?;
    try testing.expectEqualStrings("fade", said.as(@import("fluxion_script").object.String).bytes());
}

test "an editor adds animations, tracks and keys, and a track names what it moves by its path" {
    const app = try quarterSecondApp();
    defer app.destroy();
    const it = try rigged(app);
    const library = app.animation_libraries.edit(app.findAnimations("ui.anim").?).?;
    const made = try library.addAnimation(app.gpa, "shake");
    const track = try made.ensureTrack(app.gpa, "Child", "Transform2D.x");
    try testing.expectEqual(track, try made.ensureTrack(app.gpa, "Child", "Transform2D.x"));
    _ = try track.setKey(app.gpa, .{ .time = 1, .value = .{ .number = 10 } });
    _ = try track.setKey(app.gpa, .{ .time = 0, .value = .{ .number = 0 } });
    try testing.expectEqual(@as(usize, 1), try track.setKey(app.gpa, .{ .time = 1.0001, .value = .{ .number = 20 } }));
    try testing.expectEqual(@as(usize, 2), track.keys.items.len);
    try testing.expectEqual(@as(f64, 20), track.keys.items[1].value.number);
    try library.renameAnimation(app.gpa, library.indexOf("shake").?, "wobble");
    library.touched();
    try animation.pose(app, it.root, library.find("wobble").?, 0.5);
    try testing.expectApproxEqAbs(@as(f32, 10), app.world.get(it.child, Transform2D).?.x, 0.001);
    library.removeAnimation(app.gpa, library.indexOf("wobble").?);
    try testing.expect(library.find("wobble") == null);

    var buffer: [64]u8 = undefined;
    const grandchild = try app.world.spawnWith(.{ Transform2D.at(0, 0), components.Parent.of(it.child) });
    try testing.expect(animation.targetPath(app, it.root, grandchild, &buffer) == null);
    try app.setName(grandchild, "Hand");
    try testing.expectEqualStrings("Child/Hand", animation.targetPath(app, it.root, grandchild, &buffer).?);
    try testing.expectEqualStrings("", animation.targetPath(app, it.root, it.root, &buffer).?);
    try testing.expect(animation.targetPath(app, it.child, it.root, &buffer) == null);
}

const bones_text =
    \\{ "fluxion_animation": 1, "animations": [
    \\  { "name": "raise", "length": 1, "tracks": [
    \\    { "target": "Rig", "bone": "Arm", "property": "position", "keys": [ { "time": 0, "value": [0, 1, 0] }, { "time": 1, "value": [0, 3, 0] } ] },
    \\    { "target": "Rig", "bone": "Arm", "property": "rotation",
    \\      "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0, "w": 1 } }, { "time": 1, "value": { "x": 0, "y": 0, "z": 0.70710678, "w": 0.70710678 } } ] } ] },
    \\  { "name": "lift", "length": 1, "loop": "repeat", "tracks": [
    \\    { "target": "Rig", "bone": "Hips", "property": "position", "keys": [ { "time": 0, "value": [0, 2, 0] } ] },
    \\    { "target": "Rig", "bone": "Tail", "property": "position", "keys": [ { "time": 0, "value": [9, 9, 9] } ] },
    \\    { "target": "", "property": "Transform3D.position", "keys": [ { "time": 0, "value": [4, 0, 0] } ] } ] } ] }
;

/// A player over an entity called `Rig` with a skeleton of two bones: the
/// arm one up from the hips.
fn boned(app: *App) !struct { root: ecs.Entity, rig: ecs.Entity } {
    const bones = [_]skeleton_table.Bone{
        .{ .name = "Hips" },
        .{ .name = "Arm", .parent = 0, .rest = .{ .translation = .init(0, 1, 0) } },
    };
    const skeleton = try app.addSkeleton("rig", try skeleton_table.Skeleton.init(app.gpa, &bones));
    const library = try app.addAnimations("rig.anim", bones_text);
    const root = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), AnimationPlayer{ .library = library } });
    const rig = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), components.Parent.of(root), components.Skeleton3D{ .skeleton = skeleton } });
    try app.setName(rig, "Rig");
    return .{ .root = root, .rig = rig };
}

test "a bone's track moves that bone of the skeleton it names, and is written with its bone" {
    const app = try quarterSecondApp();
    defer app.destroy();
    const it = try boned(app);
    app.world.get(it.root, AnimationPlayer).?.play("raise", -1);
    _ = try app.step();
    try testing.expect(app.bonePosition(it.rig, 1).approxEql(.init(0, 1.5, 0)));
    for (0..3) |_| _ = try app.step();
    try testing.expect(app.bonePosition(it.rig, 1).approxEql(.init(0, 3, 0)));
    // A quarter turn about z: the arm's tip, one up from it, points left.
    try testing.expect(app.boneRotation(it.rig, 1).rotate(.init(0, 1, 0)).sub(.init(-1, 0, 0)).len() < 1e-4);
    try testing.expect(app.bonePosition(it.rig, 0).approxEql(.zero));

    const text = try app.animation_libraries.textOf(app, testing.allocator, app.findAnimations("rig.anim").?);
    defer testing.allocator.free(text);
    try testing.expect(std.mem.find(u8, text, "\"bone\": \"Arm\"") != null);
    const copy = app.animation_libraries.edit(try app.addAnimations("copy.anim", text)).?;
    const track = copy.animations.items[0].boneTrackOf("Rig", "Arm", "rotation").?;
    try testing.expectEqual(@as(usize, 2), track.keys.items.len);
    try testing.expect(copy.animations.items[0].trackOf("Rig", "rotation") == null);
}

const morphs_text =
    \\{ "fluxion_animation": 1, "animations": [
    \\  { "name": "smile", "length": 1, "tracks": [
    \\    { "target": "Face", "morph": "Smile", "property": "weight", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 1 } ] },
    \\    { "target": "Face", "morph": "Frown", "property": "weight", "keys": [ { "time": 0, "value": 1 } ] } ] } ] }
;

test "a morph's track moves the weight of that morph of its target's mesh, and is written with its morph" {
    const app = try quarterSecondApp();
    defer app.destroy();
    const mesh = @import("../render/mesh.zig");
    var shaped = try mesh.box(app.gpa, .init(1, 1, 1));
    shaped.morphs = try app.gpa.alloc(mesh.Morph, 1);
    shaped.morphs[0] = .{ .name = try app.gpa.dupe(u8, "Smile"), .deltas = try app.gpa.dupe(mesh.MorphDelta, &.{.{ .vertex = 0, .position = .{ 0, 1, 0 } }}) };
    const handle = try app.addMesh("face", shaped);
    const library = try app.addAnimations("face.anim", morphs_text);
    const root = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), AnimationPlayer{ .library = library } });
    const face = try app.world.spawnWith(.{ Transform3D.at(0, 0, 0), components.Parent.of(root), components.MeshInstance3D{ .mesh = handle }, components.MorphWeights3D{} });
    try app.setName(face, "Face");
    app.world.get(root, AnimationPlayer).?.play("smile", -1);
    _ = try app.step();
    try testing.expectApproxEqAbs(@as(f32, 0.25), app.morphWeight(face, "Smile"), 1e-5);
    // A morph the mesh has not is passed over.
    try testing.expectEqual(@as(f32, 0), app.morphWeight(face, "Frown"));
    for (0..3) |_| _ = try app.step();
    try testing.expectEqual(@as(f32, 1), app.world.get(face, components.MorphWeights3D).?.weights[0]);

    const text = try app.animation_libraries.textOf(app, testing.allocator, library);
    defer testing.allocator.free(text);
    try testing.expect(std.mem.find(u8, text, "\"morph\": \"Smile\"") != null);
    const copy = app.animation_libraries.edit(try app.addAnimations("copy.anim", text)).?;
    const track = copy.animations.items[0].morphTrackOf("Face", "Smile").?;
    try testing.expectEqual(@as(usize, 2), track.keys.items.len);
    try testing.expect(copy.animations.items[0].trackOf("Face", "weight") == null);
}

test "a track's keys are found by halving, as one key after another would find them" {
    var track: animation.Track = .{ .target = &.{}, .property = &.{} };
    defer track.keys.deinit(testing.allocator);
    for (0..1000) |at| try track.keys.append(testing.allocator, .{ .time = @floatFromInt(at), .value = .{ .number = @floatFromInt(at * 2) } });
    try testing.expectEqual(@as(f64, 0), track.sample(-5).?.number);
    try testing.expectEqual(@as(f64, 1998), track.sample(5000).?.number);
    try testing.expectApproxEqAbs(@as(f64, 1001), track.sample(500.5).?.number, 1e-3);
    try testing.expectApproxEqAbs(@as(f64, 14), track.sample(7).?.number, 1e-3);
    track.update = .discrete;
    try testing.expectEqual(@as(f64, 1000), track.sample(500.9).?.number);
}

test "a change of animation fades: each bone between the two, one only the old moved toward its rest" {
    const app = try quarterSecondApp();
    defer app.destroy();
    const it = try boned(app);
    app.world.get(it.root, AnimationPlayer).?.play("raise", -1);
    for (0..4) |_| _ = try app.step();
    try testing.expect(app.bonePosition(it.rig, 1).approxEql(.init(0, 3, 0)));

    // Over a second: a quarter of the way after a quarter.
    app.world.get(it.root, AnimationPlayer).?.play("lift", 1);
    _ = try app.step();
    try testing.expect(app.bonePosition(it.rig, 1).approxEql(.init(0, 2.5, 0)));
    try testing.expect(app.bonePosition(it.rig, 0).approxEql(.init(0, 0.5, 0)));
    // A property only the new one moves is where it says at once.
    try testing.expect(app.world.get(it.root, Transform3D).?.position.approxEql(.init(4, 0, 0)));
    for (0..3) |_| _ = try app.step();
    try testing.expect(app.bonePosition(it.rig, 1).approxEql(.init(0, 1, 0)));
    try testing.expect(app.boneRotation(it.rig, 1).approxEql(.identity));
    try testing.expect(app.bonePosition(it.rig, 0).approxEql(.init(0, 2, 0)));
    try testing.expectEqual(@as(f32, 0), app.world.get(it.root, AnimationPlayer).?.fade_length);

    // With a default, a change with no blend of its own fades too; nought
    // cuts.
    const player = app.world.get(it.root, AnimationPlayer).?;
    player.default_blend = 0.5;
    player.play("raise", -1);
    _ = try app.step();
    try testing.expect(app.world.get(it.root, AnimationPlayer).?.fade_length > 0);
    app.world.get(it.root, AnimationPlayer).?.play("lift", 0);
    _ = try app.step();
    try testing.expectEqual(@as(f32, 0), app.world.get(it.root, AnimationPlayer).?.fade_length);
    try testing.expect(app.bonePosition(it.rig, 0).approxEql(.init(0, 2, 0)));
}

const blends_text =
    \\{ "fluxion_animation": 1, "animations": [
    \\  { "name": "slow", "length": 1, "loop": "repeat", "tracks": [
    \\    { "target": "Rig", "bone": "Arm", "property": "position", "keys": [ { "time": 0, "value": [0, 0, 0] }, { "time": 1, "value": [0, 2, 0] } ] } ] },
    \\  { "name": "fast", "length": 0.5, "loop": "repeat", "tracks": [
    \\    { "target": "Rig", "bone": "Arm", "property": "position", "keys": [ { "time": 0, "value": [2, 0, 0] }, { "time": 0.5, "value": [2, 2, 0] } ] },
    \\    { "target": "Rig", "bone": "Hips", "property": "position", "keys": [ { "time": 0, "value": [0, 4, 0] } ] } ] },
    \\  { "name": "wave", "length": 1, "loop": "repeat", "tracks": [
    \\    { "target": "Rig", "bone": "Arm", "property": "position", "keys": [ { "time": 0, "value": [0, 5, 0] } ] },
    \\    { "target": "Rig", "bone": "Hips", "property": "position", "keys": [ { "time": 0, "value": [0, 7, 0] } ] } ] },
    \\  { "name": "lean", "length": 1, "loop": "repeat", "tracks": [
    \\    { "target": "Rig", "bone": "Hips", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0.70710678, "w": 0.70710678 } } ] } ] } ],
    \\  "blend_spaces": [ { "name": "move", "points": [ { "animation": "slow", "at": 0 }, { "animation": "fast", "at": 1 } ] } ],
    \\  "masks": [ { "name": "arm", "bones": [ { "target": "Rig", "bone": "Arm" } ] }, { "name": "hips alone", "bones": [ { "target": "Rig", "bone": "Hips" } ], "below": false } ] }
;

/// `boned`'s rig, its player's library `blends_text`, and a layer over it.
fn layered(app: *App) !struct { root: ecs.Entity, rig: ecs.Entity, layer: ecs.Entity } {
    const it = try boned(app);
    const library = try app.addAnimations("blends.anim", blends_text);
    app.world.get(it.root, AnimationPlayer).?.library = library;
    const layer = try app.world.spawnWith(.{AnimationPlayer{ .library = library, .over = it.root }});
    return .{ .root = it.root, .rig = it.rig, .layer = layer };
}

test "a blend space plays its animations in step, each as far as the player's blend is near its point" {
    const app = try quarterSecondApp();
    defer app.destroy();
    const it = try layered(app);
    const player = app.world.get(it.root, AnimationPlayer).?;
    try testing.expect(app.hasAnimation(it.root, "move"));
    player.setBlend(0.5, 0);
    // Half of each: as long as three quarters of a second.
    try testing.expectApproxEqAbs(@as(f32, 0.75), app.animationLength(it.root, "move"), 1e-5);
    player.play("move", -1);
    _ = try app.step();
    // A quarter of a second is a third of the way through each: the slow
    // one's arm two thirds up, the fast one's too, two to the side.
    try testing.expect(app.bonePosition(it.rig, 1).sub(.init(1, 2.0 / 3.0, 0)).len() < 1e-4);
    // The hips only the fast one moves: half way from their rest.
    try testing.expect(app.bonePosition(it.rig, 0).sub(.init(0, 2, 0)).len() < 1e-4);

    // All the way along, the fast one alone, half a second round.
    app.world.get(it.root, AnimationPlayer).?.setBlend(1, 0);
    _ = try app.step();
    try testing.expect(app.bonePosition(it.rig, 0).sub(.init(0, 4, 0)).len() < 1e-4);
    // Past the last point, the last all the way.
    app.world.get(it.root, AnimationPlayer).?.setBlend(3, 0);
    _ = try app.step();
    try testing.expectEqual(@as(f32, 2), app.bonePosition(it.rig, 1).x);

    // Read back as written.
    const text = try app.animation_libraries.textOf(app, testing.allocator, app.findAnimations("blends.anim").?);
    defer testing.allocator.free(text);
    const copy = app.animation_libraries.get(try app.addAnimations("copy.anim", text)).?;
    try testing.expectEqual(@as(usize, 2), copy.findSpace("move").?.points.items.len);
    try testing.expectEqual(@as(f32, 1), copy.findSpace("move").?.points.items[1].at[0]);
    try testing.expect(!copy.findMask("hips alone").?.below);
    try testing.expectEqualStrings("Arm", copy.findMask("arm").?.bones.items[0].bone);
}

test "a blend space of two axes plays each point's animation alone at its point, and some of each between" {
    const gpa = testing.allocator;
    var space: animation.BlendSpace = .{ .name = try gpa.dupe(u8, "move"), .axes = 2 };
    defer {
        for (space.points.items) |point| gpa.free(point.animation);
        space.points.deinit(gpa);
        gpa.free(space.name);
    }
    for ([_][2]f32{ .{ 0, 0 }, .{ 0, 1 }, .{ 1, 0 }, .{ -1, 0 } }) |at| try space.points.append(gpa, .{ .animation = try gpa.dupe(u8, "a"), .at = at });
    var weights: [4]f32 = undefined;
    for (space.points.items, 0..) |point, at| {
        space.weightsAt(point.at, &weights);
        for (weights, 0..) |weight, i| try testing.expectApproxEqAbs(@as(f32, if (i == at) 1 else 0), weight, 1e-5);
    }
    space.weightsAt(.{ 0.25, 0.25 }, &weights);
    var total: f32 = 0;
    for (weights) |weight| total += weight;
    try testing.expectApproxEqAbs(@as(f32, 1), total, 1e-5);
    try testing.expect(weights[0] > weights[1] and weights[1] > 0 and weights[2] > 0);
    try testing.expectEqual(@as(f32, 0), weights[3]);
}

test "a layer is put over its player as far as its weight, only on what its mask has" {
    const app = try quarterSecondApp();
    defer app.destroy();
    const it = try layered(app);
    app.world.get(it.root, AnimationPlayer).?.play("slow", -1);
    const layer = app.world.get(it.layer, AnimationPlayer).?;
    layer.setMask("arm");
    layer.play("wave", -1);
    _ = try app.step();
    // The arm waves; the hips, which its mask has not, are the player's.
    try testing.expect(app.bonePosition(it.rig, 1).approxEql(.init(0, 5, 0)));
    try testing.expect(app.bonePosition(it.rig, 0).approxEql(.zero));

    // Half over: half way between the two - the player's arm is one up by
    // now, and the wave's five.
    app.world.get(it.layer, AnimationPlayer).?.weight = 0.5;
    _ = try app.step();
    try testing.expect(app.bonePosition(it.rig, 1).sub(.init(0, 3, 0)).len() < 1e-4);

    // Stopped, it shows no more.
    app.world.get(it.layer, AnimationPlayer).?.stop();
    _ = try app.step();
    try testing.expect(app.bonePosition(it.rig, 1).sub(.init(0, 1.5, 0)).len() < 1e-4);

    // A mask that has a bone alone has not those under it; one it names
    // that its library has not moves nothing.
    const again = app.world.get(it.layer, AnimationPlayer).?;
    again.setMask("hips alone");
    again.weight = 1;
    again.play("wave", -1);
    _ = try app.step();
    try testing.expect(app.bonePosition(it.rig, 0).approxEql(.init(0, 7, 0)));
    // The arm is the player's, somewhere on its way up, not waved.
    const arm = app.bonePosition(it.rig, 1);
    try testing.expect(arm.x == 0 and arm.y <= 2 + 1e-4);
    app.world.get(it.layer, AnimationPlayer).?.setMask("gone");
    _ = try app.step();
    try testing.expect(app.bonePosition(it.rig, 0).approxEql(.zero));
}

test "an additive layer turns what is under it as far as it turns from rest, and one coming in fades in" {
    const app = try quarterSecondApp();
    defer app.destroy();
    const it = try layered(app);
    app.world.get(it.root, AnimationPlayer).?.play("slow", -1);
    const layer = app.world.get(it.layer, AnimationPlayer).?;
    layer.mode = .additive;
    layer.weight = 0.5;
    layer.play("lean", -1);
    _ = try app.step();
    // Half its quarter turn about z, on top of the hips' own.
    const half: math.Quat = .fromAxisAngle(.unit_z, std.math.pi / 4.0);
    try testing.expect(app.boneRotation(it.rig, 0).sameRotation(half));
    // What it does not move is the player's.
    try testing.expect(app.bonePosition(it.rig, 1).sub(.init(0, 0.5, 0)).len() < 1e-4);

    // Coming in over a second, from nothing: a quarter in after a quarter.
    const over = app.world.get(it.layer, AnimationPlayer).?;
    over.stop();
    _ = try app.step();
    try testing.expect(app.boneRotation(it.rig, 0).sameRotation(.identity));
    over.mode = .override;
    over.weight = 1;
    over.setMask("arm");
    over.play("wave", 1);
    _ = try app.step();
    // The player's arm is three quarters up - one and a half - and the wave
    // a quarter of the way over it, toward five.
    try testing.expect(app.bonePosition(it.rig, 1).sub(.init(0, 2.375, 0)).len() < 1e-4);
    for (0..4) |_| _ = try app.step();
    try testing.expect(app.bonePosition(it.rig, 1).approxEql(.init(0, 5, 0)));
}

test "a layer's weight changed poses its player again, though all of it is paused" {
    const app = try quarterSecondApp();
    defer app.destroy();
    const it = try layered(app);
    app.world.get(it.root, AnimationPlayer).?.play("slow", -1);
    const layer = app.world.get(it.layer, AnimationPlayer).?;
    layer.setMask("arm");
    layer.play("wave", -1);
    _ = try app.step();
    try testing.expect(app.bonePosition(it.rig, 1).approxEql(.init(0, 5, 0)));
    app.world.get(it.root, AnimationPlayer).?.pause();
    app.world.get(it.layer, AnimationPlayer).?.pause();
    app.world.get(it.layer, AnimationPlayer).?.weight = 0;
    _ = try app.step();
    // The player's arm, where it was paused: a quarter of two up.
    try testing.expect(app.bonePosition(it.rig, 1).sub(.init(0, 0.5, 0)).len() < 1e-4);
}
