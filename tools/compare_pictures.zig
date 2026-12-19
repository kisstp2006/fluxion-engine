// SPDX-License-Identifier: MIT OR Apache-2.0

//! A picture a test drew held against its reference: what `zig build
//! visual-test` runs for each backend and scene.
//!
//! ```bash
//! compare-pictures <reference.png> <drawn.png> <name> [--update]
//! ```
//!
//! Two GPUs - or two backends on one - do not draw the same pixels: a
//! filter reads a texel more or less, an edge falls a pixel over. So they
//! are held to a tolerance rather than to sameness: no more than half a
//! percent of the pixels may differ by more than `far` in any channel, and
//! the mean difference may be no more than `mean_most`. A shadow missing,
//! moved or turned over is far past both; a softer edge is not.
//!
//! With `--update` - `zig build visual-test -Dvisual-update` - the drawn
//! picture becomes the reference instead: for a change meant to change
//! what is drawn. A
//! picture that was not drawn - no display to draw on - is skipped.

const std = @import("std");
const image = @import("fluxion_image");

/// How far apart two channels are before their pixel counts as differing.
const far = 32;
/// The most of the pixels that may differ that far.
const most_far = 0.005;
/// The most the channels may differ by on the mean.
const mean_most = 2.0;

pub fn main(init: std.process.Init) !u8 {
    const gpa = init.gpa;
    const io = init.io;
    var buffer: [1024]u8 = undefined;
    var stdout: std.Io.File.Writer = .init(.stdout(), io, &buffer);
    const out = &stdout.interface;
    defer out.flush() catch {};

    const args = try init.minimal.args.toSlice(init.arena.allocator());
    if (args.len < 4) {
        try out.print("usage: compare-pictures <reference.png> <drawn.png> <name>\n", .{});
        return 2;
    }
    const reference_path = args[1];
    const drawn_path = args[2];
    const name = args[3];

    var drawn = image.readFile(gpa, io, drawn_path, .{}) catch |err| {
        try out.print("{s}: skipped, nothing drawn ({t}) - no display, or no such backend here\n", .{ name, err });
        return 0;
    };
    defer drawn.deinit(gpa);

    if (args.len > 4 and std.mem.eql(u8, args[4], "--update")) {
        const bytes = try std.Io.Dir.cwd().readFileAlloc(io, drawn_path, gpa, .limited(64 << 20));
        defer gpa.free(bytes);
        try std.Io.Dir.cwd().writeFile(io, .{ .sub_path = reference_path, .data = bytes });
        try out.print("{s}: reference made from what was drawn\n", .{name});
        return 0;
    }

    var reference = image.readFile(gpa, io, reference_path, .{}) catch |err| {
        try out.print("{s}: FAILED, no reference at {s} ({t}): make one with zig build visual-test -Dvisual-update\n", .{ name, reference_path, err });
        return 1;
    };
    defer reference.deinit(gpa);

    if (reference.width != drawn.width or reference.height != drawn.height) {
        try out.print("{s}: FAILED, drawn {d}x{d}, the reference is {d}x{d}\n", .{ name, drawn.width, drawn.height, reference.width, reference.height });
        return 1;
    }
    const said = compare(reference.pixels, drawn.pixels);
    const ok = said.far_share <= most_far and said.mean <= mean_most;
    try out.print("{s}: {s}, {d:.3}% of the pixels differ by more than {d}, by {d:.2} on the mean, {d} at most\n", .{
        name, if (ok) "same" else "FAILED", said.far_share * 100, far, said.mean, said.most,
    });
    return if (ok) 0 else 1;
}

const Difference = struct { far_share: f64, mean: f64, most: u8 };

/// How two RGBA pictures of one size differ: the share of their pixels
/// that differ by more than `far` in some channel, the mean difference of
/// a colour channel, and the largest.
fn compare(a: []const u8, b: []const u8) Difference {
    var far_count: usize = 0;
    var sum: u64 = 0;
    var most: u8 = 0;
    var at: usize = 0;
    while (at + 4 <= a.len) : (at += 4) {
        var pixel_most: u8 = 0;
        for (0..3) |c| {
            const d: u8 = if (a[at + c] > b[at + c]) a[at + c] - b[at + c] else b[at + c] - a[at + c];
            sum += d;
            pixel_most = @max(pixel_most, d);
        }
        most = @max(most, pixel_most);
        if (pixel_most > far) far_count += 1;
    }
    const pixels: f64 = @floatFromInt(@max(a.len / 4, 1));
    return .{ .far_share = @as(f64, @floatFromInt(far_count)) / pixels, .mean = @as(f64, @floatFromInt(sum)) / (pixels * 3), .most = most };
}

test "pictures alike are the same, a pixel off is within the tolerance, and a patch gone is not" {
    var a: [4 * 400]u8 = @splat(100);
    var b = a;
    try std.testing.expectEqual(@as(f64, 0), compare(&a, &b).mean);
    b[0] = 255;
    const one = compare(&a, &b);
    try std.testing.expect(one.far_share <= most_far and one.mean <= mean_most);
    @memset(b[0 .. 4 * 40], 0);
    const patch = compare(&a, &b);
    try std.testing.expect(patch.far_share > most_far);
}
