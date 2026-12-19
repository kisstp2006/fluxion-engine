// SPDX-License-Identifier: MIT OR Apache-2.0

//! The game's shaders compiled before they are drawn, on every core at
//! once: a start with no shader cache compiles what it will draw here, where
//! a loading screen can say how far it has got and what it is on, rather
//! than one stage at a time on the frames that first draw each - which is
//! minutes of a frozen window.
//!
//! What is compiled is each shader - the engine's own, one for each shading
//! program, and the project's `.shader3d` files - as each variant the frame
//! asks for (lit, caster, geometry, motion, and the solid caster of the
//! engine's own), bent by a skeleton or not. Each is made into HLSL and
//! compiled with `rhi.HlslPrecompiler`, and kept in the shader cache the
//! device reads: when the device makes a shader, its stages are there. Where
//! the device does not use HLSL there is nothing to compile ahead: the status
//! is `.done` at once, with nothing in it.
//!
//! ```zig
//! if (!app.shaderCacheReady(.{})) {
//!     try app.warmShaders(.{});
//!     // each frame, behind the loading screen:
//!     bar.value = app.shaderWarmProgress() * 100;
//!     label.text = app.shaderWarmWhat();            // "openpbr, lit, bent by a skeleton"
//!     if (app.shaderWarmStatus() == .done) app.finishShaderWarm();
//! }
//! ```
//!
//! When it has gone through all of them, a marker is left in the cache
//! folder: `shaderCacheReady` is whether it is there for these shaders, which
//! it asks without compiling anything. An export bakes a folder of its own the
//! same way (`--bake-shaders`), and ships it beside the game: see
//! `render/shader_cache.zig`.

const std = @import("std");
const builtin = @import("builtin");
const Allocator = std.mem.Allocator;
const testing = std.testing;

const rhi = @import("fluxion_rhi");

const App = @import("../App.zig");
const Project = @import("../project/Project.zig");
const file_table = @import("../assets/file_table.zig");
const shader3d = @import("shader3d.zig");
const shading = @import("shading.zig");
const engine_version = @import("../app/version.zig");
const shader_cache = @import("shader_cache.zig");

const log = std.log.scoped(.fluxion_engine);

/// Whether there are threads to compile on.
pub const threaded = !builtin.single_threaded and !builtin.target.cpu.arch.isWasm();

/// The most threads there are, whatever the machine has.
pub const most_threads = 16;

/// Which shading programs the engine's own shader is compiled for.
pub const Programs = enum {
    /// The project's default shading, and those of the materials made so
    /// far: what a game that has not loaded its scenes yet knows of.
    used,
    /// Those the project's files say: its default shading, and each its
    /// material files and its models' imports name. What an export bakes,
    /// with no scene loaded to say.
    project,
    /// Every one.
    all,
};

/// How a shader warm-up is set up: see `App.warmShaders`.
pub const Options = struct {
    /// Threads to compile on; nought is one fewer than the cores.
    threads: u32 = 0,
    programs: Programs = .project,
    /// The project's own `.shader3d` files, found in it - in its folder, or
    /// its pack - and not only those loaded.
    custom_shaders: bool = true,
    /// Each variant bent by a skeleton as well.
    skinned: bool = true,
    /// The outline variant, for the shadings that outline.
    outline: bool = false,
    /// The debug views' variant: what the editor shows, and a game does not.
    debug_views: bool = false,
    /// The sources the shader cache kept with no bytecode beside them - the
    /// engine's own passes as a run before made them, or as an export
    /// shipped them - compiled too.
    kept_sources: bool = true,
};

/// Where a shader warm-up is: see `App.shaderWarmStatus`.
pub const Status = enum {
    /// Nothing started.
    none,
    /// Compiling, on threads of its own.
    working,
    /// All gone through, or nothing to go through.
    done,
};

/// How a warm-up has got on: see `App.shaderWarmReport`.
pub const Report = struct {
    status: Status = .none,
    /// Variants gone through, of how many.
    done: u32 = 0,
    total: u32 = 0,
    /// Stages compiled now, and stages the cache had.
    compiled: u32 = 0,
    cached: u32 = 0,
    /// Variants that did not compile.
    failed: u32 = 0,
    /// Whether this device has anything to compile ahead.
    supported: bool = false,
    /// What it is on, in words.
    current: []const u8 = "",

    pub fn fraction(self: Report) f32 {
        if (self.total == 0) return 1;
        return @min(1, @as(f32, @floatFromInt(self.done)) / @as(f32, @floatFromInt(self.total)));
    }
};

const Item = struct {
    /// Which shader text, and which of its names - or, for a source the
    /// cache kept, which of those.
    text: u32,
    /// A kept source rather than a shader: `text` is in `Plan.raws`.
    raw: bool = false,
    variant: shader3d.Variant,
    skinned: bool,
    which: shading.Program,
};

/// What there is to compile.
const Plan = struct {
    gpa: Allocator,
    texts: std.ArrayList([]u8) = .empty,
    names: std.ArrayList([]u8) = .empty,
    items: std.ArrayList(Item) = .empty,
    /// The sources the cache kept whose bytecode is missing: the engine's
    /// own passes - its effects, sky, fog, interface - as they were made
    /// on a run before, or on the machine that made the game.
    raws: []shader_cache.Folder.Missing = &.{},
    /// How they are compiled: what the cache keeps them under.
    optimization: rhi.HlslOptimization = .full,

    fn deinit(self: *Plan) void {
        for (self.raws) |held| held.deinit(self.gpa);
        self.gpa.free(self.raws);
        for (self.texts.items) |held| self.gpa.free(held);
        for (self.names.items) |held| self.gpa.free(held);
        self.texts.deinit(self.gpa);
        self.names.deinit(self.gpa);
        self.items.deinit(self.gpa);
    }

    /// A text, kept once whatever number of times it is added.
    fn addText(self: *Plan, text: []const u8, name: []const u8) Allocator.Error!?u32 {
        for (self.texts.items) |held| if (std.mem.eql(u8, held, text)) return null;
        const own_text = try self.gpa.dupe(u8, text);
        errdefer self.gpa.free(own_text);
        const own_name = try self.gpa.dupe(u8, name);
        errdefer self.gpa.free(own_name);
        try self.texts.append(self.gpa, own_text);
        errdefer _ = self.texts.pop();
        try self.names.append(self.gpa, own_name);
        return @intCast(self.texts.items.len - 1);
    }

    fn addVariants(self: *Plan, text_at: u32, programs: *const [shading.program_count]bool, options: Options) Allocator.Error!void {
        var buffer: [7]shader3d.Variant = undefined;
        const variants = shader3d.variantsOf(self.texts.items[text_at], options.outline, options.debug_views, &buffer);
        for (programs, 0..) |wanted, number| {
            if (!wanted) continue;
            const which: shading.Program = @enumFromInt(number);
            for (variants) |variant| {
                try self.items.append(self.gpa, .{ .text = text_at, .variant = variant, .skinned = false, .which = which });
                if (options.skinned) try self.items.append(self.gpa, .{ .text = text_at, .variant = variant, .skinned = true, .which = which });
            }
        }
    }
};

/// The programs a plan compiles the engine's shader for.
fn programsOf(app: *App, wanted: Programs) [shading.program_count]bool {
    var out: [shading.program_count]bool = @splat(wanted == .all);
    if (wanted == .all) return out;
    // PBR always: the engine's own shader is made for it as the 3D layer
    // starts, and every shader file is compiled for it as it is loaded.
    markShading(&out, .pbr);
    markShading(&out, app.defaultShading());
    if (wanted == .project) {
        projectPrograms(app, &out) catch |err| {
            log.warn("the project's shadings were not read, and every one is compiled: {t}", .{err});
            out = @splat(true);
        };
        return out;
    }
    var it = app.materials.table.iterator();
    while (it.next()) |entry| {
        const look = entry.value.material;
        out[@intFromEnum(shading.modelOf(look.shading).program(look))] = true;
    }
    return out;
}

/// The programs a surface of `which` shading can be drawn with: OpenPBR's
/// whole one and its lean one, which a plain material goes by.
fn markShading(out: *[shading.program_count]bool, which: shading.Shading) void {
    switch (which) {
        .pbr => out[@intFromEnum(shading.Program.pbr)] = true,
        .toon => out[@intFromEnum(shading.Program.toon)] = true,
        .openpbr => {
            out[@intFromEnum(shading.Program.openpbr)] = true;
            out[@intFromEnum(shading.Program.openpbr_lean)] = true;
        },
    }
}

/// Every shading the project's material files and models' imports name -
/// `"shading": "toon"` and the like - and PBR for a material file that names
/// none, which is what it is drawn as then.
fn projectPrograms(app: *App, out: *[shading.program_count]bool) !void {
    const gpa = warmAllocator(app);
    var paths: std.ArrayList([]u8) = .empty;
    defer {
        for (paths.items) |held| gpa.free(held);
        paths.deinit(gpa);
    }
    try projectFiles(app, gpa, &.{ ".mat3d", ".import" }, &paths);
    const files = app.project.files();
    for (paths.items) |path| {
        const text = files.read(gpa, path, .limited(file_table.file_limit)) catch continue;
        defer gpa.free(text);
        if (shadingsIn(text, out, app.defaultShading()) == 0 and std.mem.endsWith(u8, path, ".mat3d")) markShading(out, .pbr);
    }
}

/// Mark each shading `"shading": "..."` names in `text`; `project` is
/// `default`. How many it named.
fn shadingsIn(text: []const u8, out: *[shading.program_count]bool, default: shading.Shading) usize {
    var named: usize = 0;
    var at: usize = 0;
    while (std.mem.findPos(u8, text, at, "\"shading\"")) |found| {
        at = found + "\"shading\"".len;
        const rest = std.mem.trimStart(u8, text[at..], " \t\r\n:");
        if (rest.len == 0 or rest[0] != '"') continue;
        const close = std.mem.findScalar(u8, rest[1..], '"') orelse continue;
        const word = rest[1 .. 1 + close];
        named += 1;
        if (std.mem.eql(u8, word, "project")) {
            markShading(out, default);
        } else if (std.meta.stringToEnum(shading.Shading, word)) |which| markShading(out, which);
    }
    return named;
}

fn plan(app: *App, gpa: Allocator, options: Options) !Plan {
    var out: Plan = .{ .gpa = gpa, .optimization = app.hlslOptimization() };
    errdefer out.deinit();
    const programs = programsOf(app, options.programs);
    if (try out.addText(shader3d.plain, "the engine's own")) |at| try out.addVariants(at, &programs, options);

    // Those loaded.
    var it = app.shaders.table.iterator();
    while (it.next()) |entry| {
        const held = entry.value;
        if (!std.mem.endsWith(u8, held.source, shader3d.extension)) continue;
        if (try out.addText(held.text, held.source)) |at| try out.addVariants(at, &programs, options);
    }
    // Those in the project.
    if (options.custom_shaders) try projectShaders(app, &out, &programs, options);
    // And the sources the cache kept that it has no bytecode for.
    if (options.kept_sources) if (app.shader_cache) |*folder| {
        out.raws = try folder.missingSources(gpa, out.optimization);
        for (out.raws, 0..) |_, at| try out.items.append(gpa, .{ .text = @intCast(at), .raw = true, .variant = .lit, .skinned = false, .which = .pbr });
    };
    return out;
}

/// The project's `.shader3d` files, in its pack or its folder, each read.
fn projectShaders(app: *App, out: *Plan, programs: *const [shading.program_count]bool, options: Options) !void {
    const gpa = out.gpa;
    var paths: std.ArrayList([]u8) = .empty;
    defer {
        for (paths.items) |held| gpa.free(held);
        paths.deinit(gpa);
    }
    try projectFiles(app, gpa, &.{shader3d.extension}, &paths);
    const files = app.project.files();
    for (paths.items) |path| {
        const text = files.read(gpa, path, .limited(file_table.file_limit)) catch |err| {
            log.warn("the shader {s} was not read to be compiled ahead: {t}", .{ path, err });
            continue;
        };
        defer gpa.free(text);
        if (try out.addText(text, path)) |at| try out.addVariants(at, programs, options);
    }
}

/// The `res://` paths of the project's files that end in one of `endings`,
/// in its pack or under its folder - the folders whose names start with a
/// dot, and the build's, passed over.
fn projectFiles(app: *App, gpa: Allocator, endings: []const []const u8, paths: *std.ArrayList([]u8)) !void {
    if (app.project.pack) |pack| {
        for (pack.entries()) |entry| {
            if (!endsWithAny(entry.path, endings)) continue;
            try paths.append(gpa, try std.mem.concat(gpa, u8, &.{ Project.scheme, entry.path }));
        }
        return;
    }
    const io = app.io orelse return;
    var root = std.Io.Dir.cwd().openDir(io, app.project.root, .{ .iterate = true }) catch return;
    defer root.close(io);
    var walker = try root.walkSelectively(gpa);
    defer walker.deinit();
    while (try walker.next(io)) |entry| switch (entry.kind) {
        .directory => if (entry.basename.len > 0 and entry.basename[0] != '.' and !std.mem.eql(u8, entry.basename, "zig-out") and !std.mem.eql(u8, entry.basename, "zig-pkg"))
            try walker.enter(io, entry),
        .file => if (endsWithAny(entry.basename, endings)) {
            const relative = try gpa.dupe(u8, entry.path);
            defer gpa.free(relative);
            std.mem.replaceScalar(u8, relative, '\\', '/');
            try paths.append(gpa, try std.mem.concat(gpa, u8, &.{ Project.scheme, relative }));
        },
        else => {},
    };
}

fn endsWithAny(name: []const u8, endings: []const []const u8) bool {
    for (endings) |ending| if (std.mem.endsWith(u8, name, ending)) return true;
    return false;
}

/// What decides whether a folder has what this plan would put in it: the
/// engine's version, and each text, variant and shading.
fn tagOf(built: *const Plan) u64 {
    // Each item's own hash, summed: the same items in any order - a shader
    // loaded before the question or found in the project after - are the
    // same plan.
    var sum: u64 = 0;
    for (built.items.items) |item| {
        if (item.raw) continue;
        var hash: std.hash.Wyhash = .init(0x77a2);
        hash.update(built.texts.items[item.text]);
        hash.update(&[_]u8{ @intFromEnum(item.variant), @intFromBool(item.skinned), @intFromEnum(item.which) });
        sum +%= hash.final();
    }
    var whole: std.hash.Wyhash = .init(sum);
    whole.update(engine_version.text);
    whole.update(@tagName(built.optimization));
    return whole.final();
}

/// Whether the cache already holds what a warm-up with `options` would
/// compile: it has been gone through before, for these shaders. Compiles
/// nothing, and is quick - the shaders are read and no more.
pub fn isReady(app: *App, options: Options) bool {
    const folder = if (app.shader_cache) |*held| held else return true;
    if (!supported()) return true;
    var built = plan(app, warmAllocator(app), options) catch return false;
    defer built.deinit();
    return built.raws.len == 0 and folder.hasMarker(tagOf(&built));
}

/// Whether this build and this machine can compile ahead at all.
fn supported() bool {
    return threaded and builtin.target.os.tag == .windows;
}

/// Memory any thread can ask for, where there are threads; the app's own
/// where there are none.
fn warmAllocator(app: *App) Allocator {
    return if (threaded) std.heap.smp_allocator else app.gpa;
}

pub const Warm = struct {
    plan: ?Plan = null,
    tag: u64 = 0,
    precompiler: ?rhi.HlslPrecompiler = null,
    folder: ?*@import("shader_cache.zig").Folder = null,
    io: ?std.Io = null,

    next: std.atomic.Value(u32) = .init(0),
    done: std.atomic.Value(u32) = .init(0),
    compiled: std.atomic.Value(u32) = .init(0),
    cached: std.atomic.Value(u32) = .init(0),
    failed: std.atomic.Value(u32) = .init(0),
    /// Workers still going.
    live: std.atomic.Value(u32) = .init(0),
    started: bool = false,
    was_supported: bool = false,
    threads: [most_threads]?std.Thread = @splat(null),

    mutex: std.Io.Mutex = .init,
    current: [192]u8 = undefined,
    current_len: usize = 0,
    /// What `report` hands out: a copy, made under the lock.
    said: [192]u8 = undefined,

    pub fn deinit(self: *Warm) void {
        self.join();
        if (self.plan) |*held| held.deinit();
        self.plan = null;
    }

    /// Start compiling, on threads of its own, and return. A warm-up going on
    /// is let be.
    pub fn start(self: *Warm, app: *App, options: Options) !void {
        if (self.started and self.live.load(.acquire) > 0) return;
        self.deinit();
        self.* = .{};
        self.started = true;
        self.io = app.io;
        const folder = if (app.shader_cache) |*held| held else return;
        self.folder = folder;
        if (!supported()) return;
        var compiler = rhi.HlslPrecompiler.init(folder.cache()) orelse return;
        // As the device compiles, or what is compiled ahead is not what it reads.
        compiler.optimization = app.hlslOptimization();
        self.precompiler = compiler;
        self.was_supported = true;

        var built = try plan(app, warmAllocator(app), options);
        errdefer built.deinit();
        self.tag = tagOf(&built);
        self.plan = built;
        const total = built.items.items.len;
        if (total == 0) {
            folder.writeMarker(self.tag);
            return;
        }
        const cores = std.Thread.getCpuCount() catch 2;
        const wanted: usize = if (options.threads > 0) options.threads else @max(cores -| 1, 1);
        const count = @min(@min(wanted, most_threads), total);
        self.live.store(@intCast(count), .release);
        var spawned: u32 = 0;
        for (self.threads[0..count]) |*slot| {
            // A build with no threads has no `spawn` - nor gets this far.
            slot.* = if (threaded) std.Thread.spawn(.{}, work, .{self}) catch null else null;
            if (slot.* != null) spawned += 1;
        }
        // Workers that did not start leave their share to those that did; with
        // none, the warm-up is not done, and the draws compile as they always
        // did.
        if (spawned < count) _ = self.live.fetchSub(@intCast(count - spawned), .acq_rel);
        if (spawned == 0) {
            log.warn("no thread started to compile the shaders ahead", .{});
            self.live.store(0, .release);
            self.next.store(@intCast(total), .release);
        }
    }

    fn say(self: *Warm, item: Item) void {
        const io = self.io orelse return;
        const built = &(self.plan orelse return);
        self.mutex.lockUncancelable(io);
        defer self.mutex.unlock(io);
        if (item.raw) {
            const target = built.raws[item.text].target;
            const written = std.fmt.bufPrint(&self.current, "the engine's own: a {s} stage", .{if (std.mem.startsWith(u8, target, "vs")) "vertex" else "pixel"}) catch self.current[0..0];
            self.current_len = written.len;
            return;
        }
        const written = std.fmt.bufPrint(&self.current, "{s}: {s}, {s}{s}", .{
            built.names.items[item.text],
            shading.labelOf(item.which),
            @tagName(item.variant),
            if (item.skinned) ", bent by a skeleton" else "",
        }) catch self.current[0..0];
        self.current_len = written.len;
    }

    fn work(self: *Warm) void {
        const gpa = std.heap.smp_allocator;
        const built = &(self.plan.?);
        const compiler = self.precompiler.?;
        while (true) {
            const at = self.next.fetchAdd(1, .acq_rel);
            if (at >= built.items.items.len) break;
            const item = built.items.items[at];
            self.say(item);
            if (item.raw) {
                const held = built.raws[item.text];
                var log_words: std.Io.Writer.Allocating = .init(gpa);
                defer log_words.deinit();
                if (compiler.precompileFor(gpa, held.source, held.target, &log_words.writer)) |outcome| switch (outcome) {
                    .cached => _ = self.cached.fetchAdd(1, .acq_rel),
                    .compiled => _ = self.compiled.fetchAdd(1, .acq_rel),
                } else |_| {
                    _ = self.failed.fetchAdd(1, .acq_rel);
                }
                _ = self.done.fetchAdd(1, .acq_rel);
                continue;
            }
            if (shader3d.precompileVariant(gpa, compiler, built.texts.items[item.text], item.variant, item.skinned, item.which)) |made| {
                _ = self.compiled.fetchAdd(made.compiled, .acq_rel);
                _ = self.cached.fetchAdd(made.cached, .acq_rel);
            } else |_| {
                _ = self.failed.fetchAdd(1, .acq_rel);
            }
            _ = self.done.fetchAdd(1, .acq_rel);
        }
        // The last to finish leaves the marker.
        if (self.live.fetchSub(1, .acq_rel) == 1) {
            if (self.folder) |folder| folder.writeMarker(self.tag);
        }
    }

    /// Wait for the workers, and let go of them.
    pub fn join(self: *Warm) void {
        // A build with no threads started none, and has no `join` to wait in.
        if (!threaded) return;
        for (&self.threads) |*slot| if (slot.*) |thread| {
            thread.join();
            slot.* = null;
        };
    }

    pub fn status(self: *const Warm) Status {
        if (!self.started) return .none;
        return if (self.live.load(.acquire) > 0) .working else .done;
    }

    pub fn report(self: *Warm, buffer: []u8) Report {
        const total: u32 = if (self.plan) |held| @intCast(held.items.items.len) else 0;
        var out: Report = .{
            .status = self.status(),
            .done = @min(self.done.load(.acquire), total),
            .total = total,
            .compiled = self.compiled.load(.acquire),
            .cached = self.cached.load(.acquire),
            .failed = self.failed.load(.acquire),
            .supported = self.was_supported,
        };
        if (self.io) |io| if (out.status == .working) {
            self.mutex.lockUncancelable(io);
            defer self.mutex.unlock(io);
            const length = @min(self.current_len, buffer.len);
            @memcpy(buffer[0..length], self.current[0..length]);
            out.current = buffer[0..length];
        };
        return out;
    }
};

test "a plan of the engine's own shader has every variant of every program" {
    var built: Plan = .{ .gpa = testing.allocator };
    defer built.deinit();
    const at = (try built.addText(shader3d.plain, "the engine's own")).?;
    // The same text again is the same shader.
    try testing.expectEqual(@as(?u32, null), try built.addText(shader3d.plain, "again"));
    const programs: [shading.program_count]bool = @splat(true);
    try built.addVariants(at, &programs, .{});
    // lit, caster, geometry, motion and the solid caster, each bent or not.
    try testing.expectEqual(@as(usize, shading.program_count * 5 * 2), built.items.items.len);
    var straight: Plan = .{ .gpa = testing.allocator };
    defer straight.deinit();
    const only = (try straight.addText(shader3d.plain, "x")).?;
    try straight.addVariants(only, &programs, .{ .skinned = false });
    try testing.expectEqual(@as(usize, shading.program_count * 5), straight.items.items.len);
}

test "a plan's tag changes with what is in it" {
    var a: Plan = .{ .gpa = testing.allocator };
    defer a.deinit();
    var b: Plan = .{ .gpa = testing.allocator };
    defer b.deinit();
    const programs: [shading.program_count]bool = @splat(true);
    try a.addVariants((try a.addText(shader3d.plain, "x")).?, &programs, .{});
    try b.addVariants((try b.addText(shader3d.plain, "x")).?, &programs, .{});
    try testing.expectEqual(tagOf(&a), tagOf(&b));
    try b.addVariants((try b.addText("fragment { ALBEDO = vec3(1.0); }", "own")).?, &programs, .{});
    try testing.expect(tagOf(&a) != tagOf(&b));
}

test "the shadings a project's files name are the programs it is compiled for" {
    var out: [shading.program_count]bool = @splat(false);
    const text =
        \\{ "albedo": 1, "shading": "openpbr" }
        \\{ "shading" : "project" }
    ;
    try testing.expectEqual(@as(usize, 2), shadingsIn(text, &out, .toon));
    try testing.expect(out[@intFromEnum(shading.Program.openpbr)]);
    try testing.expect(out[@intFromEnum(shading.Program.openpbr_lean)]);
    try testing.expect(out[@intFromEnum(shading.Program.toon)]);
    try testing.expect(!out[@intFromEnum(shading.Program.pbr)]);
    try testing.expectEqual(@as(usize, 0), shadingsIn("{ \"albedo\": 1 }", &out, .pbr));
}

test "a plan's tag does not hang on the order its shaders were found in" {
    var a: Plan = .{ .gpa = testing.allocator };
    defer a.deinit();
    var b: Plan = .{ .gpa = testing.allocator };
    defer b.deinit();
    const programs: [shading.program_count]bool = @splat(true);
    const own = "fragment { ALBEDO = vec3(1.0); }";
    try a.addVariants((try a.addText(shader3d.plain, "x")).?, &programs, .{});
    try a.addVariants((try a.addText(own, "own")).?, &programs, .{});
    try b.addVariants((try b.addText(own, "own")).?, &programs, .{});
    try b.addVariants((try b.addText(shader3d.plain, "x")).?, &programs, .{});
    try testing.expectEqual(tagOf(&a), tagOf(&b));
}
