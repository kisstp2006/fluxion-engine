// SPDX-License-Identifier: MIT OR Apache-2.0

//! Models through a whole app, headless: a glTF read as a scene and made
//! into entities, its parts kept under its name, read in the background
//! with the scene that names it, an FBX read from what an editor made of
//! it, import settings, and materials as files.

const std = @import("std");
const testing = std.testing;

const image = @import("fluxion_image");

const App = @import("../App.zig");
const Project = @import("../project/Project.zig");
const components = @import("../scene/components.zig");
const materials = @import("../render/materials.zig");
const gltf = @import("gltf.zig");
const models = @import("models.zig");
const vrm = @import("vrm.zig");
const vrm_meta = @import("vrm_meta.zig");
const background_load = @import("background_load.zig");
const animation = @import("../animation/animation.zig");
const avatars = @import("../animation/avatars.zig");
const script = @import("../script/script.zig");
const math = @import("fluxion_math");
const ecs = @import("fluxion_ecs");
const rhi = @import("fluxion_rhi");

const Transform3D = components.Transform3D;
const MeshInstance3D = components.MeshInstance3D;
const Material3DData = components.Material3DData;
const Camera3D = components.Camera3D;
const DirectionalLight3D = components.DirectionalLight3D;
const Skeleton3D = components.Skeleton3D;
const BoneAttachment3D = components.BoneAttachment3D;
const AnimationPlayer = animation.AnimationPlayer;

/// A project in a folder of its own, with a model in `models/`: a red
/// triangle under a node 1, 2, 3 along, its picture beside it, a camera and
/// the sun.
const Folder = struct {
    tmp: testing.TmpDir,
    buffer: [160]u8 = undefined,

    /// Where it is, from the working folder: in its own buffer, so only
    /// once it is where it stays.
    fn root(self: *Folder) []const u8 {
        return std.mem.print(&self.buffer, ".zig-cache/tmp/{s}", .{self.tmp.sub_path}) catch unreachable;
    }

    fn init(folder: *Folder) !void {
        folder.* = .{ .tmp = testing.tmpDir(.{}) };
        try Project.writeSettings(testing.allocator, testing.io, folder.root(), .{ .application = .{ .name = "Models" } });
        try folder.tmp.dir.createDirPath(testing.io, "models");
        try folder.put("models/tri.gltf", try triangle());
        var pixels: [2 * 2 * 4]u8 = undefined;
        for (0..4) |at| pixels[at * 4 ..][0..4].* = .{ 220, 40, 40, 255 };
        var path: [200]u8 = undefined;
        try image.png.writeFile(testing.allocator, testing.io, try std.mem.print(&path, "{s}/models/red.png", .{folder.root()}), .{ .width = 2, .height = 2, .pixels = &pixels, .row_pitch = 8 }, .{});
    }

    fn deinit(self: *Folder) void {
        self.tmp.cleanup();
    }

    fn put(self: *Folder, name: []const u8, text: []const u8) !void {
        try self.tmp.dir.writeFile(testing.io, .{ .sub_path = name, .data = text });
    }

    fn exists(self: *Folder, name: []const u8) bool {
        self.tmp.dir.access(testing.io, name, .{}) catch return false;
        return true;
    }
};

var triangle_text: [4096]u8 = undefined;

fn triangle() ![]const u8 {
    const positions = [_]f32{ 0, 0, 0, 1, 0, 0, 0, 1, 0 };
    const uvs = [_]f32{ 0, 0, 1, 0, 0, 1 };
    var raw: [36 + 24]u8 = undefined;
    @memcpy(raw[0..36], std.mem.asBytes(&positions));
    @memcpy(raw[36..], std.mem.asBytes(&uvs));
    var coded: [std.base64.standard.Encoder.calcSize(raw.len)]u8 = undefined;
    _ = std.base64.standard.Encoder.encode(&coded, &raw);
    return std.mem.print(&triangle_text,
        \\{{
        \\  "asset": {{ "version": "2.0" }},
        \\  "scenes": [{{ "nodes": [0, 2, 3] }}],
        \\  "nodes": [
        \\    {{ "name": "Holder", "translation": [1, 2, 3], "children": [1] }},
        \\    {{ "name": "Tri", "mesh": 0 }},
        \\    {{ "name": "Eye", "camera": 0, "translation": [1.3, 2.3, 8] }},
        \\    {{ "name": "Sun", "extensions": {{ "KHR_lights_punctual": {{ "light": 0 }} }} }}
        \\  ],
        \\  "meshes": [{{ "name": "Triangle", "primitives": [{{ "attributes": {{ "POSITION": 0, "TEXCOORD_0": 1 }}, "material": 0 }}] }}],
        \\  "materials": [{{ "name": "Red", "pbrMetallicRoughness": {{ "baseColorTexture": {{ "index": 0 }} }}, "doubleSided": true }}],
        \\  "textures": [{{ "source": 0 }}],
        \\  "images": [{{ "uri": "red.png" }}],
        \\  "accessors": [
        \\    {{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3" }},
        \\    {{ "bufferView": 1, "componentType": 5126, "count": 3, "type": "VEC2" }}
        \\  ],
        \\  "bufferViews": [{{ "buffer": 0, "byteLength": 36 }}, {{ "buffer": 0, "byteOffset": 36, "byteLength": 24 }}],
        \\  "buffers": [{{ "byteLength": 60, "uri": "data:application/octet-stream;base64,{s}" }}],
        \\  "cameras": [{{ "type": "perspective", "perspective": {{ "yfov": 0.9, "znear": 0.1, "zfar": 100 }} }}],
        \\  "extensions": {{ "KHR_lights_punctual": {{ "lights": [{{ "type": "directional", "intensity": 2 }}] }} }}
        \\}}
    , .{coded});
}

fn appIn(folder: *Folder) !*App {
    return App.create(testing.allocator, .{ .headless = true, .io = testing.io, .root = folder.root(), .width = 64, .height = 64 });
}

test "streaming shares PBR maps, budgets adoption, evicts after hysteresis and reloads native LOD cache" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const no_image = try std.mem.replaceOwned(u8, testing.allocator, try triangle(), "\"images\": [{ \"uri\": \"red.png\" }]", "\"images\": []");
    defer testing.allocator.free(no_image);
    const no_texture = try std.mem.replaceOwned(u8, testing.allocator, no_image, "\"textures\": [{ \"source\": 0 }]", "\"textures\": []");
    defer testing.allocator.free(no_texture);
    const package = try std.mem.replaceOwned(u8, testing.allocator, no_texture, "\"baseColorTexture\": { \"index\": 0 }", "\"baseColorFactor\": [1, 1, 1, 1]");
    defer testing.allocator.free(package);
    try folder.put("models/one.gltf", package);
    try folder.put("models/two.gltf", package);
    const settings = "{\"materials\":[{\"name\":\"Red\",\"material\":\"res://models/shared.mat3d\"}]}";
    try folder.put("models/one.gltf.import", settings);
    try folder.put("models/two.gltf.import", settings);
    try folder.put("models/shared.mat3d", "{\"albedo_texture\":\"res://models/red.png\",\"roughness\":0.7}");
    const app = try appIn(&folder);
    defer app.destroy();
    const camera = try app.world.spawnWith(.{ Transform3D.at(0, 0, 2), Camera3D{} });
    const first = try app.world.spawnWith(.{ Transform3D{}, MeshInstance3D{}, components.StreamMesh3D{ .load_distance = 10, .unload_distance = 20 } });
    const second = try app.world.spawnWith(.{ Transform3D.at(1, 0, 0), MeshInstance3D{}, components.StreamMesh3D{ .load_distance = 10, .unload_distance = 20 } });
    try app.setText(first, components.StreamMesh3D, "source", "models/one.gltf");
    try app.setText(second, components.StreamMesh3D, "source", "models/two.gltf");
    for (0..10000) |_| {
        try app.streams.update(app);
        if (app.streams.desired == 2 and app.streams.ready == 2) break;
        std.Thread.yield() catch {};
    }
    try testing.expectEqual(@as(usize, 2), app.streams.ready);
    try testing.expect(folder.exists(".fluxion/imported/models/one.gltf.lods"));
    const texture = app.assets.findTexture("res://models/red.png").?;
    const mesh_one = app.world.get(first, MeshInstance3D).?.mesh;
    app.world.get(first, Transform3D).?.position.x = 100;
    app.time.elapsed += 9;
    try app.streams.update(app);
    try testing.expect(app.meshOf(mesh_one) == null);
    try testing.expect(app.assets.get(texture) != null); // second still owns it
    app.world.get(camera, Transform3D).?.position.x = 200;
    app.time.elapsed += 9;
    try app.streams.update(app);
    try testing.expect(app.assets.get(texture) == null);
    try testing.expectEqual(@as(usize, 0), app.streams.resident_bytes);
    app.world.get(camera, Transform3D).?.position.x = 0;
    for (0..10000) |_| {
        try app.streams.update(app);
        if (app.streams.desired == 1 and app.streams.ready == 1) break;
        std.Thread.yield() catch {};
    }
    try testing.expectEqual(@as(usize, 1), app.streams.ready);
    try testing.expect(app.assets.findTexture("res://models/red.png") != null);
}

test "a streamed package only drawn lets its triangles go once they are on the GPU, and is drawn still" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const no_image = try std.mem.replaceOwned(u8, testing.allocator, try triangle(), "\"images\": [{ \"uri\": \"red.png\" }]", "\"images\": []");
    defer testing.allocator.free(no_image);
    const no_texture = try std.mem.replaceOwned(u8, testing.allocator, no_image, "\"textures\": [{ \"source\": 0 }]", "\"textures\": []");
    defer testing.allocator.free(no_texture);
    const package = try std.mem.replaceOwned(u8, testing.allocator, no_texture, "\"baseColorTexture\": { \"index\": 0 }", "\"baseColorFactor\": [1, 1, 1, 1]");
    defer testing.allocator.free(package);
    try folder.put("models/drawn.gltf", package);
    try folder.put("models/solid.gltf", package);
    const app = try appIn(&folder);
    defer app.destroy();
    const camera = try app.world.spawnWith(.{ Transform3D.at(0, 0, 2), Camera3D{} });
    try app.makeCurrent3D(camera);
    const drawn = try app.world.spawnWith(.{ Transform3D{}, MeshInstance3D{}, components.StreamMesh3D{ .load_distance = 10, .unload_distance = 20 } });
    // One something collides with keeps its triangles.
    const solid = try app.world.spawnWith(.{ Transform3D.at(0, -50, 0), MeshInstance3D{}, components.StreamMesh3D{ .load_distance = 100, .unload_distance = 200 }, components.Collider3D{ .shape = .mesh } });
    try app.setText(drawn, components.StreamMesh3D, "source", "models/drawn.gltf");
    try app.setText(solid, components.StreamMesh3D, "source", "models/solid.gltf");
    for (0..10000) |_| {
        try app.streams.update(app);
        if (app.streams.desired == 2 and app.streams.ready == 2) break;
        std.Thread.yield() catch {};
    }
    try testing.expectEqual(@as(usize, 2), app.streams.ready);
    const light = app.meshes.keptOf(app.world.get(drawn, MeshInstance3D).?.mesh).?;
    try testing.expect(light.released);
    try testing.expect(light.gpu != null);
    try testing.expectEqual(@as(usize, 0), light.mesh.vertices.len);
    try testing.expectEqual(@as(usize, 0), light.mesh.indices.len);
    try testing.expect(light.mesh.surfaces.len > 0);
    const heavy = app.meshes.keptOf(app.world.get(solid, MeshInstance3D).?.mesh).?;
    try testing.expect(!heavy.released);
    try testing.expect(heavy.mesh.indices.len > 0);
    // The same package held once, and twice: the budget counts what is held.
    var once = heavy.mesh.vertices.len * @sizeOf(@TypeOf(heavy.mesh.vertices[0])) + heavy.mesh.indices.len * 4;
    for (heavy.mesh.lods) |level| once += level.indices.len * 4;
    try testing.expectEqual(3 * once, app.streams.resident_bytes);
    _ = try app.step();
    try testing.expect(app.renderer3d.drawn >= 1);
}

test "a glTF model is a scene: its nodes an entity tree, its parts kept under its name" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const app = try appIn(&folder);
    defer app.destroy();

    const scene = try app.loadScene("res://models/tri.gltf");
    const root = try app.instantiate(scene, .none);
    try testing.expectEqualStrings("tri", app.nameOf(root).?);
    const holder = app.find("Holder").?;
    try testing.expect(app.parentOf(holder).eql(root));
    try testing.expect(app.world.get(holder, Transform3D).?.position.approxEql(.init(1, 2, 3)));
    const tri = app.find("Tri").?;
    try testing.expect(app.parentOf(tri).eql(holder));
    try testing.expect(app.globalPosition3D(tri).?.approxEql(.init(1, 2, 3)));

    // Its mesh, its material and its picture, by the model's name.
    const mesh = app.world.get(tri, MeshInstance3D).?.mesh;
    try testing.expect(mesh.eql(app.findMesh("res://models/tri.gltf#mesh/0").?));
    const surface = app.meshOf(mesh).?.surfaces[0];
    try testing.expect(surface.material.eql(app.findMaterial("res://models/tri.gltf#material/0").?));
    const look = app.materialOf(surface.material).?;
    try testing.expectEqual(Material3DData.Cull.disabled, look.cull);
    try testing.expect(look.albedo_texture.eql(app.assets.findTexture("res://models/tri.gltf#image/0").?));

    try testing.expectApproxEqAbs(@as(f32, 0.9), app.world.get(app.find("Eye").?, Camera3D).?.fov, 1e-6);
    try testing.expectEqual(@as(f32, 2), app.world.get(app.find("Sun").?, DirectionalLight3D).?.energy);

    // Seen through its own camera, it is drawn.
    try app.makeCurrent3D(app.find("Eye").?);
    _ = try app.step();
    try testing.expectEqual(@as(u32, 1), app.renderer3d.drawn);

    // A part is named, and read, as any file - and has no UUID file of its own.
    try testing.expect(app.loadMesh("res://models/tri.gltf#mesh/0") catch null != null);
    try app.saveScene("res://level.json", .{});
    try testing.expect(!folder.exists("models/tri.gltf#image/0.uid"));
    try testing.expect(app.scenes.find("res://models/tri.gltf") != null);
}

test "a scene naming a model reads the model with it in the background, a step at a time" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    try folder.put("level.json",
        \\{ "fluxion_scene": 3, "entities": [ { "name": "Thing", "Transform3D": {}, "MeshInstance3D": { "mesh": "res://models/tri.gltf#mesh/0" } } ] }
    );
    const app = try appIn(&folder);
    defer app.destroy();

    try app.loadInBackground("res://level.json");
    var words: [256]u8 = undefined;
    var frames: usize = 0;
    var most: u32 = 0;
    while (frames < 5000) : (frames += 1) {
        const report = app.loadReport("res://level.json", &words).?;
        most = @max(most, report.total);
        if (report.finished) break;
        _ = try app.step();
    }
    // The scene, the project's .uid files looked through, the model, its
    // picture and its mesh.
    try testing.expectEqual(@as(u32, 5), most);
    const all = app.loadsReport(&words);
    try testing.expect(all.finished);

    const level = try app.loadScene("res://level.json");
    try testing.expectEqual(@as(usize, 0), app.loads.list.items.len);
    try testing.expect(app.scenes.find("res://models/tri.gltf") != null);
    try app.openScene(level);
    const thing = app.find("Thing").?;
    try testing.expect(app.world.get(thing, MeshInstance3D).?.mesh.eql(app.findMesh("res://models/tri.gltf#mesh/0").?));
}

test "a picture adopted with what its file is kept under is kept under that, for the next read to find without decoding" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const app = try appIn(&folder);
    defer app.destroy();
    const cache = app.assets.texture_cache orelse return error.SkipZigTest;
    var pixels: [4 * 4 * 4]u8 = undefined;
    for (&pixels, 0..) |*p, at| p.* = @truncate(at * 11);
    const key: u64 = 0x0DEC_0DED_0000_0001;
    _ = try app.assets.adoptTexture("res://models/tri.gltf#image/9", 4, 4, &pixels, .{ .mips = true, .cache_key = key });
    var kept = cache.load(testing.allocator, key) orelse return error.TestExpectedKept;
    kept.deinit(testing.allocator);
}

test "a scene's models read in the background alone are the ones its read takes, its own pictures left for it to read as it says" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    try folder.put("level.json",
        \\{ "fluxion_scene": 3, "entities": [ { "name": "Thing", "Transform3D": {}, "MeshInstance3D": { "mesh": "res://models/tri.gltf#mesh/0" } },
        \\  { "name": "Picture", "Sprite": { "texture": "res://models/red.png" } } ] }
    );
    const app = try appIn(&folder);
    defer app.destroy();

    try background_load.startModels(app, "res://level.json");
    try app.finishLoad("res://level.json");
    try testing.expectEqual(@as(usize, 0), app.loads.list.items.len);
    try testing.expect(app.scenes.find("res://models/tri.gltf") != null);
    try testing.expect(app.assets.findTexture("res://models/red.png") == null);

    try app.openScene(try app.loadScene("res://level.json"));
    try testing.expect(app.world.get(app.find("Thing").?, MeshInstance3D).?.mesh.eql(app.findMesh("res://models/tri.gltf#mesh/0").?));
    try testing.expect(app.assets.findTexture("res://models/red.png") != null);
}

/// A second picture beside the first, green, at `name` under `models/`.
fn putGreen(folder: *Folder, name: []const u8) !void {
    var pixels: [4 * 4 * 4]u8 = undefined;
    for (0..16) |at| pixels[at * 4 ..][0..4].* = .{ 30, 200, 60, 255 };
    var path: [200]u8 = undefined;
    try image.png.writeFile(testing.allocator, testing.io, try std.mem.print(&path, "{s}/models/{s}", .{ folder.root(), name }), .{ .width = 4, .height = 4, .pixels = &pixels, .row_pitch = 16 }, .{});
}

/// Whether `a` and `b` are the same texture made twice: the same picture,
/// kept and sampled the same way.
fn expectSameTexture(a: *const @import("assets.zig").Texture, b: *const @import("assets.zig").Texture) !void {
    try testing.expectEqualStrings(a.source, b.source);
    try testing.expectEqual(a.width, b.width);
    try testing.expectEqual(a.height, b.height);
    try testing.expectEqual(a.format, b.format);
    try testing.expectEqual(a.mips, b.mips);
    try testing.expectEqual(a.role, b.role);
    try testing.expectEqual(a.compress, b.compress);
    try testing.expectEqual(a.max_size, b.max_size);
    try testing.expectEqual(a.filter, b.filter);
    try testing.expectEqual(a.wrap, b.wrap);
    try testing.expectEqual(a.limited, b.limited);
    try testing.expectEqualSlices(u8, &a.fingerprint.?, &b.fingerprint.?);
}

test "a material file a model's import names has its pictures read ahead with the model, made as they are made without" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    try putGreen(&folder, "green.png");
    try putGreen(&folder, "bump.png");
    try folder.put("models/brick.mat3d", "{ \"albedo_texture\": \"res://models/green.png\", \"normal_texture\": \"res://models/bump.png\", \"params\": { \"tint\": [1, 2] } }");
    try folder.put("models/tri.gltf.import", "{ \"materials\": [{ \"name\": \"Red\", \"material\": \"res://models/brick.mat3d\" }] }");
    const app = try appIn(&folder);
    defer app.destroy();

    try app.loadInBackground("res://models/tri.gltf");
    const load = app.loads.of("res://models/tri.gltf").?;
    load.finish();
    // One as a colour's and one as a normal map.
    var read: usize = 0;
    for (load.ahead) |held| {
        if (held != null) read += 1;
    }
    try testing.expectEqual(@as(usize, 2), read);
    // The material's file read with them.
    try testing.expectEqual(@as(usize, 1), load.read_materials.items.len);
    try app.finishLoad("res://models/tri.gltf");
    // Each taken by the material's read.
    try testing.expectEqual(@as(usize, 0), app.assets.ahead.items.len);
    try testing.expectEqual(@as(usize, 0), app.materials.ahead.items.len);
    const brick = app.materialOf(app.findMaterial("res://models/brick.mat3d").?).?;
    try testing.expect(!brick.albedo_texture.eql(brick.normal_texture));

    const plain = try appIn(&folder);
    defer plain.destroy();
    const direct = plain.materialOf(try plain.loadMaterial("res://models/brick.mat3d")).?;
    try expectSameTexture(app.assets.get(brick.albedo_texture).?, plain.assets.get(direct.albedo_texture).?);
    try expectSameTexture(app.assets.get(brick.normal_texture).?, plain.assets.get(direct.normal_texture).?);
    try testing.expectEqual(@import("assets.zig").Role.normal, app.assets.get(brick.normal_texture).?.role);
}

test "a scene read for its models alone has its pictures and its materials' read ahead, each made as the scene says, the rest let go of once it opens" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    try putGreen(&folder, "green.png");
    try putGreen(&folder, "unused.png");
    try folder.put("models/brick.mat3d", "{ \"albedo_texture\": \"res://models/green.png\" }");
    try folder.put("level.json",
        \\{ "fluxion_scene": 3, "entities": [ { "name": "Thing", "Transform3D": {}, "MeshInstance3D": { "mesh": "res://models/tri.gltf#mesh/0" }, "Material3D": { "material": "res://models/brick.mat3d" } },
        \\  { "name": "Picture", "Sprite": { "texture": "res://models/red.png" } }, { "name": "res://models/unused.png" } ] }
    );
    const app = try appIn(&folder);
    defer app.destroy();

    try background_load.startModels(app, "res://level.json");
    try app.finishLoad("res://level.json");
    // Its picture decoded, its material's chained, and one named where no
    // picture is read: kept for the scene.
    try testing.expectEqual(@as(usize, 3), app.assets.ahead.items.len);
    try testing.expectEqual(@as(usize, 1), app.materials.ahead.items.len);
    try testing.expect(app.assets.findTexture("res://models/red.png") == null);

    try app.openScene(try app.loadScene("res://level.json"));
    try testing.expectEqual(@as(usize, 0), app.assets.ahead.items.len);
    try testing.expectEqual(@as(usize, 0), app.materials.ahead.items.len);
    try testing.expect(app.findMaterial("res://models/brick.mat3d") != null);

    const plain = try appIn(&folder);
    defer plain.destroy();
    try plain.openScene(try plain.loadScene("res://level.json"));
    try expectSameTexture(app.assets.get(app.assets.findTexture("res://models/red.png").?).?, plain.assets.get(plain.assets.findTexture("res://models/red.png").?).?);
    try expectSameTexture(app.assets.get(app.assets.findTexture("res://models/green.png").?).?, plain.assets.get(plain.assets.findTexture("res://models/green.png").?).?);
    try testing.expect(app.assets.get(app.assets.findTexture("res://models/green.png").?).?.mips);
}

test "a scene read in the background reads its animation files and looks through the project's .uid files for it, as its opening would" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    try folder.put("moves.anim",
        \\{ "fluxion_animation": 1, "animations": [
        \\  { "name": "wave", "length": 2, "loop": "linear", "tracks": [
        \\    { "target": "Thing", "property": "Transform3D.position", "keys": [ { "time": 0, "value": [0, 0, 0] }, { "time": 2, "value": [0, 1, 0], "ease": "quad_out" } ] },
        \\    { "target": "Thing", "bone": "arm", "property": "rotation", "update": "discrete", "keys": [ { "time": 1, "value": { "x": 0, "y": 0, "z": 0, "w": 1 } } ] } ] },
        \\  { "name": "still", "tracks": [] } ] }
    );
    try folder.put("models/red.png.uid", "uid://6f1c2a3b-4d5e-4f60-8a7b-9c0d1e2f3a4b");
    try folder.put("level.json",
        \\{ "fluxion_scene": 3, "entities": [ { "name": "Thing", "Transform3D": {}, "AnimationPlayer": { "library": "res://moves.anim" } } ] }
    );
    const app = try appIn(&folder);
    defer app.destroy();
    try testing.expect(!app.project.scanned);

    try background_load.startModels(app, "res://level.json");
    try app.finishLoad("res://level.json");
    try testing.expect(app.project.scanned);
    try testing.expectEqualStrings("res://models/red.png", (try app.project.pathOf(try @import("fluxion_id").Uuid.parse("6f1c2a3b-4d5e-4f60-8a7b-9c0d1e2f3a4b"))).?);
    const read = app.animation_libraries.get(app.findAnimations("res://moves.anim") orelse return error.TestExpectedRead).?;

    const plain = try appIn(&folder);
    defer plain.destroy();
    const direct = plain.animation_libraries.get(try plain.loadAnimations("res://moves.anim")).?;
    try testing.expectEqual(direct.animations.items.len, read.animations.items.len);
    for (direct.animations.items, read.animations.items) |a, b| {
        try testing.expectEqualStrings(a.name, b.name);
        try testing.expectEqual(a.length, b.length);
        try testing.expectEqual(a.loop, b.loop);
        try testing.expectEqual(a.tracks.items.len, b.tracks.items.len);
        for (a.tracks.items, b.tracks.items) |x, y| {
            try testing.expectEqualStrings(x.target, y.target);
            try testing.expectEqualStrings(x.property, y.property);
            try testing.expectEqualStrings(x.bone, y.bone);
            try testing.expectEqual(x.update, y.update);
            try testing.expectEqual(x.keys.items.len, y.keys.items.len);
            for (x.keys.items, y.keys.items) |k, l| {
                try testing.expectEqual(k.time, l.time);
                try testing.expectEqual(k.ease, l.ease);
                try testing.expect(std.meta.eql(k.value, l.value));
            }
        }
    }
    try testing.expect(read.on_disc);

    // The scene opens with the library read.
    try app.openScene(try app.loadScene("res://level.json"));
    try testing.expect(app.world.get(app.find("Thing").?, AnimationPlayer).?.library.eql(app.findAnimations("res://moves.anim").?));
}

test "an FBX no editor has turned into glTF is refused, and read once one has" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    try folder.put("models/box.fbx", "Kaydara FBX Binary");
    const app = try appIn(&folder);
    defer app.destroy();
    try testing.expectError(error.NotImported, app.loadScene("res://models/box.fbx"));

    try folder.tmp.dir.createDirPath(testing.io, ".fluxion/imported/models");
    try folder.put(".fluxion/imported/models/box.fbx.glb", try triangle());
    // The picture the glTF names is beside what was made, as an editor puts it.
    try folder.put(".fluxion/imported/models/red.png", "not a picture");
    const scene = try app.loadScene("res://models/box.fbx");
    _ = try app.instantiate(scene, .none);
    try testing.expect(app.find("box") != null);
    try testing.expect(app.findMesh("res://models/box.fbx#mesh/0") != null);
}

test "converted models use their original import settings, including materials, in both loading paths" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    try folder.put("models/box.fbx", "Kaydara FBX Binary");
    try folder.tmp.dir.createDirPath(testing.io, ".fluxion/imported/models");
    try folder.put(".fluxion/imported/models/box.fbx.glb", try triangle());
    const picture = try folder.tmp.dir.readFileAlloc(testing.io, "models/red.png", testing.allocator, .limited(4096));
    defer testing.allocator.free(picture);
    try folder.put(".fluxion/imported/models/red.png", picture);
    try folder.put("models/blue.mat3d", "{ \"albedo_color\": { \"r\": 0, \"g\": 0, \"b\": 1, \"a\": 1 } }");
    try folder.put("models/box.fbx.import", "{ \"scale\": 0.5, \"materials\": [{ \"name\": \"Red\", \"material\": \"res://models/blue.mat3d\" }] }");
    for ([_]bool{ false, true }) |background| {
        const app = try appIn(&folder);
        defer app.destroy();
        if (background) {
            try app.loadInBackground("res://models/box.fbx");
            try app.finishLoad("res://models/box.fbx");
        }
        const root = try app.instantiate(try app.loadScene("res://models/box.fbx"), .none);
        try testing.expectEqual(@as(f32, 0.5), app.world.get(root, Transform3D).?.scale.x);
        const mesh = app.meshOf(app.findMesh("res://models/box.fbx#mesh/0").?).?;
        try testing.expect(mesh.surfaces[0].material.eql(app.findMaterial("res://models/blue.mat3d").?));
    }
}

fn settingsWithAllocationFailures(gpa: std.mem.Allocator, files: Project.Files) !void {
    const settings = try models.settingsOf(gpa, files, "res://models/tri.gltf");
    defer settings.deinit(gpa);
    try testing.expectEqualStrings("res://models/blue.mat3d", settings.materialFor("Red").?);
    try testing.expectEqualStrings("res://models/green.mat3d", settings.materialFor("Green").?);
}

test "import settings keep their material names and release every partial copy on allocation failure" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    try folder.put("models/tri.gltf.import", "{ \"materials\": [{ \"name\": \"Red\", \"material\": \"res://models/blue.mat3d\" }, { \"name\": \"Green\", \"material\": \"res://models/green.mat3d\" }] }");
    const app = try appIn(&folder);
    defer app.destroy();
    try testing.checkAllAllocationFailures(testing.allocator, settingsWithAllocationFailures, .{app.project.files()});
}

fn vrmSettingsWithAllocationFailures(gpa: std.mem.Allocator, files: Project.Files) !void {
    const settings = try models.settingsOf(gpa, files, "res://models/doll.vrm");
    defer settings.deinit(gpa);
    try testing.expect(settings.vrm != null);
}

test "what was accepted of a VRM's licence is kept beside it, said of no other model, and asked again when its meta changes" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const app = try appIn(&folder);
    defer app.destroy();
    const files = app.project.files();

    var meta: vrm.Meta = .{
        .name = "Doll",
        .authors = &.{ "Ann", "Bo" },
        .license_url = "https://vrm.dev/licenses/1.0/",
        .avatar_permission = .{ .is = .only_author },
        .commercial_usage = .{ .is = .personal_non_profit },
        .allow_redistribution = .{ .is = false },
    };
    const accepted = try models.vrmLicenceOf(testing.allocator, meta, "2026-12-04T10:31:00Z");
    defer accepted.deinit(testing.allocator);
    try testing.expect(accepted.restricts("allow_redistribution"));
    try testing.expect(accepted.restricts("commercial_usage"));
    try testing.expect(!accepted.restricts("credit_notation"));
    try testing.expect(accepted.credit);

    var settings: models.ImportSettings = .{};
    try settings.setVrm(testing.allocator, accepted);
    defer settings.deinit(testing.allocator);
    try models.writeSettings(testing.allocator, files, "res://models/doll.vrm", settings);

    var read = try models.settingsOf(testing.allocator, files, "res://models/doll.vrm");
    defer read.deinit(testing.allocator);
    const hashed = vrm_meta.hash(meta);
    try testing.expect(read.acceptsVrm(&hashed));
    try testing.expectEqualStrings("Doll", read.vrm.?.name);
    try testing.expectEqualStrings("Bo", read.vrm.?.authors[1]);
    try testing.expectEqualStrings("https://vrm.dev/licenses/1.0/", read.vrm.?.license);
    try testing.expect(read.vrm.?.restricts("avatar_permission"));
    try testing.checkAllAllocationFailures(testing.allocator, vrmSettingsWithAllocationFailures, .{files});

    // A meta that says anything else is not what was accepted.
    meta.allow_redistribution = .{ .is = true };
    const changed = vrm_meta.hash(meta);
    try testing.expect(!read.acceptsVrm(&changed));

    // A model that is no VRM says nothing of one.
    try models.writeSettings(testing.allocator, files, "res://models/tri.gltf", .{ .scale = 0.5 });
    const text = try app.readText(testing.allocator, "res://models/tri.gltf.import");
    defer testing.allocator.free(text);
    try testing.expect(std.mem.find(u8, text, "vrm") == null);
    var plain = try models.settingsOf(testing.allocator, files, "res://models/tri.gltf");
    defer plain.deinit(testing.allocator);
    try testing.expect(plain.vrm == null);
    try testing.expect(!plain.acceptsVrm(&hashed));
}

test "a model's import settings scale its root" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    try folder.put("models/tri.gltf.import", "{ \"scale\": 0.5 }");
    const app = try appIn(&folder);
    defer app.destroy();
    const root = try app.instantiate(try app.loadScene("res://models/tri.gltf"), .none);
    try testing.expectEqual(@as(f32, 0.5), app.world.get(root, Transform3D).?.scale.x);
    try testing.expect(app.globalPosition3D(app.find("Holder").?).?.approxEql(.init(0.5, 1, 1.5)));
}

test "a model's material is drawn with a material file in its place where its import says so, by its name" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    try folder.put("models/blue.mat3d", "{ \"albedo_color\": { \"r\": 0, \"g\": 0, \"b\": 1, \"a\": 1 } }");
    try folder.put("models/tri.gltf.import", "{ \"materials\": [{ \"name\": \"Red\", \"material\": \"res://models/blue.mat3d\" }] }");
    const app = try appIn(&folder);
    defer app.destroy();
    _ = try app.instantiate(try app.loadScene("res://models/tri.gltf"), .none);
    const blue = app.findMaterial("res://models/blue.mat3d").?;
    const drawn = app.meshOf(app.findMesh("res://models/tri.gltf#mesh/0").?).?;
    try testing.expect(drawn.surfaces[0].material.eql(blue));
    try testing.expectEqual(@as(f32, 1), app.materialOf(blue).?.albedo_color.b);
    // A name the model has not is passed over; one that does not read is
    // said, and the model's own drawn.
    try folder.put("models/tri.gltf.import", "{ \"materials\": [{ \"name\": \"Red\", \"material\": \"res://models/none.mat3d\" }, { \"name\": \"Green\", \"material\": \"res://models/blue.mat3d\" }] }");
    const again = try appIn(&folder);
    defer again.destroy();
    _ = try again.instantiate(try again.loadScene("res://models/tri.gltf"), .none);
    const own = again.meshOf(again.findMesh("res://models/tri.gltf#mesh/0").?).?;
    try testing.expect(own.surfaces[0].material.eql(again.findMaterial("res://models/tri.gltf#material/0").?));
}

test "a material is written to a file and read back, its picture by its path and its shader's numbers with it" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const app = try appIn(&folder);
    defer app.destroy();
    const red = try app.loadAsset(@import("assets.zig").TextureHandle, "res://models/red.png");
    const made = try app.addMaterial("brick", .{ .albedo_texture = red, .emission = .{ .r = 1, .g = 0.5, .b = 0, .a = 1 }, .emission_energy = 2, .transparency = .scissor, .cull = .front });
    try app.setMaterialParam(made, "speed", &.{ 2, 3 });
    try app.setMaterialParam(made, "glow", &.{1});
    try app.setMaterialParam(made, "glow", &.{});
    try app.saveMaterial(made, "res://brick.mat3d");
    app.unloadMaterial(made);
    const back = try app.loadMaterial("res://brick.mat3d");
    const look = app.materialOf(back).?;
    try testing.expect(look.albedo_texture.eql(red));
    try testing.expectEqual(@as(f32, 2), look.emission_energy);
    try testing.expectEqual(Material3DData.Transparency.scissor, look.transparency);
    try testing.expectEqual(Material3DData.Cull.front, look.cull);
    // What it leaves out is what a material starts as.
    try testing.expectEqual(@as(f32, 0.5), look.alpha_scissor_threshold);
    try testing.expectEqualStrings("res://brick.mat3d", app.assetSource(back).?);
    try testing.expectEqualSlices(f32, &.{ 2, 3 }, app.materialParam(back, "speed").?);
    try testing.expect(app.materialParam(back, "glow") == null);
}

test "a mesh is written with its surfaces' materials and read back drawn with them; one made in code is not named" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const app = try appIn(&folder);
    defer app.destroy();
    const made_brick = try app.addMaterial("brick", .{ .emission_energy = 3 });
    try app.saveMaterial(made_brick, "res://brick.mat3d");
    app.unloadMaterial(made_brick);
    const brick = try app.loadMaterial("res://brick.mat3d");
    const glass = try app.addMaterial("glass", .{ .transparency = .alpha });
    // A box of two surfaces: one brick, one glass.
    var crate = try @import("../render/mesh.zig").box(testing.allocator, .init(1, 1, 1));
    testing.allocator.free(crate.surfaces);
    crate.surfaces = try testing.allocator.dupe(@import("../render/mesh.zig").Surface, &.{
        .{ .first_index = 0, .index_count = 18, .material = brick },
        .{ .first_index = 18, .index_count = 18, .material = glass },
    });
    const handle = try app.addMesh("crate", crate);
    try app.saveMesh(handle, "res://crate.mesh");
    app.unloadMesh(handle);
    const back = app.meshOf(try app.loadMesh("res://crate.mesh")).?;
    try testing.expectEqual(brick, back.surfaces[0].material);
    try testing.expectEqual(materials.MaterialHandle.none, back.surfaces[1].material);
}

/// The red triangle as one GLB, its picture in its binary part.
fn triangleGlb(gpa: std.mem.Allocator) ![]u8 {
    var pixels: [2 * 2 * 4]u8 = undefined;
    for (0..4) |at| pixels[at * 4 ..][0..4].* = .{ 40, 200, 40, 255 };
    const png = try image.png.encodeAlloc(gpa, .{ .width = 2, .height = 2, .pixels = &pixels, .row_pitch = 8 }, .{});
    defer gpa.free(png);
    const positions = [_]f32{ 0, 0, 0, 1, 0, 0, 0, 1, 0 };
    const uvs = [_]f32{ 0, 0, 1, 0, 0, 1 };
    var bin: std.ArrayList(u8) = .empty;
    defer bin.deinit(gpa);
    try bin.appendSlice(gpa, std.mem.asBytes(&positions));
    try bin.appendSlice(gpa, std.mem.asBytes(&uvs));
    try bin.appendSlice(gpa, png);
    while (bin.items.len % 4 != 0) try bin.append(gpa, 0);
    var text: std.ArrayList(u8) = .empty;
    defer text.deinit(gpa);
    try text.print(gpa,
        \\{{ "asset": {{ "version": "2.0" }}, "scenes": [{{ "nodes": [0] }}], "nodes": [{{ "name": "Tri", "mesh": 0 }}],
        \\  "meshes": [{{ "primitives": [{{ "attributes": {{ "POSITION": 0, "TEXCOORD_0": 1 }}, "material": 0 }}] }}],
        \\  "materials": [{{ "pbrMetallicRoughness": {{ "baseColorTexture": {{ "index": 0 }} }} }}],
        \\  "textures": [{{ "source": 0 }}], "images": [{{ "bufferView": 2, "mimeType": "image/png" }}],
        \\  "accessors": [{{ "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3" }}, {{ "bufferView": 1, "componentType": 5126, "count": 3, "type": "VEC2" }}],
        \\  "bufferViews": [{{ "buffer": 0, "byteLength": 36 }}, {{ "buffer": 0, "byteOffset": 36, "byteLength": 24 }}, {{ "buffer": 0, "byteOffset": 60, "byteLength": {d} }}],
        \\  "buffers": [{{ "byteLength": {d} }}] }}
    , .{ png.len, bin.items.len });
    while (text.items.len % 4 != 0) try text.append(gpa, ' ');
    var out: std.ArrayList(u8) = .empty;
    errdefer out.deinit(gpa);
    const total: u32 = @intCast(12 + 8 + text.items.len + 8 + bin.items.len);
    try out.appendSlice(gpa, "glTF");
    for ([_]u32{ 2, total, @intCast(text.items.len), 0x4E4F534A }) |word| try out.appendSlice(gpa, std.mem.asBytes(&word));
    try out.appendSlice(gpa, text.items);
    for ([_]u32{ @intCast(bin.items.len), 0x004E4942 }) |word| try out.appendSlice(gpa, std.mem.asBytes(&word));
    try out.appendSlice(gpa, bin.items);
    return out.toOwnedSlice(gpa);
}

test "taking a prepared model releases its decoded pixels and can reload them" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const app = try appIn(&folder);
    defer app.destroy();
    const files = app.project.files();
    var prepared = try models.prepare(testing.allocator, files, "res://models/tri.gltf", "res://models/tri.gltf");
    defer prepared.deinit();
    try testing.expect(prepared.model.images[0].pixels.len > 0);
    _ = try models.take(app, "res://models/tri.gltf", &prepared);
    try testing.expectEqual(@as(usize, 0), prepared.model.images[0].pixels.len);
    const handle = app.assets.findTexture("res://models/tri.gltf#image/0").?;
    // A reload keeps the public handle, decodes fresh pixels and releases
    // those too; a background allocator's pixels never become app.gpa's.
    var again = try models.prepare(testing.allocator, files, "res://models/tri.gltf", "res://models/tri.gltf");
    defer again.deinit();
    _ = try models.take(app, "res://models/tri.gltf", &again);
    try testing.expectEqual(@as(usize, 0), again.model.images[0].pixels.len);
    try testing.expect(handle.eql(app.assets.findTexture("res://models/tri.gltf#image/0").?));
    try testing.expectEqual(@as(f32, 2), app.assets.sizeOf(handle).?.width);
}

test "a synchronous GLB keeps its binary data until its deferred pictures reach the device" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const glb = try triangleGlb(testing.allocator);
    defer testing.allocator.free(glb);
    try folder.put("models/tri.glb", glb);
    const app = try appIn(&folder);
    defer app.destroy();
    _ = try app.loadScene("res://models/tri.glb");
    const texture = app.assets.findTexture("res://models/tri.glb#image/0").?;
    try testing.expectEqual(@as(f32, 2), app.assets.sizeOf(texture).?.width);
    try testing.expect(app.findMesh("res://models/tri.glb#mesh/0") != null);
}

test "a GLB read in the background makes its picture and its mesh from its own binary part" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const glb = try triangleGlb(testing.allocator);
    defer testing.allocator.free(glb);
    try folder.put("models/tri.glb", glb);
    const app = try appIn(&folder);
    defer app.destroy();

    try app.loadInBackground("res://models/tri.glb");
    var words: [64]u8 = undefined;
    while (app.loadStatus("res://models/tri.glb") == .loading) _ = app.loadsReport(&words);
    _ = try app.instantiate(try app.loadScene("res://models/tri.glb"), .none);
    const picture = app.assets.findTexture("res://models/tri.glb#image/0").?;
    try testing.expectEqual(@as(f32, 2), app.assets.sizeOf(picture).?.width);
    try testing.expect(app.findMesh("res://models/tri.glb#mesh/0") != null);
}

/// A ball of `slices` round and `stacks` down as a GLB: positions, normals
/// and indices - dense enough for levels of detail.
fn ballGlb(gpa: std.mem.Allocator, slices: u32, stacks: u32) ![]u8 {
    var bin: std.ArrayList(u8) = .empty;
    defer bin.deinit(gpa);
    const row = slices + 1;
    for (0..stacks + 1) |j| for (0..row) |i| {
        const phi = @as(f32, @floatFromInt(j)) / @as(f32, @floatFromInt(stacks)) * std.math.pi;
        const theta = @as(f32, @floatFromInt(i)) / @as(f32, @floatFromInt(slices)) * std.math.tau;
        const r = 1 + 0.05 * @sin(theta * 5) * @sin(phi * 4);
        const p = [3]f32{ r * @cos(theta) * @sin(phi), r * @cos(phi), -r * @sin(theta) * @sin(phi) };
        try bin.appendSlice(gpa, std.mem.asBytes(&p));
    };
    const positions_len = bin.items.len;
    for (0..stacks + 1) |j| for (0..row) |i| {
        const phi = @as(f32, @floatFromInt(j)) / @as(f32, @floatFromInt(stacks)) * std.math.pi;
        const theta = @as(f32, @floatFromInt(i)) / @as(f32, @floatFromInt(slices)) * std.math.tau;
        const n = [3]f32{ @cos(theta) * @sin(phi), @cos(phi), -@sin(theta) * @sin(phi) };
        try bin.appendSlice(gpa, std.mem.asBytes(&n));
    };
    const vertex_count = (stacks + 1) * row;
    for (0..stacks) |j| for (0..slices) |i| {
        const a: u32 = @intCast(j * row + i);
        const b = a + row;
        const six = [6]u32{ a, b, b + 1, a, b + 1, a + 1 };
        try bin.appendSlice(gpa, std.mem.asBytes(&six));
    };
    const index_count = stacks * slices * 6;
    const indices_at = 2 * positions_len;
    var text: std.ArrayList(u8) = .empty;
    defer text.deinit(gpa);
    try text.print(gpa,
        \\{{ "asset": {{ "version": "2.0" }}, "scenes": [{{ "nodes": [0] }}], "nodes": [{{ "name": "Ball", "mesh": 0 }}],
        \\  "meshes": [{{ "primitives": [{{ "attributes": {{ "POSITION": 0, "NORMAL": 2 }}, "indices": 1 }}] }}],
        \\  "accessors": [{{ "bufferView": 0, "componentType": 5126, "count": {d}, "type": "VEC3" }}, {{ "bufferView": 1, "componentType": 5125, "count": {d}, "type": "SCALAR" }}, {{ "bufferView": 2, "componentType": 5126, "count": {d}, "type": "VEC3" }}],
        \\  "bufferViews": [{{ "buffer": 0, "byteLength": {d} }}, {{ "buffer": 0, "byteOffset": {d}, "byteLength": {d} }}, {{ "buffer": 0, "byteOffset": {d}, "byteLength": {d} }}],
        \\  "buffers": [{{ "byteLength": {d} }}] }}
    , .{ vertex_count, index_count, vertex_count, positions_len, indices_at, bin.items.len - indices_at, positions_len, positions_len, bin.items.len });
    while (text.items.len % 4 != 0) try text.append(gpa, ' ');
    var out: std.ArrayList(u8) = .empty;
    errdefer out.deinit(gpa);
    const total: u32 = @intCast(12 + 8 + text.items.len + 8 + bin.items.len);
    try out.appendSlice(gpa, "glTF");
    for ([_]u32{ 2, total, @intCast(text.items.len), 0x4E4F534A }) |word| try out.appendSlice(gpa, std.mem.asBytes(&word));
    try out.appendSlice(gpa, text.items);
    for ([_]u32{ @intCast(bin.items.len), 0x004E4942 }) |word| try out.appendSlice(gpa, std.mem.asBytes(&word));
    try out.appendSlice(gpa, bin.items);
    return out.toOwnedSlice(gpa);
}

test "a dense model's meshes get levels of detail as it is read, kept in a file an editor makes, read back from there" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const glb = try ballGlb(testing.allocator, 96, 48);
    defer testing.allocator.free(glb);
    try folder.put("models/ball.glb", glb);
    const lods = @import("../render/lods.zig");
    {
        // No file of them: made as it is read.
        const app = try appIn(&folder);
        defer app.destroy();
        _ = try app.loadScene("res://models/ball.glb");
        const made = app.meshOf(app.findMesh("res://models/ball.glb#mesh/0").?).?;
        try testing.expect(made.lods.len >= 2);
        // Kept as an editor keeps them.
        try testing.expectEqual(@as(usize, 1), try models.makeLodFile(testing.allocator, app.project.files(), "res://models/ball.glb"));
        try testing.expect(folder.exists(".fluxion/imported/models/ball.glb.lods"));
    }
    // The first level's distance changed in the file: read from there, it
    // has the file's.
    const bytes = try folder.tmp.dir.readFileAlloc(testing.io, ".fluxion/imported/models/ball.glb.lods", testing.allocator, .limited(1 << 24));
    defer testing.allocator.free(bytes);
    const distance_at = lods.magic.len + 4 + 8 + 4;
    std.mem.writeInt(u32, bytes[distance_at..][0..4], @bitCast(@as(f32, 123)), .little);
    try folder.tmp.dir.writeFile(testing.io, .{ .sub_path = ".fluxion/imported/models/ball.glb.lods", .data = bytes });
    const app = try appIn(&folder);
    defer app.destroy();
    _ = try app.loadScene("res://models/ball.glb");
    const read = app.meshOf(app.findMesh("res://models/ball.glb#mesh/0").?).?;
    try testing.expectEqual(@as(f32, 123), read.lods[0].distance);
}

test "a model's file of levels another version wrote is written again as the model is read, and read from then on" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const glb = try ballGlb(testing.allocator, 96, 48);
    defer testing.allocator.free(glb);
    try folder.put("models/ball.glb", glb);
    const lods = @import("../render/lods.zig");
    const path = ".fluxion/imported/models/ball.glb.lods";
    try folder.tmp.dir.createDirPath(testing.io, ".fluxion/imported/models");
    try folder.put(path, "FXLODS03, a version gone");
    {
        // Not read: made, and the file written again as this version writes it.
        const app = try appIn(&folder);
        defer app.destroy();
        _ = try app.loadScene("res://models/ball.glb");
        try testing.expect(app.meshOf(app.findMesh("res://models/ball.glb#mesh/0").?).?.lods.len >= 2);
    }
    const bytes = try folder.tmp.dir.readFileAlloc(testing.io, path, testing.allocator, .limited(1 << 24));
    defer testing.allocator.free(bytes);
    try testing.expectEqualStrings(lods.magic, bytes[0..lods.magic.len]);
    // Read from there the next time: the first level's distance changed in
    // the file is the one the mesh has.
    const distance_at = lods.magic.len + 4 + 8 + 4;
    std.mem.writeInt(u32, bytes[distance_at..][0..4], @bitCast(@as(f32, 321)), .little);
    try folder.tmp.dir.writeFile(testing.io, .{ .sub_path = path, .data = bytes });
    const app = try appIn(&folder);
    defer app.destroy();
    _ = try app.loadScene("res://models/ball.glb");
    try testing.expectEqual(@as(f32, 321), app.meshOf(app.findMesh("res://models/ball.glb#mesh/0").?).?.lods[0].distance);
}

test "an app let go of with loads under way and loads done but not taken frees them all" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const app = try appIn(&folder);
    defer app.destroy();
    try app.loadInBackground("res://models/tri.gltf");
    try app.loadInBackground("res://models/red.png");
    var words: [64]u8 = undefined;
    while (app.loadStatus("res://models/red.png") == .loading) _ = app.loadsReport(&words);
}

test "a skin is a skeleton on the entity its bones hang from, and what hangs from a bone follows it" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    // Two bones bending a square, and a hat on the upper bone.
    const text = try gltf.skinnedGltf(testing.allocator);
    defer testing.allocator.free(text);
    const upper_hat = try std.mem.replaceOwned(u8, testing.allocator, text, "{ \"name\": \"Upper\", \"translation\": [0, 1, 0] }", "{ \"name\": \"Upper\", \"translation\": [0, 1, 0], \"children\": [4] }");
    defer testing.allocator.free(upper_hat);
    const with_hat = try std.mem.replaceOwned(u8, testing.allocator, upper_hat, "{ \"name\": \"Body\", \"mesh\": 0, \"skin\": 0 }", "{ \"name\": \"Body\", \"mesh\": 0, \"skin\": 0 }, { \"name\": \"Hat\", \"translation\": [0, 0.5, 0], \"mesh\": 0 }");
    defer testing.allocator.free(with_hat);
    try testing.expect(!std.mem.eql(u8, text, with_hat));
    try folder.put("models/skinned.gltf", with_hat);
    const app = try appIn(&folder);
    defer app.destroy();

    const root = try app.instantiate(try app.loadScene("res://models/skinned.gltf"), .none);
    const armature = app.find("Armature").?;
    try testing.expect(app.parentOf(armature).eql(root));
    const skeleton = app.world.get(armature, Skeleton3D).?.skeleton;
    try testing.expect(skeleton.eql(app.findSkeleton("res://models/skinned.gltf#skeleton/0").?));
    const bones = app.skeletonOf(skeleton).?.bones;
    try testing.expectEqual(@as(usize, 2), bones.len);
    try testing.expectEqualStrings("Upper", bones[1].name);
    try testing.expectEqual(@as(?u16, 0), bones[1].parent);
    try testing.expect(bones[1].rest.translation.approxEql(.init(0, 1, 0)));

    // The bones are not entities; the mesh is bent by the armature's skeleton.
    try testing.expect(app.find("Lower") == null);
    const body = app.find("Body").?;
    try testing.expect(app.world.get(body, MeshInstance3D).?.skeleton.eql(armature));
    // It moves: no lightmap holds it.
    try testing.expect(app.world.get(body, MeshInstance3D).?.gi_mode == .dynamic);
    const square = app.meshOf(app.world.get(body, MeshInstance3D).?.mesh).?;
    try testing.expectEqual(@as(usize, 6), square.skin.len);
    try testing.expectEqual(@as(usize, 2), square.bone_bounds.len);

    // The hat hangs from an entity named after its bone, which follows it.
    const upper = app.find("Upper").?;
    try testing.expectEqualStrings("Upper", app.world.get(upper, BoneAttachment3D).?.boneName());
    try testing.expect(app.parentOf(upper).eql(armature));
    const hat = app.find("Hat").?;
    try testing.expect(app.parentOf(hat).eql(upper));
    // Carried by the bone, it moves too: no lightmap holds it.
    try testing.expect(app.world.get(hat, MeshInstance3D).?.gi_mode == .dynamic);
    _ = try app.step();
    try testing.expect(app.globalPosition3D(hat).?.approxEql(.init(0, 1.5, 0)));

    // The lower bone turned a quarter about z: the hat swings round with it.
    try testing.expectEqual(@as(u32, 2), app.boneCount(armature));
    try testing.expectEqual(@as(i32, 0), app.findBone(armature, "Lower"));
    try testing.expectEqual(@as(i32, -1), app.findBone(armature, "Tail"));
    app.setBoneRotation(armature, 0, .fromAxisAngle(.unit_z, std.math.pi / 2.0));
    _ = try app.step();
    try testing.expect(app.globalPosition3D(hat).?.sub(.init(-1.5, 0, 0)).len() < 1e-4);
    try testing.expect(app.boneGlobalPosition(armature, 1).sub(.init(-1, 0, 0)).len() < 1e-4);
    app.resetPose(armature);
    try testing.expect(app.bonePosition(armature, 1).approxEql(.init(0, 1, 0)));
}

test "a model's animations are a library its root plays: a bone's channel moves the bone, a step's jumps, a spline's is made straight" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const text = try gltf.skinnedGltf(testing.allocator);
    defer testing.allocator.free(text);
    try folder.put("models/skinned.gltf", text);
    const app = try appIn(&folder);
    defer app.destroy();

    const root = try app.instantiate(try app.loadScene("res://models/skinned.gltf"), .none);
    const armature = app.find("Armature").?;
    const library = app.findAnimations("res://models/skinned.gltf#animations").?;
    try testing.expect(app.world.get(root, AnimationPlayer).?.library.eql(library));
    try testing.expect((try app.loadAnimations("res://models/skinned.gltf#animations")).eql(library));
    const bend = &app.animation_libraries.edit(library).?.animations.items[0];
    try testing.expectEqualStrings("Bend", bend.name);
    try testing.expectEqual(@as(f32, 1), bend.length);
    try testing.expectEqual(animation.Loop.none, bend.loop);
    // The weights of a mesh with no morphs are left out.
    try testing.expectEqual(@as(usize, 3), bend.tracks.items.len);
    try testing.expectEqual(animation.Update.discrete, bend.boneTrackOf("Armature", "Lower", "position").?.update);
    // From one to two with no slope at either end, thirty keys a second:
    // half way at half a second, and a quarter in, less than a quarter of
    // the way.
    const size = bend.boneTrackOf("Armature", "Upper", "scale").?;
    try testing.expectEqual(@as(usize, 31), size.keys.items.len);
    try testing.expectApproxEqAbs(@as(f32, 1.5), size.sample(0.5).?.vec3[1], 1e-4);
    try testing.expect(size.sample(0.25).?.vec3[1] < 1.25);

    try animation.pose(app, root, bend, 0.5);
    try testing.expect(app.bonePosition(armature, 0).approxEql(.zero));
    try testing.expect(app.boneRotation(armature, 1).approxEql(.fromAxisAngle(.unit_z, std.math.pi / 4.0)));
    try animation.pose(app, root, bend, 1);
    try testing.expect(app.bonePosition(armature, 0).approxEql(.init(0, 3, 0)));

    // The first frame has no time to start it in.
    app.world.get(root, AnimationPlayer).?.play("Bend", -1);
    for (0..3) |_| _ = try app.step();
    try testing.expectEqualStrings("Bend", app.world.get(root, AnimationPlayer).?.currentName());
}

test "a model's morphs are its mesh's, drawn at the weights the file gives, and its animation's weights are morph tracks" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const text = try gltf.morphedGltf(testing.allocator);
    defer testing.allocator.free(text);
    try folder.put("models/face.gltf", text);
    const app = try appIn(&folder);
    defer app.destroy();

    const root = try app.instantiate(try app.loadScene("res://models/face.gltf"), .none);
    const face = app.find("Face").?;
    const instance = app.world.get(face, MeshInstance3D).?;
    // Its morphs move it: no lightmap holds it.
    try testing.expect(instance.gi_mode == .dynamic);
    const shape = app.meshOf(instance.mesh).?;
    try testing.expectEqual(@as(usize, 2), shape.morphs.len);
    // Its box as far as both morphs reach.
    try testing.expectApproxEqAbs(@as(f32, 1), shape.bounds.max.z, 1e-5);
    try testing.expectEqual(@as(i32, 1), app.findMorph(face, "Blink"));
    try testing.expectEqual(@as(f32, 0.25), app.morphWeight(face, "Smile"));
    try testing.expectEqual(@as(f32, 0), app.morphWeight(face, "Blink"));

    // The weights' channel: a track for each morph.
    const library = app.findAnimations("res://models/face.gltf#animations").?;
    const talk = &app.animation_libraries.edit(library).?.animations.items[0];
    try testing.expectEqual(@as(usize, 2), talk.tracks.items.len);
    try testing.expectEqual(@as(usize, 2), talk.morphTrackOf("Face", "Smile").?.keys.items.len);
    try animation.pose(app, root, talk, 0.5);
    try testing.expectApproxEqAbs(@as(f32, 0.5), app.morphWeight(face, "Smile"), 1e-5);
    try testing.expectApproxEqAbs(@as(f32, 0.25), app.morphWeight(face, "Blink"), 1e-5);
}

test "an avatar's expressions draw its face's morphs at the end of each frame, VRM's way" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const face_text = try gltf.morphedGltf(testing.allocator);
    defer testing.allocator.free(face_text);
    // Happy smiles and blocks the blink; a grin of its own smiles half as
    // much, and names a morph the face has not.
    const text = try std.mem.replaceOwned(u8, testing.allocator, face_text, "\"asset\": { \"version\": \"2.0\" },",
        \\"asset": { "version": "2.0" },
        \\  "extensions": { "VRMC_vrm": { "specVersion": "1.0", "expressions": {
        \\    "preset": {
        \\      "happy": { "overrideBlink": "block", "morphTargetBinds": [{ "node": 0, "index": 0, "weight": 1 }] },
        \\      "blink": { "morphTargetBinds": [{ "node": 0, "index": 1, "weight": 1 }] } },
        \\    "custom": { "Grin": { "morphTargetBinds": [{ "node": 0, "index": 0, "weight": 0.5 }, { "node": 0, "index": 7, "weight": 1 }] } } } } },
    );
    defer testing.allocator.free(text);
    try folder.put("models/face.gltf", text);
    const app = try appIn(&folder);
    defer app.destroy();

    const root = try app.instantiate(try app.loadScene("res://models/face.gltf"), .none);
    const face = app.find("Face").?;
    const weights = app.world.get(root, components.Expressions3D).?;
    try testing.expectEqualStrings("res://models/face.gltf", weights.avatarPath());
    const set = app.expressionsOf(root).?;
    try testing.expectEqual(@as(usize, 3), set.expressions.len);
    try testing.expectEqual(@as(usize, 2), set.presets);
    try testing.expectEqualStrings("Face", set.expressions[0].morphs[0].path);
    // The morph the face has not is passed over.
    try testing.expectEqual(@as(usize, 1), set.expressions[2].morphs.len);

    // The morphs an expression moves are its own: the file's quarter of a
    // smile is nought while no expression is made.
    _ = try app.step();
    try testing.expectEqual(@as(f32, 0), app.morphWeight(face, "Smile"));

    try testing.expect(app.setExpression(root, "blink", 1));
    _ = try app.step();
    try testing.expectEqual(@as(f32, 1), app.morphWeight(face, "Blink"));

    // Happy made at all blocks the blink all the way.
    try testing.expect(app.setExpression(root, "happy", 0.5));
    _ = try app.step();
    try testing.expectEqual(@as(f32, 0.5), app.morphWeight(face, "Smile"));
    try testing.expectEqual(@as(f32, 0), app.morphWeight(face, "Blink"));

    // Two that move one morph add up, no further than all the way.
    try testing.expect(app.setExpression(root, "Grin", 1));
    _ = try app.step();
    try testing.expectEqual(@as(f32, 1), app.morphWeight(face, "Smile"));
    try testing.expectEqual(@as(f32, 1), app.expressionWeight(root, "Grin"));
    try testing.expectEqual(@as(f32, 1), weights.custom[0]);
    try testing.expect(!app.setExpression(root, "wink", 1));
    try testing.expect(!app.setExpression(face, "happy", 1));
}

test "an avatar's binary expression snaps past a half, an override blends what it overrides down, and a VRM 0.x's blend shapes are made the same way" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const face_text = try gltf.morphedGltf(testing.allocator);
    defer testing.allocator.free(face_text);
    // Happy takes the mouth down by as much as it is made; a snap of its
    // own smiles all the way or not at all.
    const one = try std.mem.replaceOwned(u8, testing.allocator, face_text, "\"asset\": { \"version\": \"2.0\" },",
        \\"asset": { "version": "2.0" },
        \\  "extensions": { "VRMC_vrm": { "specVersion": "1.0", "expressions": {
        \\    "preset": {
        \\      "happy": { "overrideMouth": "blend", "morphTargetBinds": [{ "node": 0, "index": 0, "weight": 1 }] },
        \\      "aa": { "morphTargetBinds": [{ "node": 0, "index": 1, "weight": 1 }] } },
        \\    "custom": { "Snap": { "isBinary": true, "morphTargetBinds": [{ "node": 0, "index": 0, "weight": 1 }] } } } } },
    );
    defer testing.allocator.free(one);
    try folder.put("models/face.gltf", one);
    // 0.x's: joy is 1.0's happy, a bind's weight is out of a hundred, and
    // its blink is binary.
    const zero = try std.mem.replaceOwned(u8, testing.allocator, face_text, "\"asset\": { \"version\": \"2.0\" },",
        \\"asset": { "version": "2.0" },
        \\  "extensions": { "VRM": { "specVersion": "0.0", "blendShapeMaster": { "blendShapeGroups": [
        \\    { "name": "Joy", "presetName": "joy", "binds": [{ "mesh": 0, "index": 0, "weight": 100 }] },
        \\    { "name": "Blink", "presetName": "blink", "isBinary": true, "binds": [{ "mesh": 0, "index": 1, "weight": 50 }] } ] } } },
    );
    defer testing.allocator.free(zero);
    try folder.put("models/face0.gltf", zero);
    const app = try appIn(&folder);
    defer app.destroy();

    const root = try app.instantiate(try app.loadScene("res://models/face.gltf"), .none);
    const face = app.findPath(root, "Face").?;
    try testing.expect(app.setExpression(root, "aa", 1));
    try testing.expect(app.setExpression(root, "happy", 0.25));
    _ = try app.step();
    try testing.expectApproxEqAbs(@as(f32, 0.25), app.morphWeight(face, "Smile"), 1e-6);
    try testing.expectApproxEqAbs(@as(f32, 0.75), app.morphWeight(face, "Blink"), 1e-6);

    try testing.expect(app.setExpression(root, "happy", 0));
    try testing.expect(app.setExpression(root, "Snap", 0.6));
    _ = try app.step();
    try testing.expectEqual(@as(f32, 1), app.morphWeight(face, "Smile"));
    try testing.expect(app.setExpression(root, "Snap", 0.4));
    _ = try app.step();
    try testing.expectEqual(@as(f32, 0), app.morphWeight(face, "Smile"));

    const old = try app.instantiate(try app.loadScene("res://models/face0.gltf"), .none);
    const old_face = app.findPath(old, "Face").?;
    const names = try std.mem.join(testing.allocator, ",", app.expressionNames(old));
    defer testing.allocator.free(names);
    try testing.expectEqualStrings("happy,blink", names);
    try testing.expect(app.setExpression(old, "happy", 0.5));
    try testing.expect(app.setExpression(old, "blink", 0.6));
    _ = try app.step();
    try testing.expectApproxEqAbs(@as(f32, 0.5), app.morphWeight(old_face, "Smile"), 1e-6);
    try testing.expectApproxEqAbs(@as(f32, 0.5), app.morphWeight(old_face, "Blink"), 1e-6);
    try testing.expect(app.setExpression(old, "blink", 0.4));
    _ = try app.step();
    try testing.expectEqual(@as(f32, 0), app.morphWeight(old_face, "Blink"));
}

test "an avatar FLUXION_TEST_VRM names makes each of its expressions with its face's morphs" {
    // A real avatar is not the engine's to ship: the person running the
    // tests names one of their own, or the test is passed over.
    const path = testing.environ.getAlloc(testing.allocator, "FLUXION_TEST_VRM") catch |err| switch (err) {
        error.EnvironmentVariableMissing => return error.SkipZigTest,
        else => return err,
    };
    defer testing.allocator.free(path);
    const bytes = try std.Io.Dir.cwd().readFileAlloc(testing.io, path, testing.allocator, .limited(1 << 30));
    defer testing.allocator.free(bytes);
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    try folder.put("models/avatar.vrm", bytes);
    const app = try appIn(&folder);
    defer app.destroy();

    const root = try app.instantiate(try app.loadScene("res://models/avatar.vrm"), .none);
    const set = app.expressionsOf(root) orelse return error.TestUnexpectedResult;
    try testing.expect(set.expressions.len > 0);
    for (set.expressions, 0..) |expression, at| {
        std.debug.print("{s}: {d} morphs\n", .{ expression.name, expression.morphs.len });
        // Each of its morphs is found where the scene has it: made all the
        // way, it is drawn as far as the expression says.
        const weights = app.world.get(root, components.Expressions3D).?;
        weights.* = .of("res://models/avatar.vrm");
        (weights.weightOf(set, at) orelse continue).* = 1;
        _ = try app.step();
        for (expression.morphs) |bind| {
            const entity = app.findPath(root, bind.path) orelse return error.TestUnexpectedResult;
            const drawn = app.world.get(entity, components.MorphWeights3D) orelse return error.TestUnexpectedResult;
            try testing.expect(drawn.weights[bind.index] >= bind.weight - 1e-5);
        }
    }
}

test "an avatar FLUXION_TEST_VRM names has its face's morphs, each by its name" {
    // A real avatar is not the engine's to ship: the person running the
    // tests names one of their own, or the test is passed over.
    const path = testing.environ.getAlloc(testing.allocator, "FLUXION_TEST_VRM") catch |err| switch (err) {
        error.EnvironmentVariableMissing => return error.SkipZigTest,
        else => return err,
    };
    defer testing.allocator.free(path);
    const bytes = try std.Io.Dir.cwd().readFileAlloc(testing.io, path, testing.allocator, .limited(1 << 30));
    defer testing.allocator.free(bytes);
    var model = try models.parse(testing.allocator, bytes, null);
    defer model.deinit();
    var meshes: usize = 0;
    var morphs: usize = 0;
    var deltas: usize = 0;
    for (0..model.meshes.len) |at| {
        try gltf.buildMesh(&model, at);
        const held = &model.meshes[at];
        if (held.morphs.len == 0) continue;
        meshes += 1;
        morphs += held.morphs.len;
        for (held.morphs, held.morph_names) |morph, name| {
            try testing.expectEqualStrings(name, morph.name);
            try testing.expect(name.len > 0);
            for (morph.deltas) |delta| try testing.expect(delta.vertex < held.vertices.len);
            deltas += morph.deltas.len;
        }
        try testing.expectEqual(@as(usize, 0), held.lods.len);
    }
    std.debug.print("{d} meshes with morphs, {d} morphs, {d} vertices moved in all\n", .{ meshes, morphs, deltas });
    for (model.notes.items) |note| std.debug.print("note: {s}\n", .{note});
    try testing.expect(morphs > 0);
}

/// A person: hips, a head turned a quarter about x at rest - as a bone made
/// in Blender is - and two eyes, the left turned about z, bending a body of
/// three triangles: one on the hips; one a corner of which the head moves
/// half; and one on the left eye, alone in a second surface. A VRM 1.0 that
/// looks by `kind`, its outer maps going `outer` for ninety degrees off,
/// its inner half as far, with a look left and a look up to make.
fn personGltf(gpa: std.mem.Allocator, kind: []const u8, outer: f32) ![]u8 {
    var raw: std.ArrayList(u8) = .empty;
    defer raw.deinit(gpa);
    const positions = [_]f32{
        -0.5, 0,    0,    0.5,  0,    0,    0,    0.5,  0,
        -0.1, 1.4,  0,    0.1,  1.4,  0,    0,    1.6,  0,
        0.02, 1.55, 0.05, 0.04, 1.55, 0.05, 0.03, 1.57, 0.05,
    };
    const weights = [_]f32{ 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 0.5, 0.5, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 };
    const joints = [_]u8{ 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 2, 0, 0, 0, 2, 0, 0, 0 };
    const body = [_]u16{ 0, 1, 2, 3, 4, 5 };
    const eye = [_]u16{ 6, 7, 8 };
    try raw.appendSlice(gpa, std.mem.sliceAsBytes(&positions)); // 0, 108
    try raw.appendSlice(gpa, std.mem.sliceAsBytes(&weights)); // 108, 144
    try raw.appendSlice(gpa, &joints); // 252, 36
    try raw.appendSlice(gpa, std.mem.sliceAsBytes(&body)); // 288, 12
    try raw.appendSlice(gpa, std.mem.sliceAsBytes(&eye)); // 300, 6
    const coded = try gpa.alloc(u8, std.base64.standard.Encoder.calcSize(raw.items.len));
    defer gpa.free(coded);
    _ = std.base64.standard.Encoder.encode(coded, raw.items);
    const half = std.math.sqrt1_2;
    return std.fmt.allocPrint(gpa,
        \\{{
        \\  "asset": {{ "version": "2.0" }},
        \\  "scene": 0,
        \\  "scenes": [{{ "nodes": [0] }}],
        \\  "nodes": [
        \\    {{ "name": "Person", "children": [1, 5] }},
        \\    {{ "name": "Hips", "translation": [0, 1, 0], "children": [2] }},
        \\    {{ "name": "Head", "translation": [0, 0.5, 0], "rotation": [{d}, 0, 0, {d}], "children": [3, 4] }},
        \\    {{ "name": "LeftEye", "translation": [0.03, 0, 0.05], "rotation": [0, 0, 0.247404, 0.968912] }},
        \\    {{ "name": "RightEye", "translation": [-0.03, 0, 0.05] }},
        \\    {{ "name": "Body", "mesh": 0, "skin": 0 }}
        \\  ],
        \\  "meshes": [{{ "name": "Body", "primitives": [
        \\    {{ "attributes": {{ "POSITION": 0, "WEIGHTS_0": 1, "JOINTS_0": 2 }}, "indices": 3 }},
        \\    {{ "attributes": {{ "POSITION": 0, "WEIGHTS_0": 1, "JOINTS_0": 2 }}, "indices": 4 }} ] }}],
        \\  "skins": [{{ "name": "Bones", "joints": [1, 2, 3, 4] }}],
        \\  "accessors": [
        \\    {{ "bufferView": 0, "componentType": 5126, "count": 9, "type": "VEC3" }},
        \\    {{ "bufferView": 1, "componentType": 5126, "count": 9, "type": "VEC4" }},
        \\    {{ "bufferView": 2, "componentType": 5121, "count": 9, "type": "VEC4" }},
        \\    {{ "bufferView": 3, "componentType": 5123, "count": 6, "type": "SCALAR" }},
        \\    {{ "bufferView": 4, "componentType": 5123, "count": 3, "type": "SCALAR" }}
        \\  ],
        \\  "bufferViews": [
        \\    {{ "buffer": 0, "byteOffset": 0, "byteLength": 108 }}, {{ "buffer": 0, "byteOffset": 108, "byteLength": 144 }},
        \\    {{ "buffer": 0, "byteOffset": 252, "byteLength": 36 }}, {{ "buffer": 0, "byteOffset": 288, "byteLength": 12 }},
        \\    {{ "buffer": 0, "byteOffset": 300, "byteLength": 6 }}
        \\  ],
        \\  "buffers": [{{ "byteLength": {d}, "uri": "data:application/octet-stream;base64,{s}" }}],
        \\  "extensions": {{ "VRMC_vrm": {{ "specVersion": "1.0",
        \\    "meta": {{ "name": "Person", "authors": ["Ada", "Bo"], "licenseUrl": "https://vrm.dev/licenses/1.0/", "commercialUsage": "personalProfit" }},
        \\    "humanoid": {{ "humanBones": {{ "hips": {{ "node": 1 }}, "head": {{ "node": 2 }}, "leftEye": {{ "node": 3 }}, "rightEye": {{ "node": 4 }} }} }},
        \\    "lookAt": {{ "type": "{s}", "offsetFromHeadBone": [0, 0.06, 0],
        \\      "rangeMapHorizontalOuter": {{ "inputMaxValue": 90, "outputScale": {d} }},
        \\      "rangeMapHorizontalInner": {{ "inputMaxValue": 90, "outputScale": {d} }},
        \\      "rangeMapVerticalUp": {{ "inputMaxValue": 90, "outputScale": {d} }},
        \\      "rangeMapVerticalDown": {{ "inputMaxValue": 90, "outputScale": {d} }} }},
        \\    "expressions": {{ "preset": {{ "lookLeft": {{}}, "lookUp": {{}} }} }} }} }}
        \\}}
    , .{ half, half, raw.items.len, coded, kind, outer, outer / 2, outer, outer });
}

/// Which way the eye `bone` of `skeleton` looks now, as it looked at rest
/// along +Z - turned `rest` then, in the model's space.
fn lookOf(app: *App, skeleton: ecs.Entity, bone: u32, rest: math.Quat) math.Vec3 {
    const now = app.boneGlobalPose(skeleton, bone).?.rotation;
    return now.mul(rest.conj()).rotate(.unit_z);
}

fn expectNear(want: math.Vec3, got: math.Vec3) !void {
    if (want.sub(got).len() < 1e-3) return;
    std.debug.print("want {any}, got {any}\n", .{ want, got });
    return error.TestExpectedApproxEqAbs;
}

test "an avatar's bones are found by a person's names, and its eyes turn to what it looks at as far as its maps say" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const text = try personGltf(testing.allocator, "bone", 90);
    defer testing.allocator.free(text);
    try folder.put("models/person.gltf", text);
    const app = try appIn(&folder);
    defer app.destroy();

    const root = try app.instantiate(try app.loadScene("res://models/person.gltf"), .none);
    try testing.expectEqualStrings("res://models/person.gltf", app.world.get(root, components.Avatar3D).?.avatarPath());
    // It looks at nothing until it is told to.
    try testing.expectEqual(avatars.LookMode.none, app.world.get(root, components.LookAt3D).?.mode);

    // Its bones are its skeleton's, on the entity they hang from.
    const person = app.find("Person").?;
    const head = app.humanBone(root, .head).?;
    try testing.expect(head.entity.eql(person));
    const head_bone: u32 = @intCast(app.findBone(person, "Head"));
    try testing.expectEqual(@as(?u32, head_bone), head.bone);
    const left = app.humanBone(root, .left_eye).?.bone.?;
    const right = app.humanBone(root, .right_eye).?.bone.?;
    try testing.expect(app.humanBone(root, .left_upper_arm) == null);
    try testing.expect(app.humanBone(person, .head) == null);

    // How each eye is turned at rest, in the model's space.
    const head_rest: math.Quat = .fromAxisAngle(.unit_x, std.math.pi / 2.0);
    const left_rest = head_rest.mul(.{ .x = 0, .y = 0, .z = 0.247404, .w = 0.968912 });
    const right_rest = head_rest;
    _ = try app.step();
    try expectNear(.unit_z, lookOf(app, person, left, left_rest));

    // A ball to its front left, level with its eyes - 6 cm above its head
    // bone: the left eye goes out all the way, the right in half as far.
    const ball = try app.world.spawnWith(.{Transform3D.at(1, 1.56, 1)});
    _ = try app.world.spawnWith(.{ Transform3D.at(0, 2.56, 1), Camera3D{} });
    const look = app.world.get(root, components.LookAt3D).?;
    look.* = .{ .mode = .entity, .target = ball };
    _ = try app.step();
    try testing.expectApproxEqAbs(@as(f32, 45), look.yaw, 1e-3);
    try testing.expectApproxEqAbs(@as(f32, 0), look.pitch, 1e-3);
    const eighth = std.math.pi / 8.0;
    try expectNear(.init(std.math.sqrt1_2, 0, std.math.sqrt1_2), lookOf(app, person, left, left_rest));
    try expectNear(.init(@sin(eighth), 0, @cos(eighth)), lookOf(app, person, right, right_rest));

    // The camera, as far above its eyes as it is in front: both look up.
    look.mode = .camera;
    _ = try app.step();
    try testing.expectApproxEqAbs(@as(f32, 45), look.pitch, 1e-3);
    try expectNear(.init(0, std.math.sqrt1_2, std.math.sqrt1_2), lookOf(app, person, left, left_rest));
    try expectNear(.init(0, std.math.sqrt1_2, std.math.sqrt1_2), lookOf(app, person, right, right_rest));

    // Its head turned to its left, the ball there is straight ahead: its
    // eyes look where its head does.
    app.setBoneRotation(person, head.bone.?, math.Quat.fromAxisAngle(.unit_y, std.math.pi / 2.0).mul(head_rest));
    app.world.get(ball, Transform3D).?.position = .init(5, 1.56, 0);
    look.mode = .entity;
    _ = try app.step();
    try testing.expectApproxEqAbs(@as(f32, 0), look.yaw, 1e-3);
    try expectNear(.unit_x, lookOf(app, person, left, left_rest));

    // Told where to look, it looks there - the right eye out all the way
    // to its right.
    app.resetPose(person);
    look.* = .{ .mode = .angles, .yaw = -90, .pitch = 0 };
    _ = try app.step();
    try expectNear(.init(-1, 0, 0), lookOf(app, person, right, right_rest));

    // Its own range in place of its maps: one to one, no further.
    look.eye_range = 10;
    _ = try app.step();
    const ten = std.math.pi / 18.0;
    try expectNear(.init(-@sin(ten), 0, @cos(ten)), lookOf(app, person, right, right_rest));
    look.yaw = -5;
    _ = try app.step();
    const five = std.math.pi / 36.0;
    try expectNear(.init(-@sin(five), 0, @cos(five)), lookOf(app, person, right, right_rest));

    // Told to look at nothing, its eyes go back to rest - and are then
    // left as a script turns them.
    look.mode = .none;
    _ = try app.step();
    try expectNear(.unit_z, lookOf(app, person, right, right_rest));
    try expectNear(.unit_z, lookOf(app, person, left, left_rest));
    const own: math.Quat = .fromAxisAngle(.unit_x, 0.3);
    app.setBoneRotation(person, right, own);
    _ = try app.step();
    try testing.expect(app.bonePose(person, right).?.rotation.sameRotation(own));
}

test "a VRM 0.x avatar faces -Z: what is to its left is -X, its eyes a little above its head by its offset turned out of Unity's space" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const one = try personGltf(testing.allocator, "bone", 90);
    defer testing.allocator.free(one);
    const start = std.mem.find(u8, one, "\"extensions\"").?;
    const text = try std.mem.concat(testing.allocator, u8, &.{ one[0..start],
        \\"extensions": { "VRM": { "specVersion": "0.0",
        \\    "meta": { "title": "Person", "author": "Ada", "licenseName": "CC0" },
        \\    "humanoid": { "humanBones": [{ "bone": "hips", "node": 1 }, { "bone": "head", "node": 2 }, { "bone": "leftEye", "node": 3 }, { "bone": "rightEye", "node": 4 }] },
        \\    "firstPerson": { "firstPersonBone": 2, "firstPersonBoneOffset": { "x": 0, "y": 0.06, "z": 0.02 }, "lookAtTypeName": "Bone",
        \\      "lookAtHorizontalOuter": { "curve": [0, 0, 0, 1, 1, 1, 1, 0], "xRange": 90, "yRange": 90 },
        \\      "lookAtHorizontalInner": { "curve": [0, 0, 0, 1, 1, 1, 1, 0], "xRange": 90, "yRange": 45 },
        \\      "lookAtVerticalUp": { "curve": [0, 0, 0, 1, 1, 1, 1, 0], "xRange": 90, "yRange": 90 },
        \\      "lookAtVerticalDown": { "curve": [0, 0, 0, 1, 1, 1, 1, 0], "xRange": 90, "yRange": 90 } } } }
        \\}
    });
    defer testing.allocator.free(text);
    try folder.put("models/person0.gltf", text);
    const app = try appIn(&folder);
    defer app.destroy();

    const root = try app.instantiate(try app.loadScene("res://models/person0.gltf"), .none);
    const person = app.find("Person").?;
    const left = app.humanBone(root, .left_eye).?.bone.?;
    const right = app.humanBone(root, .right_eye).?.bone.?;
    try testing.expectEqualStrings("Ada", app.avatarMeta(root).?.authors[0]);
    const head_rest: math.Quat = .fromAxisAngle(.unit_x, std.math.pi / 2.0);
    const left_rest = head_rest.mul(.{ .x = 0, .y = 0, .z = 0.247404, .w = 0.968912 });
    const right_rest = head_rest;

    // Its eyes are 6 cm above its head bone and 2 cm in front of it, at
    // -Z: a ball 45 degrees to its front left - at -X, -Z - level with them.
    const ball = try app.world.spawnWith(.{Transform3D.at(-1, 1.56, -1.02)});
    const look = app.world.get(root, components.LookAt3D).?;
    look.* = .{ .mode = .entity, .target = ball };
    _ = try app.step();
    try testing.expectApproxEqAbs(@as(f32, 45), look.yaw, 1e-3);
    try testing.expectApproxEqAbs(@as(f32, 0), look.pitch, 1e-3);
    // Each eye looked ahead along -Z, and turns to its left: the left one
    // out all the way, the right in half as far.
    const ahead: math.Vec3 = .init(0, 0, -1);
    const eighth = std.math.pi / 8.0;
    try expectNear(.init(-std.math.sqrt1_2, 0, -std.math.sqrt1_2), app.boneGlobalPose(person, left).?.rotation.mul(left_rest.conj()).rotate(ahead));
    try expectNear(.init(-@sin(eighth), 0, -@cos(eighth)), app.boneGlobalPose(person, right).?.rotation.mul(right_rest.conj()).rotate(ahead));
}

test "an avatar that looks by its expressions makes its look's, as far as its maps say" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const text = try personGltf(testing.allocator, "expression", 1);
    defer testing.allocator.free(text);
    try folder.put("models/person.gltf", text);
    const app = try appIn(&folder);
    defer app.destroy();

    const root = try app.instantiate(try app.loadScene("res://models/person.gltf"), .none);
    const ball = try app.world.spawnWith(.{Transform3D.at(1, 1.56, 1)});
    app.world.get(root, components.LookAt3D).?.* = .{ .mode = .entity, .target = ball };
    _ = try app.step();
    const weights = app.world.get(root, components.Expressions3D).?;
    try testing.expectApproxEqAbs(@as(f32, 0.5), weights.look_left, 1e-4);
    try testing.expectEqual(@as(f32, 0), weights.look_right);
    try testing.expectApproxEqAbs(@as(f32, 0), weights.look_up, 1e-4);
    // Its eyes' bones are left as they are.
    const person = app.find("Person").?;
    const left = app.humanBone(root, .left_eye).?.bone.?;
    try testing.expect(app.bonePose(person, left).?.rotation.sameRotation(.{ .x = 0, .y = 0, .z = 0.247404, .w = 0.968912 }));

    // Its own range: all the way there, 45 degrees off.
    const look = app.world.get(root, components.LookAt3D).?;
    look.eye_range = 45;
    _ = try app.step();
    try testing.expectApproxEqAbs(@as(f32, 1), weights.look_left, 1e-4);
    // Told to look at nothing, it makes none of its look.
    look.mode = .none;
    _ = try app.step();
    try testing.expectEqual(@as(f32, 0), weights.look_left);
    try testing.expectEqual(@as(f32, 0), weights.look_up);
}

test "a script finds an avatar's bones, makes its expressions and reads what its VRM says of it" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const text = try personGltf(testing.allocator, "bone", 90);
    defer testing.allocator.free(text);
    try folder.put("models/person.gltf", text);
    const app = try appIn(&folder);
    defer app.destroy();
    try app.useScripts(.{});

    const root = try app.instantiate(try app.loadScene("res://models/person.gltf"), .none);
    const file = try app.addScript("face.flux",
        \\var head = -1;
        \\var names = "";
        \\var made = false;
        \\var weight = 0.0;
        \\var unmade = true;
        \\var morph = 0;
        \\var title = "";
        \\var author = "";
        \\var usage = "";
        \\struct Face {
        \\    fn ready(self) {
        \\        const bone = self.entity.humanBone(HumanBone.head) orelse return;
        \\        head = bone.bone orelse -1;
        \\        names = self.entity.expressionNames().join(",");
        \\        made = self.entity.setExpression("lookUp", 0.25);
        \\        weight = self.entity.expressionWeight("lookUp");
        \\        unmade = self.entity.setExpression("frown", 1);
        \\        morph = self.entity.findMorph("smile");
        \\        const meta = self.entity.avatarMeta() orelse return;
        \\        title = meta.name;
        \\        author = self.entity.avatarAuthors()[1];
        \\        usage = self.entity.avatarPermission("commercial_usage");
        \\    }
        \\}
    );
    try app.world.add(root, script.Script.of(file));
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);

    const scripts = app.scripts.?;
    const module = scripts.moduleOf(file).?;
    const person = app.find("Person").?;
    try testing.expectEqual(@as(i64, app.findBone(person, "Head")), scripts.vm.get(module, "head").?.asInt());
    try testing.expectEqualStrings("lookUp,lookLeft", scripts.vm.get(module, "names").?.as(script.flux.object.String).bytes());
    try testing.expect(scripts.vm.get(module, "made").?.asBool());
    try testing.expectApproxEqAbs(@as(f64, 0.25), scripts.vm.get(module, "weight").?.asFloat(), 1e-6);
    try testing.expect(!scripts.vm.get(module, "unmade").?.asBool());
    try testing.expectEqual(@as(i64, -1), scripts.vm.get(module, "morph").?.asInt());
    try testing.expectEqualStrings("Person", scripts.vm.get(module, "title").?.as(script.flux.object.String).bytes());
    try testing.expectEqualStrings("Bo", scripts.vm.get(module, "author").?.as(script.flux.object.String).bytes());
    try testing.expectEqualStrings("personal_profit", scripts.vm.get(module, "usage").?.as(script.flux.object.String).bytes());
    try testing.expectEqual(@as(f32, 0.25), app.expressionWeight(root, "lookUp"));
    try testing.expectEqualStrings("Ada", app.avatarMeta(root).?.authors[0]);
}

test "an avatar whose import sets its person's layers is seen whole from elsewhere and without its head from its own eyes" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const text = try personGltf(testing.allocator, "bone", 10);
    defer testing.allocator.free(text);
    try folder.put("models/person.gltf", text);
    try folder.put("models/headless.gltf", text);
    try folder.put("models/headless.gltf.import", "{ \"first_person_layer\": 9, \"third_person_layer\": 10 }");
    const app = try appIn(&folder);
    defer app.destroy();

    // Set nothing, it is drawn whole for every camera.
    const plain = try app.instantiate(try app.loadScene("res://models/person.gltf"), .none);
    const plain_body = app.findPath(plain, "Person/Body").?;
    try testing.expectEqual(@as(u32, 1), app.world.get(plain_body, MeshInstance3D).?.layers);
    try testing.expect(app.findPath(plain, "Person/Body/Body (first person)") == null);
    try testing.expect(app.findMesh("res://models/person.gltf#mesh/0/first_person") == null);

    // Its body - which VRM says nothing of - on the third person's layer,
    // and a copy of it without the triangles its head and eye move on the
    // first's, bent by the same bones.
    const root = try app.instantiate(try app.loadScene("res://models/headless.gltf"), .none);
    const body = app.findPath(root, "Person/Body").?;
    const whole = app.world.get(body, MeshInstance3D).?;
    try testing.expectEqual(@as(u32, 1 << 9), whole.layers);
    const copy = app.findPath(root, "Person/Body/Body (first person)").?;
    const own = app.world.get(copy, MeshInstance3D).?;
    try testing.expectEqual(@as(u32, 1 << 8), own.layers);
    try testing.expect(own.skeleton.eql(whole.skeleton));
    const headless = app.meshOf(own.mesh).?;
    const full = app.meshOf(whole.mesh).?;
    try testing.expectEqual(@as(usize, 9), full.indices.len);
    try testing.expectEqual(@as(usize, 2), full.surfaces.len);
    try testing.expectEqual(@as(usize, 3), headless.indices.len);
    try testing.expectEqual(@as(usize, 1), headless.surfaces.len);
    try testing.expectEqual(full.skin.len, headless.skin.len);
    _ = try app.step();
}

/// A head with a lock of hair that swings - the hair a bone, its end a node
/// that is none - and a ball on the head a little to the right of where
/// the hair ends, which the hair is kept out of where `kept_out`.
fn hairGltf(gpa: std.mem.Allocator, kept_out: bool) ![]u8 {
    return std.fmt.allocPrint(gpa,
        \\{{
        \\  "asset": {{ "version": "2.0" }},
        \\  "scene": 0,
        \\  "scenes": [{{ "nodes": [0] }}],
        \\  "nodes": [
        \\    {{ "name": "Person", "children": [1] }},
        \\    {{ "name": "Hips", "translation": [0, 1, 0], "children": [2] }},
        \\    {{ "name": "Head", "translation": [0, 0.5, 0], "children": [3] }},
        \\    {{ "name": "Hair", "translation": [0, 0, -0.1], "children": [4] }},
        \\    {{ "name": "HairEnd", "translation": [0, -0.3, 0] }}
        \\  ],
        \\  "skins": [{{ "name": "Bones", "joints": [1, 2, 3] }}],
        \\  "extensions": {{
        \\    "VRMC_vrm": {{ "specVersion": "1.0",
        \\      "meta": {{ "name": "Hair", "authors": ["Ada"], "licenseUrl": "https://vrm.dev/licenses/1.0/" }},
        \\      "humanoid": {{ "humanBones": {{ "hips": {{ "node": 1 }}, "head": {{ "node": 2 }} }} }} }},
        \\    "VRMC_springBone": {{ "specVersion": "1.0",
        \\      "colliders": [{{ "node": 2, "shape": {{ "sphere": {{ "offset": [0.02, -0.3, -0.1], "radius": 0.05 }} }} }}],
        \\      "colliderGroups": [{{ "name": "Head", "colliders": [0] }}],
        \\      "springs": [{{ "name": "Hair", "colliderGroups": [{s}], "joints": [
        \\        {{ "node": 3, "hitRadius": 0.02, "stiffness": 1, "dragForce": 0.4 }}, {{ "node": 4 }} ] }}] }} }}
        \\}}
    , .{if (kept_out) "0" else ""});
}

/// An app whose frames are each a sixtieth of a second, whatever the clock.
fn steadyAppIn(folder: *Folder) !*App {
    return App.create(testing.allocator, .{ .headless = true, .io = testing.io, .root = folder.root(), .width = 64, .height = 64, .frame_time = 1.0 / 60.0 });
}

/// Which way the hair hangs now, from its bone toward its end: down at
/// rest.
fn hairWay(app: *App, person: ecs.Entity, hair: u32) math.Vec3 {
    return app.boneGlobalPose(person, hair).?.rotation.rotate(.init(0, -1, 0));
}

test "an avatar's spring bones swing as it moves, settle back where they hang, and are put back at rest when asked or put somewhere else" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const text = try hairGltf(testing.allocator, false);
    defer testing.allocator.free(text);
    try folder.put("models/hair.gltf", text);
    const app = try steadyAppIn(&folder);
    defer app.destroy();

    const root = try app.instantiate(try app.loadScene("res://models/hair.gltf"), .none);
    const bones = app.world.get(root, components.SpringBones3D).?;
    const rig = avatars.rigOf(app, root).?;
    // The hair swings, its end only where it points.
    try testing.expectEqual(@as(usize, 1), rig.springs.len);
    try testing.expectEqual(@as(usize, 1), rig.springs[0].joints.len);
    try expectNear(.init(0, -0.3, 0), rig.springs[0].joints[0].tail);
    try testing.expectEqual(@as(usize, 1), rig.colliders.len);
    try testing.expectEqual(@as(usize, 0), rig.springs[0].colliders.len);

    const person = app.find("Person").?;
    const hair: u32 = @intCast(app.findBone(person, "Hair"));
    for (0..3) |_| _ = try app.step();
    try expectNear(.init(0, -1, 0), hairWay(app, person, hair));

    // Moved to its right, its hair is left behind - and settles back.
    app.world.get(root, Transform3D).?.position = .init(0.3, 0, 0);
    _ = try app.step();
    _ = try app.step();
    try testing.expect(hairWay(app, person, hair).x < -0.05);
    for (0..240) |_| _ = try app.step();
    try expectNear(.init(0, -1, 0), hairWay(app, person, hair));

    // A wind to its right blows it so.
    bones.wind = .init(5, 0, 0);
    for (0..60) |_| _ = try app.step();
    try testing.expect(hairWay(app, person, hair).x > 0.1);

    // Put somewhere else, further than its reset distance: it hangs at
    // rest there at once.
    bones.wind = .zero;
    app.world.get(root, Transform3D).?.position = .init(10, 0, 0);
    _ = try app.step();
    try expectNear(.init(0, -1, 0), hairWay(app, person, hair));

    // Blown again, and put back at rest when asked.
    bones.wind = .init(5, 0, 0);
    for (0..30) |_| _ = try app.step();
    try testing.expect(hairWay(app, person, hair).x > 0.1);
    bones.wind = .zero;
    app.resetSpringBones(root);
    _ = try app.step();
    try expectNear(.init(0, -1, 0), hairWay(app, person, hair));

    // Its time held, it stays where it was blown.
    bones.wind = .init(5, 0, 0);
    for (0..30) |_| _ = try app.step();
    const blown = hairWay(app, person, hair);
    bones.time_scale = 0;
    bones.wind = .zero;
    for (0..30) |_| _ = try app.step();
    try expectNear(blown, hairWay(app, person, hair));
    // Moved while it stands still, it is carried as it is - however far.
    app.world.get(root, Transform3D).?.position = .init(12, 0, 0);
    _ = try app.step();
    try expectNear(blown, hairWay(app, person, hair));
    bones.time_scale = 1;
    // Its time going on, it swings back from there.
    _ = try app.step();
    try testing.expect(hairWay(app, person, hair).x > 0.1);
    for (0..240) |_| _ = try app.step();

    // Switched off, it is left as a script turns it.
    try app.setComponentEnabled(root, "SpringBones3D", false);
    const own: math.Quat = .fromAxisAngle(.unit_z, 0.5);
    app.setBoneRotation(person, hair, own);
    _ = try app.step();
    try testing.expect(app.bonePose(person, hair).?.rotation.sameRotation(own));
    try testing.expect(app.spring_states.of_entity.get(root) == null);
    // Switched on again, it swings from rest.
    try app.setComponentEnabled(root, "SpringBones3D", true);
    _ = try app.step();
    try expectNear(.init(0, -1, 0), hairWay(app, person, hair));

    // Drawn: each joint to its tail, and the colliders.
    app.debug_views.springs = true;
    _ = try app.step();
}

test "a script puts an avatar's spring bones back at rest" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const text = try hairGltf(testing.allocator, false);
    defer testing.allocator.free(text);
    try folder.put("models/hair.gltf", text);
    const app = try steadyAppIn(&folder);
    defer app.destroy();
    try app.useScripts(.{});

    const root = try app.instantiate(try app.loadScene("res://models/hair.gltf"), .none);
    const person = app.find("Person").?;
    const hair: u32 = @intCast(app.findBone(person, "Hair"));
    const bones = app.world.get(root, components.SpringBones3D).?;
    bones.wind = .init(5, 0, 0);
    for (0..30) |_| _ = try app.step();
    try testing.expect(hairWay(app, person, hair).x > 0.1);
    bones.wind = .zero;
    const file = try app.addScript("hair.flux",
        \\struct Hair {
        \\    fn ready(self) {
        \\        self.entity.resetSpringBones();
        \\    }
        \\}
    );
    try app.world.add(root, script.Script.of(file));
    _ = try app.step();
    try testing.expectEqual(@as(usize, 0), app.scripts.?.failures);
    try expectNear(.init(0, -1, 0), hairWay(app, person, hair));
}

test "a spring bone's tail is kept out of the colliders its spring names, grown by its own size" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const text = try hairGltf(testing.allocator, true);
    defer testing.allocator.free(text);
    try folder.put("models/hair.gltf", text);
    const app = try steadyAppIn(&folder);
    defer app.destroy();

    const root = try app.instantiate(try app.loadScene("res://models/hair.gltf"), .none);
    try testing.expectEqualSlices(u32, &.{0}, avatars.rigOf(app, root).?.springs[0].colliders);
    const person = app.find("Person").?;
    const hair: u32 = @intCast(app.findBone(person, "Hair"));
    for (0..30) |_| _ = try app.step();
    // The ball a little to the right of its end pushes it to its left.
    const way = hairWay(app, person, hair);
    try testing.expect(way.x < -0.1);
    try testing.expect(way.y < -0.9);
}

test "an avatar FLUXION_TEST_VRM names has its bones where its scene has them, looks with its eyes, and is seen without its head from them" {
    // A real avatar is not the engine's to ship: the person running the
    // tests names one of their own, or the test is passed over.
    const path = testing.environ.getAlloc(testing.allocator, "FLUXION_TEST_VRM") catch |err| switch (err) {
        error.EnvironmentVariableMissing => return error.SkipZigTest,
        else => return err,
    };
    defer testing.allocator.free(path);
    const bytes = try std.Io.Dir.cwd().readFileAlloc(testing.io, path, testing.allocator, .limited(1 << 30));
    defer testing.allocator.free(bytes);
    var avatar = (try vrm.fromBytes(testing.allocator, bytes)) orelse return error.TestUnexpectedResult;
    defer avatar.deinit();
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    try folder.put("models/avatar.vrm", bytes);
    try folder.put("models/avatar.vrm.import", "{ \"first_person_layer\": 9, \"third_person_layer\": 10 }");
    const app = try appIn(&folder);
    defer app.destroy();

    const root = try app.instantiate(try app.loadScene("res://models/avatar.vrm"), .none);
    // Every bone it has is found, and each one VRM asks for.
    for (std.enums.values(vrm.HumanBone)) |bone| {
        const found = app.humanBone(root, bone);
        if (avatar.humanoid.node(bone) != null and found == null) {
            std.debug.print("{s} is not found\n", .{vrm.spelling(bone)});
            return error.TestUnexpectedResult;
        }
        if (bone.required(avatar.version)) try testing.expect(found != null);
    }

    // Something far to its left: each eye turns as far as its maps say.
    _ = try app.step();
    const head = app.humanBone(root, .head).?;
    const head_at = avatars.placeIn(app, root, head).?.translation;
    const front = math.Vec3.fromArray(avatar.front());
    const left_way = math.Vec3.unit_y.cross(front);
    const ball = try app.world.spawnWith(.{Transform3D{ .position = head_at.add(left_way.scale(10)) }});
    const eyes = [_]?avatars.BoneAt{ app.humanBone(root, .left_eye), app.humanBone(root, .right_eye) };
    var before: [2]math.Quat = undefined;
    for (eyes, &before) |eye, *turn| turn.* = if (eye) |held| app.boneGlobalPose(held.entity, held.bone.?).?.rotation else .identity;
    const look = app.world.get(root, components.LookAt3D).?;
    look.* = .{ .mode = .entity, .target = ball };
    _ = try app.step();
    std.debug.print("looks {d:.2} degrees to its left and {d:.2} up, by its {t}\n", .{ look.yaw, look.pitch, avatar.look_at.kind });
    try testing.expect(look.yaw > 85 and look.yaw < 95);
    if (avatar.look_at.kind == .bone) {
        const maps = [_]vrm.RangeMap{ avatar.look_at.horizontal_outer, avatar.look_at.horizontal_inner };
        for (eyes, before, maps) |eye, rest, map| {
            const held = eye orelse continue;
            const now = app.boneGlobalPose(held.entity, held.bone.?).?.rotation;
            const turned = now.mul(rest.conj()).angle() * 180 / std.math.pi;
            const want = @sqrt(map.map(look.yaw) * map.map(look.yaw) + avatar.look_at.vertical_up.map(@abs(look.pitch)) * avatar.look_at.vertical_up.map(@abs(look.pitch)));
            std.debug.print("an eye turned {d:.3} degrees, its map {d:.3}\n", .{ turned, map.map(look.yaw) });
            try testing.expectApproxEqAbs(want, turned, 0.25);
        }
    }

    // Its meshes on the layers its import sets: a copy of each its bones
    // bend, without what hangs from its head, where anything is left.
    var copies: usize = 0;
    var it = try ecs.Query(.{MeshInstance3D}).over(&app.world);
    while (it.next()) |chunk| for (chunk.slice(MeshInstance3D), chunk.entities) |instance, entity| {
        const name = app.nameOf(entity) orelse "";
        const drawn = app.meshOf(instance.mesh) orelse continue;
        std.debug.print("{s}: layers {x}, {d} triangles\n", .{ name, instance.layers, drawn.indices.len / 3 });
        if (std.mem.endsWith(u8, name, " (first person)")) {
            copies += 1;
            try testing.expectEqual(@as(u32, 1 << 8), instance.layers);
            const whole = app.world.get(app.parentOf(entity), MeshInstance3D).?;
            try testing.expect(drawn.indices.len < app.meshOf(whole.mesh).?.indices.len);
        }
    };
    try testing.expect(copies > 0);

    // What hangs from it swings: each of its joints found, and most of them
    // turned once its hips move under its springs' center - not as all of
    // it moves, which its center moves with.
    try testing.expect(app.world.get(root, components.SpringBones3D) != null);
    app.time.source = .{ .fixed = 1.0 / 60.0 };
    for (0..120) |_| _ = try app.step();
    const state = app.spring_states.of_entity.getPtr(root).?;
    for (state.joints) |found| try testing.expect(!found.entity.isNone());
    const turns = try testing.allocator.alloc(math.Quat, state.joints.len);
    defer testing.allocator.free(turns);
    for (state.joints, turns) |found, *turn| turn.* = jointTurn(app, found.entity, found.bone);
    app.world.get(root, Transform3D).?.position = .init(0.5, 0, 0);
    for (0..3) |_| _ = try app.step();
    var still: usize = 0;
    for (state.joints, turns) |found, turn| {
        if (jointTurn(app, found.entity, found.bone).mul(turn.conj()).angle() < std.math.pi / 180.0) still += 1;
    }
    std.debug.print("{d} of its joints still as all of it moves\n", .{still});
    try testing.expect(still * 2 > state.joints.len);
    for (state.joints, turns) |found, *turn| turn.* = jointTurn(app, found.entity, found.bone);
    const hips = app.humanBone(root, .hips).?;
    app.setBonePosition(hips.entity, hips.bone.?, app.bonePosition(hips.entity, hips.bone.?).add(.init(0.3, 0, 0)));
    for (0..3) |_| _ = try app.step();
    var swung: usize = 0;
    for (state.joints, turns) |found, turn| {
        if (jointTurn(app, found.entity, found.bone).mul(turn.conj()).angle() > std.math.pi / 180.0) swung += 1;
    }
    const rig = avatars.rigOf(app, root).?;
    std.debug.print("{d} springs, {d} joints, {d} colliders: {d} joints swung\n", .{ rig.springs.len, state.joints.len, rig.colliders.len, swung });
    try testing.expect(swung * 2 > state.joints.len);
}

/// How a spring's joint is turned from its parent now: a bone of `entity`'s,
/// or `entity` itself.
fn jointTurn(app: *App, entity: ecs.Entity, bone: ?u16) math.Quat {
    if (bone) |held| return app.bonePose(entity, held).?.rotation;
    return app.world.get(entity, Transform3D).?.rotation.quat();
}

test "a bone hung from its parent through a node that is not a bone moves as that node does" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    // Between the two bones a node a unit up that turns a quarter about z
    // in a second.
    const text = try gltf.skinnedGltf(testing.allocator);
    defer testing.allocator.free(text);
    const lower = try std.mem.replaceOwned(u8, testing.allocator, text, "{ \"name\": \"Lower\", \"children\": [2] }", "{ \"name\": \"Lower\", \"children\": [4] }");
    defer testing.allocator.free(lower);
    const mid = try std.mem.replaceOwned(u8, testing.allocator, lower, "{ \"name\": \"Body\", \"mesh\": 0, \"skin\": 0 }", "{ \"name\": \"Body\", \"mesh\": 0, \"skin\": 0 }, { \"name\": \"Mid\", \"translation\": [0, 1, 0], \"children\": [2] }");
    defer testing.allocator.free(mid);
    const turned = try std.mem.replaceOwned(u8, testing.allocator, mid, "{ \"sampler\": 0, \"target\": { \"node\": 3, \"path\": \"weights\" } }", "{ \"sampler\": 0, \"target\": { \"node\": 4, \"path\": \"rotation\" } }");
    defer testing.allocator.free(turned);
    try testing.expect(!std.mem.eql(u8, mid, turned));
    try folder.put("models/between.gltf", turned);
    const app = try appIn(&folder);
    defer app.destroy();

    const root = try app.instantiate(try app.loadScene("res://models/between.gltf"), .none);
    const armature = app.find("Armature").?;
    // At rest the upper bone is two up: its own unit and the node's.
    try testing.expect(app.bonePosition(armature, 1).approxEql(.init(0, 2, 0)));
    const bend = &app.animation_libraries.edit(app.findAnimations("res://models/between.gltf#animations").?).?.animations.items[0];
    // Baked whole: where it is, how it is turned and how big, from its
    // keys, the node's and thirty a second between.
    const place = bend.boneTrackOf("Armature", "Upper", "position").?;
    try testing.expectEqual(@as(usize, 31), place.keys.items.len);
    try testing.expect(bend.boneTrackOf("Armature", "Upper", "scale") != null);

    // A second in, the node has turned a quarter: the bone is a unit to
    // its left, turned with it as well as by its own quarter.
    try animation.pose(app, root, bend, 1);
    try testing.expect(app.bonePosition(armature, 1).sub(.init(-1, 1, 0)).len() < 1e-4);
    try testing.expect(app.boneRotation(armature, 1).rotate(.init(1, 0, 0)).sub(.init(-1, 0, 0)).len() < 1e-4);
    try animation.pose(app, root, bend, 0.5);
    const half = std.math.sqrt1_2;
    try testing.expect(app.bonePosition(armature, 1).sub(.init(-half, 1 + half, 0)).len() < 1e-3);
}

test "a picture a material or a scene names is sampled as the project says, unless the scene says otherwise" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    try Project.writeSettings(testing.allocator, testing.io, folder.root(), .{ .application = .{ .name = "Models" }, .rendering = .{ .default_texture_filter = .linear } });
    var pixels: [2 * 2 * 4]u8 = @splat(255);
    var path: [200]u8 = undefined;
    for ([_][]const u8{ "blue", "green" }) |name| {
        try image.png.writeFile(testing.allocator, testing.io, try std.mem.print(&path, "{s}/models/{s}.png", .{ folder.root(), name }), .{ .width = 2, .height = 2, .pixels = &pixels, .row_pitch = 8 }, .{});
    }
    try folder.put("models/floor.mat3d", "{ \"albedo_texture\": \"res://models/red.png\" }");
    try folder.put("models/two.json",
        \\{ "fluxion_scene": 3, "entities": [
        \\  { "uuid": "00000000-0000-4000-8000-000000000001", "name": "Two" },
        \\  { "parent": "00000000-0000-4000-8000-000000000001", "Sprite": { "texture": "res://models/blue.png" } },
        \\  { "parent": "00000000-0000-4000-8000-000000000001", "Sprite": { "texture": "res://models/green.png" } } ],
        \\  "assets": { "res://models/green.png": { "filter": "nearest" } } }
    );
    const app = try appIn(&folder);
    defer app.destroy();

    // A material's picture, and a scene's of which it says nothing: as the
    // project says.
    const floor = try app.loadMaterial("res://models/floor.mat3d");
    try testing.expectEqual(rhi.Filter.linear, app.assets.get(app.materialOf(floor).?.albedo_texture).?.filter);
    // Read into the world as it is, so that writing it writes its sprites.
    const bytes = try app.project.readFileAlloc(testing.allocator, "res://models/two.json", .unlimited);
    defer testing.allocator.free(bytes);
    _ = try @import("../scene/scene_read.zig").read(app, bytes, .{});
    const blue = app.assets.findTexture("res://models/blue.png").?;
    const green = app.assets.findTexture("res://models/green.png").?;
    try testing.expectEqual(rhi.Filter.linear, app.assets.get(blue).?.filter);
    try testing.expectEqual(rhi.Filter.nearest, app.assets.get(green).?.filter);

    // Written again, only what is not the project's is said.
    const text = try @import("../scene/scene_write.zig").write(app, testing.allocator, .{});
    defer testing.allocator.free(text);
    try testing.expect(std.mem.find(u8, text, "\"nearest\"") != null);
    try testing.expect(std.mem.find(u8, text, "\"linear\"") == null);
}

test "a picture read in the background has its .uid file read with it, so the game's thread never reads one" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    try folder.put("models/red.png.uid", "uid://6f1c2a1e-5b7d-4e3a-9c2f-0a1b2c3d4e5f\n");
    const app = try appIn(&folder);
    defer app.destroy();
    try app.loadInBackground("res://models/red.png");
    var words: [64]u8 = undefined;
    while (app.loadStatus("res://models/red.png") == .loading) _ = app.loadsReport(&words);
    // Gone before the picture is taken: what the taking knows of it, the
    // loading thread read.
    try folder.tmp.dir.deleteFile(testing.io, "models/red.png.uid");
    try app.finishLoad("res://models/red.png");
    try testing.expect(app.assets.findTexture("res://models/red.png") != null);
    const uid = (try app.project.uidOf("res://models/red.png")).?;
    var text: [36]u8 = undefined;
    try testing.expectEqualStrings("6f1c2a1e-5b7d-4e3a-9c2f-0a1b2c3d4e5f", std.mem.print(&text, "{f}", .{uid}) catch unreachable);
}

test "streaming skips resident picture decoding and recovers eviction during preparation" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const no_image = try std.mem.replaceOwned(u8, testing.allocator, try triangle(), "\"images\": [{ \"uri\": \"red.png\" }]", "\"images\": []");
    defer testing.allocator.free(no_image);
    const no_texture = try std.mem.replaceOwned(u8, testing.allocator, no_image, "\"textures\": [{ \"source\": 0 }]", "\"textures\": []");
    defer testing.allocator.free(no_texture);
    const package = try std.mem.replaceOwned(u8, testing.allocator, no_texture, "\"baseColorTexture\": { \"index\": 0 }", "\"baseColorFactor\": [1, 1, 1, 1]");
    defer testing.allocator.free(package);
    try folder.put("models/one.gltf", package);
    try folder.put("models/two.gltf", package);
    const settings = "{\"materials\":[{\"name\":\"Red\",\"material\":\"res://models/shared.mat3d\"}]}";
    try folder.put("models/one.gltf.import", settings);
    try folder.put("models/two.gltf.import", settings);
    try folder.put("models/shared.mat3d", "{\"albedo_texture\":\"res://models/red.png\",\"roughness\":0.7}");
    const app = try appIn(&folder);
    defer app.destroy();
    const background = @import("background_load.zig");
    const path = "res://models/one.gltf";
    const existing = try app.assets.loadTexture("res://models/red.png", .{});
    try background.startStreaming(app, path);
    for (0..100000) |_| {
        if (app.loads.of(path).?.done()) break;
        std.Thread.yield() catch {};
    }
    const load = app.loads.of(path).?;
    try testing.expect(load.done());
    try testing.expect(load.decoded[0] == null); // reused, not decoded again
    app.assets.unload(existing); // eviction while the worker prepared geometry
    try testing.expect(!try background.refreshStreamingTextures(app, path));
    for (0..100000) |_| {
        if (load.done()) break;
        std.Thread.yield() catch {};
    }
    try testing.expect(load.done());
    try testing.expect(load.decoded[0] != null); // only missing map was requeued
    while (!try background.commitStreaming(app, path)) {}
    try testing.expect(app.assets.findTexture("res://models/red.png") != null);
    const handle = app.findMesh("res://models/one.gltf#mesh/0").?;
    try testing.expect(app.materialOf(app.meshOf(handle).?.surfaces[0].material).?.albedo_texture.isNone() == false);
}

test "a material file loads its pictures with mipmaps before the first draw while sprites keep their default" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    try folder.put("models/brick.mat3d", "{ \"albedo_texture\": \"res://models/red.png\" }");
    const app = try appIn(&folder);
    defer app.destroy();
    const material = try app.loadMaterial("res://models/brick.mat3d");
    const texture = app.materialOf(material).?.albedo_texture;
    try testing.expect(app.assets.get(texture).?.mips);
    try testing.expectEqual(@as(u32, 2), (try app.device.textureInfo(app.assets.get(texture).?.gpu)).mip_levels);
    app.assets.wantMips(texture);
    try testing.expectEqual(@as(usize, 0), app.assets.mipsPending());

    const ui = try appIn(&folder);
    defer ui.destroy();
    const sprite = try ui.assets.loadTexture("res://models/red.png", .{});
    try testing.expect(!ui.assets.get(sprite).?.mips);
    // A shared picture still keeps its original handle.
    const shared = try ui.loadMaterial("res://models/brick.mat3d");
    try testing.expect(sprite.eql(ui.materialOf(shared).?.albedo_texture));
}

test "a model's pictures and materials are written as files of the project's own, and the model is drawn from them" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const extract = @import("model_extract.zig");
    const app = try appIn(&folder);
    defer app.destroy();

    const pictures = try extract.textures(app, "res://models/tri.gltf", "res://models/tri_textures");
    try testing.expectEqual(@as(usize, 1), pictures.written);
    try testing.expect(folder.exists("models/tri_textures/Image_0.png"));
    const looks = try extract.materials(app, "res://models/tri.gltf", "res://models/tri_materials", "res://models/tri_textures");
    try testing.expectEqual(@as(usize, 1), looks.written);
    try testing.expect(folder.exists("models/tri_materials/Red.mat3d"));

    // The material written is the engine's, naming the picture written.
    const text = try app.readText(testing.allocator, "res://models/tri_materials/Red.mat3d");
    defer testing.allocator.free(text);
    try testing.expect(std.mem.find(u8, text, "res://models/tri_textures/Image_0.png") != null);

    // The import says to draw from them, and the model is.
    var settings = try models.settingsOf(testing.allocator, app.project.files(), "res://models/tri.gltf");
    defer settings.deinit(testing.allocator);
    try testing.expectEqualStrings("res://models/tri_materials/Red.mat3d", settings.materialFor("Red").?);
    try testing.expectEqualStrings("res://models/tri_textures/Image_0.png", settings.textureFor("Image 0").?);
    const handle = try app.loadScene("res://models/tri.gltf");
    const root = try app.instantiate(handle, .none);
    _ = root;
    try testing.expect(app.materials.find("res://models/tri_materials/Red.mat3d") != null);
}

test "a model's animations written to a file of their own are thinned, are what its root plays, and can be taken back" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const text = try gltf.skinnedGltf(testing.allocator);
    defer testing.allocator.free(text);
    try folder.put("models/skinned.gltf", text);
    const app = try appIn(&folder);
    defer app.destroy();
    _ = try app.loadScene("res://models/skinned.gltf");

    const done = try @import("model_extract.zig").animations(app, "res://models/skinned.gltf", "res://models/skinned.anim");
    try testing.expectEqual(@as(usize, 1), done.written);
    const written = try app.readText(testing.allocator, "res://models/skinned.anim");
    defer testing.allocator.free(written);
    try testing.expect(std.mem.find(u8, written, "\"Bend\"") != null);
    try testing.expect(std.mem.find(u8, written, "\"bone\"") != null);

    var settings = try models.settingsOf(testing.allocator, app.project.files(), "res://models/skinned.gltf");
    defer settings.deinit(testing.allocator);
    try testing.expectEqualStrings("res://models/skinned.anim", settings.animations);

    // Read again, its root plays the file, which can be changed and saved.
    _ = try app.reloadScene(app.findScene("res://models/skinned.gltf").?);
    const root = try app.instantiate(app.findScene("res://models/skinned.gltf").?, .none);
    const library = app.findAnimations("res://models/skinned.anim").?;
    try testing.expect(app.world.get(root, AnimationPlayer).?.library.eql(library));
    try testing.expectEqualStrings("Bend", app.animation_libraries.get(library).?.animations.items[0].name);
    try app.animation_libraries.save(app, library);

    // A file that is gone is said, and its own are played.
    try folder.put("models/skinned.gltf.import", "{ \"animations\": \"res://models/gone.anim\" }");
    var without = try models.settingsOf(testing.allocator, app.project.files(), "res://models/skinned.gltf");
    defer without.deinit(testing.allocator);
    try testing.expectEqual(@as(usize, 0), without.animations.len);
}

test "an avatar's MToon material is a toon one unless the import names another shading, and any other material is as the project says" {
    var model = try models.parse(testing.allocator,
        \\{ "asset": { "version": "2.0" },
        \\  "materials": [{ "name": "Skin", "extensions": { "KHR_materials_unlit": {}, "VRMC_materials_mtoon": { "specVersion": "1.0", "outlineWidthMode": "worldCoordinates", "outlineWidthFactor": 0.001 } } },
        \\    { "name": "Steel", "pbrMetallicRoughness": { "metallicFactor": 1 } }] }
    , null);
    defer model.deinit();
    var lost: models.MToonLost = .{};
    const skin = models.lookOf(&model, 0, .project, .pbr, "doll.vrm", &lost);
    try testing.expectEqual(.toon, skin.shading);
    try testing.expect(!skin.unshaded and skin.toon.outline);
    try testing.expectEqual(@as(u32, 1), lost.count);
    try testing.expect(lost.lost.outline_metres and !lost.lost.toon_shading);
    // Any other material as the project's.
    try testing.expectEqual(.pbr, models.lookOf(&model, 1, .project, .pbr, "doll.vrm", &lost).shading);
    try testing.expectEqual(@as(u32, 1), lost.count);

    // PBR named: the glTF material in its place, unlit as that one is.
    var as_pbr: models.MToonLost = .{};
    const fallback = models.lookOf(&model, 0, .pbr, .toon, "doll.vrm", &as_pbr);
    try testing.expectEqual(.pbr, fallback.shading);
    try testing.expect(fallback.unshaded);
    try testing.expect(as_pbr.lost.toon_shading and as_pbr.lost.outline);
    try testing.expectEqual(.pbr, as_pbr.shading);
}

/// A person's motion of a second: its head, under hips turned at rest, nods
/// 0.4 forward from rest; its hips move half as far to its left as they
/// stand high; and - for a `.vrma` - it smiles past all the way and looks
/// 30 degrees to its left and 20 up. Its bones are called `names` - hips,
/// spine, head - and with `vrma` its extension says what its nodes are.
fn motionGltf(gpa: std.mem.Allocator, names: [3][]const u8, vrma: bool) ![]u8 {
    const degrees = std.math.pi / 180.0;
    const hips_rest: math.Quat = .fromAxisAngle(.unit_z, 0.3);
    const head_rest: math.Quat = .fromAxisAngle(.unit_y, 0.5);
    // How the head is turned from the spine, nodded: in the file's space it
    // is turned 0.4 about x from its rest.
    const nodded = hips_rest.conj().mul(math.Quat.fromAxisAngle(.unit_x, 0.4)).mul(hips_rest).mul(head_rest);
    const look = math.Quat.fromAxisAngle(.unit_y, 30 * degrees).mul(.fromAxisAngle(.unit_x, -20 * degrees));
    const numbers = [_]f32{
        0,            1, // times: 0, 8
        head_rest.x,  head_rest.y, head_rest.z, head_rest.w, nodded.x, nodded.y, nodded.z, nodded.w, // 8, 32
        0,            0.8, 0, 0.4, 0.8, 0, // hips: 40, 24
        0,            0, 0, 1.5, 0, 0, // smile: 64, 24
        0,            0, 0, 1, look.x, look.y, look.z, look.w, // look: 88, 32
    };
    const bytes = std.mem.sliceAsBytes(&numbers);
    const coded = try gpa.alloc(u8, std.base64.standard.Encoder.calcSize(bytes.len));
    defer gpa.free(coded);
    _ = std.base64.standard.Encoder.encode(coded, bytes);
    const extension = if (vrma)
        \\, "extensions": { "VRMC_vrm_animation": { "specVersion": "1.0",
        \\    "humanoid": { "humanBones": { "hips": { "node": 1 }, "spine": { "node": 2 }, "head": { "node": 3 } } },
        \\    "expressions": { "preset": { "happy": { "node": 4 } } },
        \\    "lookAt": { "node": 5, "offsetFromHeadBone": [0, 0.06, 0] } } }
    else
        "";
    return std.fmt.allocPrint(gpa,
        \\{{
        \\  "asset": {{ "version": "2.0" }},
        \\  "scene": 0,
        \\  "scenes": [{{ "nodes": [0] }}],
        \\  "nodes": [
        \\    {{ "name": "Root", "children": [1, 4, 5] }},
        \\    {{ "name": "{s}", "translation": [0, 0.8, 0], "rotation": [{d}, {d}, {d}, {d}], "children": [2] }},
        \\    {{ "name": "{s}", "translation": [0, 0.2, 0], "children": [3] }},
        \\    {{ "name": "{s}", "translation": [0, 0.4, 0], "rotation": [{d}, {d}, {d}, {d}] }},
        \\    {{ "name": "Happy" }}, {{ "name": "Look" }}
        \\  ],
        \\  "animations": [{{ "name": "Nod",
        \\    "channels": [ {{ "sampler": 0, "target": {{ "node": 3, "path": "rotation" }} }}, {{ "sampler": 1, "target": {{ "node": 1, "path": "translation" }} }},
        \\      {{ "sampler": 2, "target": {{ "node": 4, "path": "translation" }} }}, {{ "sampler": 3, "target": {{ "node": 5, "path": "rotation" }} }} ],
        \\    "samplers": [ {{ "input": 0, "output": 1 }}, {{ "input": 0, "output": 2 }}, {{ "input": 0, "output": 3 }}, {{ "input": 0, "output": 4 }} ] }}],
        \\  "accessors": [
        \\    {{ "bufferView": 0, "componentType": 5126, "count": 2, "type": "SCALAR", "min": [0], "max": [1] }},
        \\    {{ "bufferView": 1, "componentType": 5126, "count": 2, "type": "VEC4" }},
        \\    {{ "bufferView": 2, "componentType": 5126, "count": 2, "type": "VEC3" }},
        \\    {{ "bufferView": 3, "componentType": 5126, "count": 2, "type": "VEC3" }},
        \\    {{ "bufferView": 4, "componentType": 5126, "count": 2, "type": "VEC4" }}
        \\  ],
        \\  "bufferViews": [
        \\    {{ "buffer": 0, "byteOffset": 0, "byteLength": 8 }}, {{ "buffer": 0, "byteOffset": 8, "byteLength": 32 }},
        \\    {{ "buffer": 0, "byteOffset": 40, "byteLength": 24 }}, {{ "buffer": 0, "byteOffset": 64, "byteLength": 24 }},
        \\    {{ "buffer": 0, "byteOffset": 88, "byteLength": 32 }}
        \\  ],
        \\  "buffers": [{{ "byteLength": {d}, "uri": "data:application/octet-stream;base64,{s}" }}]
        \\  {s}
        \\}}
    , .{ names[0], hips_rest.x, hips_rest.y, hips_rest.z, hips_rest.w, names[1], names[2], head_rest.x, head_rest.y, head_rest.z, head_rest.w, bytes.len, coded, extension });
}

/// The person of `personGltf`, who can smile, a second into `library`'s
/// `Nod`: its head's turn from its rest and its hips' place, in its root's
/// space.
fn noddedPerson(app: *App, folder: *Folder, library: []const u8) !struct { root: ecs.Entity, head: math.Quat, hips: math.Vec3 } {
    const text = try personGltf(testing.allocator, "bone", 90);
    defer testing.allocator.free(text);
    const smiling = try std.mem.replaceOwned(u8, testing.allocator, text, "\"lookLeft\": {}", "\"happy\": {}, \"lookLeft\": {}");
    defer testing.allocator.free(smiling);
    try testing.expect(!std.mem.eql(u8, text, smiling));
    try folder.put("models/person.gltf", smiling);
    const root = try app.instantiate(try app.loadScene("res://models/person.gltf"), .none);
    const handle = try app.loadAnimations(library);
    const nod = app.animation_libraries.get(handle).?.find("Nod").?;
    try animation.pose(app, root, nod, 1);
    const head = app.humanBone(root, .head).?;
    const hips = app.humanBone(root, .hips).?;
    const head_rest: math.Quat = .fromAxisAngle(.unit_x, std.math.pi / 2.0);
    return .{
        .root = root,
        .head = avatars.placeIn(app, root, head).?.rotation.mul(head_rest.conj()),
        .hips = avatars.placeIn(app, root, hips).?.translation,
    };
}

test "a VRM animation's bones turn an avatar's from their rest as far as the file's turn from theirs, and it smiles and looks as it says" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const motion = try motionGltf(testing.allocator, .{ "Hips", "Spine", "Head" }, true);
    defer testing.allocator.free(motion);
    try folder.put("models/nod.vrma", motion);
    const app = try appIn(&folder);
    defer app.destroy();

    // Its tracks are a person's, for any avatar: nothing of its own nodes.
    const handle = try app.loadAnimations("res://models/nod.vrma#animations");
    const nod = app.animation_libraries.get(handle).?.find("Nod").?;
    try testing.expectEqual(@as(usize, 5), nod.tracks.items.len);
    for (nod.tracks.items) |track| try testing.expectEqualStrings("", track.target);
    try testing.expectEqualStrings("head", nod.tracks.items[0].humanoid);
    try testing.expectEqualStrings("hips", nod.tracks.items[1].humanoid);
    try testing.expectEqualStrings("position", nod.tracks.items[1].property);
    try testing.expectEqualStrings("happy", nod.tracks.items[2].expression);
    // The hips stand at nought point eight: half as far to the left as that.
    try testing.expectApproxEqAbs(@as(f32, 0.5), nod.tracks.items[1].keys.items[1].value.vec3[0], 1e-5);

    // On an avatar whose head is turned a quarter at rest, whose hips stand
    // a unit high.
    const nodded = try noddedPerson(app, &folder, "res://models/nod.vrma#animations");
    try testing.expect(nodded.head.sameRotation(.fromAxisAngle(.unit_x, 0.4)));
    try expectNear(.init(0.5, 1, 0), nodded.hips);
    // Smiling all the way, no further.
    try testing.expectEqual(@as(f32, 1), app.world.get(nodded.root, components.Expressions3D).?.happy);
    // Its look keyed to its left and up, for it to look by its angles.
    const look = app.world.get(nodded.root, components.LookAt3D).?;
    try testing.expectApproxEqAbs(@as(f32, 30), look.yaw, 1e-3);
    try testing.expectApproxEqAbs(@as(f32, 20), look.pitch, 1e-3);

    // Its player plays it.
    const playing = app.world.get(nodded.root, AnimationPlayer) orelse blk: {
        try app.world.add(nodded.root, AnimationPlayer{});
        break :blk app.world.get(nodded.root, AnimationPlayer).?;
    };
    playing.library = handle;
    playing.play("Nod", -1);
    _ = try app.step();
    try testing.expect(app.world.get(nodded.root, AnimationPlayer).?.isPlaying());
}

test "a Mixamo rig's animations, read as a person's, play on an avatar as a VRM animation's do, and the rig is an avatar" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const motion = try motionGltf(testing.allocator, .{ "mixamorig:Hips", "mixamorig:Spine", "mixamorig:Head" }, false);
    defer testing.allocator.free(motion);
    try folder.put("models/nod.gltf", motion);
    try folder.put("models/nod.gltf.import", "{ \"humanoid\": \"mixamo\", \"humanoid_animations\": true }");
    const app = try appIn(&folder);
    defer app.destroy();

    const nodded = try noddedPerson(app, &folder, "res://models/nod.gltf#animations");
    try testing.expect(nodded.head.sameRotation(.fromAxisAngle(.unit_x, 0.4)));
    try expectNear(.init(0.5, 1, 0), nodded.hips);
    // What moves anything else is kept as it was: the smile's node moves.
    const nod = app.animation_libraries.get(try app.loadAnimations("res://models/nod.gltf#animations")).?.find("Nod").?;
    const kept = for (nod.tracks.items) |track| {
        if (std.mem.eql(u8, track.target, "Root/Happy") and std.mem.eql(u8, track.property, "Transform3D.position")) break true;
    } else false;
    try testing.expect(kept);

    // Its own root is an avatar's, its bones found by a person's names.
    const rig = try app.instantiate(try app.loadScene("res://models/nod.gltf"), .none);
    try testing.expect(app.world.get(rig, components.Avatar3D) != null);
    const head = app.humanBone(rig, .head).?;
    try testing.expect(head.entity.eql(app.findPath(rig, "Root/mixamorig:Hips/mixamorig:Spine/mixamorig:Head").?));
    try testing.expect(app.humanBone(rig, .chest) == null);
}

test "a layer whose mask names a person's head turns that and what hangs from it alone, on any avatar" {
    var folder: Folder = undefined;
    try folder.init();
    defer folder.deinit();
    const text = try personGltf(testing.allocator, "bone", 90);
    defer testing.allocator.free(text);
    try folder.put("models/person.gltf", text);
    const app = try appIn(&folder);
    defer app.destroy();
    app.time.source = .{ .fixed = 0.25 };
    const root = try app.instantiate(try app.loadScene("res://models/person.gltf"), .none);
    const library = try app.addAnimations("person.anim",
        \\{ "fluxion_animation": 1, "animations": [
        \\  { "name": "Stand", "length": 1, "loop": "repeat", "tracks": [
        \\    { "target": "", "humanoid": "hips", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0, "w": 1 } } ] } ] },
        \\  { "name": "Look", "length": 1, "loop": "repeat", "tracks": [
        \\    { "target": "", "humanoid": "head", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0.19866933, "y": 0, "z": 0, "w": 0.98006658 } } ] },
        \\    { "target": "", "humanoid": "hips", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0.29552021, "z": 0, "w": 0.95533649 } } ] } ] } ],
        \\  "masks": [ { "name": "head", "humanoid": ["head"] } ] }
    );
    const head = app.humanBone(root, .head).?;
    const hips = app.humanBone(root, .hips).?;
    const hips_rest = avatars.placeIn(app, root, hips).?.rotation;
    if (app.world.get(root, AnimationPlayer) == null) try app.world.add(root, AnimationPlayer{});
    const player = app.world.get(root, AnimationPlayer).?;
    player.library = library;
    player.play("Stand", -1);
    const layer = try app.world.spawnWith(.{AnimationPlayer{ .library = library, .over = root }});
    app.world.get(layer, AnimationPlayer).?.setMask("head");
    app.world.get(layer, AnimationPlayer).?.play("Look", -1);
    _ = try app.step();

    // The head nods as the layer says; the hips stand as the player's do.
    const head_rest: math.Quat = .fromAxisAngle(.unit_x, std.math.pi / 2.0);
    const nodded = avatars.placeIn(app, root, head).?.rotation.mul(head_rest.conj());
    try testing.expect(nodded.sameRotation(.fromAxisAngle(.unit_x, 0.4)));
    try testing.expect(avatars.placeIn(app, root, hips).?.rotation.sameRotation(hips_rest));
    // With no mask, the hips turn too.
    app.world.get(layer, AnimationPlayer).?.setMask("");
    _ = try app.step();
    try testing.expect(!avatars.placeIn(app, root, hips).?.rotation.sameRotation(hips_rest));
}
