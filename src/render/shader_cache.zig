// SPDX-License-Identifier: BSD-3-Clause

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

    pub fn init(gpa: Allocator, io: std.Io, path: []const u8) Allocator.Error!Folder {
        return .{ .gpa = gpa, .io = io, .path = try gpa.dupe(u8, path) };
    }

    pub fn deinit(self: *Folder) void {
        self.gpa.free(self.path);
        self.* = undefined;
    }

    /// The folder as the device is given it. It points at `self`, which has
    /// to stay where it is for as long as the device does.
    pub fn cache(self: *Folder) rhi.ShaderCache {
        return .{ .context = self, .load = load, .store = store };
    }

    fn load(context: *anyopaque, gpa: Allocator, key: rhi.ShaderCache.Key) ?[]u8 {
        const self: *Folder = @ptrCast(@alignCast(context));
        var dir = std.Io.Dir.cwd().openDir(self.io, self.path, .{}) catch return null;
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
