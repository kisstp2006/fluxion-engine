// SPDX-License-Identifier: BSD-1-Clause

//! The program a game is shipped as. The editor's export takes a copy of it
//! for each platform, named after the game, and puts the game's pack beside
//! it: see the engine's `pack_locator.zig`.
//!
//! It opens the pack it finds, and in it the project, as the game opened in
//! the editor: its boot splash, its autoloads, its main scene, its scripts
//! running. Its log goes to standard error, and to `logs/game.log` in the
//! player's folder for the game - where a player finds it to send, from a
//! program with no console.
//!
//! ```bash
//! game                        # Game.fxpack beside it
//! game --pack other.fxpack    # that pack instead
//! game --root my-game         # a project's folder, no pack: a quick look
//! game --frames 300 --capture shot.png
//! ```
//!
//! Built as `fluxion-server` it is a dedicated server's build: no window and
//! no sound, frames held to 128 a second, the game told so
//! (`app.isServerBuild`) - its scripts for the server's build alone run,
//! its players' alone do not - and its console the terminal it was started
//! in: each line typed there is the game's (`app.terminalLines`), and what
//! the game says to it is written there (`app.printTerminal`). Its log goes
//! to standard error as the game's does.
//!
//! ```bash
//! game-server --pack Game.fxpack +map de_dust2
//! ```
//!
//! In a browser it is a WebAssembly module the page drives: `init` once,
//! `frame` once an animation frame until it answers false, then `deinit`.
//! Its command line and the page's address come in as WASI's arguments and
//! environment: see the web template's `fluxion.js`.
//!
//! This file is under the BSD 1-Clause licence, and so is the program built
//! from it: a game shipped with it owes nobody a notice for it. The engine
//! and the libraries built into it are under their own - the export writes
//! theirs beside the game, in `LICENSES.txt`.

const std = @import("std");
const builtin = @import("builtin");

const fx = @import("fluxion_engine");
const App = fx.App;
const shipped = fx.shipped;

const log = std.log.scoped(.game);
/// Whether this is `fluxion-server`: see the build.
const server = @import("runtime_options").server;
const android = builtin.target.abi.isAndroid();
const web = builtin.target.cpu.arch.isWasm();

pub const std_options: std.Options = .{ .logFn = logFn };

const Flags = struct {
    app: App.Flags = .{},
    /// `--pack game.fxpack`: this pack, instead of the one the program
    /// looks for.
    pack: ?[]const u8 = null,
    /// `--bake-shaders <folder>`: no game, no window - every shader the game
    /// can draw compiled, on every core, into this folder, which an export
    /// ships beside the game. See `render/shader_warm.zig`.
    bake_shaders: ?[]const u8 = null,
    /// `--bake-threads 8`: the threads it compiles on; one fewer than the
    /// cores without.
    bake_threads: ?u32 = null,
};

pub fn main(init: std.process.Init) !void {
    const arguments = try init.minimal.args.toSlice(init.arena.allocator());
    // A flag nobody here knows - a launcher's own, the game's - is passed
    // over, and the game reads its own with `app.commandArgument`. One of
    // the engine's with a wrong value leaves the game to start with none,
    // rather than not at all.
    const flags = App.parseKnownFlags(Flags, arguments) catch |err| blk: {
        log.warn("the command line was passed over: {t}", .{err});
        break :blk Flags{};
    };
    // What went wrong is in the log already.
    run(init.gpa, init.io, flags, arguments) catch std.process.exit(1);
}

/// What the platform's activity runs, on a thread of its own: Android has
/// no `main`.
fn fluxionMain() callconv(.c) void {
    const gpa = std.heap.c_allocator;
    var threaded: std.Io.Threaded = .init(gpa, .{});
    defer threaded.deinit();
    run(gpa, threaded.io(), .{}, &.{}) catch {};
}

comptime {
    if (android) @export(&fluxionMain, .{ .name = "fluxionMain" });
    if (web) {
        @export(&page.init, .{ .name = "init" });
        @export(&page.frame, .{ .name = "frame" });
        @export(&page.deinit, .{ .name = "deinit" });
    }
}

/// What a page calls: the game made, a frame of it, and the game let go of.
const page = struct {
    var threaded: std.Io.Threaded = .init_single_threaded;
    var app: ?*App = null;

    // The C library's: the decoders' memory comes from it too.
    const gpa = std.heap.c_allocator;

    fn init() callconv(.c) bool {
        const arguments = wasiStrings(.args) catch return false;
        const address = wasiStrings(.environ) catch return false;
        const flags = App.parseKnownFlags(Flags, arguments) catch |err| blk: {
            log.warn("the command line was passed over: {t}", .{err});
            break :blk Flags{};
        };
        app = start(gpa, threaded.io(), flags, arguments, address) catch return false;
        return true;
    }

    fn frame() callconv(.c) bool {
        const game = app orelse return false;
        return game.step() catch |err| {
            tell(game, err);
            return false;
        };
    }

    fn deinit() callconv(.c) void {
        const game = app orelse return;
        game.stop() catch |err| tell(game, err);
        journal.close();
        game.destroy();
        app = null;
    }

    /// WASI's arguments or environment, for as long as the program runs.
    fn wasiStrings(comptime which: enum { args, environ }) ![]const []const u8 {
        const wasi = std.os.wasi;
        var count: usize = 0;
        var size: usize = 0;
        const sizes = if (which == .args) wasi.args_sizes_get(&count, &size) else wasi.environ_sizes_get(&count, &size);
        if (sizes != .SUCCESS) return error.Unexpected;
        const pointers = try gpa.alloc([*:0]u8, count);
        const bytes = try gpa.alloc(u8, size);
        const got = if (which == .args) wasi.args_get(pointers.ptr, bytes.ptr) else wasi.environ_get(pointers.ptr, bytes.ptr);
        if (got != .SUCCESS) return error.Unexpected;
        const strings = try gpa.alloc([]const u8, count);
        for (strings, pointers) |*string, pointer| string.* = std.mem.span(pointer);
        return strings;
    }
};

/// The game, until it ends. What goes wrong is logged.
fn run(gpa: std.mem.Allocator, io: std.Io, flags: Flags, arguments: []const []const u8) !void {
    if (flags.bake_shaders != null) return bake(gpa, io, flags);
    const app = try start(gpa, io, flags, arguments, &.{});
    defer {
        journal.close();
        app.destroy();
    }
    while (app.step() catch |err| return failed(app, err)) {}
    if (flags.app.capture) |path| {
        if (app.saveCapture(path)) |_| log.info("wrote {s}", .{path}) else |err| log.err("{s} was not written: {t}", .{ path, err });
    }
    app.stop() catch |err| return failed(app, err);
}

/// Every shader of the game compiled into a folder: what `--bake-shaders`
/// asks. The game is not played and nothing is drawn; its project is opened
/// for the shaders in it and for the engine's own, which are compiled for
/// every shading, bent by a skeleton or not.
fn bake(gpa: std.mem.Allocator, io: std.Io, flags: Flags) !void {
    const pack: ?fx.vfs.Pack = if (flags.app.root != null and flags.pack == null) null else shipped.openPack(gpa, io, flags.pack) catch |err| {
        log.err("the game's pack did not open: {t}", .{err});
        return err;
    };
    var options = flags.app.apply(.{});
    options.io = io;
    options.pack = pack;
    options.open_project = true;
    options.headless = true;
    options.shader_cache = flags.bake_shaders.?;
    const app = App.create(gpa, options) catch |err| {
        log.err("the project did not open to bake its shaders: {t}", .{err});
        return err;
    };
    defer app.destroy();
    app.warmShaders(.{ .programs = .project, .threads = flags.bake_threads orelse 0 }) catch |err| {
        log.err("the shaders could not be compiled: {t}", .{err});
        return err;
    };
    var words: [192]u8 = undefined;
    var shown: u32 = 0;
    while (app.shaderWarmStatus() == .working) {
        io.sleep(.fromMilliseconds(250), .awake) catch {};
        const report = app.shaderWarmReport(&words);
        // A line a few seconds, not a flood.
        if (report.done != shown and (report.done == report.total or report.done >= shown + 4)) {
            shown = report.done;
            log.info("shaders {d}/{d}: {s}", .{ report.done, report.total, report.current });
        }
    }
    app.finishShaderWarm();
    const report = app.shaderWarmReport(&words);
    if (!report.supported) log.warn("this machine has no HLSL compiler: nothing was baked", .{});
    log.info("baked {d} variants: {d} stages compiled, {d} already in the folder, {d} variants did not compile", .{ report.total, report.compiled, report.cached, report.failed });
}

/// The game made and started: its pack opened, its project, its scripts and
/// its first scene. `address` is the page's, as `name=value`, in a browser.
fn start(gpa: std.mem.Allocator, io: std.Io, flags: Flags, arguments: []const []const u8, address: []const []const u8) !*App {
    // A project's folder when one is named, and no pack is: a game looked at
    // without exporting it.
    const pack: ?fx.vfs.Pack = if (flags.app.root != null and flags.pack == null) null else pack: {
        break :pack shipped.openPack(gpa, io, flags.pack) catch |err| {
            switch (err) {
                error.NoGame => log.err("there is no game here: no pack beside this program", .{}),
                else => log.err("the game's pack did not open: {t}", .{err}),
            }
            return err;
        };
    };

    var options = flags.app.apply(.{});
    // Android has OpenGL ES and Vulkan, and the engine draws with Vulkan. A
    // page has WebGL, whatever renderer the project says.
    if (android and flags.app.backend == null) options.backend = .vulkan;
    if (web and flags.app.backend == null) options.backend = .webgl;
    options.io = io;
    options.pack = pack;
    options.open_project = true;
    options.arguments = arguments;
    options.page = address;
    if (server) {
        options.headless = true;
        options.server = true;
        // A server's frames come as fast as its players need them, no
        // faster: not a core spent spinning.
        if (options.max_fps == null) options.max_fps = 128;
    }
    // What the device compiles is kept between runs, where every program on
    // the engine keeps it, unless `--shader-cache` says where: a game's
    // second start does not compile its shaders again. A server draws none.
    const shared_cache = if (flags.app.shader_cache == null and !server) fx.render.shader_cache.defaultFolder(gpa, io) catch null else null;
    defer if (shared_cache) |path| gpa.free(path);
    if (shared_cache) |path| options.shader_cache = path;
    // What the export baked, beside the program: read where the shared one
    // has none, so a first start compiles nothing it came with.
    const shipped_cache = if (flags.app.shader_cache == null and !server) shippedShaderCache(gpa, io) else null;
    defer if (shipped_cache) |path| gpa.free(path);
    if (shipped_cache) |path| options.shader_cache_shipped = path;
    const app = App.create(gpa, options) catch |err| {
        log.err("the game did not start: {t}", .{err});
        return err;
    };
    errdefer app.destroy();
    journal.open(app);
    errdefer journal.close();

    // A label with no font of its own is drawn in the first font loaded.
    _ = app.assets.loadSystemFont(.{ .label = "default font" }) catch |err| log.warn("the system's font did not open: {t}", .{err});
    // And what every text falls back on, for its emoji.
    app.assets.loadEmojiFonts() catch |err| log.warn("the system's emoji fonts did not open: {t}", .{err});
    app.useScripts(.{}) catch |err| return failed(app, err);
    app.useControlNodes() catch |err| return failed(app, err);

    app.startup() catch |err| return failed(app, err);
    if (server) {
        app.startTerminal() catch |err| log.warn("the terminal is not read: {t}", .{err});
        log.info("a dedicated server: type the console's commands here", .{});
    }
    return app;
}

/// The `shader-cache` folder beside the program, where an export baked the
/// game's compiled shaders: null where there is none.
fn shippedShaderCache(gpa: std.mem.Allocator, io: std.Io) ?[]u8 {
    const program = std.process.executableDirPathAlloc(io, gpa) catch return null;
    defer gpa.free(program);
    const path = std.Io.Dir.path.join(gpa, &.{ program, "shader-cache" }) catch return null;
    var dir = std.Io.Dir.cwd().openDir(io, path, .{}) catch {
        gpa.free(path);
        return null;
    };
    dir.close(io);
    return path;
}

fn failed(app: *App, err: anyerror) anyerror {
    tell(app, err);
    return err;
}

/// What stopped the game, in the log.
fn tell(app: *App, err: anyerror) void {
    if (app.schedule.failed) |failure| log.err("{f}", .{failure}) else log.err("the game stopped: {t}", .{err});
}

/// The log's copy in the player's folder, once the game knows where that
/// is. Written a line at a time, from any thread.
var journal: Journal = .{};

const Journal = struct {
    io: ?std.Io = null,
    file: ?std.Io.File = null,
    at: u64 = 0,
    lock: std.Io.Mutex = .init,

    const name = "logs/game.log";

    fn open(self: *Journal, app: *App) void {
        const io = app.io orelse return;
        const root = app.project.userRoot() catch return;
        var folder = std.Io.Dir.cwd().createDirPathOpen(io, root, .{}) catch return;
        defer folder.close(io);
        folder.createDirPath(io, std.Io.Dir.path.dirname(name).?) catch return;
        const file = folder.createFile(io, name, .{}) catch return;
        self.lock.lockUncancelable(io);
        defer self.lock.unlock(io);
        self.io = io;
        self.file = file;
    }

    fn close(self: *Journal) void {
        const io = self.io orelse return;
        self.lock.lockUncancelable(io);
        defer self.lock.unlock(io);
        if (self.file) |file| file.close(io);
        self.file = null;
    }

    fn write(self: *Journal, line: []const u8) void {
        const io = self.io orelse return;
        self.lock.lockUncancelable(io);
        defer self.lock.unlock(io);
        const file = self.file orelse return;
        file.writePositionalAll(io, line, self.at) catch return;
        self.at += line.len;
    }
};

fn logFn(
    comptime level: std.log.Level,
    comptime scope: @EnumLiteral(),
    comptime format: []const u8,
    args: anytype,
) void {
    const prefix = if (scope == .default) ": " else "(" ++ @tagName(scope) ++ "): ";
    var buffer: [2048]u8 = undefined;
    const line = std.mem.print(&buffer, level.asText() ++ prefix ++ format ++ "\n", args) catch cut: {
        @memcpy(buffer[buffer.len - 4 ..], "...\n");
        break :cut &buffer;
    };
    if (android) {
        buffer[@min(line.len, buffer.len - 1)] = 0;
        _ = logcat.write(switch (level) {
            .err => 6,
            .warn => 5,
            .info => 4,
            .debug => 3,
        }, "fluxion", @ptrCast(line.ptr));
    } else std.log.defaultLog(level, scope, format, args);
    journal.write(line);
}

/// Android's log, which `adb logcat` shows.
const logcat = struct {
    extern "log" fn __android_log_write(priority: c_int, tag: [*:0]const u8, text: [*:0]const u8) c_int;
    const write = __android_log_write;
};
