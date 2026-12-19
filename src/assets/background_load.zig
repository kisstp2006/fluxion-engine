// SPDX-License-Identifier: MIT OR Apache-2.0

//! Files read while the game goes on, in steps shared out among a few
//! loading threads of the engine's own - or on a page, which has none, a few
//! steps a frame. What needs the GPU, the mixer and the world is left for
//! the game's own thread, when the file is taken:
//!
//! - a picture is decoded in a step, and made a texture when taken;
//! - a sound and a font are read, and made one when taken;
//! - a scene is read, then the pictures, the sounds and the models it names
//!   are each a step - or a load - of their own, on whichever thread is
//!   free, all made when it is taken;
//! - a model is read, then each of its meshes is made and each of its
//!   pictures decoded in a step of its own; see `assets/models.zig`;
//! - the pictures of the material files a scene or a model's import names
//!   are read ahead, each a step, as a 3D surface's chains - found kept, or
//!   made and kept - and those of a scene read for its models alone
//!   decoded: whoever loads one then takes it as made, sampled as it says.
//!   See `Assets.Ahead`;
//! - a scene's animation files are read and understood, and the project's
//!   `.uid` files looked through, where the game's thread has not yet:
//!   each a step, taken as read;
//! - the engine's other files - a tile set, a theme, an animation - are read,
//!   and understood when taken, which is quick.
//!
//! ```zig
//! try app.loadInBackground("res://levels/two.json");
//! // each frame:
//! var words: [256]u8 = undefined;
//! const report = app.loadReport("res://levels/two.json", &words).?;
//! bar.value = report.fraction() * 100;               // and report.current: what is being read
//! if (report.finished) app.changeScene(try app.loadScene("res://levels/two.json"));
//! ```

const std = @import("std");
const assets = @import("assets.zig");
const texture_cache = @import("texture_cache.zig");

/// Whether this engine was built with the 3D world: see `-D3d`.
const has_3d = @import("engine_options").has_3d;
const builtin = @import("builtin");
const testing = std.testing;
const Allocator = std.mem.Allocator;

const image = @import("fluxion_image");
const json = @import("fluxion_json");

const App = @import("../App.zig");
const AssetKind = @import("asset_kind.zig").AssetKind;
const Project = @import("../project/Project.zig");
const file_table = @import("file_table.zig");
const gltf = @import("gltf.zig");
const models = @import("models.zig");
const materials = @import("../render/materials.zig");
const animation = @import("../animation/animation.zig");

const log = std.log.scoped(.fluxion_engine);

/// Whether loads have threads to run on, or are worked a few steps a frame.
pub const threaded = !builtin.single_threaded and !builtin.target.cpu.arch.isWasm();

/// The most loading threads there are, whatever the machine has.
pub const most_threads = 6;

/// One step of a load's work.
const Step = struct {
    load: *Load,
    kind: Kind,
    index: u32 = 0,

    const Kind = enum { read, picture, sound, image, mesh, ahead, library, uids };

    fn run(self: Step) void {
        const load = self.load;
        load.latest.store(self.ordinal(), .release);
        switch (self.kind) {
            .read => load.readStep(),
            .picture => load.decodePicture(self.index) catch |err| load.failStep(err),
            .sound => load.readSound(self.index) catch |err| load.failStep(err),
            .image => if (has_3d) load.modelPicture(self.index) catch |err| load.failStep(err),
            .mesh => if (has_3d) {
                gltf.buildMesh(&load.prepared.?.model, self.index) catch |err| load.failStep(err);
                if (load.streaming and load.prepared.?.model.meshes[self.index].built)
                    load.cacheStreamLods(self.index) catch {};
            },
            // One that does not read is read again by whoever loads it,
            // which says what is wrong then.
            .ahead => load.readAhead(self.index) catch {},
            .library => load.readLibrary(self.index) catch {},
            .uids => load.uids = Project.findUids(load.gpa, load.files.io, load.uid_root.?) catch null,
        }
        load.stepDone();
    }

    /// Where the step is among its load's, for what it is called.
    fn ordinal(self: Step) u32 {
        const load = self.load;
        return switch (self.kind) {
            .read => 0,
            .picture => 1 + self.index,
            .sound => 1 + @as(u32, @intCast(load.pictures.len)) + self.index,
            .image => 1 + self.index,
            .mesh => 1 + @as(u32, @intCast(load.prepared.?.model.images.len)) + self.index,
            .ahead => 1 + load.others() + self.index,
            .library => 1 + load.others() + @as(u32, @intCast(load.wants.len)) + self.index,
            .uids => 0,
        };
    }
};

/// The loading threads and the steps they take, first come first taken.
pub const Pool = struct {
    gpa: Allocator,
    io: std.Io,
    mutex: std.Io.Mutex = .init,
    waiting: std.Io.Condition = .init,
    queue: std.ArrayList(Step) = .empty,
    /// The next step to take: steps before it were taken.
    next: usize = 0,
    threads: [most_threads]?std.Thread = @splat(null),
    started: bool = false,
    stopping: bool = false,

    /// Start the threads, if there are to be any and they are not started.
    fn start(self: *Pool) void {
        if (comptime !threaded) return;
        if (self.started) return;
        self.started = true;
        const cores = std.Thread.getCpuCount() catch 2;
        const count = std.math.clamp(cores -| 1, 1, most_threads);
        for (self.threads[0..count]) |*slot| slot.* = std.Thread.spawn(.{}, work, .{self}) catch null;
    }

    fn push(self: *Pool, step: Step) Allocator.Error!void {
        self.mutex.lockUncancelable(self.io);
        defer self.mutex.unlock(self.io);
        try self.queue.append(self.gpa, step);
        self.waiting.signal(self.io);
    }

    /// Take the next step, if there is one, under the lock.
    fn take(self: *Pool) ?Step {
        if (self.next >= self.queue.items.len) return null;
        const step = self.queue.items[self.next];
        self.next += 1;
        // Taken all: the list starts again from nought.
        if (self.next == self.queue.items.len) {
            self.queue.clearRetainingCapacity();
            self.next = 0;
        }
        return step;
    }

    /// One step run on the thread that asks, if one is waiting: what a
    /// thread waiting for a load does, and what a page does each frame.
    pub fn runOne(self: *Pool) bool {
        self.mutex.lockUncancelable(self.io);
        const step = self.take();
        self.mutex.unlock(self.io);
        (step orelse return false).run();
        return true;
    }

    fn work(self: *Pool) void {
        while (true) {
            self.mutex.lockUncancelable(self.io);
            while (!self.stopping and self.next >= self.queue.items.len) self.waiting.waitUncancelable(self.io, &self.mutex);
            if (self.stopping) {
                self.mutex.unlock(self.io);
                return;
            }
            const step = self.take().?;
            self.mutex.unlock(self.io);
            step.run();
        }
    }

    /// The threads stopped, each after the step it is on; steps not taken
    /// are not run.
    pub fn deinit(self: *Pool) void {
        if (comptime threaded) {
            self.mutex.lockUncancelable(self.io);
            self.stopping = true;
            self.waiting.broadcast(self.io);
            self.mutex.unlock(self.io);
            for (&self.threads) |*slot| if (slot.*) |thread| {
                thread.join();
                slot.* = null;
            };
        }
        self.queue.deinit(self.gpa);
        self.* = undefined;
    }

    /// Steps of `load`'s let go of before they run: it is going.
    fn forget(self: *Pool, load: *Load) void {
        self.mutex.lockUncancelable(self.io);
        defer self.mutex.unlock(self.io);
        var at = self.next;
        while (at < self.queue.items.len) {
            if (self.queue.items[at].load == load) {
                _ = self.queue.orderedRemove(at);
                load.stepDone();
            } else at += 1;
        }
    }
};

/// One file on its way. Made by `start`, and let go of when `App.loadAsset`
/// - or a kind's own load - takes it.
pub const Load = struct {
    /// Everything the steps touch is the load's own or behind these atomics
    /// and its lock: memory from an allocator that takes calls from any
    /// thread.
    gpa: Allocator,
    pool: *Pool,
    kind: AssetKind,
    /// A model, read as glTF: see `assets/models.zig`.
    model: bool,
    /// The file as it is found: `res://`, `user://`, or the system's own.
    source: []u8,
    /// What `files` reads it by, worked out before the steps start: the
    /// system's path, or a `res://` one in a pack.
    file: []u8,
    /// The project's reading, for the file and the ones a scene names. The
    /// project outlives every load.
    files: Project.Files,
    /// Steps not finished yet: none left, it is done.
    pending: std.atomic.Value(u32) = .init(1),
    steps: std.atomic.Value(u32) = .init(1),
    steps_done: std.atomic.Value(u32) = .init(0),
    /// The step started last, by `Step.ordinal`: what it is said to be on.
    latest: std.atomic.Value(u32) = .init(0),
    /// Whether the first step has found what else there is to do: what
    /// names the others are read under, which are not changed after.
    named: std.atomic.Value(bool) = .init(false),
    lock: std.Io.Mutex = .init,
    failure: ?anyerror = null,
    // The steps' until the load is done, the taker's after.
    bytes: []u8 = &.{},
    pictures: [][]u8 = &.{},
    decoded: []?Decoded = &.{},
    sounds: [][]u8 = &.{},
    heard: []?Read = &.{},
    /// The models a scene names, each a load of its own.
    children: []*Load = &.{},
    /// Where `finishStep` is in taking it, a few at a time: whether what the
    /// load read is handed over, and the next child, picture and sound.
    slice_handed: bool = false,
    slice_child: usize = 0,
    slice_picture: usize = 0,
    slice_sound: usize = 0,
    prepared: ?models.Prepared = null,
    /// Small runtime packages opt into bounded, nonblocking GPU adoption.
    streaming: bool = false,
    /// A scene's load that reads the models it names and nothing else of
    /// it: its pictures and sounds are left for the scene to read as it
    /// says, sampled as it says. See `startModels`.
    models_only: bool = false,
    /// Where the chains of pictures are kept, and what their recipes are
    /// made from: a model's pictures found kept are never decoded. Taken
    /// on the game's thread as the load starts. See `texture_cache.zig`.
    chain_cache: ?texture_cache.Cache = null,
    recipes: ?assets.RecipeBase = null,
    stream_picture: usize = 0,
    // Main-thread snapshot; workers never inspect mutable asset tables.
    cached_pictures: std.StringHashMapUnmanaged(void) = .empty,
    material_files: []MaterialFile = &.{},
    /// Pictures read ahead of whoever loads them, each a step - see
    /// `readAhead` - and what each made, until the load is taken.
    wants: []Want = &.{},
    ahead: []?assets.Ahead = &.{},
    /// The scene's load a model's is under.
    parent: ?*Load = null,
    /// A load that is under none: the pictures it or one under it reads
    /// ahead, by what they are wanted as and their paths, read once.
    claimed: std.StringHashMapUnmanaged(void) = .empty,
    /// The `.mat3d` files it names, or its import does, read ahead with
    /// their `.uid` files: taken as `Materials.load` would have read them.
    read_materials: std.ArrayList(materials.Materials.Ahead) = .empty,
    /// The animation files a scene names, and each as read: taken as the
    /// game's own read of the file would have read it.
    library_paths: [][]u8 = &.{},
    libraries: []?animation.Library = &.{},
    /// The project's folder, where its `.uid` files are to be looked
    /// through ahead of the game's thread - which has not yet - and what
    /// was found there.
    uid_root: ?[]u8 = null,
    uids: ?[]Project.FoundUid = null,

    pub const MaterialFile = struct { source: []u8, bytes: []u8 };

    /// A picture to read ahead: as a 3D surface's, to what it is to its
    /// surface, or as one with no chain.
    pub const Want = struct { path: []u8, mips: bool, role: assets.Role };

    /// A picture decoded, waiting for the GPU.
    pub const Decoded = struct {
        width: u32,
        height: u32,
        pixels: []u8,
        /// The `.uid` file beside it, read with it on the loading thread.
        uid: Project.UidRead = .unknown,
    };

    /// A sound's file read, waiting for the mixer.
    pub const Read = struct {
        bytes: []u8,
    };

    /// How far it has got, from nought to one, the models a scene names
    /// counted in.
    pub fn progress(self: *const Load) f32 {
        const counted = self.count();
        if (counted.total == 0) return 1;
        return @min(1, @as(f32, @floatFromInt(counted.done)) / @as(f32, @floatFromInt(counted.total)));
    }

    /// Steps done, and how many there are so far: more come as the files
    /// say what else they name.
    pub fn count(self: *const Load) struct { done: u32, total: u32 } {
        var done_steps = self.steps_done.load(.acquire);
        var total = self.steps.load(.acquire);
        if (self.named.load(.acquire)) for (self.children) |child| {
            const theirs = child.count();
            done_steps += theirs.done;
            total += theirs.total;
        };
        return .{ .done = done_steps, .total = total };
    }

    /// Whether it - and every model it names - has got as far as it will:
    /// taking it then waits for nothing.
    pub fn done(self: *const Load) bool {
        if (self.pending.load(.acquire) != 0) return false;
        for (self.children) |child| if (!child.done()) return false;
        return true;
    }

    /// What it is on, in words, into `buffer`.
    pub fn current(self: *const Load, buffer: []u8) []const u8 {
        if (self.done()) return std.mem.print(buffer, "{s}", .{self.source}) catch buffer[0..0];
        // A model a scene names, once the scene's own steps are done.
        if (self.pending.load(.acquire) == 0) for (self.children) |child| {
            if (!child.done()) return child.current(buffer);
        };
        const at = self.latest.load(.acquire);
        if (at == 0 or !self.named.load(.acquire)) return std.mem.print(buffer, "Reading {s}", .{self.source}) catch buffer[0..0];
        if (self.prepared) |*held| {
            const model = &held.model;
            if (at <= model.images.len) return std.mem.print(buffer, "{s}: decoding {s}", .{ self.source, model.images[at - 1].name }) catch buffer[0..0];
            const m = at - 1 - model.images.len;
            if (m < model.meshes.len) return std.mem.print(buffer, "{s}: making {s}", .{ self.source, model.meshes[m].name }) catch buffer[0..0];
        }
        const before = 1 + self.others();
        if (at >= before and at - before < self.wants.len) return std.mem.print(buffer, "Reading {s}", .{self.wants[at - before].path}) catch buffer[0..0];
        const later = before + @as(u32, @intCast(self.wants.len));
        if (at >= later and at - later < self.library_paths.len) return std.mem.print(buffer, "Reading {s}", .{self.library_paths[at - later]}) catch buffer[0..0];
        if (self.prepared != null) return std.mem.print(buffer, "{s}", .{self.source}) catch buffer[0..0];
        if (at <= self.pictures.len) return std.mem.print(buffer, "Decoding {s}", .{self.pictures[at - 1]}) catch buffer[0..0];
        const s = at - 1 - self.pictures.len;
        if (s < self.sounds.len) return std.mem.print(buffer, "Reading {s}", .{self.sounds[s]}) catch buffer[0..0];
        return std.mem.print(buffer, "{s}", .{self.source}) catch buffer[0..0];
    }

    /// The steps after the first that come before those reading pictures
    /// ahead: a model's pictures and meshes, or a scene's pictures and
    /// sounds.
    fn others(self: *const Load) u32 {
        if (self.prepared) |*held| return @intCast(held.model.images.len + held.model.meshes.len + self.pictures.len);
        return @intCast(self.pictures.len + self.sounds.len);
    }

    fn stepDone(self: *Load) void {
        _ = self.steps_done.fetchAdd(1, .acq_rel);
        _ = self.pending.fetchSub(1, .acq_rel);
    }

    fn failStep(self: *Load, err: anyerror) void {
        self.lock.lockUncancelable(self.pool.io);
        defer self.lock.unlock(self.pool.io);
        if (self.failure == null) self.failure = err;
    }

    /// Steps more to wait for, counted before they are queued so the load
    /// is not done between.
    fn expect(self: *Load, more: u32) void {
        _ = self.pending.fetchAdd(more, .acq_rel);
        _ = self.steps.fetchAdd(more, .acq_rel);
    }

    /// The file read, and what else it names found: each a step, or a load,
    /// of its own.
    fn readStep(self: *Load) void {
        self.readFile() catch |err| self.failStep(err);
        self.named.store(true, .release);
    }

    fn readFile(self: *Load) !void {
        if (self.model) {
            // A model is 3D, which an engine built without it does not read.
            if (!has_3d) return error.No3DWorld;
            // Kept as long as the load: a GLB's pictures and meshes are read
            // from its binary part by the steps after this one.
            self.bytes = try self.files.read(self.gpa, self.file, .limited(file_table.file_limit));
            var beside: models.Beside = .{ .files = self.files, .folder = models.folderOf(self.file) };
            self.prepared = made: {
                var model = try models.parse(self.gpa, self.bytes, beside.fetch());
                errdefer model.deinit();
                break :made .{ .model = model, .settings = try models.settingsOf(self.gpa, self.files, self.source) };
            };
            try self.prepared.?.holdChains();
            try self.prepared.?.holdSeen();
            const model = &self.prepared.?.model;
            if (self.streaming) {
                // One GPU mesh/material per package; large authoring models
                // must be packed offline instead of creating an unbounded spike.
                if (model.meshes.len != 1 or model.materials.len > 1 or model.images.len != 0)
                    return error.StreamPackageTooLarge;
                var vertices: usize = 0;
                for (model.doc.meshes[0].primitives) |primitive| {
                    if (primitive.attributes.POSITION) |at| vertices += model.doc.accessors[at].count;
                }
                if (vertices > 12000) return error.StreamPackageTooLarge;
                try self.readStreamMaterials();
            }
            model.unwrap_lightmap = self.prepared.?.settings.lightmap_uvs;
            model.lod_file = try models.lodFileOf(self.gpa, self.files, self.source);
            // The pictures of the material files its import draws it with,
            // which its take reads.
            if (!self.streaming) {
                var wants: std.ArrayList(Want) = .empty;
                errdefer freeWants(self.gpa, &wants);
                for (self.prepared.?.settings.materials) |override| try self.wantMaterial(&wants, override.material);
                try self.keepWants(&wants);
            }
            var picture_steps: usize = 0;
            for (self.pictures) |path| if (!self.cached_pictures.contains(path)) {
                picture_steps += 1;
            };
            const more: u32 = @intCast(model.images.len + model.meshes.len + picture_steps + self.wants.len);
            self.expect(more);
            for (0..model.images.len) |at| try self.pool.push(.{ .load = self, .kind = .image, .index = @intCast(at) });
            for (0..model.meshes.len) |at| try self.pool.push(.{ .load = self, .kind = .mesh, .index = @intCast(at) });
            for (self.pictures, 0..) |path, at| {
                if (self.cached_pictures.contains(path)) continue;
                try self.pool.push(.{ .load = self, .kind = .picture, .index = @intCast(at) });
            }
            for (0..self.wants.len) |at| try self.pool.push(.{ .load = self, .kind = .ahead, .index = @intCast(at) });
            return;
        }
        self.bytes = try self.files.read(self.gpa, self.file, .limited(file_table.file_limit));
        switch (self.kind) {
            .texture => {
                var picture = try image.decode(self.gpa, self.bytes);
                errdefer picture.deinit(self.gpa);
                self.decoded = try self.gpa.alloc(?Decoded, 1);
                self.decoded[0] = .{ .width = picture.width, .height = picture.height, .pixels = picture.pixels, .uid = Project.readUidWith(self.gpa, self.files, self.source) };
            },
            .scene => try self.findNamed(),
            else => {},
        }
    }

    /// Material IO and PNG/JPEG decoding belong to the worker, including
    /// native material overrides that ordinary glTF images do not cover.
    fn readStreamMaterials(self: *Load) !void {
        var files: std.ArrayList(MaterialFile) = .empty;
        var pictures: std.ArrayList([]u8) = .empty;
        errdefer {
            for (files.items) |file| {
                self.gpa.free(file.source);
                self.gpa.free(file.bytes);
            }
            files.deinit(self.gpa);
            for (pictures.items) |path| self.gpa.free(path);
            pictures.deinit(self.gpa);
        }
        for (self.prepared.?.settings.materials) |override| {
            const bytes = try self.files.read(self.gpa, override.material, .limited(64 * 1024));
            errdefer self.gpa.free(bytes);
            const source = try self.gpa.dupe(u8, override.material);
            errdefer self.gpa.free(source);
            var reader: json.Reader = .init(self.gpa, bytes, .{ .syntax = .json5 });
            defer reader.deinit();
            while (try reader.next()) |token| {
                const path = switch (token) {
                    .string => |held| held,
                    else => continue,
                };
                if (!std.mem.startsWith(u8, path, Project.scheme)) continue;
                if ((AssetKind.ofPath(path) orelse continue) != .texture or names(pictures.items, path)) continue;
                const copy = try self.gpa.dupe(u8, path);
                errdefer self.gpa.free(copy);
                try pictures.append(self.gpa, copy);
            }
            try files.append(self.gpa, .{ .source = source, .bytes = bytes });
        }
        self.material_files = try files.toOwnedSlice(self.gpa);
        self.pictures = try pictures.toOwnedSlice(self.gpa);
        self.decoded = try self.gpa.alloc(?Decoded, self.pictures.len);
        @memset(self.decoded, null);
    }

    /// Persist the native FXLODS cache on the worker. The original highest
    /// detail mesh remains intact; subsequent runs read verified native LODs.
    /// Atomic replacement prevents an editor/game pair seeing a partial file.
    fn cacheStreamLods(self: *Load, at: u32) !void {
        const model = &self.prepared.?.model;
        if (self.files.pack != null or model.lod_file.len != 0) return;
        const lods = @import("../render/lods.zig");
        const held = model.meshes[at];
        const bytes = try lods.write(self.gpa, &.{.{ .hash = lods.hashOf(held.vertices, held.indices), .levels = held.lods }});
        defer self.gpa.free(bytes);
        const path = try models.lodsPath(self.gpa, self.source);
        defer self.gpa.free(path);
        const file = try Project.underRoot(self.gpa, self.files.root, path);
        defer self.gpa.free(file);
        var suffix: u64 = undefined;
        self.files.io.random(std.mem.asBytes(&suffix));
        const temp = try self.gpa.print("{s}.{x}.tmp", .{ file, suffix });
        defer self.gpa.free(temp);
        const dir = std.Io.Dir.cwd();
        if (std.Io.Dir.path.dirname(file)) |folder| try dir.createDirPath(self.files.io, folder);
        defer dir.deleteFile(self.files.io, temp) catch {};
        try dir.writeFile(self.files.io, .{ .sub_path = temp, .data = bytes });
        try dir.rename(temp, dir, file, self.files.io);
    }

    /// The pictures, sounds and models a scene names, wherever it names
    /// them: what takes the longest to make of it.
    fn findNamed(self: *Load) !void {
        var pictures: std.ArrayList([]u8) = .empty;
        var sounds: std.ArrayList([]u8) = .empty;
        var named_models: std.ArrayList([]u8) = .empty;
        defer named_models.deinit(self.gpa);
        defer for (named_models.items) |held| self.gpa.free(held);
        var named_materials: std.ArrayList([]u8) = .empty;
        defer named_materials.deinit(self.gpa);
        defer for (named_materials.items) |held| self.gpa.free(held);
        var named_libraries: std.ArrayList([]u8) = .empty;
        defer named_libraries.deinit(self.gpa);
        defer for (named_libraries.items) |held| self.gpa.free(held);
        // The project's `.uid` files looked through first, beside the rest.
        if (self.uid_root != null) {
            self.expect(1);
            try self.pool.push(.{ .load = self, .kind = .uids });
        }
        var wants: std.ArrayList(Want) = .empty;
        errdefer freeWants(self.gpa, &wants);
        errdefer {
            for (pictures.items) |held| self.gpa.free(held);
            pictures.deinit(self.gpa);
            for (sounds.items) |held| self.gpa.free(held);
            sounds.deinit(self.gpa);
        }
        var reader: json.Reader = .init(self.gpa, self.bytes, .{ .syntax = .json5 });
        defer reader.deinit();
        while (try reader.next()) |token| {
            const text = switch (token) {
                .string, .key => |held| held,
                else => continue,
            };
            if (!std.mem.startsWith(u8, text, Project.scheme)) continue;
            const path = models.baseOf(text) orelse text;
            const kind = AssetKind.ofPath(path);
            // A picture of a scene read for its models alone: decoded
            // ahead, for the scene to make as it says.
            if (self.models_only and kind == .texture and !models.isModel(path)) {
                try self.want(&wants, path, false, .color);
                continue;
            }
            const list = if (models.isModel(path)) &named_models else switch (kind orelse continue) {
                .material => &named_materials,
                .animation => &named_libraries,
                .texture => if (self.models_only) continue else &pictures,
                .audio => if (self.models_only) continue else &sounds,
                else => continue,
            };
            if (names(list.items, path)) continue;
            const copy = try self.gpa.dupe(u8, path);
            errdefer self.gpa.free(copy);
            try list.append(self.gpa, copy);
        }
        self.pictures = try pictures.toOwnedSlice(self.gpa);
        self.sounds = try sounds.toOwnedSlice(self.gpa);
        self.decoded = try self.gpa.alloc(?Decoded, self.pictures.len);
        @memset(self.decoded, null);
        self.heard = try self.gpa.alloc(?Read, self.sounds.len);
        @memset(self.heard, null);
        for (named_materials.items) |path| try self.wantMaterial(&wants, path);
        try self.keepWants(&wants);
        self.libraries = try self.gpa.alloc(?animation.Library, named_libraries.items.len);
        @memset(self.libraries, null);
        self.library_paths = try named_libraries.toOwnedSlice(self.gpa);
        // Each model its own load, under this one.
        var children: std.ArrayList(*Load) = .empty;
        errdefer {
            for (children.items) |child| destroy(child);
            children.deinit(self.gpa);
        }
        for (named_models.items) |path| {
            const made_load = (try self.modelLoad(path)) orelse continue;
            try children.append(self.gpa, made_load);
        }
        self.children = try children.toOwnedSlice(self.gpa);
        const more: u32 = @intCast(self.pictures.len + self.sounds.len + self.wants.len + self.library_paths.len);
        self.expect(more);
        for (0..self.library_paths.len) |at| try self.pool.push(.{ .load = self, .kind = .library, .index = @intCast(at) });
        for (0..self.pictures.len) |at| try self.pool.push(.{ .load = self, .kind = .picture, .index = @intCast(at) });
        for (0..self.sounds.len) |at| try self.pool.push(.{ .load = self, .kind = .sound, .index = @intCast(at) });
        for (0..self.wants.len) |at| try self.pool.push(.{ .load = self, .kind = .ahead, .index = @intCast(at) });
        for (self.children) |child| try self.pool.push(.{ .load = child, .kind = .read });
    }

    /// The pictures the material file at `path` names, to read ahead as a
    /// 3D surface's are: its `normal_texture` as a normal map, any other as
    /// a colour's, as `scene_read` reads them. A file that is not a
    /// `.mat3d`, or does not read, is left for whoever loads it.
    fn wantMaterial(self: *Load, wants: *std.ArrayList(Want), path: []const u8) !void {
        if (!std.ascii.endsWithIgnoreCase(path, materials.extension)) return;
        // Read once whatever names it: what reads it again takes the
        // first read.
        if (!try self.claim("material", path)) return;
        const bytes = self.files.read(self.gpa, path, .limited(file_table.file_limit)) catch return;
        defer self.gpa.free(bytes);
        // Kept for its load, its `.uid` file read with it.
        {
            const source = try self.gpa.dupe(u8, path);
            errdefer self.gpa.free(source);
            const kept = try self.gpa.dupe(u8, bytes);
            errdefer self.gpa.free(kept);
            try self.read_materials.append(self.gpa, .{ .gpa = self.gpa, .source = source, .bytes = kept, .uid = Project.readUidWith(self.gpa, self.files, path) });
        }
        var reader: json.Reader = .init(self.gpa, bytes, .{ .syntax = .json5 });
        defer reader.deinit();
        var depth: u32 = 0;
        var normal = false;
        while (reader.next() catch return) |token| switch (token) {
            .object_begin, .array_begin => depth += 1,
            .object_end, .array_end => depth -|= 1,
            .key => |name| if (depth == 1) {
                normal = std.mem.eql(u8, name, "normal_texture");
            },
            .string => |text| {
                if (!std.mem.startsWith(u8, text, Project.scheme)) continue;
                if (AssetKind.ofPath(text) != .texture or models.isModel(models.baseOf(text) orelse text)) continue;
                try self.want(wants, text, true, if (depth == 1 and normal) .normal else .color);
            },
            else => {},
        };
    }

    /// `path` to read ahead as `mips` and `role` say, unless this load or
    /// another under the same one reads it so already.
    fn want(self: *Load, wants: *std.ArrayList(Want), path: []const u8, mips: bool, role: assets.Role) !void {
        const how: [2]u8 = .{ if (mips) 'm' else 'p', if (role == .normal) 'n' else 'c' };
        if (!try self.claim(&how, path)) return;
        const copy = try self.gpa.dupe(u8, path);
        errdefer self.gpa.free(copy);
        try wants.append(self.gpa, .{ .path = copy, .mips = mips, .role = role });
    }

    /// Whether `path`, read as `how` says, is this load's to read: no load
    /// under the same one has said so of it before.
    fn claim(self: *Load, how: []const u8, path: []const u8) !bool {
        const top = self.parent orelse self;
        const name = try std.mem.concat(self.gpa, u8, &.{ how, "\x00", path });
        top.lock.lockUncancelable(top.pool.io);
        defer top.lock.unlock(top.pool.io);
        const slot = top.claimed.getOrPut(top.gpa, name) catch |err| {
            self.gpa.free(name);
            return err;
        };
        if (slot.found_existing) self.gpa.free(name);
        return !slot.found_existing;
    }

    /// `wants` the load's, with a place for what each makes.
    fn keepWants(self: *Load, wants: *std.ArrayList(Want)) !void {
        const ahead = try self.gpa.alloc(?assets.Ahead, wants.items.len);
        @memset(ahead, null);
        self.wants = wants.toOwnedSlice(self.gpa) catch |err| {
            self.gpa.free(ahead);
            return err;
        };
        self.ahead = ahead;
    }

    fn freeWants(gpa: Allocator, wants: *std.ArrayList(Want)) void {
        for (wants.items) |held| gpa.free(held.path);
        wants.deinit(gpa);
    }

    /// The animation file `at` of `library_paths`, read and understood.
    /// One that does not is left for the game's thread to read, which says
    /// what is wrong with it then.
    fn readLibrary(self: *Load, at: u32) !void {
        const path = self.library_paths[at];
        const text = try self.files.read(self.gpa, path, .limited(file_table.file_limit));
        defer self.gpa.free(text);
        var library: animation.Library = .{ .source = path, .on_disc = true };
        errdefer library.deinitContent(self.gpa);
        try animation.read(self.gpa, &library, text);
        self.libraries[at] = library;
    }

    /// The picture `at` of `wants`, read as `loadTexture` would read it,
    /// but for the GPU's part: for a 3D surface's, its chain to the recipe
    /// its own import settings and its role come to - as kept, or made and
    /// kept - and for one with none, decoded.
    fn readAhead(self: *Load, at: u32) !void {
        const wanted = self.wants[at];
        const bytes = try self.files.read(self.gpa, wanted.path, .limited(file_table.file_limit));
        defer self.gpa.free(bytes);
        const source = try self.gpa.dupe(u8, wanted.path);
        errdefer self.gpa.free(source);
        const uid = Project.readUidWith(self.gpa, self.files, wanted.path);
        if (!wanted.mips) {
            var picture = try image.decode(self.gpa, bytes);
            errdefer picture.deinit(self.gpa);
            self.ahead[at] = .{ .gpa = self.gpa, .source = source, .uid = uid, .made = .{ .pixels = .{ .width = picture.width, .height = picture.height, .rgba = picture.pixels } } };
            return;
        }
        const base = self.recipes orelse return error.NoRecipes;
        const own: assets.TextureSettings = .of(self.gpa, self.files, wanted.path);
        const compress = own.compress();
        const max_size = own.maxSize();
        const recipe = base.recipeFor(.{ .mips = true, .role = wanted.role, .compress = compress, .max_size = max_size });
        const key = texture_cache.Cache.keyOf(bytes, recipe);
        const kept = if (self.chain_cache) |cache| cache.load(self.gpa, key) else null;
        var chain = kept orelse made: {
            var picture = try image.decode(self.gpa, bytes);
            defer picture.deinit(self.gpa);
            break :made try texture_cache.chainOf(self.gpa, self.chain_cache, key, picture.width, picture.height, picture.pixels, recipe);
        };
        errdefer chain.deinit(self.gpa);
        self.ahead[at] = .{ .gpa = self.gpa, .source = source, .uid = uid, .made = .{ .chain = .{ .recipe = recipe, .compress = compress, .max_size = max_size, .key = key, .chain = chain } } };
    }

    /// A load of the model at `source`, under this one: its file as this
    /// one's are read. Null for one whose file there is no saying.
    fn modelLoad(self: *Load, source: []const u8) !?*Load {
        const readable = try models.readablePath(self.gpa, source);
        defer self.gpa.free(readable);
        // A scene names a model by its `res://` path, which `files` reads
        // under the root or out of the pack.
        if (!std.mem.startsWith(u8, readable, Project.scheme)) return null;
        const file = try self.gpa.dupe(u8, readable);
        errdefer self.gpa.free(file);
        const owned = try self.gpa.dupe(u8, source);
        errdefer self.gpa.free(owned);
        const load = try self.gpa.create(Load);
        load.* = .{ .gpa = self.gpa, .pool = self.pool, .kind = .scene, .model = true, .source = owned, .file = file, .files = self.files, .chain_cache = self.chain_cache, .recipes = self.recipes, .parent = self };
        return load;
    }

    fn names(held: []const []u8, path: []const u8) bool {
        for (held) |one| {
            if (std.mem.eql(u8, one, path)) return true;
        }
        return false;
    }

    /// A model's picture `at`: its chain as kept, where it was made before,
    /// and not decoded; else decoded, its key kept for its chain to be kept
    /// under. One a file of the import's is drawn in place of is neither.
    fn modelPicture(self: *Load, at: u32) !void {
        const prepared = &self.prepared.?;
        if (prepared.settings.textureFor(prepared.model.images[at].name) != null) return;
        if (self.recipes) |base| if (prepared.findKeptChain(at, self.chain_cache, base)) return;
        try gltf.decodeImage(&prepared.model, at);
    }

    fn decodePicture(self: *Load, at: u32) !void {
        const bytes = try self.files.read(self.gpa, self.pictures[at], .limited(file_table.file_limit));
        defer self.gpa.free(bytes);
        const picture = try image.decode(self.gpa, bytes);
        self.decoded[at] = .{ .width = picture.width, .height = picture.height, .pixels = picture.pixels, .uid = Project.readUidWith(self.gpa, self.files, self.pictures[at]) };
    }

    fn readSound(self: *Load, at: u32) !void {
        self.heard[at] = .{ .bytes = try self.files.read(self.gpa, self.sounds[at], .limited(file_table.file_limit)) };
    }

    /// Wait for every step, running waiting steps on this thread meanwhile.
    pub fn finish(self: *Load) void {
        while (!self.done()) {
            if (!self.pool.runOne()) {
                if (comptime threaded) std.Thread.yield() catch {};
            }
        }
    }

    /// Let go of everything it holds. Its steps not run are forgotten and
    /// the one running waited for.
    pub fn deinit(self: *Load) void {
        self.pool.forget(self);
        for (self.children) |held| self.pool.forget(held);
        while (!self.done()) {
            if (!self.pool.runOne()) {
                if (comptime threaded) std.Thread.yield() catch {};
            }
        }
        const gpa = self.gpa;
        for (self.children) |held| destroy(held);
        gpa.free(self.children);
        gpa.free(self.source);
        gpa.free(self.file);
        gpa.free(self.bytes);
        for (self.pictures) |held| gpa.free(held);
        gpa.free(self.pictures);
        for (self.decoded) |held| if (held) |picture| gpa.free(picture.pixels);
        gpa.free(self.decoded);
        for (self.sounds) |held| gpa.free(held);
        gpa.free(self.sounds);
        for (self.heard) |held| if (held) |sound| gpa.free(sound.bytes);
        gpa.free(self.heard);
        if (self.prepared) |*held| held.deinit();
        for (self.material_files) |file| {
            gpa.free(file.source);
            gpa.free(file.bytes);
        }
        gpa.free(self.material_files);
        var cached = self.cached_pictures.keyIterator();
        while (cached.next()) |key| gpa.free(key.*);
        self.cached_pictures.deinit(gpa);
        for (self.wants) |held| gpa.free(held.path);
        gpa.free(self.wants);
        for (self.ahead) |*held| if (held.*) |*ahead| ahead.deinit();
        gpa.free(self.ahead);
        var claimed = self.claimed.keyIterator();
        while (claimed.next()) |key| gpa.free(key.*);
        self.claimed.deinit(gpa);
        for (self.read_materials.items) |*held| held.deinit();
        self.read_materials.deinit(gpa);
        for (self.libraries) |*held| if (held.*) |*library| library.deinitContent(gpa);
        gpa.free(self.libraries);
        for (self.library_paths) |held| gpa.free(held);
        gpa.free(self.library_paths);
        if (self.uid_root) |held| gpa.free(held);
        if (self.uids) |held| Project.freeFound(gpa, held);
    }

    /// What it read ahead that is the app's, not a picture's: the
    /// animation files a scene names, and the project's `.uid` files.
    fn handRead(self: *Load, app: *App) void {
        for (self.children) |child| child.handRead(app);
        for (self.read_materials.items) |held| app.materials.keepAhead(app.gpa, held);
        self.read_materials.clearRetainingCapacity();
        if (self.uids) |found| app.project.adoptScan(found) catch {};
        for (self.library_paths, self.libraries) |path, *held| if (held.*) |*library| {
            const canonical = app.project.canonical(app.gpa, path) catch continue;
            defer app.gpa.free(canonical);
            // As `Libraries.load` would have read it: its UUID learned.
            if (Project.isProjectPath(canonical)) _ = app.project.uidOf(canonical) catch {};
            app.animation_libraries.adoptRead(app.gpa, canonical, library) catch {};
        };
    }

    /// What it and every load under it read ahead, handed to `held` for
    /// whoever loads the pictures.
    fn handAhead(self: *Load, held: *assets) void {
        for (self.children) |child| child.handAhead(held);
        for (self.ahead) |*slot| if (slot.*) |ahead| {
            held.keepAhead(ahead);
            slot.* = null;
        };
    }
};

fn destroy(load: *Load) void {
    const gpa = load.gpa;
    load.deinit();
    gpa.destroy(load);
}

/// Every file reading in the background, and the threads that read them.
pub const Loads = struct {
    list: std.ArrayList(*Load) = .empty,
    pool: ?*Pool = null,

    /// Every load let go of, done or not, and the threads stopped.
    pub fn deinit(self: *Loads, gpa: Allocator) void {
        // Each load's steps forgotten, and those running waited for, while
        // the pool is there to say which; then the threads stopped.
        while (self.list.pop()) |load| destroy(load);
        self.list.deinit(gpa);
        if (self.pool) |pool| {
            pool.deinit();
            poolAllocator(gpa).destroy(pool);
        }
        self.pool = null;
    }

    fn poolOf(self: *Loads, gpa: Allocator, io: std.Io) Allocator.Error!*Pool {
        if (self.pool) |held| return held;
        const allocator = poolAllocator(gpa);
        const pool = try allocator.create(Pool);
        pool.* = .{ .gpa = allocator, .io = io };
        self.pool = pool;
        return pool;
    }

    /// The load of the file at `source`, as `Project.canonical` spells it.
    pub fn of(self: *const Loads, source: []const u8) ?*Load {
        for (self.list.items) |load| if (std.mem.eql(u8, load.source, source)) return load;
        return null;
    }

    /// A few steps on this thread, where there are no loading threads: once
    /// a frame.
    pub fn work(self: *Loads) void {
        if (threaded) return;
        const pool = self.pool orelse return;
        for (0..steps_a_frame) |_| if (!pool.runOne()) return;
    }

    /// How many steps a page works a frame.
    const steps_a_frame = 4;

    /// A load let go of, whether it was taken or not.
    fn drop(self: *Loads, load: *Load) void {
        for (self.list.items, 0..) |held, at| {
            if (held != load) continue;
            _ = self.list.swapRemove(at);
            break;
        }
        destroy(load);
    }

    /// Every load at once: steps done and how many, and what one of them is
    /// on - what a window says while a scene opens and files are brought in.
    pub fn report(self: *const Loads, buffer: []u8) Report {
        var out: Report = .{ .current = buffer[0..0] };
        for (self.list.items) |load| {
            const counted = load.count();
            out.done += counted.done;
            out.total += counted.total;
            if (out.current.len == 0 and !load.done()) out.current = load.current(buffer);
        }
        out.finished = out.done >= out.total;
        return out;
    }
};

/// Memory any thread can ask for, where there are threads; the app's own
/// where there are none.
fn poolAllocator(gpa: Allocator) Allocator {
    return if (threaded) std.heap.smp_allocator else gpa;
}

/// How far loading has got: see `App.loadReport`.
pub const Report = struct {
    done: u32 = 0,
    total: u32 = 0,
    /// What it is on, in words.
    current: []const u8,
    /// Got as far as it will: taking it waits for nothing.
    finished: bool = false,

    pub fn fraction(self: Report) f32 {
        if (self.total == 0) return 1;
        return @min(1, @as(f32, @floatFromInt(self.done)) / @as(f32, @floatFromInt(self.total)));
    }
};

/// Read a file beside the game in the background: see
/// `App.loadInBackground`. `error.NotAnAsset` for a file the engine does
/// not read by its ending.
pub fn start(app: *App, path: []const u8) !void {
    return startWithOptions(app, path, false, false);
}

pub fn startStreaming(app: *App, path: []const u8) !void {
    if (!models.isModel(path)) return error.NotAnAsset;
    return startWithOptions(app, path, true, false);
}

/// The scene at `path` read in the background for the models it names
/// alone - each a load of its own, its meshes and pictures steps on
/// whichever loading thread is free - which a load of the scene then takes
/// as made: the same models, read side by side rather than one after
/// another. Its pictures are decoded ahead and its materials' read, each
/// made when the scene asks for it as it says, and its animation files and
/// the project's `.uid` files read; its sounds are the scene's to read.
pub fn startModels(app: *App, path: []const u8) !void {
    return startWithOptions(app, path, false, true);
}

fn startWithOptions(app: *App, path: []const u8, streaming: bool, models_only: bool) !void {
    if (app.io == null) return error.NoIo;
    const gpa = poolAllocator(app.gpa);
    const source = try app.project.canonical(gpa, path);
    errdefer gpa.free(source);
    const kind = kindOf(source) orelse return error.NotAnAsset;
    if (isRead(app, kind, source) or app.loads.of(source) != null) {
        gpa.free(source);
        return;
    }
    const model = models.isModel(source);
    const readable = if (model) try models.readablePath(gpa, source) else try gpa.dupe(u8, source);
    defer gpa.free(readable);
    // A `res://` path `files` reads under the root or out of the pack; any
    // other is the system's.
    const file = if (std.mem.startsWith(u8, readable, Project.scheme)) try gpa.dupe(u8, readable) else try app.project.osPath(gpa, readable);
    errdefer gpa.free(file);
    const pool = try app.loads.poolOf(app.gpa, app.io.?);
    pool.start();
    const load = try gpa.create(Load);
    errdefer gpa.destroy(load);
    load.* = .{ .gpa = gpa, .pool = pool, .kind = kind, .model = model, .source = source, .file = file, .files = app.project.files(), .streaming = streaming, .models_only = models_only, .chain_cache = app.assets.texture_cache, .recipes = app.assets.recipeBase() };
    // A scene's load looks through the project's `.uid` files where the
    // game's thread has not, which a scene naming its files by them does as
    // it opens.
    if (kind == .scene and !model and !app.project.scanned and app.project.pack == null and app.project.io != null)
        load.uid_root = gpa.dupe(u8, app.project.root) catch null;
    errdefer if (load.uid_root) |held| gpa.free(held);
    errdefer {
        var cached = load.cached_pictures.keyIterator();
        while (cached.next()) |key| gpa.free(key.*);
        load.cached_pictures.deinit(gpa);
    }
    if (streaming) {
        var textures = app.assets.textures.iterator();
        while (textures.next()) |texture| {
            if (texture.value.source.len == 0 or load.cached_pictures.contains(texture.value.source)) continue;
            const key = try gpa.dupe(u8, texture.value.source);
            errdefer gpa.free(key);
            try load.cached_pictures.put(gpa, key, {});
        }
    }
    try app.loads.list.append(app.gpa, load);
    errdefer _ = app.loads.list.pop();
    try pool.push(.{ .load = load, .kind = .read });
}

/// A cached texture may have been evicted while a worker parsed the model.
/// Requeue just that missing picture; never decode or wait on the frame thread.
pub fn refreshStreamingTextures(app: *App, path: []const u8) !bool {
    const load = app.loads.of(path) orelse return true;
    if (!load.done()) return false;
    if (load.failure != null) return true;
    var queued = false;
    for (load.pictures, load.decoded, 0..) |source, decoded, at| {
        if (decoded != null or app.assets.findTexture(source) != null) continue;
        load.expect(1);
        load.pool.push(.{ .load = load, .kind = .picture, .index = @intCast(at) }) catch |err| {
            _ = load.pending.fetchSub(1, .acq_rel);
            return err;
        };
        queued = true;
    }
    return !queued;
}

/// Never waits or decodes on the game thread. One new texture (with GPU
/// mipmaps), or one <=12k-vertex model, is adopted per call. The caller
/// controls the time/operation budget and retains dependencies until eviction.
pub fn commitStreaming(app: *App, path: []const u8) !bool {
    const load = app.loads.of(path) orelse return app.scenes.find(path) != null;
    if (!load.done()) return false;
    if (load.failure) |err| {
        app.loads.drop(load);
        return err;
    }
    while (load.stream_picture < load.decoded.len) {
        const at = load.stream_picture;
        load.stream_picture += 1;
        const picture = load.decoded[at] orelse continue;
        if (app.assets.findTexture(load.pictures[at]) != null) continue;
        if (picture.width > 1024 or picture.height > 1024) return error.StreamTextureTooLarge;
        _ = try app.assets.adoptTexture(load.pictures[at], picture.width, picture.height, picture.pixels, .{ .mips = true, .wrap = .repeat, .uid = picture.uid });
        return false;
    }
    defer app.loads.drop(load);
    for (load.material_files) |file| {
        if (app.materials.find(file.source) == null) _ = try app.materials.adoptFile(app, file.source, file.bytes);
    }
    _ = try models.take(app, path, &load.prepared.?);
    return true;
}

/// Discard only completed work: no joining a worker in an interactive frame.
pub fn discardStreaming(app: *App, path: []const u8) bool {
    const load = app.loads.of(path) orelse return true;
    if (!load.done()) return false;
    app.loads.drop(load);
    return true;
}

/// How far the file at `path` has got, from nought to one: one once it is
/// read, in the background or not, and nought while nothing is reading it.
pub fn progress(app: *App, path: []const u8) f32 {
    const named = app.project.canonical(app.gpa, path) catch return 0;
    defer app.gpa.free(named);
    if (kindOf(named)) |kind| if (isRead(app, kind, named)) return 1;
    const load = app.loads.of(named) orelse return 0;
    // One only once it can be taken without a wait.
    return if (load.done()) 1 else @min(load.progress(), 0.99);
}

/// How far the file at `path` has got, and what it is on, in words in
/// `buffer`; null while nothing is reading it.
pub fn report(app: *App, path: []const u8, buffer: []u8) ?Report {
    const named = app.project.canonical(app.gpa, path) catch return null;
    defer app.gpa.free(named);
    const load = app.loads.of(named) orelse return null;
    const counted = load.count();
    return .{ .done = counted.done, .total = counted.total, .current = load.current(buffer), .finished = load.done() };
}

/// Where a file is in `start`: `done` once it is read - in the background or
/// not - `failed` for a load that did not read, which says why when it is
/// taken, and `none` when nothing is reading it.
pub const LoadStatus = enum { none, loading, done, failed };

pub fn status(app: *App, path: []const u8) LoadStatus {
    const named = app.project.canonical(app.gpa, path) catch return .none;
    defer app.gpa.free(named);
    if (kindOf(named)) |kind| if (isRead(app, kind, named)) return .done;
    const load = app.loads.of(named) orelse return .none;
    if (!load.done()) return .loading;
    return if (load.failure != null) .failed else .done;
}

/// Wait for the background load of `path`, if there is one, and make what
/// it read what it is: the next load of the file finds it. What went wrong
/// is its error. Nothing when nothing is reading it.
pub fn finish(app: *App, path: []const u8) !void {
    if (app.loads.list.items.len == 0) return;
    const named = try app.project.canonical(app.gpa, path);
    defer app.gpa.free(named);
    if (app.loads.of(named)) |load| try take(app, load);
}

/// What a file is to `start`: what its ending says, and a scene for a
/// `.json`, which is the one a game loads.
fn kindOf(path: []const u8) ?AssetKind {
    if (AssetKind.ofPath(path)) |kind| return kind;
    return if (std.ascii.endsWithIgnoreCase(path, ".json")) .scene else null;
}

/// Whether the file at `path`, of `kind`, is read into its table.
fn isRead(app: *App, kind: AssetKind, path: []const u8) bool {
    return switch (kind) {
        inline else => |k| app.findAsset(k.Handle(), path) != null,
    };
}

/// What a load read, once it is done - waited for, if it is not - made what
/// it is: the models scenes, the pictures textures, the sounds clips, the
/// scene a scene. The engine's other files are read again by their own
/// loads, which is quick. The load is let go of either way. A file that did
/// not read is its error.
fn take(app: *App, load: *Load) !void {
    defer app.loads.drop(load);
    load.finish();
    load.handAhead(&app.assets);
    load.handRead(app);
    try made(app, load);
}

const Budget = models.Budget;

/// Take a load that is read, a few steps a frame: see `App.finishLoadStep`.
/// True once everything it read is taken.
pub fn finishStep(app: *App, path: []const u8, budget_ns: i96) !bool {
    if (app.loads.list.items.len == 0) return true;
    const named = try app.project.canonical(app.gpa, path);
    defer app.gpa.free(named);
    const load = app.loads.of(named) orelse return true;
    const io = app.io orelse {
        try take(app, load);
        return true;
    };
    // Its threads are still reading: nothing is waited for.
    if (!load.done()) return false;
    const budget: Budget = .{ .io = io, .began = std.Io.Timestamp.now(io, .awake), .ns = budget_ns };
    const finished = sliced(app, load, budget) catch |err| {
        app.loads.drop(load);
        return err;
    };
    if (finished) app.loads.drop(load);
    return finished;
}

fn sliced(app: *App, load: *Load, budget: Budget) !bool {
    // What it makes is put in the GPU's buffers as it is made: not by the
    // first frame that draws it, which would make them all at once.
    app.meshes.eager_upload = true;
    defer app.meshes.eager_upload = false;
    if (!load.slice_handed) {
        load.finish();
        load.handAhead(&app.assets);
        load.handRead(app);
        load.slice_handed = true;
    }
    while (load.slice_child < load.children.len) {
        // A model that does not read is left for the scene to say. One that
        // is large is taken a piece at a time, as far as the budget goes.
        const finished = madeOwn(app, load.children[load.slice_child], budget) catch true;
        if (!finished) return false;
        load.slice_child += 1;
        if (budget.spent()) return false;
    }
    return try madeOwn(app, load, budget);
}

fn made(app: *App, load: *Load) !void {
    for (load.children) |child| {
        // A model that does not read is left for the scene to say, as it
        // would have been read then anyway.
        made(app, child) catch {};
    }
    _ = try madeOwn(app, load, null);
}

/// What the load itself read made what it is, as far as `budget` goes:
/// false where it is not all taken yet.
fn madeOwn(app: *App, load: *Load, budget: ?Budget) !bool {
    if (load.failure) |err| return err;
    if (load.model) {
        if (app.scenes.find(load.source) == null) {
            const handle = try models.takeStep(app, load.source, &load.prepared.?, budget);
            if (handle == null) return false;
        }
        return true;
    }
    while (load.slice_picture < load.decoded.len) {
        const at = load.slice_picture;
        load.slice_picture += 1;
        const picture = load.decoded[at] orelse continue;
        const source = if (load.kind == .texture) load.source else load.pictures[at];
        if (app.assets.findTexture(source) != null) continue;
        _ = app.assets.adoptTexture(source, picture.width, picture.height, picture.pixels, .{ .uid = picture.uid }) catch |err|
            log.warn("the picture {s} did not reach the GPU: {t}", .{ source, err });
        if (budget) |held| if (held.spent()) return false;
    }
    while (load.slice_sound < load.heard.len) {
        const at = load.slice_sound;
        load.slice_sound += 1;
        const sound = load.heard[at] orelse continue;
        const source = load.sounds[at];
        if (app.audio.find(source) != null) continue;
        _ = app.audio.adopt(app, source, sound.bytes) catch |err|
            log.warn("the sound {s} was not taken: {t}", .{ source, err });
        if (budget) |held| if (held.spent()) return false;
    }
    switch (load.kind) {
        .scene => if (app.scenes.find(load.source) == null) {
            _ = try app.scenes.add(app.gpa, load.source, load.bytes);
        },
        .audio => if (app.audio.find(load.source) == null) {
            _ = try app.audio.adopt(app, load.source, load.bytes);
        },
        .font => if (app.assets.findFont(load.source) == null) {
            _ = try app.assets.adoptFont(load.source, load.bytes, .{});
        },
        else => {},
    }
    return true;
}
