// SPDX-License-Identifier: MIT OR Apache-2.0

//! What the C# tiles bench (tools/Bench/Fluxion.Tiles.Bench) measures of tile
//! maps, done by this engine: cells painted and read, a chunk's solid tiles
//! made into its body again, and a headless frame with a screen of tiles
//! beside one without. Each case is the best of several runs.
//!
//! zig build bench-tiles -Doptimize=ReleaseFast

const std = @import("std");
const fx = @import("fluxion_engine");

const App = fx.App;
const Cell = fx.Cell;
const TileMap = fx.TileMap;
const Transform2D = fx.Transform2D;

const painted_side = 256;
const painted_cells = painted_side * painted_side;
const solid_side = 128;
const chunk_side = 16;
const solid_chunks = (solid_side / chunk_side) * (solid_side / chunk_side);
const rebuilds = 50;
const screen_width = 960;
const screen_height = 540;
const tile_pixels = 16;
const screen_columns = screen_width / tile_pixels;
const screen_rows = (screen_height + tile_pixels - 1) / tile_pixels;
const runs = 5;
const warm_up_frames = 200;
const measured_frames = 2_000;

/// Two whole tiles and a ramp, and a picture that is no more than that.
const tile_set_text =
    \\{
    \\  "fluxion_tileset": 1,
    \\  "tile_size": [16, 16],
    \\  "sources": [{ "id": 0, "tiles": [
    \\    { "at": [0, 0], "collision": "full" },
    \\    { "at": [1, 0], "collision": "full" },
    \\    { "at": [2, 0], "collision": "polygon", "polygon": [[0, 16], [16, 0], [16, 16]] }
    \\  ] }]
    \\}
;

fn since(io: std.Io, began: std.Io.Timestamp) f64 {
    return @floatFromInt(began.durationTo(std.Io.Timestamp.now(io, .awake)).nanoseconds);
}

fn headlessApp(gpa: std.mem.Allocator, io: std.Io) !*App {
    return App.create(gpa, .{ .headless = true, .io = io, .width = screen_width, .height = screen_height });
}

fn makeMap(app: *App) !fx.Entity {
    const set = try app.addTileSet("bench.tileset", tile_set_text);
    return app.world.spawnWith(.{ Transform2D{}, TileMap{ .tile_set = set } });
}

/// Every fourth row a floor, and a ramp here and there across the rest.
fn level(x: i32, y: i32) Cell {
    if (@mod(y, 4) == 3) return .at(0, 0, 0);
    if (@mod(x + y, 17) == 0) return .at(0, 2, 0);
    return .empty;
}

pub fn main(init: std.process.Init) !void {
    const gpa = std.heap.smp_allocator;
    const io = init.io;
    var buffer: [4096]u8 = undefined;
    var stdout: std.Io.File.Writer = .init(.stdout(), io, &buffer);
    const out = &stdout.interface;
    defer out.flush() catch {};

    var best_paint: f64 = std.math.floatMax(f64);
    var best_read: f64 = std.math.floatMax(f64);
    var seen: u64 = 0;
    for (0..runs) |_| {
        const app = try headlessApp(gpa, io);
        defer app.destroy();
        const map = try makeMap(app);
        var began = std.Io.Timestamp.now(io, .awake);
        for (0..painted_side) |y| for (0..painted_side) |x| {
            _ = try app.setTile(map, @intCast(x), @intCast(y), .at(0, @intCast(x & 1), 0));
        };
        best_paint = @min(best_paint, since(io, began) / painted_cells);
        began = std.Io.Timestamp.now(io, .awake);
        for (0..painted_side) |y| for (0..painted_side) |x| {
            seen +%= app.tileAt(map, @intCast(x), @intCast(y)).x;
        };
        best_read = @min(best_read, since(io, began) / painted_cells);
    }
    try out.print("a cell painted:                            {d:8.1} ns\n", .{best_paint});
    try out.print("a cell read:                               {d:8.1} ns  ({d} seen)\n", .{ best_read, seen });

    {
        const app = try headlessApp(gpa, io);
        defer app.destroy();
        const map = try makeMap(app);
        var y: i32 = 0;
        while (y < solid_side) : (y += 1) {
            var x: i32 = 0;
            while (x < solid_side) : (x += 1) _ = try app.setTile(map, x, y, level(x, y));
        }
        try app.syncBodies();
        var best_rebuild: f64 = std.math.floatMax(f64);
        for (0..runs) |_| {
            var took: f64 = 0;
            for (0..rebuilds) |round| {
                // A cell of every chunk changed, so every chunk's body is made again.
                var chunk_y: i32 = 0;
                while (chunk_y < solid_side) : (chunk_y += chunk_side) {
                    var chunk_x: i32 = 0;
                    while (chunk_x < solid_side) : (chunk_x += chunk_side) _ = try app.setTile(map, chunk_x, chunk_y, .at(0, @intCast(round & 1), 0));
                }
                const began = std.Io.Timestamp.now(io, .awake);
                try app.syncBodies();
                took += since(io, began);
            }
            best_rebuild = @min(best_rebuild, took / (rebuilds * solid_chunks));
        }
        try out.print("a chunk's body made again:                 {d:8.1} ns  ({d} bodies)\n", .{ best_rebuild, app.physics.bodyCount() });
    }

    const empty_frame = try bestFrame(gpa, io, false);
    const tiled_frame = try bestFrame(gpa, io, true);
    try out.print("a headless frame, no tiles:                {d:8.1} ns\n", .{empty_frame});
    try out.print("a headless frame, {d} tiles on screen:   {d:8.1} ns  ({d:.1} ns a tile)\n", .{
        screen_columns * screen_rows,
        tiled_frame,
        (tiled_frame - empty_frame) / (screen_columns * screen_rows),
    });
}

fn bestFrame(gpa: std.mem.Allocator, io: std.Io, tiled: bool) !f64 {
    const app = try headlessApp(gpa, io);
    defer app.destroy();
    if (tiled) {
        const map = try makeMap(app);
        for (0..screen_rows) |y| for (0..screen_columns) |x| {
            // Pictures only, so the frame is the drawing and no bodies.
            _ = try app.setTile(map, @intCast(x), @intCast(y), .at(0, 3, @intCast(y & 1)));
        };
    }
    for (0..warm_up_frames) |_| _ = try app.step();
    var best: f64 = std.math.floatMax(f64);
    for (0..runs) |_| {
        const began = std.Io.Timestamp.now(io, .awake);
        for (0..measured_frames) |_| _ = try app.step();
        best = @min(best, since(io, began) / measured_frames);
    }
    return best;
}
