// SPDX-License-Identifier: MIT OR Apache-2.0

//! The graphics device's shader cache on disk: what Direct3D compiles from
//! HLSL - slowly - kept a file a stage in a folder, so that the next run
//! takes it rather than compile it again. See `rhi.ShaderCache`.
//!
//! A stage is kept under a hash of everything that decides it, so one
//! folder serves every program on the engine: `defaultFolder`, in the
//! system's cache, is where the editor and the games it starts keep theirs.
//! A file holds the bytes after their own SHA-256, and one whose bytes are
//! not what it says - cut short by a crash, written over - is passed over,
//! and written again by the next compilation of it.

const std = @import("std");
const testing = std.testing;
const Allocator = std.mem.Allocator;
const rhi = @import("fluxion_rhi");
const folders = @import("fluxion_platform").folders;

const log = std.log.scoped(.fluxion_engine);

/// What every file starts with: the format, its version, and the SHA-256 of
/// what follows.
const magic = "FXSC";
const version: u32 = 1;
const header_len = magic.len + 4 + 32;

/// The most a stage's bytecode is taken to be: far past any real one.
const max_size = 16 * 1024 * 1024;

/// `fluxion/shader-cache` in the system's cache folder - `%LOCALAPPDATA%` on
/// Windows, `~/.cache` on Linux, `~/Library/Caches` on a Mac - for the caller
/// to free, or null where the system has none.
pub fn defaultFolder(gpa: Allocator, io: std.Io) Allocator.Error!?[]u8 {
    const cache = folders.path(gpa, io, .cache) catch |err| switch (err) {
        error.OutOfMemory => return error.OutOfMemory,
        else => return null,
    };
    defer gpa.free(cache);
    return try std.Io.Dir.path.join(gpa, &.{ cache, "fluxion", "shader-cache" });
}

/// A folder the device keeps its compiled stages in, a file each. Made when
/// the first is kept.
pub const Folder = struct {
    gpa: Allocator,
    io: std.Io,
    path: []u8,
    /// A folder that came with the game, read where `path` has none and
    /// never written: what an export baked.
    shipped: ?[]u8 = null,

    pub fn init(gpa: Allocator, io: std.Io, path: []const u8) Allocator.Error!Folder {
        return .{ .gpa = gpa, .io = io, .path = try gpa.dupe(u8, path) };
    }

    /// Read `path` too, after the folder's own, and write nothing there.
    pub fn useShipped(self: *Folder, path: []const u8) Allocator.Error!void {
        if (self.shipped) |held| self.gpa.free(held);
        self.shipped = try self.gpa.dupe(u8, path);
    }

    pub fn deinit(self: *Folder) void {
        if (self.shipped) |held| self.gpa.free(held);
        self.gpa.free(self.path);
        self.* = undefined;
    }

    /// Whether a warm-up of what `tag` stands for has gone through to the
    /// end, in this folder or in the one that came with the game.
    pub fn hasMarker(self: *Folder, tag: u64) bool {
        var name: [32]u8 = undefined;
        const file = std.fmt.bufPrint(&name, "warm-{x:0>16}.ok", .{tag}) catch return false;
        if (self.markerIn(self.path, file)) return true;
        if (self.shipped) |path| return self.markerIn(path, file);
        return false;
    }

    fn markerIn(self: *Folder, path: []const u8, file: []const u8) bool {
        var dir = std.Io.Dir.cwd().openDir(self.io, path, .{}) catch return false;
        defer dir.close(self.io);
        dir.access(self.io, file, .{}) catch return false;
        return true;
    }

    /// Say a warm-up of what `tag` stands for has gone through to the end.
    pub fn writeMarker(self: *Folder, tag: u64) void {
        var name: [32]u8 = undefined;
        const file = std.fmt.bufPrint(&name, "warm-{x:0>16}.ok", .{tag}) catch return;
        self.writeMarkerFile(file) catch |err| log.warn("the shader warm-up's marker was not kept in {s}: {t}", .{ self.path, err });
    }

    fn writeMarkerFile(self: *Folder, file: []const u8) !void {
        const io = self.io;
        try std.Io.Dir.cwd().createDirPath(io, self.path);
        var dir = try std.Io.Dir.cwd().openDir(io, self.path, .{});
        defer dir.close(io);
        var atomic = try dir.createFileAtomic(io, file, .{ .replace = true });
        defer atomic.deinit(io);
        var buffer: [64]u8 = undefined;
        var writer = atomic.file.writer(io, &buffer);
        try writer.interface.writeAll("warm\n");
        try writer.interface.flush();
        try atomic.replace(io);
    }

    /// The folder as the device is given it. It points at `self`, which has
    /// to stay where it is for as long as the device does.
    pub fn cache(self: *Folder) rhi.ShaderCache {
        return .{ .context = self, .load = load, .store = store, .keep_source = keepSource };
    }

    /// The extension a kept source's file has: `<key>.hlsl`, its target on
    /// the first line and the source after.
    pub const source_extension = ".hlsl";

    /// A stage's source, kept beside its bytecode the first time it is made
    /// - whether compiled or found - so a warm-up can compile it ahead
    /// where the bytecode is missing: on a player's first start, from the
    /// sources an export shipped. Kept once; one in either folder is kept.
    fn keepSource(context: *anyopaque, key: rhi.ShaderCache.Key, target: []const u8, source: []const u8) void {
        const self: *Folder = @ptrCast(@alignCast(context));
        // Named by what it is, not by how it was compiled: one file for a
        // source, whichever way the device compiles it.
        _ = key;
        const named = rhi.hlslKeyFor(source, target, .full);
        var name: [64 + source_extension.len]u8 = undefined;
        const file = std.fmt.bufPrint(&name, "{s}{s}", .{ std.fmt.bytesToHex(named, .lower), source_extension }) catch return;
        if (self.markerIn(self.path, file)) return;
        if (self.shipped) |path| if (self.markerIn(path, file)) return;
        self.writeSource(file, target, source) catch |err| log.warn("a shader's source was not kept in {s}: {t}", .{ self.path, err });
    }

    fn writeSource(self: *Folder, file: []const u8, target: []const u8, source: []const u8) !void {
        const io = self.io;
        try std.Io.Dir.cwd().createDirPath(io, self.path);
        var dir = try std.Io.Dir.cwd().openDir(io, self.path, .{});
        defer dir.close(io);
        var atomic = try dir.createFileAtomic(io, file, .{ .replace = true });
        defer atomic.deinit(io);
        var buffer: [4096]u8 = undefined;
        var writer = atomic.file.writer(io, &buffer);
        try writer.interface.writeAll(target);
        try writer.interface.writeAll("\n");
        try writer.interface.writeAll(source);
        try writer.interface.flush();
        try atomic.replace(io);
    }

    /// A kept source whose bytecode neither folder has.
    pub const Missing = struct {
        /// `vs_5_0`, `ps_5_0`: what it is compiled for.
        target: [:0]u8,
        source: []u8,

        pub fn deinit(self: Missing, gpa: Allocator) void {
            gpa.free(self.target);
            gpa.free(self.source);
        }
    };

    /// Every kept source - in this folder or the one that came with the
    /// game - whose bytecode is in neither: what a warm-up compiles, beside
    /// the materials' shaders, for the engine's own passes it does not make
    /// itself. The caller's, each with `gpa`.
    pub fn missingSources(self: *Folder, gpa: Allocator, optimization: rhi.HlslOptimization) Allocator.Error![]Missing {
        var out: std.ArrayList(Missing) = .empty;
        errdefer {
            for (out.items) |held| held.deinit(gpa);
            out.deinit(gpa);
        }
        var seen: std.StringHashMapUnmanaged(void) = .empty;
        defer {
            var keys = seen.keyIterator();
            while (keys.next()) |key| gpa.free(key.*);
            seen.deinit(gpa);
        }
        const places = [2]?[]const u8{ self.path, self.shipped };
        for (places) |maybe| {
            const path = maybe orelse continue;
            var dir = std.Io.Dir.cwd().openDir(self.io, path, .{ .iterate = true }) catch continue;
            defer dir.close(self.io);
            var walk = dir.iterate();
            while (walk.next(self.io) catch null) |entry| {
                if (entry.kind != .file or !std.mem.endsWith(u8, entry.name, source_extension)) continue;
                const hex = entry.name[0 .. entry.name.len - source_extension.len];
                if (hex.len != 64 or seen.contains(hex)) continue;
                try seen.put(gpa, try gpa.dupe(u8, hex), {});
                const text = dir.readFileAlloc(self.io, entry.name, gpa, .limited(max_size)) catch continue;
                defer gpa.free(text);
                const line = std.mem.findScalar(u8, text, '\n') orelse continue;
                // Its bytecode, as this device compiles it: under that key.
                const wanted = std.fmt.bytesToHex(rhi.hlslKeyFor(text[line + 1 ..], std.mem.trimEnd(u8, text[0..line], "\r"), optimization), .lower);
                if (self.markerIn(self.path, &wanted)) continue;
                if (self.shipped) |other| if (self.markerIn(other, &wanted)) continue;
                const target = try gpa.dupeSentinel(u8, std.mem.trimEnd(u8, text[0..line], "\r"), 0);
                errdefer gpa.free(target);
                const source = try gpa.dupe(u8, text[line + 1 ..]);
                errdefer gpa.free(source);
                try out.append(gpa, .{ .target = target, .source = source });
            }
        }
        return out.toOwnedSlice(gpa);
    }

    fn load(context: *anyopaque, gpa: Allocator, key: rhi.ShaderCache.Key) ?[]u8 {
        const self: *Folder = @ptrCast(@alignCast(context));
        if (self.readFrom(self.path, gpa, key)) |bytes| return bytes;
        if (self.shipped) |path| return self.readFrom(path, gpa, key);
        return null;
    }

    fn readFrom(self: *Folder, path: []const u8, gpa: Allocator, key: rhi.ShaderCache.Key) ?[]u8 {
        var dir = std.Io.Dir.cwd().openDir(self.io, path, .{}) catch return null;
        defer dir.close(self.io);
        const name = std.fmt.bytesToHex(key, .lower);
        const file = dir.readFileAlloc(self.io, &name, gpa, .limited(header_len + max_size)) catch return null;
        defer gpa.free(file);
        const bytes = unwrapped(file) orelse return null;
        return gpa.dupe(u8, bytes) catch null;
    }

    fn store(context: *anyopaque, key: rhi.ShaderCache.Key, bytes: []const u8) void {
        const self: *Folder = @ptrCast(@alignCast(context));
        self.write(key, bytes) catch |err| log.warn("a compiled shader was not kept in {s}: {t}", .{ self.path, err });
    }

    /// Written whole or not at all: into a file of its own, put in place
    /// when it is.
    fn write(self: *Folder, key: rhi.ShaderCache.Key, bytes: []const u8) !void {
        const io = self.io;
        try std.Io.Dir.cwd().createDirPath(io, self.path);
        var dir = try std.Io.Dir.cwd().openDir(io, self.path, .{});
        defer dir.close(io);
        const name = std.fmt.bytesToHex(key, .lower);
        var atomic = try dir.createFileAtomic(io, &name, .{ .replace = true });
        defer atomic.deinit(io);
        var buffer: [4096]u8 = undefined;
        var writer = atomic.file.writer(io, &buffer);
        const header = headerOf(bytes);
        try writer.interface.writeAll(&header);
        try writer.interface.writeAll(bytes);
        try writer.interface.flush();
        try atomic.replace(io);
    }
};

fn headerOf(bytes: []const u8) [header_len]u8 {
    var header: [header_len]u8 = undefined;
    @memcpy(header[0..4], magic);
    std.mem.writeInt(u32, header[4..8], version, .little);
    std.crypto.hash.sha2.Sha256.hash(bytes, header[8..40], .{});
    return header;
}

/// What a file this folder wrote holds, if the file is whole: this
/// version's header, and bytes that hash to what it says.
fn unwrapped(file: []const u8) ?[]const u8 {
    if (file.len < header_len) return null;
    if (!std.mem.eql(u8, file[0..4], magic)) return null;
    if (std.mem.readInt(u32, file[4..8], .little) != version) return null;
    const bytes = file[header_len..];
    var digest: [32]u8 = undefined;
    std.crypto.hash.sha2.Sha256.hash(bytes, &digest, .{});
    if (!std.mem.eql(u8, file[8..40], &digest)) return null;
    return bytes;
}

fn keyOf(text: []const u8) rhi.ShaderCache.Key {
    var key: rhi.ShaderCache.Key = undefined;
    std.crypto.hash.sha2.Sha256.hash(text, &key, .{});
    return key;
}

test "what is kept is taken back as it was, from a folder made for it" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var root: [std.Io.Dir.max_path_bytes]u8 = undefined;
    const len = try tmp.dir.realPath(testing.io, &root);
    const path = try std.Io.Dir.path.join(testing.allocator, &.{ root[0..len], "not", "there", "yet" });
    defer testing.allocator.free(path);

    var folder: Folder = try .init(testing.allocator, testing.io, path);
    defer folder.deinit();
    const cache = folder.cache();
    const key = keyOf("a stage");
    try testing.expect(cache.load(cache.context, testing.allocator, key) == null);

    cache.store(cache.context, key, "DXBC and the rest of it");
    const back = cache.load(cache.context, testing.allocator, key).?;
    defer testing.allocator.free(back);
    try testing.expectEqualStrings("DXBC and the rest of it", back);
    // Another key is another file.
    try testing.expect(cache.load(cache.context, testing.allocator, keyOf("another stage")) == null);

    // Kept again, it is the new bytes.
    cache.store(cache.context, key, "DXBC, changed");
    const again = cache.load(cache.context, testing.allocator, key).?;
    defer testing.allocator.free(again);
    try testing.expectEqualStrings("DXBC, changed", again);
}

test "a file cut short, written over, or of another version is passed over" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var root: [std.Io.Dir.max_path_bytes]u8 = undefined;
    const len = try tmp.dir.realPath(testing.io, &root);

    var folder: Folder = try .init(testing.allocator, testing.io, root[0..len]);
    defer folder.deinit();
    const cache = folder.cache();
    const key = keyOf("a stage");
    const name = std.fmt.bytesToHex(key, .lower);
    const bytes = "DXBC and the rest of it";
    const header = headerOf(bytes);

    // Whole: taken.
    try tmp.dir.writeFile(testing.io, .{ .sub_path = &name, .data = &header ++ bytes.* });
    const whole = cache.load(cache.context, testing.allocator, key).?;
    testing.allocator.free(whole);

    // Cut short.
    try tmp.dir.writeFile(testing.io, .{ .sub_path = &name, .data = &header ++ bytes[0..10].* });
    try testing.expect(cache.load(cache.context, testing.allocator, key) == null);
    // A byte written over.
    var over = header ++ bytes.*;
    over[over.len - 1] ^= 1;
    try tmp.dir.writeFile(testing.io, .{ .sub_path = &name, .data = &over });
    try testing.expect(cache.load(cache.context, testing.allocator, key) == null);
    // Another version's.
    var other = header ++ bytes.*;
    std.mem.writeInt(u32, other[4..8], version + 1, .little);
    try tmp.dir.writeFile(testing.io, .{ .sub_path = &name, .data = &other });
    try testing.expect(cache.load(cache.context, testing.allocator, key) == null);
    // Shorter than a header.
    try tmp.dir.writeFile(testing.io, .{ .sub_path = &name, .data = "FXSC" });
    try testing.expect(cache.load(cache.context, testing.allocator, key) == null);
}

test "the default folder is fluxion's in the system's cache" {
    const path = (try defaultFolder(testing.allocator, testing.io)) orelse return error.SkipZigTest;
    defer testing.allocator.free(path);
    try testing.expect(std.mem.endsWith(u8, path, "shader-cache"));
    try testing.expect(std.mem.find(u8, path, "fluxion") != null);
}
