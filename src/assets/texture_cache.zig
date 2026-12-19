// SPDX-License-Identifier: MIT OR Apache-2.0

//! The chains of levels made of a project's pictures, kept on disc in its
//! `.fluxion/imported/textures/` folder: a 3D surface's picture is decoded,
//! halved into its levels and pressed into BC's blocks once, and every
//! later read of it - the editor's next start, a game started from it, a
//! picture read again - takes the chain as it was made. Making one is most
//! of what a large scene takes to read: a 4K picture's blocks take a second
//! of a processor's time.
//!
//! A chain is kept under what it was made of and how: its picture's bytes as
//! they are stored (a PNG's, a JPEG's) where they are known, else its
//! pixels, and the `Recipe` it was made to. Nothing is ever kept under a
//! name: a picture changed is other bytes, and finds nothing kept, so
//! nothing kept is ever stale. A game exported carries none: the folder is
//! the project's own, and an export leaves out its hidden folders.
//!
//! What cannot be read - a file cut short, another version's - is passed
//! over and made again, and what cannot be written is let go of: the cache
//! makes reading faster, and nothing depends on it.

const std = @import("std");
const Allocator = std.mem.Allocator;

const rhi = @import("fluxion_rhi");

const assets = @import("assets.zig");
const Chain = assets.Chain;
const Recipe = assets.Recipe;

/// Raised when what a kept chain holds, or how, changes: every chain kept
/// before is made again.
const version: u32 = 1;
const magic = "FXCHAIN\x00";

/// Where a project keeps its chains, under its root.
pub const folder_name = ".fluxion/imported/textures";

pub const Cache = struct {
    io: std.Io,
    /// The folder on the system's disc, the owner's.
    folder: []const u8,

    /// What a chain made of `bytes` - a picture's file as stored, or its
    /// pixels - to `recipe` is kept under.
    pub fn keyOf(bytes: []const u8, recipe: Recipe) u64 {
        var hash: std.hash.Wyhash = .init(version);
        hash.update(bytes);
        hash.update(std.mem.asBytes(&recipe.max_size));
        hash.update(&.{ @intFromBool(recipe.bc1), @intFromBool(recipe.bc3), @intFromBool(recipe.bc5), @intFromBool(recipe.partial_blocks) });
        hash.update(@tagName(recipe.role));
        return hash.final();
    }

    /// The chain kept under `key`, or null for none - or one that does not
    /// read as this version writes it.
    pub fn load(self: Cache, gpa: Allocator, key: u64) ?Chain {
        var name: [32]u8 = undefined;
        const path = pathOf(self, gpa, &name, key) catch return null;
        defer gpa.free(path);
        const bytes = std.Io.Dir.cwd().readFileAlloc(self.io, path, gpa, .limited(1 << 31)) catch return null;
        defer gpa.free(bytes);
        return decode(gpa, bytes) catch null;
    }

    /// Keep `chain` under `key`, written whole or not at all: a reader on
    /// another thread or in another program finds the last one or none.
    pub fn store(self: Cache, gpa: Allocator, key: u64, chain: *const Chain) void {
        const bytes = encode(gpa, chain) catch return;
        defer gpa.free(bytes);
        var name: [32]u8 = undefined;
        const path = pathOf(self, gpa, &name, key) catch return;
        defer gpa.free(path);
        const cwd = std.Io.Dir.cwd();
        cwd.createDirPath(self.io, self.folder) catch return;
        // A name of its own for the writing, then put in place at once.
        const nonce = std.hash.Wyhash.hash(key, std.mem.asBytes(&std.Thread.getCurrentId()));
        const writing = std.fmt.allocPrint(gpa, "{s}.{x}.part", .{ path, nonce }) catch return;
        defer gpa.free(writing);
        cwd.writeFile(self.io, .{ .sub_path = writing, .data = bytes }) catch return;
        cwd.rename(writing, cwd, path, self.io) catch cwd.deleteFile(self.io, writing) catch {};
    }

    fn pathOf(self: Cache, gpa: Allocator, name: *[32]u8, key: u64) ![]u8 {
        const file = try std.fmt.bufPrint(name, "{x:0>16}.chain", .{key});
        return std.Io.Dir.path.join(gpa, &.{ self.folder, file });
    }
};

/// A chain as it is kept: what it is, then each level after its length.
fn encode(gpa: Allocator, chain: *const Chain) ![]u8 {
    var out: std.Io.Writer.Allocating = .init(gpa);
    errdefer out.deinit();
    const w = &out.writer;
    try w.writeAll(magic);
    try w.writeInt(u32, version, .little);
    try w.writeInt(u32, chain.width, .little);
    try w.writeInt(u32, chain.height, .little);
    try w.writeAll(@tagName(chain.format));
    try w.writeByte(0);
    try w.writeByte(@intFromBool(chain.limited));
    try w.writeAll(&chain.fingerprint);
    try w.writeInt(u32, @intCast(chain.levels.len), .little);
    for (chain.levels) |level| {
        try w.writeInt(u64, level.len, .little);
        try w.writeAll(level);
    }
    return out.toOwnedSlice();
}

fn decode(gpa: Allocator, bytes: []const u8) !Chain {
    var r: std.Io.Reader = .fixed(bytes);
    if (!std.mem.eql(u8, try r.take(magic.len), magic)) return error.NotAChain;
    if (try r.takeInt(u32, .little) != version) return error.OtherVersion;
    const width = try r.takeInt(u32, .little);
    const height = try r.takeInt(u32, .little);
    const format_name = try r.takeDelimiterExclusive(0);
    r.toss(1);
    const format = std.meta.stringToEnum(rhi.Format, format_name) orelse return error.NotAChain;
    const limited = try r.takeByte() != 0;
    var fingerprint: [32]u8 = undefined;
    @memcpy(&fingerprint, try r.take(32));
    const count = try r.takeInt(u32, .little);
    if (count == 0 or count > 32) return error.NotAChain;
    const levels = try gpa.alloc([]u8, count);
    var made: usize = 0;
    errdefer {
        for (levels[0..made]) |level| gpa.free(level);
        gpa.free(levels);
    }
    for (levels) |*level| {
        const len = try r.takeInt(u64, .little);
        level.* = try gpa.dupe(u8, try r.take(@intCast(len)));
        made += 1;
    }
    return .{ .width = width, .height = height, .format = format, .levels = levels, .limited = limited, .fingerprint = fingerprint };
}

/// The chain of `rgba` to `recipe`: as kept under `key` where `cache` has
/// it, else made and kept there. Without a cache, made. Given a `key` -
/// what the picture's file was kept under - and nothing under it, a chain
/// kept under its pixels is taken and kept under the key too, rather than
/// made again: what was kept before keys were given still counts.
pub fn chainOf(gpa: Allocator, cache: ?Cache, key: ?u64, width: u32, height: u32, rgba: []const u8, recipe: Recipe) Allocator.Error!Chain {
    const held = cache orelse return assets.makeChain(gpa, width, height, rgba, recipe);
    const by_pixels = if (key == null) Cache.keyOf(rgba[0 .. @as(usize, width) * height * 4], recipe) else null;
    const named = key orelse by_pixels.?;
    if (held.load(gpa, named)) |kept| return kept;
    if (key != null) if (held.load(gpa, Cache.keyOf(rgba[0 .. @as(usize, width) * height * 4], recipe))) |kept| {
        held.store(gpa, named, &kept);
        return kept;
    };
    var made = try assets.makeChainOn(gpa, held.io, width, height, rgba, recipe);
    errdefer made.deinit(gpa);
    held.store(gpa, named, &made);
    return made;
}

const testing = std.testing;

test "a chain kept under its pixels is found by its file's key too, and kept under it from then on" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [160]u8 = undefined;
    const folder = try std.fmt.bufPrint(&buffer, ".zig-cache/tmp/{s}/textures", .{tmp.sub_path});
    const cache: Cache = .{ .io = testing.io, .folder = folder };
    var pixels: [8 * 8 * 4]u8 = undefined;
    for (&pixels, 0..) |*p, at| p.* = @truncate(at * 5);
    const recipe: Recipe = .{ .bc1 = true, .bc3 = true };
    // Kept as a picture with no file's key was.
    var first = try chainOf(testing.allocator, cache, null, 8, 8, &pixels, recipe);
    defer first.deinit(testing.allocator);
    const file_key: u64 = 0xF11E_0000_0000_0001;
    try testing.expect(cache.load(testing.allocator, file_key) == null);
    // Asked for by its file's key: the one kept under its pixels, now kept
    // under the key as well.
    var second = try chainOf(testing.allocator, cache, file_key, 8, 8, &pixels, recipe);
    defer second.deinit(testing.allocator);
    try testing.expectEqualSlices(u8, &first.fingerprint, &second.fingerprint);
    var kept = cache.load(testing.allocator, file_key).?;
    defer kept.deinit(testing.allocator);
    try testing.expectEqualSlices(u8, &first.fingerprint, &kept.fingerprint);
}

test "a chain kept is the chain made, and a picture changed finds nothing kept" {
    var tmp = testing.tmpDir(.{});
    defer tmp.cleanup();
    var buffer: [160]u8 = undefined;
    const folder = try std.fmt.bufPrint(&buffer, ".zig-cache/tmp/{s}/textures", .{tmp.sub_path});
    const cache: Cache = .{ .io = testing.io, .folder = folder };
    var pixels: [8 * 8 * 4]u8 = undefined;
    for (&pixels, 0..) |*p, at| p.* = @truncate(at * 7);
    const recipe: Recipe = .{ .bc1 = true, .bc3 = true };

    var made = try chainOf(testing.allocator, cache, null, 8, 8, &pixels, recipe);
    defer made.deinit(testing.allocator);
    const key = Cache.keyOf(&pixels, recipe);
    var kept = cache.load(testing.allocator, key).?;
    defer kept.deinit(testing.allocator);
    try testing.expectEqual(made.format, kept.format);
    try testing.expectEqual(made.levels.len, kept.levels.len);
    for (made.levels, kept.levels) |a, b| try testing.expectEqualSlices(u8, a, b);
    try testing.expectEqualSlices(u8, &made.fingerprint, &kept.fingerprint);

    // Another recipe, or other pixels, is another key.
    try testing.expect(Cache.keyOf(&pixels, .{}) != key);
    pixels[0] +%= 1;
    try testing.expect(Cache.keyOf(&pixels, recipe) != key);
    try testing.expect(cache.load(testing.allocator, Cache.keyOf(&pixels, recipe)) == null);
}
