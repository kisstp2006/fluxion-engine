// SPDX-License-Identifier: MIT OR Apache-2.0

//! Materials as files: a `.mat3d` is a `Material3DData`'s fields, written
//! as a scene writes a component, and its shader's numbers under `params`,
//! kept under a `MaterialHandle` - what a `Material3D` and a mesh's surface
//! name.
//!
//! ```zig
//! const brick = try app.loadMaterial("res://materials/brick.mat3d");
//! app.world.get(wall, fx.Material3D).?.material = brick;
//! const glass = try app.addMaterial("glass", .{ .albedo_color = .hexa(0x9FD3FF55), .transparency = .alpha });
//! try app.saveMaterial(glass, "res://materials/glass.mat3d");
//! ```
//!
//! ```json
//! { "albedo_color": { "r": 0.8, "g": 0.4, "b": 0.3, "a": 1.0 }, "shader": "res://shaders/waves.shader3d", "params": { "speed": 2 } }
//! ```
//!
//! A model's materials are kept the same way, named after the model:
//! `res://models/robot.glb#material/2`.

const std = @import("std");
const Allocator = std.mem.Allocator;

const id = @import("fluxion_id");
const json = @import("fluxion_json");

const App = @import("../App.zig");
const Project = @import("../project/Project.zig");
const file_table = @import("../assets/file_table.zig");
const Material3DData = @import("render3d_components.zig").Material3DData;
const scene_read = @import("../scene/scene_read.zig");
const scene_write = @import("../scene/scene_write.zig");
const shaders = @import("shaders.zig");

/// What a material's file ends in.
pub const extension = ".mat3d";

/// A material, the way a `TextureHandle` is a picture.
const materialx = @import("materialx.zig");

pub const MaterialHandle = file_table.Handle("MaterialHandle");

/// What a material's file holds: the material, and its shader's numbers -
/// whose names are the caller's to free with `shaders.freeParams`.
pub const Read = struct {
    material: Material3DData,
    params: shaders.ParamList,
};

/// A material's file's text as a material. What it leaves out is what a
/// `Material3DData` starts as.
pub fn read(app: *App, bytes: []const u8, diagnostics: ?*json.Diagnostics) !Read {
    var out: Read = .{ .material = .{}, .params = .empty };
    errdefer shaders.freeParams(app.gpa, &out.params);
    try scene_read.readValueTextKeeping(app, Material3DData, bytes, &out.material, diagnostics, &out.params);
    return out;
}

/// A material as its file's text, the caller's: what it holds that is not
/// what a `Material3DData` starts as, and the numbers it gives its shader.
pub fn write(app: *App, gpa: Allocator, material: Material3DData, params: []const shaders.Param) ![]u8 {
    return scene_write.writeValueTextWith(app, gpa, Material3DData, &material, params);
}

/// Every material read or made, under its handle.
pub const Materials = struct {
    table: Inner = .empty,
    /// Material files a loading thread read ahead of whoever loads them:
    /// each taken by the `load` that asks for it, and those none asked for
    /// let go of when the next scene has opened.
    ahead: std.ArrayList(Ahead) = .empty,

    /// A material file's text read on a loading thread, and its `.uid`
    /// file: what `load` would have read on the game's.
    pub const Ahead = struct {
        /// What its memory is from: the loading thread's allocator.
        gpa: Allocator,
        /// Its path as `Project.canonical` spells it.
        source: []u8,
        bytes: []u8,
        uid: Project.UidRead,

        pub fn deinit(self: *Ahead) void {
            self.gpa.free(self.source);
            self.gpa.free(self.bytes);
            self.* = undefined;
        }
    };

    /// Keep `ahead` for the `load` that asks for its file, or let it go of
    /// when it cannot be kept.
    pub fn keepAhead(self: *Materials, gpa: Allocator, ahead: Ahead) void {
        var held = ahead;
        self.ahead.append(gpa, held) catch held.deinit();
    }

    /// Every material file read ahead and not asked for, let go of.
    pub fn forgetAhead(self: *Materials, gpa: Allocator) void {
        for (self.ahead.items) |*held| held.deinit();
        self.ahead.clearAndFree(gpa);
    }

    fn takeAhead(self: *Materials, source: []const u8) ?Ahead {
        for (self.ahead.items, 0..) |held, at| {
            if (std.mem.eql(u8, held.source, source)) return self.ahead.swapRemove(at);
        }
        return null;
    }

    const Inner = id.handle.Table(Entry);

    const Entry = struct {
        source: []u8,
        on_disc: bool,
        material: Material3DData,
        /// Its shader's numbers: what each mesh drawn with it gives the
        /// shader, unless the mesh's entity gives its own.
        params: shaders.ParamList = .empty,
    };

    fn toId(handle: MaterialHandle) Inner.Handle {
        return .{ .index = handle.index, .generation = handle.generation };
    }

    fn fromId(handle: Inner.Handle) MaterialHandle {
        return .{ .index = handle.index, .generation = handle.generation };
    }

    pub fn deinit(self: *Materials, gpa: Allocator) void {
        self.forgetAhead(gpa);
        var it = self.table.iterator();
        while (it.next()) |entry| {
            gpa.free(entry.value.source);
            shaders.freeParams(gpa, &entry.value.params);
        }
        self.table.deinit(gpa);
        self.* = .{};
    }

    /// Keep `material` under `name`: a name given before gets the new one,
    /// and keeps its handle.
    pub fn add(self: *Materials, gpa: Allocator, name: []const u8, material: Material3DData) Allocator.Error!MaterialHandle {
        return self.keep(gpa, name, .{ .material = material, .params = .empty }, false);
    }

    /// Material bytes read by a streaming worker; textures must already be
    /// adopted. Keeps the normal editable file provenance without rereading IO.
    pub fn adoptFile(self: *Materials, app: *App, path: []const u8, bytes: []const u8) !MaterialHandle {
        var made = try readAt(app, path, bytes);
        errdefer shaders.freeParams(app.gpa, &made.params);
        return self.keep(app.gpa, path, made, true);
    }

    /// Keep what was read, its numbers' names now the table's.
    fn keep(self: *Materials, gpa: Allocator, name: []const u8, made: Read, on_disc: bool) Allocator.Error!MaterialHandle {
        if (self.find(name)) |known| {
            const held = self.table.get(toId(known)).?;
            held.material = made.material;
            shaders.freeParams(gpa, &held.params);
            held.params = made.params;
            held.on_disc = on_disc;
            return known;
        }
        const source = try gpa.dupe(u8, name);
        errdefer gpa.free(source);
        return fromId(try self.table.add(gpa, .{ .source = source, .on_disc = on_disc, .material = made.material, .params = made.params }));
    }

    /// The material in the `.mat3d` file - or a MaterialX document's, see
    /// `materialx.zig` - at `path`, read now unless it was read before.
    pub fn load(self: *Materials, app: *App, path: []const u8) !MaterialHandle {
        if (self.find(path)) |known| return known;
        const source = try app.project.canonical(app.gpa, path);
        defer app.gpa.free(source);
        if (self.find(source)) |known| return known;
        // Read ahead on a loading thread: read as it would be here.
        var ahead = self.takeAhead(source);
        defer if (ahead) |*held| held.deinit();
        var made = if (ahead) |held| try readAt(app, source, held.bytes) else try readFile(app, source);
        errdefer shaders.freeParams(app.gpa, &made.params);
        if (Project.isProjectPath(source)) {
            if (ahead) |held| app.project.learnUid(source, held.uid) catch {} else _ = app.project.uidOf(source) catch {};
        }
        return self.keep(app.gpa, source, made, true);
    }

    fn readFile(app: *App, source: []const u8) !Read {
        const bytes = try app.project.readFileAlloc(app.gpa, materialx.fileOf(source), .limited(file_table.file_limit));
        defer app.gpa.free(bytes);
        return readAt(app, source, bytes);
    }

    /// The material at `source`, its file's text being `bytes`: as its ending says.
    fn readAt(app: *App, source: []const u8, bytes: []const u8) !Read {
        if (materialx.isIt(source)) return .{ .material = try materialx.materialOf(app, source, bytes), .params = .empty };
        return read(app, bytes, null);
    }

    /// Read a material's file again. Says whether it had one.
    pub fn reload(self: *Materials, app: *App, handle: MaterialHandle) !bool {
        const held = self.table.get(toId(handle)) orelse return false;
        if (!held.on_disc) return false;
        const made = try readFile(app, held.source);
        held.material = made.material;
        shaders.freeParams(app.gpa, &held.params);
        held.params = made.params;
        return true;
    }

    pub fn unload(self: *Materials, gpa: Allocator, handle: MaterialHandle) void {
        const held = self.table.get(toId(handle)) orelse return;
        gpa.free(held.source);
        shaders.freeParams(gpa, &held.params);
        _ = self.table.remove(toId(handle));
    }

    pub fn find(self: *Materials, source: []const u8) ?MaterialHandle {
        var it = self.table.iterator();
        while (it.next()) |entry| {
            if (std.mem.eql(u8, entry.value.source, source)) return fromId(entry.handle);
        }
        return null;
    }

    pub fn sourceOf(self: *Materials, handle: MaterialHandle) ?[]const u8 {
        const held = self.table.get(toId(handle)) orelse return null;
        return held.source;
    }

    /// Whether the material was read from a `.mat3d` file - its source
    /// that file's path - rather than made in code.
    pub fn fromFile(self: *Materials, handle: MaterialHandle) bool {
        const held = self.table.get(toId(handle)) orelse return false;
        return held.on_disc;
    }

    /// The material itself, to read or to change: what draws with it draws
    /// the change from the next frame.
    pub fn get(self: *Materials, handle: MaterialHandle) ?*Material3DData {
        const held = self.table.get(toId(handle)) orelse return null;
        return &held.material;
    }

    /// The numbers a material gives its shader: none for none.
    pub fn params(self: *Materials, handle: MaterialHandle) []const shaders.Param {
        const held = self.table.get(toId(handle)) orelse return &.{};
        return held.params.items;
    }

    /// Give a material's shader's field `name` `numbers`, or, for none,
    /// what the shader's file says again: every mesh drawn with it the
    /// next frame.
    pub fn setParam(self: *Materials, gpa: Allocator, handle: MaterialHandle, name: []const u8, numbers: []const f32) !void {
        const held = self.table.get(toId(handle)) orelse return error.NoSuchMaterial;
        try shaders.setIn(gpa, &held.params, name, numbers);
    }

    /// The file or folder at `old` is now at `new`.
    pub fn renamed(self: *Materials, gpa: Allocator, old: []const u8, new: []const u8) Allocator.Error!void {
        var it = self.table.iterator();
        while (it.next()) |entry| {
            if (!entry.value.on_disc) continue;
            const rest = Project.under(entry.value.source, old) orelse continue;
            const moved = try std.mem.concat(gpa, u8, &.{ new, rest });
            gpa.free(entry.value.source);
            entry.value.source = moved;
        }
    }
};
