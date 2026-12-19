// SPDX-License-Identifier: MIT OR Apache-2.0

//! A model's pictures and materials as files of the project's own, to edit
//! with whatever edits a picture or a material: each picture as the PNG or
//! JPEG it is in the model, each material as a `.mat3d` - the engine's own,
//! naming the pictures written - and the model's import told to draw from
//! them in place of its own (`ImportSettings.textures` and `.materials`).
//! The model itself is not changed: an import taken back draws it as it
//! is again.
//!
//! ```zig
//! const pictures = try fx.model_extract.textures(app, "res://models/robot.glb", "res://models/robot_textures");
//! const looks = try fx.model_extract.materials(app, "res://models/robot.glb", "res://models/robot_materials", "res://models/robot_textures");
//! ```

const std = @import("std");
const Allocator = std.mem.Allocator;

const App = @import("../App.zig");
const Project = @import("../project/Project.zig");
const file_table = @import("file_table.zig");
const gltf = @import("gltf.zig");
const fluxion_image = @import("fluxion_image");
const models = @import("models.zig");
const material_files = @import("../render/materials.zig");

/// What an extraction wrote: how many files, and where the first went, for
/// an editor to show.
pub const Extracted = struct {
    written: usize = 0,
};

/// The model's pictures written into `folder` - a `res://` one, made where
/// it is not there - each named after itself, as the kind of picture it is; a
/// file of that name there already written over. The model's import draws
/// from them from now on. A picture of no kind the engine reads is passed over.
pub fn textures(app: *App, model: []const u8, folder: []const u8) !Extracted {
    const gpa = app.gpa;
    var read = try readModel(app, model);
    defer read.deinit();
    var settings = try models.settingsOf(gpa, app.project.files(), model);
    defer settings.deinit(gpa);
    var done: Extracted = .{};
    for (read.model.images, 0..) |image, at| {
        var path_buffer: [512]u8 = undefined;
        const path = try writeImage(app, &read.names, folder, image, at, &path_buffer) orelse continue;
        try settings.setTextureFor(gpa, image.name, path);
        done.written += 1;
    }
    try models.writeSettings(gpa, app.project.files(), model, settings);
    return done;
}

/// The model's materials written into `folder` as `.mat3d` files, each
/// named after itself, their pictures written into `pictures` first - as
/// `textures` writes them - and named by them. The model's import draws
/// with the files from now on, its pictures from theirs too.
pub fn materials(app: *App, model: []const u8, folder: []const u8, pictures: []const u8) !Extracted {
    const gpa = app.gpa;
    _ = try textures(app, model, pictures);
    var read = try readModel(app, model);
    defer read.deinit();
    var settings = try models.settingsOf(gpa, app.project.files(), model);
    defer settings.deinit(gpa);

    // Each picture the materials name, from the file it was written to.
    const handles = try gpa.alloc(@import("assets.zig").TextureHandle, read.model.images.len);
    defer gpa.free(handles);
    for (read.model.images, handles, 0..) |image, *handle, at| {
        handle.* = .none;
        const file = settings.textureFor(image.name) orelse continue;
        handle.* = app.assets.findTexture(file) orelse app.assets.loadTexture(file, .{ .mips = true, .wrap = .repeat, .role = if (models.isNormalMap(&read.model, at)) .normal else .color }) catch .none;
    }

    var names: Names = .{};
    defer names.deinit(gpa);
    var done: Extracted = .{};
    var mtoon: models.MToonLost = .{};
    defer mtoon.say(model);
    for (read.model.materials, 0..) |material, at| {
        var look = models.lookOf(&read.model, at, settings.shading, app.defaultShading(), model, &mtoon);
        material.layPictures(&look, handles);
        const text = try material_files.write(app, gpa, look, &.{});
        defer gpa.free(text);
        var stem_buffer: [160]u8 = undefined;
        const stem = try names.unique(gpa, fileStem(&stem_buffer, material.name, "material", at));
        var path_buffer: [512]u8 = undefined;
        const path = std.mem.print(&path_buffer, "{s}/{s}{s}", .{ std.mem.trimEnd(u8, folder, "/"), stem, material_files.extension }) catch return error.NameTooLong;
        try writeFile(app, path, text);
        try settings.setMaterialFor(gpa, material.name, path);
        done.written += 1;
    }
    try models.writeSettings(gpa, app.project.files(), model, settings);
    return done;
}

/// How much a thinned key may be off from the key it was: a rotation's parts and
/// a position, of a bone a model's units are small to.
const thin_tolerance = 0.0004;

/// The model's animations written to `path`, a `.anim`, to edit: each track thinned
/// of the keys a sampled file has that a straight way between others gives, and
/// a bone's left out where it only ever stands as it does at rest. The model's
/// root plays them from now on. Its own stay as they are in the file, for an
/// import taken back. Says how many animations.
pub fn animations(app: *App, model: []const u8, path: []const u8) !Extracted {
    const gpa = app.gpa;
    const anim = @import("../animation/animation.zig");
    var part_buffer: [512]u8 = undefined;
    const part = std.mem.print(&part_buffer, "{s}#animations", .{model}) catch return error.NameTooLong;
    const handle = try app.loadAnimations(part);
    const own = try app.animation_libraries.textOf(app, gpa, handle);
    defer gpa.free(own);
    var library: anim.Library = .{ .source = &.{}, .on_disc = false };
    defer library.deinitContent(gpa);
    try anim.read(gpa, &library, own);
    var skeleton_buffer: [512]u8 = undefined;
    const skeleton_part = std.mem.print(&skeleton_buffer, "{s}#skeleton/0", .{model}) catch return error.NameTooLong;
    const skeleton = if (app.findSkeleton(skeleton_part)) |found| app.skeletons.get(found) else null;
    for (library.animations.items) |*held| {
        var at: usize = 0;
        while (at < held.tracks.items.len) {
            const track = &held.tracks.items[at];
            track.thin(thin_tolerance);
            if (track.keys.items.len == 1 and restsAt(skeleton, track.*)) {
                held.removeTrack(gpa, at);
            } else at += 1;
        }
    }
    const text = try anim.textOfLibrary(gpa, &library);
    defer gpa.free(text);
    try writeFile(app, path, text);
    var settings = try models.settingsOf(gpa, app.project.files(), model);
    defer settings.deinit(gpa);
    try settings.setAnimations(gpa, path);
    try models.writeSettings(gpa, app.project.files(), model, settings);
    return .{ .written = library.animations.items.len };
}

/// Whether a bone's track of one key holds what the bone is at rest anyway.
fn restsAt(skeleton: ?*const @import("../render/skeleton.zig").Skeleton, track: @import("../animation/animation.zig").Track) bool {
    if (track.bone.len == 0) return false;
    const value = track.keys.items[0].value;
    const held = skeleton orelse return false;
    const bone = for (held.bones) |*one| {
        if (std.mem.eql(u8, one.name, track.bone)) break one;
    } else return false;
    const Value = @TypeOf(value);
    const rest: Value = if (std.mem.eql(u8, track.property, "position"))
        .{ .vec3 = .{ bone.rest.translation.x, bone.rest.translation.y, bone.rest.translation.z } }
    else if (std.mem.eql(u8, track.property, "rotation"))
        .{ .quat = .{ bone.rest.rotation.x, bone.rest.rotation.y, bone.rest.rotation.z, bone.rest.rotation.w } }
    else if (std.mem.eql(u8, track.property, "scale"))
        .{ .vec3 = .{ bone.rest.scale.x, bone.rest.scale.y, bone.rest.scale.z } }
    else
        return false;
    return value.apart(rest) <= thin_tolerance;
}

/// Every material of the MaterialX document at `document` written into `folder` as
/// a `.mat3d`, each named after itself, to edit: the document is left as it is, and
/// what draws with it goes on drawing with it until it is told otherwise.
pub fn materialx(app: *App, document: []const u8, folder: []const u8) !Extracted {
    const gpa = app.gpa;
    const materialx_files = @import("../render/materialx.zig");
    const file = materialx_files.fileOf(document);
    const bytes = try app.project.files().read(gpa, file, .limited(file_table.file_limit));
    defer gpa.free(bytes);
    var memory: std.heap.ArenaAllocator = .init(gpa);
    defer memory.deinit();
    const surfaces = try materialx_files.read(memory.allocator(), bytes, materialx_files.folderOf(file), materialx_files.projectPictures(app));
    var names: Names = .{};
    defer names.deinit(gpa);
    var done: Extracted = .{};
    for (surfaces, 0..) |surface, at| {
        const text = try material_files.write(app, gpa, surface.look, &.{});
        defer gpa.free(text);
        var stem_buffer: [160]u8 = undefined;
        const stem = try names.unique(gpa, fileStem(&stem_buffer, surface.name, "material", at));
        var path_buffer: [512]u8 = undefined;
        const path = std.mem.print(&path_buffer, "{s}/{s}{s}", .{ std.mem.trimEnd(u8, folder, "/"), stem, material_files.extension }) catch return error.NameTooLong;
        try writeFile(app, path, text);
        done.written += 1;
    }
    return done;
}

/// The model's document read, its pictures' bytes with it: the glTF an
/// editor made of an FBX or a Blender file, for one of those.
const Read = struct {
    model: gltf.Model,
    bytes: []u8,
    gpa: Allocator,
    names: Names = .{},

    fn deinit(self: *Read) void {
        self.names.deinit(self.gpa);
        self.model.deinit();
        self.gpa.free(self.bytes);
    }
};

fn readModel(app: *App, model: []const u8) !Read {
    const gpa = app.gpa;
    const files = app.project.files();
    const path = try models.readablePath(gpa, model);
    defer gpa.free(path);
    const bytes = try files.read(gpa, path, .limited(file_table.file_limit));
    errdefer gpa.free(bytes);
    var beside: models.Beside = .{ .files = files, .folder = models.folderOf(path) };
    const parsed = try models.parse(gpa, bytes, beside.fetch());
    return .{ .model = parsed, .bytes = bytes, .gpa = gpa };
}

/// Write picture `at` into `folder` by its name, into `out`: null for one
/// of no kind the engine reads, or with nothing in it.
fn writeImage(app: *App, names: *Names, folder: []const u8, image: gltf.Image, at: usize, out: []u8) !?[]const u8 {
    const kind = fluxion_image.kindOf(image.bytes) orelse return null;
    const ending = fluxion_image.extensions(kind)[0];
    var stem_buffer: [160]u8 = undefined;
    const stem = try names.unique(app.gpa, fileStem(&stem_buffer, image.name, "image", at));
    const path = std.mem.print(out, "{s}/{s}{s}", .{ std.mem.trimEnd(u8, folder, "/"), stem, ending }) catch return error.NameTooLong;
    try writeFile(app, path, image.bytes);
    return path;
}

/// A name as a file's: letters, digits, `-`, `_` and `.` kept, anything
/// else `_`; `<kind>_<n>` for one with none. A name that ends in a picture's
/// ending - `wood.png` - has it taken off.
fn fileStem(buffer: []u8, name: []const u8, kind: []const u8, at: usize) []const u8 {
    var given = name;
    for ([_][]const u8{ ".png", ".jpg", ".jpeg", ".tga", ".bmp", ".qoi", ".hdr" }) |ending| {
        if (std.ascii.endsWithIgnoreCase(given, ending)) given = given[0 .. given.len - ending.len];
    }
    if (given.len == 0) return std.mem.print(buffer, "{s}_{d}", .{ kind, at }) catch kind;
    const n = @min(given.len, buffer.len);
    for (given[0..n], buffer[0..n]) |c, *o| o.* = if (std.ascii.isAlphanumeric(c) or c == '-' or c == '_' or c == '.') c else '_';
    return buffer[0..n];
}

/// The names one extraction has written, so two of the same name do not
/// write over each other: the second is `<name>_2`.
const Names = struct {
    taken: std.StringHashMapUnmanaged(void) = .empty,

    fn unique(self: *Names, gpa: Allocator, wanted: []const u8) ![]const u8 {
        var name = wanted;
        var buffer: [192]u8 = undefined;
        var n: usize = 2;
        while (self.taken.contains(name)) : (n += 1) {
            name = std.mem.print(&buffer, "{s}_{d}", .{ wanted, n }) catch return error.NameTooLong;
        }
        const kept = try gpa.dupe(u8, name);
        try self.taken.put(gpa, kept, {});
        return kept;
    }

    fn deinit(self: *Names, gpa: Allocator) void {
        var it = self.taken.keyIterator();
        while (it.next()) |key| gpa.free(key.*);
        self.taken.deinit(gpa);
    }
};

fn writeFile(app: *App, path: []const u8, bytes: []const u8) !void {
    const gpa = app.gpa;
    const io = app.io orelse return error.NoIo;
    const os_path = try Project.underRoot(gpa, app.project.root, path);
    defer gpa.free(os_path);
    if (std.Io.Dir.path.dirname(os_path)) |parent| try std.Io.Dir.cwd().createDirPath(io, parent);
    try std.Io.Dir.cwd().writeFile(io, .{ .sub_path = os_path, .data = bytes });
}
