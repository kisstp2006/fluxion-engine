// SPDX-License-Identifier: MIT OR Apache-2.0

//! Tile maps: a level painted from a tile set, every way a tile turns, a map
//! blocked out with no tile set, a turned map, and crates landing on them.
//!
//! ```bash
//! zig build example-tiles
//! zig build example-tiles -- --frames 180 --capture tiles.png
//! zig build example-tiles -- --views on
//! ```
//!
//! Left mouse paints ground where the pointer is, right mouse erases it,
//! space drops a crate there. F3 shows what the physics sees, F11 fills the
//! screen, Escape leaves.
//!
//! **The sheet is drawn here**, eight tiles of sixteen pixels, and the tile
//! set says which of them are solid: ground, brick, checker and stone whole,
//! the ramp by the three corners of its slope. A map's solid tiles are one
//! static body a chunk, so the crates stand on them as on any collider.
//!
//! **A cell is a tile and how it is turned.** The row of arrows is one tile
//! eight ways: as drawn, flipped across, upside down, both, and each of those
//! along the diagonal, which with the flips is every quarter turn.
//!
//! The same example is `Code/Samples/Tiles` in C#, and draws the same picture.

const std = @import("std");
const fx = @import("fluxion_engine");

const App = fx.App;
const Transform2D = fx.Transform2D;
const Sprite = fx.Sprite;
const RigidBody2D = fx.RigidBody2D;
const Collider2D = fx.Collider2D;
const TileMap = fx.TileMap;
const Cell = fx.Cell;
const Color = fx.Color;

const field_width: f32 = 960;
const field_height: f32 = 540;
const tile_pixels = 16;
const sheet_columns = 4;
const sheet_rows = 2;
const map_scale: f32 = 2;
const crate_size: f32 = 28;

const theme = struct {
    const background: Color = .hex(0x11151C);
    const crate: Color = .oklch(0.74, 0.12, 65);
    const blocked: Color = .hex(0x7FD1AE);
    const turned: Color = .hex(0xFFE0D8);
};

/// Where each tile is on the sheet.
const tile = struct {
    const ground = [2]u8{ 0, 0 };
    const brick = [2]u8{ 1, 0 };
    const ramp = [2]u8{ 2, 0 };
    const grass = [2]u8{ 3, 0 };
    const water = [2]u8{ 0, 1 };
    const arrow = [2]u8{ 1, 1 };
    const checker = [2]u8{ 2, 1 };
    const stone = [2]u8{ 3, 1 };
};

const tile_set_text =
    \\{
    \\  "fluxion_tileset": 1,
    \\  "tile_size": [16, 16],
    \\  "data_layers": [{ "name": "damage", "type": "int" }],
    \\  "sources": [{ "id": 0, "tiles": [
    \\    { "at": [0, 0], "collision": "full" },
    \\    { "at": [1, 0], "collision": "full" },
    \\    { "at": [2, 0], "collision": "polygon", "polygon": [[0, 16], [16, 0], [16, 16]] },
    \\    { "at": [0, 1], "data": { "damage": 1 } },
    \\    { "at": [2, 1], "collision": "full" },
    \\    { "at": [3, 1], "collision": "full" }
    \\  ] }]
    \\}
;

/// The level the pointer paints. One entity has this.
const Level = extern struct { map: fx.Entity = .none };

fn spawn(app: *App) !void {
    _ = try app.world.spawnWith(.{
        Transform2D.at(field_width / 2, field_height / 2),
        fx.Camera2D.fitting(field_width, field_height),
    });

    const set = try app.addTileSet("tiles.tileset", tile_set_text);
    const held = app.tile_sets.edit(set).?;
    held.sourceMut(0).?.texture = try sheet(app);
    held.touched();

    var placed: Transform2D = .{};
    placed.scale_x = map_scale;
    placed.scale_y = map_scale;
    var level_map: TileMap = .{ .tile_set = set };
    level_map.layer = -1;
    const level = try app.world.spawnWith(.{ placed, level_map });
    _ = try app.world.spawnWith(.{Level{ .map = level }});

    // The floor, a pool in it, and stone under it all.
    for (0..30) |x| {
        const column: i32 = @intCast(x);
        try paint(app, level, column, 15, if (column >= 18 and column < 22) tile.water else tile.ground);
        try paint(app, level, column, 16, tile.stone);
    }
    // A hill: a ramp up, a top, a ramp down.
    try paint(app, level, 4, 14, tile.ramp);
    for (5..8) |x| try paint(app, level, @intCast(x), 14, tile.ground);
    _ = try app.setTile(level, 8, 14, Cell.at(0, tile.ramp[0], tile.ramp[1]).with(Cell.flip_h, true));
    // A brick wall, and a platform of checker.
    for (11..15) |y| {
        try paint(app, level, 24, @intCast(y), tile.brick);
        try paint(app, level, 25, @intCast(y), tile.brick);
    }
    for (12..18) |x| try paint(app, level, @intCast(x), 9, tile.checker);
    for ([_]i32{ 1, 2, 10, 11, 20 }) |x| try paint(app, level, x, 14, tile.grass);

    // One arrow, eight ways round.
    const ways = [_]u8{
        0,
        Cell.flip_h,
        Cell.flip_v,
        Cell.flip_h | Cell.flip_v,
        Cell.transpose,
        Cell.transpose | Cell.flip_h,
        Cell.transpose | Cell.flip_v,
        Cell.transpose | Cell.flip_h | Cell.flip_v,
    };
    for (ways, 0..) |way, at| {
        var cell = Cell.at(0, tile.arrow[0], tile.arrow[1]);
        cell.flags |= way;
        _ = try app.setTile(level, 3 + 2 * @as(i32, @intCast(at)), 3, cell);
    }

    // Blocked out before its art exists: white squares, tinted, stopping nothing.
    const blocked = try app.world.spawnWith(.{ Transform2D.at(640, 96), TileMap{ .tint = theme.blocked } });
    for (0..6) |x| for (0..3) |y| {
        _ = try app.setTile(blocked, @intCast(x), @intCast(y), .at(0, 0, 0));
    };

    // A map turned and tinted, its stones a slope the crates stand on.
    var turned: Transform2D = .{ .x = 760, .y = 300, .rotation = 0.25 };
    turned.scale_x = map_scale;
    turned.scale_y = map_scale;
    const slope = try app.world.spawnWith(.{ turned, TileMap{ .tile_set = set, .tint = theme.turned } });
    var y: i32 = -1;
    while (y <= 1) : (y += 1) {
        var x: i32 = -2;
        while (x <= 2) : (x += 1) try paint(app, slope, x, y, tile.stone);
    }

    _ = try crate(app, 464, 200);
    _ = try crate(app, 300, 300);
    _ = try crate(app, 760, 150);
}

fn paint(app: *App, map: fx.Entity, x: i32, y: i32, at: [2]u8) !void {
    _ = try app.setTile(map, x, y, .at(0, at[0], at[1]));
}

fn crate(app: *App, x: f32, y: f32) !fx.Entity {
    return app.world.spawnWith(.{
        Transform2D.at(x, y).interpolated(),
        Sprite.solid(theme.crate, crate_size, crate_size),
        RigidBody2D{},
        Collider2D{ .friction = 0.7 },
    });
}

/// The eight tiles, drawn by rule rather than read: every pixel a whole
/// number of each colour, so both engines draw the same sheet.
fn sheet(app: *App) !fx.TextureHandle {
    const width = sheet_columns * tile_pixels;
    const height = sheet_rows * tile_pixels;
    var pixels: [width * height * 4]u8 = undefined;
    for (0..height) |py| {
        for (0..width) |px| {
            const colour = tilePixel(px / tile_pixels, py / tile_pixels, @intCast(px % tile_pixels), @intCast(py % tile_pixels));
            pixels[(py * width + px) * 4 ..][0..4].* = colour;
        }
    }
    return app.assets.textureFromPixels(width, height, &pixels, .{ .filter = .nearest, .label = "tiles" });
}

fn tilePixel(column: usize, row: usize, x: i32, y: i32) [4]u8 {
    const clear = [4]u8{ 0, 0, 0, 0 };
    const earth = [4]u8{ 0x6B, 0x4A, 0x2F, 0xFF };
    const leaf = [4]u8{ 0x5F, 0xA0, 0x3C, 0xFF };
    return switch (row * sheet_columns + column) {
        // Ground: earth with a grass top and a speck here and there.
        0 => if (y < 2) leaf else if (@mod(x * 7 + y * 3, 11) == 0) .{ 0x52, 0x38, 0x24, 0xFF } else earth,
        // Brick: courses of eight, each half a brick along from the last.
        1 => if (@mod(y, 8) == 0 or @mod(x + @divFloor(y, 8) * 8, 16) == 0) .{ 0x8A, 0x84, 0x7A, 0xFF } else .{ 0xA4, 0x4A, 0x3A, 0xFF },
        // A ramp rising to the right, grass along its slope.
        2 => if (x + y < 15) clear else if (x + y < 17) leaf else earth,
        // Grass: blades, and nothing between them.
        3 => if (y >= 10 and @mod(x, 3) == 1) .{ 0x7C, 0xC8, 0x4E, 0xFF } else clear,
        // Water, see-through, with a ripple.
        4 => if (@mod(x + y * 2, 8) == 0) .{ 0x7F, 0xB6, 0xE8, 0xC0 } else .{ 0x2E, 0x6F, 0xB8, 0xC0 },
        // An arrow pointing right, a mark at its top left so a turn shows.
        5 => blk: {
            if (x < 3 and y < 3) break :blk .{ 0xE0, 0x50, 0x50, 0xFF };
            const head = x >= 9 and x <= 14 and @abs(2 * y - 15) <= 2 * (14 - x) + 1;
            const shaft = x >= 2 and x <= 10 and (y == 7 or y == 8);
            break :blk if (head or shaft) .{ 0xF2, 0xC9, 0x4C, 0xFF } else .{ 0x22, 0x28, 0x33, 0xFF };
        },
        // Checker, four pixels a square.
        6 => if (@mod(@divFloor(x, 4) + @divFloor(y, 4), 2) == 0) .{ 0xC9, 0xD3, 0xDF, 0xFF } else .{ 0x5A, 0x66, 0x78, 0xFF },
        // Stone with a darker edge.
        else => if (x == 0 or y == 0 or x == 15 or y == 15) .{ 0x4C, 0x52, 0x5C, 0xFF } else .{ 0x70, 0x78, 0x84, 0xFF },
    };
}

fn edit(app: *App) !void {
    const level = (app.singleton(Level) orelse return).map;
    const at = app.pointerInWorld();
    if (app.input.justPressed(.space)) _ = try crate(app, at.x, at.y);
    const cell = app.cellAt(level, at) orelse return;
    if (app.input.buttonDown(.left)) _ = try app.setTile(level, cell.x, cell.y, .at(0, tile.ground[0], tile.ground[1]));
    if (app.input.buttonDown(.right)) _ = try app.setTile(level, cell.x, cell.y, .empty);
}

fn toggleViews(app: *App) !void {
    if (app.input.justPressed(.f3)) app.debug_views.colliders = !app.debug_views.colliders;
}

const Flags = struct {
    app: App.Flags = .{},
    /// `--views on`: start with F3's view showing.
    views: ?enum { on, off } = null,
};

pub fn main(init: std.process.Init) !void {
    const gpa = init.gpa;

    var buffer: [4096]u8 = undefined;
    var stdout: std.Io.File.Writer = .init(.stdout(), init.io, &buffer);
    const out = &stdout.interface;

    const flags = try App.parseFlags(Flags, try init.minimal.args.toSlice(init.arena.allocator()));
    const app = App.create(gpa, flags.app.apply(.{
        .title = "Tiles - Fluxion Engine",
        .width = 960,
        .height = 540,
        .clear_color = theme.background,
        .io = init.io,
        .quit_key = .escape,
        .fullscreen_key = .f11,
        .physics_2d = .{ .default_gravity = 981 },
    })) catch |err| switch (err) {
        error.NoDisplay => {
            try out.print("no display, so nothing to show\n", .{});
            try out.flush();
            return;
        },
        else => return err,
    };
    defer app.destroy();

    try out.print("{f}\n", .{app.device.info()});
    try out.print("Left mouse paints ground, right mouse erases it, space drops a crate. F3 shows what the physics sees, F11 fills the screen, Escape leaves.\n", .{});
    try out.flush();

    if (flags.views == .on) app.debug_views.colliders = true;
    try app.registerComponents(.{Level});
    try app.addSystem(.startup, "spawn", spawn);
    try app.addSystem(.input, "views", toggleViews);
    try app.addSystem(.update, "edit", edit);

    app.run() catch |err| {
        if (app.schedule.failed) |failure| try out.print("{f}\n", .{failure});
        try out.flush();
        return err;
    };

    try out.print("{d} frames, {d} bodies, {d} tile chunks drawn\n", .{ app.time.frame, app.physics.bodyCount(), app.sprites.tile_chunks_drawn });

    if (flags.app.capture) |path| {
        try app.saveCapture(path);
        try out.print("wrote {s}\n", .{path});
    }
    try out.flush();
}
