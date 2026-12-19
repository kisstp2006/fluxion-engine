// SPDX-License-Identifier: MIT OR Apache-2.0

//! Fits what `src/render/area_lobes.zig` holds: for each roughness and each
//! way a surface is seen from, the linear transform that turns the engine's
//! gloss - its GGX, seen from there - into a plain cosine lobe (Heitz, Dupuy,
//! Hill, Neubelt 2016, "Real-Time Polygonal-Light Shading with Linearly
//! Transformed Cosines"). A rectangle put through that transform lights a
//! surface as it would mirror in the gloss, and how a cosine lobe sees a
//! polygon has an exact answer. The fit minimises the cube of the difference
//! over the lobe, by the downhill simplex, each cell starting from the one
//! beside it.
//!
//! The lobe is `shineGlossed`'s in `render/shader3d.zig`, not a GGX of a
//! textbook's: its Schlick-GGX masking is what the lamps draw with. Run it
//! again if that changes:
//!
//!     zig run -OReleaseFast tools/fit_area_lobes.zig -- src/render/area_lobes.zig
//!
//! It then measures what it wrote, between the cells, against the lobe
//! summed over rectangles a ray at a time, and prints how far off it is.

const std = @import("std");

/// How many cells the table has each way. Small, as it is in a uniform
/// block: what lets it be is that each cell holds the transform without its
/// `1 / alpha`, which leaves it close to flat across the roughnesses.
pub const side = 20;
/// The least roughness the shader takes.
pub const least_roughness = 0.045;

const samples = 48;

const V3 = struct {
    x: f64,
    y: f64,
    z: f64,

    fn add(a: V3, b: V3) V3 {
        return .{ .x = a.x + b.x, .y = a.y + b.y, .z = a.z + b.z };
    }
    fn sub(a: V3, b: V3) V3 {
        return .{ .x = a.x - b.x, .y = a.y - b.y, .z = a.z - b.z };
    }
    fn scale(a: V3, s: f64) V3 {
        return .{ .x = a.x * s, .y = a.y * s, .z = a.z * s };
    }
    fn dot(a: V3, b: V3) f64 {
        return a.x * b.x + a.y * b.y + a.z * b.z;
    }
    fn cross(a: V3, b: V3) V3 {
        return .{ .x = a.y * b.z - a.z * b.y, .y = a.z * b.x - a.x * b.z, .z = a.x * b.y - a.y * b.x };
    }
    fn norm(a: V3) V3 {
        return a.scale(1 / @sqrt(a.dot(a)));
    }
};

/// A way, with a value and how likely its sampling was to pick it.
const Lobe = struct {
    value: f64,
    pdf: f64,
};

/// The gloss times the cosine, as `shineGlossed` has it with no Fresnel: `v`
/// seen from, `l` lit from, in a frame whose `z` is the surface's normal.
fn gloss(v: V3, l: V3, rough: f64) Lobe {
    if (l.z <= 0) return .{ .value = 0, .pdf = 0 };
    const h = v.add(l).norm();
    const a = rough * rough;
    const a2 = a * a;
    const d0 = h.z * h.z * (a2 - 1) + 1;
    const d = a2 / (std.math.pi * d0 * d0);
    const k = (rough + 1) * (rough + 1) / 8;
    const n_v = @max(v.z, 0.0001);
    const hidden = (n_v / (n_v * (1 - k) + k)) * (l.z / (l.z * (1 - k) + k));
    return .{ .value = d * hidden / (4 * n_v), .pdf = d * h.z / (4 * @max(h.dot(v), 0.0001)) };
}

/// A way the gloss sends light, from two numbers from nought to one.
fn glossWay(v: V3, rough: f64, first: f64, second: f64) V3 {
    const a = rough * rough;
    const phi = 2 * std.math.pi * first;
    const cos2 = (1 - second) / (1 + (a * a - 1) * second);
    const cos_t = @sqrt(cos2);
    const sin_t = @sqrt(@max(1 - cos2, 0));
    const h: V3 = .{ .x = sin_t * @cos(phi), .y = sin_t * @sin(phi), .z = cos_t };
    return h.scale(2 * h.dot(v)).sub(v);
}

const M3 = struct {
    /// Columns.
    c: [3]V3,

    fn apply(m: M3, v: V3) V3 {
        return m.c[0].scale(v.x).add(m.c[1].scale(v.y)).add(m.c[2].scale(v.z));
    }
    fn det(m: M3) f64 {
        return m.c[0].dot(m.c[1].cross(m.c[2]));
    }
    fn inverse(m: M3) M3 {
        const r0 = m.c[1].cross(m.c[2]);
        const r1 = m.c[2].cross(m.c[0]);
        const r2 = m.c[0].cross(m.c[1]);
        const s = 1 / m.c[0].dot(r0);
        return .{ .c = .{
            .{ .x = r0.x * s, .y = r1.x * s, .z = r2.x * s },
            .{ .x = r0.y * s, .y = r1.y * s, .z = r2.y * s },
            .{ .x = r0.z * s, .y = r1.z * s, .z = r2.z * s },
        } };
    }
};

/// A cosine lobe through `m`, leaning along `average`.
const Ltc = struct {
    m: M3,
    inv: M3,
    det_inv: f64,

    fn of(p: [3]f64, average: V3) Ltc {
        const z = average;
        const x: V3 = .{ .x = z.z, .y = 0, .z = -z.x };
        const y: V3 = .{ .x = 0, .y = 1, .z = 0 };
        const a = @max(@abs(p[0]), 1e-5);
        const b = @max(@abs(p[1]), 1e-5);
        const c = p[2];
        // (x y z) times ((a 0 c) (0 b 0) (0 0 1)).
        const m: M3 = .{ .c = .{ x.scale(a), y.scale(b), x.scale(c).add(z) } };
        const inv = m.inverse();
        return .{ .m = m, .inv = inv, .det_inv = @abs(inv.det()) };
    }

    fn eval(self: Ltc, l: V3) f64 {
        const o = self.inv.apply(l);
        const length = @sqrt(o.dot(o));
        const cosine = @max(o.z / length, 0);
        return cosine / std.math.pi * self.det_inv / (length * length * length);
    }

    fn way(self: Ltc, first: f64, second: f64) V3 {
        const r = @sqrt(first);
        const phi = 2 * std.math.pi * second;
        const o: V3 = .{ .x = r * @cos(phi), .y = r * @sin(phi), .z = @sqrt(1 - first) };
        return self.m.apply(o).norm();
    }
};

const Cell = struct {
    v: V3,
    rough: f64,
    /// How much light the lobe gives back in all.
    whole: f64,
    /// The way most of it goes.
    average: V3,

    fn of(rough: f64, cosine: f64) Cell {
        const v: V3 = .{ .x = @sqrt(@max(1 - cosine * cosine, 0)), .y = 0, .z = cosine };
        var whole: f64 = 0;
        var sum: V3 = .{ .x = 0, .y = 0, .z = 0 };
        for (0..samples) |i| for (0..samples) |j| {
            const l = glossWay(v, rough, (@as(f64, @floatFromInt(i)) + 0.5) / samples, (@as(f64, @floatFromInt(j)) + 0.5) / samples);
            const g = gloss(v, l, rough);
            if (g.pdf <= 0) continue;
            whole += g.value / g.pdf;
            sum = sum.add(l.scale(g.value / g.pdf));
        };
        whole /= samples * samples;
        var average = sum;
        average.y = 0;
        return .{ .v = v, .rough = rough, .whole = whole, .average = average.norm() };
    }

    fn miss(self: Cell, p: [3]f64) f64 {
        const ltc: Ltc = .of(p, self.average);
        var sum: f64 = 0;
        for (0..samples) |i| for (0..samples) |j| {
            const first = (@as(f64, @floatFromInt(i)) + 0.5) / samples;
            const second = (@as(f64, @floatFromInt(j)) + 0.5) / samples;
            {
                const l = ltc.way(first, second);
                const g = gloss(self.v, l, self.rough);
                const own = ltc.eval(l);
                const d = @abs(g.value / self.whole - own);
                sum += d * d * d / (own + g.pdf + 1e-9);
            }
            {
                const l = glossWay(self.v, self.rough, first, second);
                const g = gloss(self.v, l, self.rough);
                if (g.pdf > 0) {
                    const own = ltc.eval(l);
                    const d = @abs(g.value / self.whole - own);
                    sum += d * d * d / (own + g.pdf + 1e-9);
                }
            }
        };
        return sum;
    }
};

/// The downhill simplex over three numbers, from `start`.
fn fit(cell: Cell, start: [3]f64) [3]f64 {
    var points: [4][3]f64 = @splat(start);
    var values: [4]f64 = undefined;
    for (0..3) |i| points[i + 1][i] += @max(@abs(start[i]) * 0.1, 0.02);
    for (&points, &values) |p, *v| v.* = cell.miss(p);
    for (0..300) |_| {
        var order: [4]usize = .{ 0, 1, 2, 3 };
        std.mem.sort(usize, &order, &values, struct {
            fn less(of: *const [4]f64, a: usize, b: usize) bool {
                return of[a] < of[b];
            }
        }.less);
        const best = order[0];
        const worst = order[3];
        if (values[worst] - values[best] < 1e-7 * @max(values[best], 1e-9)) break;
        var middle: [3]f64 = @splat(0);
        for (order[0..3]) |o| for (0..3) |i| {
            middle[i] += points[o][i] / 3;
        };
        const along = struct {
            fn at(from: [3]f64, to: [3]f64, t: f64) [3]f64 {
                var out: [3]f64 = undefined;
                for (0..3) |i| out[i] = from[i] + (to[i] - from[i]) * t;
                return out;
            }
        }.at;
        const reflected = along(points[worst], middle, 2);
        const r = cell.miss(reflected);
        if (r < values[best]) {
            const further = along(points[worst], middle, 3);
            const e = cell.miss(further);
            if (e < r) {
                points[worst] = further;
                values[worst] = e;
            } else {
                points[worst] = reflected;
                values[worst] = r;
            }
        } else if (r < values[order[2]]) {
            points[worst] = reflected;
            values[worst] = r;
        } else {
            const nearer = along(points[worst], middle, 0.5);
            const n = cell.miss(nearer);
            if (n < values[worst]) {
                points[worst] = nearer;
                values[worst] = n;
            } else for (order[1..]) |o| {
                points[o] = along(points[o], points[best], 0.5);
                values[o] = cell.miss(points[o]);
            }
        }
    }
    var best: usize = 0;
    for (values, 0..) |v, i| if (v < values[best]) {
        best = i;
    };
    return points[best];
}

/// What the table holds of a cell: the transform from the world to the
/// cosine lobe, its corner one - `(a 0 b) (0 c 0) (d 0 1)` - with its `a`, `b`
/// and `c` times `alpha`.
fn stored(ltc: Ltc, rough: f64) [4]f32 {
    const inv = ltc.inv;
    const s = 1 / inv.c[2].z;
    const alpha = rough * rough;
    return .{
        @floatCast(inv.c[0].x * s * alpha),
        @floatCast(inv.c[2].x * s * alpha),
        @floatCast(inv.c[1].y * s * alpha),
        @floatCast(inv.c[0].z * s),
    };
}

fn roughnessAt(i: usize) f64 {
    return least_roughness + (1 - least_roughness) * @as(f64, @floatFromInt(i)) / (side - 1);
}

/// The way seen from at row `j`: a table by `sqrt(1 - cosine)`, which puts
/// more of its rows where the lobe changes fastest.
fn cosineAt(j: usize) f64 {
    const s = @as(f64, @floatFromInt(j)) / (side - 1);
    return @max(1 - s * s, 0.02);
}

/// Read as the shader reads it.
fn read(table: []const [4]f32, rough: f64, cosine: f64) [4]f64 {
    const x = std.math.clamp((rough - least_roughness) / (1 - least_roughness), 0, 1) * (side - 1);
    const y = std.math.clamp(@sqrt(@max(1 - cosine, 0)), 0, 1) * (side - 1);
    const x0: usize = @min(@as(usize, @intFromFloat(x)), side - 2);
    const y0: usize = @min(@as(usize, @intFromFloat(y)), side - 2);
    const fx = x - @as(f64, @floatFromInt(x0));
    const fy = y - @as(f64, @floatFromInt(y0));
    var out: [4]f64 = undefined;
    for (0..4) |i| {
        const a = std.math.lerp(@as(f64, table[y0 * side + x0][i]), @as(f64, table[y0 * side + x0 + 1][i]), fx);
        const b = std.math.lerp(@as(f64, table[(y0 + 1) * side + x0][i]), @as(f64, table[(y0 + 1) * side + x0 + 1][i]), fx);
        out[i] = std.math.lerp(a, b, fy);
    }
    const alpha = rough * rough;
    out[0] /= alpha;
    out[1] /= alpha;
    out[2] /= alpha;
    return out;
}

fn edge(a: V3, b: V3) f64 {
    const x = a.dot(b);
    const y = @abs(x);
    const u = 0.8543985 + (0.4965155 + 0.0145206 * y) * y;
    const w = 3.4175940 + (4.1616724 + y) * y;
    const v = u / w;
    const part = if (x > 0) v else 0.5 / @sqrt(@max(1 - x * x, 1e-7)) - v;
    return a.cross(b).z * part;
}

fn cut(a: V3, b: V3) V3 {
    return a.scale(b.z).sub(b.scale(a.z)).scale(if (a.z > 0) -1 else 1).norm();
}

fn over(a: V3, b: V3) f64 {
    if (a.z <= 0 and b.z <= 0) return 0;
    const from = if (a.z > 0) a else cut(a, b);
    const to = if (b.z > 0) b else cut(a, b);
    return edge(from, to);
}

/// How a cosine lobe sees the polygon `q` - as the shader's `rectOn`.
fn rectOn(q_in: [4]V3) f64 {
    var q = q_in;
    for (&q) |*c| c.* = c.norm();
    var sum: f64 = 0;
    for (0..4) |i| sum += over(q[i], q[(i + 1) % 4]);
    var gone: ?V3 = null;
    var back: ?V3 = null;
    for (0..4) |i| {
        const a = q[i];
        const b = q[(i + 1) % 4];
        if (a.z > 0 and b.z <= 0) gone = cut(a, b);
        if (a.z <= 0 and b.z > 0) back = cut(a, b);
    }
    if (gone != null and back != null) sum += edge(gone.?, back.?);
    return @max(sum, 0);
}

/// How far off what the table gives is: rectangles of many sizes and leans
/// over a surface, the lobe summed over each by rays.
fn check(table: []const [4]f32) void {
    var random: std.Random.DefaultPrng = .init(7);
    const r = random.random();
    var sum: f64 = 0;
    var count: f64 = 0;
    var worst: f64 = 0;
    var bright_sum: f64 = 0;
    var bright_count: f64 = 0;
    for (0..2000) |_| {
        const rough = least_roughness + (1 - least_roughness) * std.math.pow(f64, r.float(f64), 1.5);
        if (rough < 0.06) continue;
        const cosine = 0.05 + 0.95 * r.float(f64);
        const cell: Cell = .of(rough, cosine);
        const m = read(table, rough, cosine);
        // A rectangle somewhere over the surface.
        const middle: V3 = .{ .x = (r.float(f64) - 0.8) * 3, .y = (r.float(f64) - 0.5) * 3, .z = 0.5 + r.float(f64) * 2 };
        const x: V3 = .{ .x = 0.1 + r.float(f64), .y = 0, .z = 0 };
        const y: V3 = .{ .x = 0, .y = 0.1 + r.float(f64), .z = 0 };
        const corners = [4]V3{ middle.sub(x).sub(y), middle.add(x).sub(y), middle.add(x).add(y), middle.sub(x).add(y) };
        var through: [4]V3 = undefined;
        for (corners, &through) |c, *t| t.* = .{ .x = m[0] * c.x + m[1] * c.z, .y = m[2] * c.y, .z = m[3] * c.x + c.z };
        const fast = rectOn(through);
        // Rays through the lobe that meet the rectangle.
        var true_sum: f64 = 0;
        for (0..64) |i| for (0..64) |j| {
            const l = glossWay(cell.v, rough, (@as(f64, @floatFromInt(i)) + 0.5) / 64, (@as(f64, @floatFromInt(j)) + 0.5) / 64);
            const g = gloss(cell.v, l, rough);
            if (g.pdf <= 0 or l.z <= 0) continue;
            const t = middle.z / l.z;
            const at = l.scale(t).sub(middle);
            if (@abs(at.x) <= x.x and @abs(at.y) <= y.y) true_sum += g.value / g.pdf;
        };
        const truth = true_sum / (64 * 64) / cell.whole;
        const d = @abs(fast - truth);
        sum += d;
        count += 1;
        worst = @max(worst, d);
        if (truth > 0.1) {
            bright_sum += d / truth;
            bright_count += 1;
        }
    }
    std.debug.print("measured against rays: mean miss {d:.4}, worst {d:.4}; where it lights by over a tenth, {d:.1}% off in the mean ({d:.0} rectangles)\n", .{ sum / count, worst, bright_sum / bright_count * 100, count });
}

pub fn main(init: std.process.Init) !u8 {
    const io = init.io;
    const arena = init.arena.allocator();
    const args = try init.minimal.args.toSlice(arena);
    if (args.len != 2) {
        std.debug.print("usage: fit_area_lobes <out.zig>\n", .{});
        return 64;
    }
    var table: [side * side][4]f32 = undefined;
    var above: [side][3]f64 = undefined;
    var i: usize = side;
    while (i > 0) {
        i -= 1;
        const rough = roughnessAt(i);
        const alpha = rough * rough;
        var before: [3]f64 = if (i == side - 1) .{ alpha, alpha, 0 } else .{ above[0][0] * (alpha / (roughnessAt(i + 1) * roughnessAt(i + 1))), above[0][1] * (alpha / (roughnessAt(i + 1) * roughnessAt(i + 1))), 0 };
        for (0..side) |j| {
            const cell: Cell = .of(rough, cosineAt(j));
            const p = fit(cell, before);
            if (j == 0) above[0] = p;
            before = p;
            table[j * side + i] = stored(.of(p, cell.average), rough);
        }
        std.debug.print("roughness {d:.3} done\n", .{rough});
    }

    var out: std.Io.Writer.Allocating = .init(arena);
    const w = &out.writer;
    try w.writeAll(
        \\// SPDX-License-Identifier: MIT OR Apache-2.0
        \\
        \\//! Written by tools/fit_area_lobes.zig: for each roughness and each way a
        \\//! surface is seen from, the transform that makes the gloss a cosine lobe
        \\//! an `AreaLight3D`'s rectangle can be seen through in closed form. A row
        \\//! is a way seen from, by `sqrt(1 - cosine)`; across it the roughness, from
        \\//! `least_roughness` to one. Each holds `a * alpha`, `b * alpha`, `c * alpha`
        \\//! and `d` of `(a 0 b) (0 c 0) (d 0 1)`, nearly flat across the roughnesses.
        \\
        \\
    );
    try w.print("pub const side = {d};\npub const least_roughness: f32 = {d};\n\n", .{ side, least_roughness });
    try w.writeAll("pub const table = [side * side][4]f32{\n");
    for (table) |c| try w.print("    .{{ {d:.6}, {d:.6}, {d:.6}, {d:.6} }},\n", .{ c[0], c[1], c[2], c[3] });
    try w.writeAll("};\n");
    try std.Io.Dir.cwd().writeFile(io, .{ .sub_path = args[1], .data = out.written() });
    check(&table);
    return 0;
}
