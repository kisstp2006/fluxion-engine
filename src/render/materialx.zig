// SPDX-License-Identifier: MIT OR Apache-2.0

//! A MaterialX document (`.mtlx`) read as OpenPBR materials: what other programs
//! give a material as. Each `surfacematerial` in it is one, found as
//! `res://paint.mtlx#name`, and the first as `res://paint.mtlx`. An
//! `open_pbr_surface` is read as it is; a `standard_surface` by MaterialX's own
//! translation to it, and a `gltf_pbr` and a `UsdPreviewSurface` input by input.
//!
//! A document is a graph and a material here is numbers times pictures, so what
//! is read of a graph is what comes to that: an image, a channel of it (`extract`,
//! `separate`), a number times one (`multiply`), a normal map, what only passes
//! through (`dot`, `convert`, `constant`), and a nodegraph's output. Anything else
//! is said in a warning, by name, and its input keeps its default. So is what has
//! no place: a picture of an IOR, or a colour picture stored linear, which is read
//! as the sRGB every colour picture here is.
//!
//! The file is never written: `model_extract.materialx` makes `.mat3d`s of it.

const std = @import("std");
const Allocator = std.mem.Allocator;

const App = @import("../App.zig");
const assets = @import("../assets/assets.zig");
const fx_meta = @import("../fx_meta.zig");
const Color = @import("../math/color.zig").Color;
const Material3DData = @import("render3d_components.zig").Material3DData;
const openpbr = @import("shading/openpbr.zig");

const log = std.log.scoped(.fluxion_engine);

pub const extension = ".mtlx";

pub const Error = error{ BadDocument, NoMaterial } || Allocator.Error;

/// The file of a path that may name one of its materials after a `#`.
pub fn fileOf(path: []const u8) []const u8 {
    return path[0 .. std.mem.findScalar(u8, path, '#') orelse path.len];
}

/// The material a path names after a `#`.
pub fn nameOf(path: []const u8) ?[]const u8 {
    const at = std.mem.findScalar(u8, path, '#') orelse return null;
    return path[at + 1 ..];
}

/// Whether a path is of such a file.
pub fn isIt(path: []const u8) bool {
    return std.ascii.endsWithIgnoreCase(fileOf(path), extension);
}

/// A material of a document, and what could not be read of it.
pub const Surface = struct {
    name: []const u8,
    look: Material3DData,
    notes: []const []const u8,
};

pub const Role = enum { color, normal };

/// What turns a picture's path into a texture: `.none` for one that is not there.
pub const Pictures = struct {
    context: *anyopaque,
    load: *const fn (context: *anyopaque, path: []const u8, role: Role) assets.TextureHandle,
};

// -------------------------------------------------------------------------
// The XML
// -------------------------------------------------------------------------

const Attribute = struct { name: []const u8, value: []const u8 };

const Element = struct {
    tag: []const u8,
    attributes: []const Attribute = &.{},
    children: []Element = &.{},
    parent: ?*const Element = null,

    fn attribute(self: *const Element, name: []const u8) ?[]const u8 {
        for (self.attributes) |one| if (std.mem.eql(u8, one.name, name)) return one.value;
        return null;
    }

    /// A child input by its name.
    fn input(self: *const Element, name: []const u8) ?*const Element {
        for (self.children) |*child| {
            if (std.mem.eql(u8, child.tag, "input") and std.mem.eql(u8, child.attribute("name") orelse "", name)) return child;
        }
        return null;
    }

    /// A child by its name, of any kind.
    fn named(self: *const Element, name: []const u8) ?*const Element {
        for (self.children) |*child| if (std.mem.eql(u8, child.attribute("name") orelse "", name)) return child;
        return null;
    }

    /// What is said of `name` here or on what holds this: `fileprefix`, `colorspace`.
    fn inherited(self: *const Element, name: []const u8) ?[]const u8 {
        var at: ?*const Element = self;
        while (at) |one| : (at = one.parent) if (one.attribute(name)) |value| return value;
        return null;
    }
};

const Parser = struct {
    arena: Allocator,
    bytes: []const u8,
    at: usize = 0,

    fn skipSpace(self: *Parser) void {
        while (self.at < self.bytes.len and std.ascii.isWhitespace(self.bytes[self.at])) self.at += 1;
    }

    fn startsWith(self: *const Parser, text: []const u8) bool {
        return std.mem.startsWith(u8, self.bytes[self.at..], text);
    }

    /// Past what says nothing of the document: words, comments, the declaration.
    fn skipRest(self: *Parser) Error!void {
        while (self.at < self.bytes.len) {
            if (self.bytes[self.at] != '<') {
                self.at += 1;
            } else if (self.startsWith("<!--")) {
                self.at = (std.mem.findPos(u8, self.bytes, self.at, "-->") orelse return error.BadDocument) + 3;
            } else if (self.startsWith("<?")) {
                self.at = (std.mem.findPos(u8, self.bytes, self.at, "?>") orelse return error.BadDocument) + 2;
            } else if (self.startsWith("<!")) {
                self.at = (std.mem.findScalarPos(u8, self.bytes, self.at, '>') orelse return error.BadDocument) + 1;
            } else return;
        }
    }

    fn name(self: *Parser) Error![]const u8 {
        const start = self.at;
        while (self.at < self.bytes.len) : (self.at += 1) {
            const c = self.bytes[self.at];
            if (std.ascii.isWhitespace(c) or c == '=' or c == '>' or c == '/') break;
        }
        if (self.at == start) return error.BadDocument;
        return self.bytes[start..self.at];
    }

    fn unescaped(self: *Parser, text: []const u8) Error![]const u8 {
        if (std.mem.findScalar(u8, text, '&') == null) return text;
        var out: std.ArrayList(u8) = .empty;
        var i: usize = 0;
        while (i < text.len) {
            if (text[i] == '&') {
                const entities = [_][2][]const u8{ .{ "&amp;", "&" }, .{ "&lt;", "<" }, .{ "&gt;", ">" }, .{ "&quot;", "\"" }, .{ "&apos;", "'" } };
                const found = for (entities) |entity| {
                    if (std.mem.startsWith(u8, text[i..], entity[0])) break entity;
                } else null;
                if (found) |entity| {
                    try out.appendSlice(self.arena, entity[1]);
                    i += entity[0].len;
                    continue;
                }
            }
            try out.append(self.arena, text[i]);
            i += 1;
        }
        return out.items;
    }

    /// One element, and what is inside it. The parents are set once it is all read
    /// and nothing moves.
    fn element(self: *Parser, depth: u32) Error!Element {
        if (depth > 64) return error.BadDocument;
        std.debug.assert(self.bytes[self.at] == '<');
        self.at += 1;
        var out: Element = .{ .tag = try self.name() };
        var attributes: std.ArrayList(Attribute) = .empty;
        while (true) {
            self.skipSpace();
            if (self.at >= self.bytes.len) return error.BadDocument;
            if (self.startsWith("/>")) {
                self.at += 2;
                out.attributes = attributes.items;
                return out;
            }
            if (self.bytes[self.at] == '>') {
                self.at += 1;
                break;
            }
            const key = try self.name();
            self.skipSpace();
            if (self.at >= self.bytes.len or self.bytes[self.at] != '=') return error.BadDocument;
            self.at += 1;
            self.skipSpace();
            if (self.at >= self.bytes.len) return error.BadDocument;
            const quote = self.bytes[self.at];
            if (quote != '"' and quote != '\'') return error.BadDocument;
            const end = std.mem.findScalarPos(u8, self.bytes, self.at + 1, quote) orelse return error.BadDocument;
            try attributes.append(self.arena, .{ .name = key, .value = try self.unescaped(self.bytes[self.at + 1 .. end]) });
            self.at = end + 1;
        }
        out.attributes = attributes.items;
        var children: std.ArrayList(Element) = .empty;
        while (true) {
            try self.skipRest();
            if (self.at >= self.bytes.len) return error.BadDocument;
            if (self.startsWith("</")) {
                self.at = (std.mem.findScalarPos(u8, self.bytes, self.at, '>') orelse return error.BadDocument) + 1;
                out.children = children.items;
                return out;
            }
            try children.append(self.arena, try self.element(depth + 1));
        }
    }
};

fn setParents(element: *Element) void {
    for (element.children) |*child| {
        child.parent = element;
        setParents(child);
    }
}

// -------------------------------------------------------------------------
// What an input comes to
// -------------------------------------------------------------------------

/// What an input comes to: a number or a colour, times a picture where it has one.
const Source = struct {
    value: [3]f32 = .{ 1, 1, 1 },
    picture: ?[]const u8 = null,
    /// Which channel of the picture a number reads: its first if none says.
    channel: ?openpbr.Channel = null,
    /// How the picture says its numbers are stored: "" for nothing said.
    colorspace: []const u8 = "",
    tiling: ?[2]f32 = null,
    moved: ?[2]f32 = null,
    normal_scale: f32 = 1,
};

const Reader = struct {
    arena: Allocator,
    root: *const Element,
    /// What the file's pictures are beside.
    folder: []const u8,
    notes: std.ArrayList([]const u8) = .empty,
    picked: ?[2][2]f32 = null,

    fn note(self: *Reader, comptime format: []const u8, arguments: anytype) Allocator.Error!void {
        try self.notes.append(self.arena, try std.fmt.allocPrint(self.arena, format, arguments));
    }

    /// The numbers of a value: one, or three of a colour. A value with fewer has
    /// the first repeated. In the linear light a material's numbers are.
    fn numbers(self: *Reader, holder: *const Element, text: []const u8, is_color: bool) Error![3]f32 {
        var out: [3]f32 = .{ 0, 0, 0 };
        var parts = std.mem.tokenizeAny(u8, text, ", \t\n");
        var count: usize = 0;
        while (parts.next()) |part| {
            if (count == 3) break;
            // A boolean is one number, as far as a number is asked of it.
            out[count] = if (std.mem.eql(u8, part, "true")) 1 else std.fmt.parseFloat(f32, part) catch 0;
            count += 1;
        }
        if (count == 1) out = @splat(out[0]);
        if (!is_color) return out;
        const space = holder.inherited("colorspace") orelse "lin_rec709";
        return self.toLinear(out, space);
    }

    fn toLinear(self: *Reader, color: [3]f32, space: []const u8) Error![3]f32 {
        const named = struct {
            fn is(given: []const u8, comptime names: []const []const u8) bool {
                for (names) |one| if (std.mem.eql(u8, given, one)) return true;
                return false;
            }
        }.is;
        if (named(space, &.{ "lin_rec709", "lin_rec709_scene", "none", "raw", "" })) return color;
        if (named(space, &.{ "srgb_texture", "g22_rec709", "gamma22" })) {
            var out = color;
            for (&out) |*c| c.* = if (c.* <= 0.04045) c.* / 12.92 else std.math.pow(f32, (c.* + 0.055) / 1.055, 2.4);
            return out;
        }
        if (named(space, &.{ "acescg", "lin_ap1", "lin_ap1_scene" })) {
            const c = color;
            return .{
                1.70505 * c[0] - 0.62179 * c[1] - 0.08326 * c[2],
                -0.13026 * c[0] + 1.14080 * c[1] - 0.01055 * c[2],
                -0.02400 * c[0] - 0.12897 * c[1] + 1.15297 * c[2],
            };
        }
        try self.note("a colour in {s} is read as linear, as that is not known here", .{space});
        return color;
    }

    /// The node `name` where `scope`'s children are, or else in the document.
    fn nodeNamed(self: *Reader, scope: *const Element, name: []const u8) ?*const Element {
        if (scope.named(name)) |found| return found;
        return self.root.named(name);
    }

    /// What `input` comes to: its value, or what it is connected to.
    fn sourceOf(self: *Reader, input: *const Element, is_color: bool, depth: u32) Error!Source {
        if (depth > 32) return .{};
        const scope = input.parent orelse self.root;
        if (input.attribute("nodename")) |name| {
            // A node's own input is connected within what holds the node.
            const holder = if (std.mem.eql(u8, scope.tag, "nodegraph")) scope else scope.parent orelse self.root;
            const node = self.nodeNamed(holder, name) orelse {
                try self.note("the node {s} is not in the document", .{name});
                return .{};
            };
            return self.nodeSource(node, input.attribute("output"), is_color, depth + 1);
        }
        if (input.attribute("nodegraph")) |name| {
            const graph = self.root.named(name) orelse {
                try self.note("the nodegraph {s} is not in the document", .{name});
                return .{};
            };
            return self.graphSource(graph, input.attribute("output"), is_color, depth + 1);
        }
        if (input.attribute("value")) |text| return .{ .value = try self.numbers(input, text, is_color) };
        return .{};
    }

    fn graphSource(self: *Reader, graph: *const Element, output: ?[]const u8, is_color: bool, depth: u32) Error!Source {
        for (graph.children) |*child| {
            if (!std.mem.eql(u8, child.tag, "output")) continue;
            if (output) |wanted| if (!std.mem.eql(u8, child.attribute("name") orelse "", wanted)) continue;
            return self.sourceOf(child, is_color, depth + 1);
        }
        try self.note("the nodegraph {s} has no output {s}", .{ graph.attribute("name") orelse "?", output orelse "" });
        return .{};
    }

    /// `input` of `node`, or nothing.
    fn nodeInput(self: *Reader, node: *const Element, name: []const u8, is_color: bool, depth: u32) Error!?Source {
        const input = node.input(name) orelse return null;
        return try self.sourceOf(input, is_color, depth + 1);
    }

    fn nodeSource(self: *Reader, node: *const Element, output: ?[]const u8, is_color: bool, depth: u32) Error!Source {
        const tag = node.tag;
        const eql = std.mem.eql;
        if (eql(u8, tag, "image") or eql(u8, tag, "tiledimage") or eql(u8, tag, "gltf_image") or eql(u8, tag, "gltf_colorimage")) {
            return self.imageSource(node, is_color);
        }
        if (eql(u8, tag, "dot") or eql(u8, tag, "convert")) {
            return try self.nodeInput(node, "in", is_color, depth) orelse .{};
        }
        if (eql(u8, tag, "constant")) return try self.nodeInput(node, "value", is_color, depth) orelse .{};
        if (eql(u8, tag, "normalmap")) {
            var source = try self.nodeInput(node, "in", false, depth) orelse Source{};
            if (node.input("scale")) |scale| source.normal_scale = (try self.numbers(scale, scale.attribute("value") orelse "1", false))[0];
            return source;
        }
        if (eql(u8, tag, "extract")) {
            var source = try self.nodeInput(node, "in", is_color, depth) orelse Source{};
            const index = if (node.input("index")) |at| std.fmt.parseInt(u8, at.attribute("value") orelse "0", 10) catch 0 else 0;
            return channelOf(source: {
                source.value = @splat(source.value[@min(index, 2)]);
                break :source source;
            }, index);
        }
        if (std.mem.startsWith(u8, tag, "separate")) {
            var source = try self.nodeInput(node, "in", is_color, depth) orelse Source{};
            const last = if (output) |one| one[one.len - 1] else 'x';
            const index: u8 = switch (last) {
                'x', 'r' => 0,
                'y', 'g' => 1,
                'z', 'b' => 2,
                else => 3,
            };
            source.value = @splat(source.value[@min(index, 2)]);
            return channelOf(source, index);
        }
        if (eql(u8, tag, "multiply")) {
            const first = try self.nodeInput(node, "in1", is_color, depth) orelse Source{};
            const second = try self.nodeInput(node, "in2", is_color, depth) orelse Source{};
            if (first.picture != null and second.picture != null) {
                try self.note("{s} multiplies two pictures, and the first is read", .{node.attribute("name") orelse "a node"});
            }
            var out = if (first.picture != null) first else second;
            for (&out.value, first.value, second.value) |*into, a, b| into.* = a * b;
            return out;
        }
        try self.note("{s}, a {s}, is not read: its input keeps its default", .{ node.attribute("name") orelse "a node", tag });
        return .{};
    }

    fn channelOf(source: Source, index: u8) Source {
        var out = source;
        out.channel = switch (index) {
            0 => .red,
            1 => .green,
            2 => .blue,
            else => .alpha,
        };
        return out;
    }

    fn imageSource(self: *Reader, node: *const Element, is_color: bool) Error!Source {
        const file = node.input("file") orelse {
            try self.note("{s} names no file", .{node.attribute("name") orelse "an image"});
            return .{};
        };
        const given = file.attribute("value") orelse "";
        var source: Source = .{ .colorspace = file.inherited("colorspace") orelse "" };
        source.picture = try self.picturePath(file, given);
        const factor = node.input("factor");
        if (factor) |held| source.value = try self.numbers(held, held.attribute("value") orelse "1", is_color);
        for ([_][]const u8{ "uvtiling", "uv_scale" }) |name| if (node.input(name)) |held| {
            const numbers_of = try self.numbers(held, held.attribute("value") orelse "1", false);
            source.tiling = .{ numbers_of[0], numbers_of[1] };
        };
        for ([_][]const u8{ "uvoffset", "uv_offset" }) |name| if (node.input(name)) |held| {
            const numbers_of = try self.numbers(held, held.attribute("value") orelse "0", false);
            source.moved = .{ numbers_of[0], numbers_of[1] };
        };
        return source;
    }

    /// Beside the document, under what its prefix says, the way a project path is.
    fn picturePath(self: *Reader, file: *const Element, given: []const u8) Error!?[]const u8 {
        if (given.len == 0) return null;
        const text = try std.fmt.allocPrint(self.arena, "{s}{s}", .{ file.inherited("fileprefix") orelse "", given });
        const slashed = try self.arena.dupe(u8, text);
        std.mem.replaceScalar(u8, slashed, '\\', '/');
        if (std.mem.find(u8, slashed, "<UDIM>") != null or std.mem.find(u8, slashed, "<UVTILE>") != null) {
            try self.note("{s} is a picture in tiles, which are not read", .{given});
            return null;
        }
        if (slashed[0] == '/' or std.mem.find(u8, slashed, "://") != null or (slashed.len > 1 and slashed[1] == ':')) {
            try self.note("{s} is outside the project, and is not read", .{given});
            return null;
        }
        const scheme = "res://";
        var parts: std.ArrayList([]const u8) = .empty;
        var folder = std.mem.splitScalar(u8, if (std.mem.startsWith(u8, self.folder, scheme)) self.folder[scheme.len..] else self.folder, '/');
        while (folder.next()) |part| if (part.len > 0) try parts.append(self.arena, part);
        var walked = std.mem.splitScalar(u8, slashed, '/');
        while (walked.next()) |part| {
            if (part.len == 0 or std.mem.eql(u8, part, ".")) continue;
            if (std.mem.eql(u8, part, "..")) {
                if (parts.items.len == 0) {
                    try self.note("{s} is outside the project, and is not read", .{given});
                    return null;
                }
                _ = parts.pop();
                continue;
            }
            try parts.append(self.arena, part);
        }
        const joined = try std.mem.join(self.arena, "/", parts.items);
        return try std.fmt.allocPrint(self.arena, "{s}{s}", .{ scheme, joined });
    }
};

// -------------------------------------------------------------------------
// What each kind of surface's inputs are
// -------------------------------------------------------------------------

/// An input of a surface: `target` the specification's name of what it sets, here
/// `times` what it says, and `default` what it is where the file does not say.
const Row = struct {
    name: []const u8,
    target: []const u8,
    default: []const u8 = "",
    times: f32 = 1,
    /// Read as the document's colour space, not as a plain number.
    color: bool = false,
};

const open_pbr_rows = [_]Row{
    .{ .name = "base_weight", .target = "base_weight", .default = "1" },
    .{ .name = "base_color", .target = "base_color", .default = "0.8, 0.8, 0.8", .color = true },
    .{ .name = "base_diffuse_roughness", .target = "base_diffuse_roughness", .default = "0" },
    .{ .name = "base_metalness", .target = "base_metalness", .default = "0" },
    .{ .name = "specular_weight", .target = "specular_weight", .default = "1" },
    .{ .name = "specular_color", .target = "specular_color", .default = "1, 1, 1", .color = true },
    .{ .name = "specular_roughness", .target = "specular_roughness", .default = "0.3" },
    .{ .name = "specular_ior", .target = "specular_ior", .default = "1.5" },
    .{ .name = "specular_roughness_anisotropy", .target = "specular_roughness_anisotropy", .default = "0" },
    .{ .name = "transmission_weight", .target = "transmission_weight", .default = "0" },
    .{ .name = "transmission_color", .target = "transmission_color", .default = "1, 1, 1", .color = true },
    .{ .name = "transmission_depth", .target = "transmission_depth", .default = "0" },
    .{ .name = "transmission_scatter", .target = "transmission_scatter", .default = "0, 0, 0", .color = true },
    .{ .name = "transmission_scatter_anisotropy", .target = "transmission_scatter_anisotropy", .default = "0" },
    .{ .name = "transmission_dispersion_scale", .target = "transmission_dispersion_scale", .default = "0" },
    .{ .name = "transmission_dispersion_abbe_number", .target = "transmission_dispersion_abbe_number", .default = "20" },
    .{ .name = "subsurface_weight", .target = "subsurface_weight", .default = "0" },
    .{ .name = "subsurface_color", .target = "subsurface_color", .default = "0.8, 0.8, 0.8", .color = true },
    .{ .name = "subsurface_radius", .target = "subsurface_radius", .default = "1" },
    .{ .name = "subsurface_radius_scale", .target = "subsurface_radius_scale", .default = "1, 0.5, 0.25", .color = true },
    .{ .name = "subsurface_scatter_anisotropy", .target = "subsurface_scatter_anisotropy", .default = "0" },
    .{ .name = "fuzz_weight", .target = "fuzz_weight", .default = "0" },
    .{ .name = "fuzz_color", .target = "fuzz_color", .default = "1, 1, 1", .color = true },
    .{ .name = "fuzz_roughness", .target = "fuzz_roughness", .default = "0.5" },
    .{ .name = "coat_weight", .target = "coat_weight", .default = "0" },
    .{ .name = "coat_color", .target = "coat_color", .default = "1, 1, 1", .color = true },
    .{ .name = "coat_roughness", .target = "coat_roughness", .default = "0" },
    .{ .name = "coat_roughness_anisotropy", .target = "coat_roughness_anisotropy", .default = "0" },
    .{ .name = "coat_ior", .target = "coat_ior", .default = "1.6" },
    .{ .name = "coat_darkening", .target = "coat_darkening", .default = "1" },
    .{ .name = "thin_film_weight", .target = "thin_film_weight", .default = "0" },
    .{ .name = "thin_film_thickness", .target = "thin_film_thickness", .default = "0.5" },
    .{ .name = "thin_film_ior", .target = "thin_film_ior", .default = "1.4" },
    .{ .name = "emission_luminance", .target = "emission_luminance", .default = "0" },
    .{ .name = "emission_color", .target = "emission_color", .default = "1, 1, 1", .color = true },
    .{ .name = "geometry_opacity", .target = "geometry_opacity", .default = "1" },
    .{ .name = "geometry_thin_walled", .target = "geometry_thin_walled", .default = "false" },
    .{ .name = "geometry_normal", .target = "geometry_normal" },
    .{ .name = "geometry_coat_normal", .target = "geometry_coat_normal" },
    .{ .name = "geometry_tangent", .target = "geometry_tangent" },
    .{ .name = "geometry_coat_tangent", .target = "geometry_coat_tangent" },
};

/// By `standard_surface_to_open_pbr`, but that a light of `emission` one is one of
/// the engine's units, as its weight is meant: the graph's one nit would be dark.
const standard_rows = [_]Row{
    .{ .name = "base", .target = "base_weight", .default = "1" },
    .{ .name = "base_color", .target = "base_color", .default = "0.8, 0.8, 0.8", .color = true },
    .{ .name = "diffuse_roughness", .target = "base_diffuse_roughness", .default = "0" },
    .{ .name = "metalness", .target = "base_metalness", .default = "0" },
    .{ .name = "specular", .target = "specular_weight", .default = "1" },
    .{ .name = "specular_color", .target = "specular_color", .default = "1, 1, 1", .color = true },
    .{ .name = "specular_roughness", .target = "specular_roughness", .default = "0.2" },
    .{ .name = "specular_IOR", .target = "specular_ior", .default = "1.5" },
    .{ .name = "specular_anisotropy", .target = "specular_roughness_anisotropy", .default = "0" },
    .{ .name = "specular_rotation", .target = "geometry_tangent_rotation", .default = "0", .times = std.math.tau },
    .{ .name = "transmission", .target = "transmission_weight", .default = "0" },
    .{ .name = "transmission_color", .target = "transmission_color", .default = "1, 1, 1", .color = true },
    .{ .name = "transmission_depth", .target = "transmission_depth", .default = "0" },
    .{ .name = "transmission_scatter", .target = "transmission_scatter", .default = "0, 0, 0", .color = true },
    .{ .name = "transmission_scatter_anisotropy", .target = "transmission_scatter_anisotropy", .default = "0" },
    .{ .name = "transmission_dispersion", .target = "transmission_dispersion_scale", .default = "0" },
    .{ .name = "subsurface", .target = "subsurface_weight", .default = "0" },
    .{ .name = "subsurface_color", .target = "subsurface_color", .default = "1, 1, 1", .color = true },
    .{ .name = "subsurface_radius", .target = "subsurface_radius_scale", .default = "1, 1, 1", .color = true },
    .{ .name = "subsurface_scale", .target = "subsurface_radius", .default = "1" },
    .{ .name = "subsurface_anisotropy", .target = "subsurface_scatter_anisotropy", .default = "0" },
    .{ .name = "sheen", .target = "fuzz_weight", .default = "0" },
    .{ .name = "sheen_color", .target = "fuzz_color", .default = "1, 1, 1", .color = true },
    .{ .name = "sheen_roughness", .target = "fuzz_roughness", .default = "0.3" },
    .{ .name = "coat", .target = "coat_weight", .default = "0" },
    .{ .name = "coat_color", .target = "coat_color", .default = "1, 1, 1", .color = true },
    .{ .name = "coat_roughness", .target = "coat_roughness", .default = "0.1" },
    .{ .name = "coat_anisotropy", .target = "coat_roughness_anisotropy", .default = "0" },
    .{ .name = "coat_IOR", .target = "coat_ior", .default = "1.5" },
    .{ .name = "coat_affect_roughness", .target = "coat_darkening", .default = "0" },
    .{ .name = "thin_film_thickness", .target = "thin_film_thickness", .default = "0", .times = 0.001 },
    .{ .name = "thin_film_IOR", .target = "thin_film_ior", .default = "1.5" },
    .{ .name = "emission", .target = "emission_luminance", .default = "0", .times = openpbr.nits_per_unit },
    .{ .name = "emission_color", .target = "emission_color", .default = "1, 1, 1", .color = true },
    .{ .name = "opacity", .target = "geometry_opacity", .default = "1" },
    .{ .name = "thin_walled", .target = "geometry_thin_walled", .default = "false" },
    .{ .name = "normal", .target = "geometry_normal" },
    .{ .name = "coat_normal", .target = "geometry_coat_normal" },
    .{ .name = "tangent", .target = "geometry_tangent" },
};

const gltf_rows = [_]Row{
    .{ .name = "base_color", .target = "base_color", .default = "1, 1, 1", .color = true },
    .{ .name = "metallic", .target = "base_metalness", .default = "1" },
    .{ .name = "roughness", .target = "specular_roughness", .default = "1" },
    .{ .name = "normal", .target = "geometry_normal" },
    .{ .name = "occlusion", .target = "occlusion" },
    .{ .name = "transmission", .target = "transmission_weight", .default = "0" },
    .{ .name = "specular", .target = "specular_weight", .default = "1" },
    .{ .name = "specular_color", .target = "specular_color", .default = "1, 1, 1", .color = true },
    .{ .name = "ior", .target = "specular_ior", .default = "1.5" },
    .{ .name = "alpha", .target = "geometry_opacity", .default = "1" },
    .{ .name = "iridescence", .target = "thin_film_weight", .default = "0" },
    .{ .name = "iridescence_ior", .target = "thin_film_ior", .default = "1.3" },
    .{ .name = "iridescence_thickness", .target = "thin_film_thickness", .default = "100", .times = 0.001 },
    .{ .name = "sheen_color", .target = "fuzz_color", .default = "0, 0, 0", .color = true },
    .{ .name = "sheen_roughness", .target = "fuzz_roughness", .default = "0" },
    .{ .name = "clearcoat", .target = "coat_weight", .default = "0" },
    .{ .name = "clearcoat_roughness", .target = "coat_roughness", .default = "0" },
    .{ .name = "clearcoat_normal", .target = "geometry_coat_normal" },
    .{ .name = "emissive", .target = "emission_color", .default = "0, 0, 0", .color = true },
    .{ .name = "emissive_strength", .target = "emission_luminance", .default = "1", .times = openpbr.nits_per_unit },
    .{ .name = "attenuation_distance", .target = "transmission_depth", .default = "0" },
    .{ .name = "attenuation_color", .target = "transmission_color", .default = "1, 1, 1", .color = true },
    .{ .name = "anisotropy_strength", .target = "specular_roughness_anisotropy", .default = "0" },
    .{ .name = "anisotropy_rotation", .target = "geometry_tangent_rotation", .default = "0" },
};

const usd_rows = [_]Row{
    .{ .name = "diffuseColor", .target = "base_color", .default = "0.18, 0.18, 0.18", .color = true },
    .{ .name = "emissiveColor", .target = "emission_color", .default = "0, 0, 0", .color = true },
    .{ .name = "metallic", .target = "base_metalness", .default = "0" },
    .{ .name = "roughness", .target = "specular_roughness", .default = "0.5" },
    .{ .name = "clearcoat", .target = "coat_weight", .default = "0" },
    .{ .name = "clearcoatRoughness", .target = "coat_roughness", .default = "0.01" },
    .{ .name = "opacity", .target = "geometry_opacity", .default = "1" },
    .{ .name = "ior", .target = "specular_ior", .default = "1.5" },
    .{ .name = "normal", .target = "geometry_normal" },
    .{ .name = "occlusion", .target = "occlusion" },
};

const Kind = struct {
    tag: []const u8,
    rows: []const Row,
    /// What is more than one input's: `standard_surface_to_open_pbr`'s, say.
    finish: ?*const fn (read: *const Read, look: *Material3DData) void = null,
};

const kinds = [_]Kind{
    .{ .tag = "open_pbr_surface", .rows = &open_pbr_rows },
    .{ .tag = "standard_surface", .rows = &standard_rows, .finish = finishStandard },
    .{ .tag = "gltf_pbr", .rows = &gltf_rows, .finish = finishGltf },
    .{ .tag = "UsdPreviewSurface", .rows = &usd_rows, .finish = finishUsd },
};

/// What a kind's inputs came to, for what is more than one's.
const Read = struct {
    rows: []const Row,
    sources: []const Source,

    fn of(self: *const Read, name: []const u8) Source {
        for (self.rows, self.sources) |row, source| if (std.mem.eql(u8, row.name, name)) return source;
        return .{};
    }
};

fn finishStandard(read_of: *const Read, look: *Material3DData) void {
    const open = &look.openpbr;
    const coat = read_of.of("coat");
    const metal = read_of.of("metalness");
    const color = read_of.of("specular_color");
    // A metal takes the base colour for its reflectivity, not `specular`.
    if (metal.picture == null and metal.value[0] > 0) open.specular_weight = 1;
    if (color.picture == null and color.value[0] == 0 and color.value[1] == 0 and color.value[2] == 0) open.specular_color = .white;
    // The coat's colour goes into what is under it, as a weight's worth.
    const coat_color = read_of.of("coat_color");
    if (coat_color.picture == null and coat.picture == null) {
        const base = read_of.of("base_color");
        look.albedo_color = Color.fromLinear(
            base.value[0] * std.math.lerp(1, coat_color.value[0], coat.value[0]),
            base.value[1] * std.math.lerp(1, coat_color.value[1], coat.value[0]),
            base.value[2] * std.math.lerp(1, coat_color.value[2], coat.value[0]),
            look.albedo_color.a,
        );
    }
    // A coat over metal is left out of the translation.
    if (coat.picture == null and metal.picture == null and coat.value[0] * metal.value[0] > 0) open.coat_weight = 0;
    const roughness = read_of.of("sheen_roughness");
    if (roughness.picture == null) open.fuzz_roughness = std.math.pow(f32, roughness.value[0], 0.4);
    const film = read_of.of("thin_film_thickness");
    open.thin_film_weight = if (film.picture != null or film.value[0] > 0) 1 else 0;
}

fn finishGltf(read_of: *const Read, look: *Material3DData) void {
    const open = &look.openpbr;
    const sheen = read_of.of("sheen_color");
    open.fuzz_weight = if (sheen.picture != null or sheen.value[0] + sheen.value[1] + sheen.value[2] > 0) 1 else 0;
}

fn finishUsd(_: *const Read, look: *Material3DData) void {
    // Its given light is a colour alone.
    look.openpbr.emission_luminance = openpbr.nits_per_unit;
}

// -------------------------------------------------------------------------
// A material from what its inputs came to
// -------------------------------------------------------------------------

const Applier = struct {
    reader: *Reader,
    pictures: Pictures,
    look: *Material3DData,

    fn texture(self: *Applier, source: Source, role: Role) assets.TextureHandle {
        const path = source.picture orelse return .none;
        const handle = self.pictures.load(self.pictures.context, path, role);
        if (handle.isNone()) self.reader.note("the picture {s} is not there", .{path}) catch {};
        // The one place a material has for it: the first said, and any other told of.
        if (source.tiling != null or source.moved != null) {
            const place: [2][2]f32 = .{ source.tiling orelse .{ 1, 1 }, source.moved orelse .{ 0, 0 } };
            if (self.reader.picked) |held| {
                if (!std.meta.eql(held, place)) self.reader.note("{s} is laid otherwise than the material's first picture, and is laid as that", .{path}) catch {};
            } else {
                self.reader.picked = place;
                self.look.uv_scale = .init(place[0][0], place[0][1]);
                self.look.uv_offset = .init(place[1][0], place[1][1]);
            }
        }
        return handle;
    }

    fn map(self: *Applier, source: Source) openpbr.Map {
        if (source.picture == null) return .{};
        return .{ .texture = self.texture(source, .color), .channel = source.channel orelse .red };
    }

    /// What is to be read as sRGB and is said to be otherwise.
    fn colorPicture(self: *Applier, source: Source, name: []const u8) assets.TextureHandle {
        if (source.picture == null) return .none;
        const space = source.colorspace;
        if (std.mem.startsWith(u8, space, "lin_") or std.mem.eql(u8, space, "raw") or std.mem.eql(u8, space, "acescg")) {
            self.reader.note("{s}'s picture is stored as {s}, and is read as sRGB", .{ name, space }) catch {};
        }
        return self.texture(source, .color);
    }

    fn set(self: *Applier, target: []const u8, source: Source, times: f32) Error!void {
        const eql = std.mem.eql;
        const look = self.look;
        const open = &look.openpbr;
        const value = source.value[0] * times;
        const color = Color.fromLinear(source.value[0], source.value[1], source.value[2], 1);
        if (eql(u8, target, "base_color")) {
            look.albedo_color = color;
            look.albedo_texture = self.colorPicture(source, target);
        } else if (eql(u8, target, "base_metalness")) {
            look.metallic = value;
            open.base_metalness_map = self.map(source);
        } else if (eql(u8, target, "specular_roughness")) {
            look.roughness = value;
            open.specular_roughness_map = self.map(source);
        } else if (eql(u8, target, "specular_ior")) {
            look.ior = value;
            if (source.picture != null) try self.reader.note("an IOR's picture is not read", .{});
        } else if (eql(u8, target, "emission_color")) {
            look.emission = color;
            look.emission_texture = self.colorPicture(source, target);
        } else if (eql(u8, target, "geometry_opacity")) {
            look.albedo_color.a = value;
            open.geometry_opacity_map = self.map(source);
            if (value < 1 or source.picture != null) look.transparency = .alpha;
        } else if (eql(u8, target, "geometry_normal")) {
            if (source.picture != null) {
                look.normal_texture = self.texture(source, .normal);
                look.normal_scale = source.normal_scale;
            }
        } else if (eql(u8, target, "geometry_coat_normal")) {
            if (source.picture != null) open.geometry_coat_normal_map = self.texture(source, .normal);
        } else if (eql(u8, target, "geometry_tangent")) {
            if (source.picture != null) open.geometry_tangent_map = self.texture(source, .color);
        } else if (eql(u8, target, "geometry_coat_tangent")) {
            if (source.picture != null) open.geometry_coat_tangent_map = self.texture(source, .color);
        } else if (eql(u8, target, "geometry_thin_walled")) {
            open.geometry_thin_walled = value != 0;
        } else if (eql(u8, target, "occlusion")) {
            if (source.picture != null) look.occlusion_texture = self.texture(source, .color);
        } else {
            try self.setNumbers(target, source, value, color);
        }
    }

    /// One of OpenPBR's own by its name: its number or its colour, and its picture
    /// where it has a field for one.
    fn setNumbers(self: *Applier, target: []const u8, source: Source, value: f32, color: Color) Error!void {
        const open = &self.look.openpbr;
        inline for (comptime ownNumbers()) |name| {
            if (std.mem.eql(u8, name, target)) {
                const field = &@field(open, name);
                const map_name = name ++ "_map";
                if (@TypeOf(field.*) == f32) field.* = value else field.* = color;
                if (@hasField(openpbr.Numbers, map_name)) {
                    const map_field = &@field(open, map_name);
                    if (@TypeOf(map_field.*) == openpbr.Map) {
                        map_field.* = self.map(source);
                    } else {
                        map_field.* = self.colorPicture(source, target);
                    }
                } else if (source.picture != null) {
                    try self.reader.note("{s} has no picture here", .{target});
                }
                return;
            }
        }
        try self.reader.note("{s} has no place here", .{target});
    }
};

/// The names of OpenPBR's own numbers and colours.
fn ownNumbers() []const []const u8 {
    var names: []const []const u8 = &.{};
    for (fx_meta.fields(openpbr.Numbers)) |field| {
        if (field.type == f32 or field.type == Color) names = names ++ &[_][]const u8{field.name};
    }
    return names;
}

fn surfaceOf(arena: Allocator, root: *const Element, node: *const Element, name: []const u8, folder: []const u8, pictures: Pictures) Error!?Surface {
    const kind = for (kinds) |one| {
        if (std.mem.eql(u8, one.tag, node.tag)) break one;
    } else return null;
    var reader: Reader = .{ .arena = arena, .root = root, .folder = folder };
    var look: Material3DData = .{ .shading = .openpbr };
    var applier: Applier = .{ .reader = &reader, .pictures = pictures, .look = &look };
    const sources = try arena.alloc(Source, kind.rows.len);
    for (kind.rows, sources) |row, *source| {
        if (node.input(row.name)) |input| {
            source.* = try reader.sourceOf(input, row.color, 0);
        } else {
            source.* = .{ .value = if (row.default.len == 0) @splat(0) else try reader.numbers(root, row.default, false) };
        }
        if (row.default.len == 0 and source.picture == null) continue;
        try applier.set(row.target, source.*, row.times);
    }
    for (node.children) |*child| {
        if (!std.mem.eql(u8, child.tag, "input")) continue;
        const said = child.attribute("name") orelse continue;
        const known = for (kind.rows) |row| {
            if (std.mem.eql(u8, row.name, said)) break true;
        } else false;
        if (!known) try reader.note("{s}'s {s} has no place here", .{ kind.tag, said });
    }
    if (kind.finish) |finish| {
        const read_of: Read = .{ .rows = kind.rows, .sources = sources };
        finish(&read_of, &look);
    }
    return .{ .name = name, .look = look, .notes = reader.notes.items };
}

/// Every material of a document whose file is in `folder`: each surface a
/// `surfacematerial` names, or, in a document with none, each surface in it. The
/// arena keeps what comes back.
pub fn read(arena: Allocator, bytes: []const u8, folder: []const u8, pictures: Pictures) Error![]Surface {
    var parser: Parser = .{ .arena = arena, .bytes = bytes };
    try parser.skipRest();
    if (parser.at >= bytes.len) return error.BadDocument;
    const root = try arena.create(Element);
    root.* = try parser.element(0);
    setParents(root);
    if (!std.mem.eql(u8, root.tag, "materialx")) return error.BadDocument;

    var out: std.ArrayList(Surface) = .empty;
    for (root.children) |*child| {
        if (!std.mem.eql(u8, child.tag, "surfacematerial")) continue;
        const name = child.attribute("name") orelse continue;
        const input = child.input("surfaceshader") orelse continue;
        const shader = input.attribute("nodename") orelse continue;
        const node = root.named(shader) orelse continue;
        if (try surfaceOf(arena, root, node, name, folder, pictures)) |surface| {
            try out.append(arena, surface);
        } else {
            log.warn("the material {s} is a {s}, which is not read", .{ name, node.tag });
        }
    }
    if (out.items.len == 0) {
        for (root.children) |*child| {
            const name = child.attribute("name") orelse continue;
            if (try surfaceOf(arena, root, child, name, folder, pictures)) |surface| try out.append(arena, surface);
        }
    }
    if (out.items.len == 0) return error.NoMaterial;
    return out.items;
}

// -------------------------------------------------------------------------
// In the project
// -------------------------------------------------------------------------

fn loadPicture(context: *anyopaque, path: []const u8, role: Role) assets.TextureHandle {
    const app: *App = @ptrCast(@alignCast(context));
    return app.assets.findTexture(path) orelse app.assets.loadTexture(path, .{
        .mips = true,
        .wrap = .repeat,
        .role = if (role == .normal) .normal else .color,
    }) catch .none;
}

/// Pictures read through the project.
pub fn projectPictures(app: *App) Pictures {
    return .{ .context = app, .load = loadPicture };
}

/// The folder a project file's pictures are named from.
pub fn folderOf(file: []const u8) []const u8 {
    return std.fs.path.dirnamePosix(file) orelse "";
}

/// The material a path names, its document's text being `bytes`: the one after its
/// `#`, or the first. What it could not read is said in warnings.
pub fn materialOf(app: *App, path: []const u8, bytes: []const u8) !Material3DData {
    var arena: std.heap.ArenaAllocator = .init(app.gpa);
    defer arena.deinit();
    const file = fileOf(path);
    const surfaces = try read(arena.allocator(), bytes, folderOf(file), projectPictures(app));
    const wanted = nameOf(path);
    const chosen = for (surfaces) |surface| {
        if (wanted == null or std.mem.eql(u8, wanted.?, surface.name)) break surface;
    } else return error.NoMaterial;
    for (chosen.notes) |said| log.warn("{s}, the material {s}: {s}", .{ file, chosen.name, said });
    return chosen.look;
}

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

const testing = std.testing;

/// Hands out a texture for each path it is asked for, and keeps them.
const Fake = struct {
    paths: [16][]const u8 = undefined,
    roles: [16]Role = undefined,
    count: u32 = 0,

    fn load(context: *anyopaque, path: []const u8, role: Role) assets.TextureHandle {
        const self: *Fake = @ptrCast(@alignCast(context));
        for (self.paths[0..self.count], 0..) |one, at| {
            if (std.mem.eql(u8, one, path)) return .{ .index = @intCast(at + 1), .generation = 1 };
        }
        self.paths[self.count] = path;
        self.roles[self.count] = role;
        self.count += 1;
        return .{ .index = self.count, .generation = 1 };
    }

    fn pictures(self: *Fake) Pictures {
        return .{ .context = self, .load = load };
    }
};

fn readText(arena: Allocator, fake: *Fake, text: []const u8) ![]Surface {
    return read(arena, text, "res://paint", fake.pictures());
}

test "an OpenPBR surface is read by the specification's names, what it does not say being the specification's default" {
    var memory: std.heap.ArenaAllocator = .init(testing.allocator);
    defer memory.deinit();
    var fake: Fake = .{};
    const surfaces = try readText(memory.allocator(), &fake,
        \\<?xml version="1.0"?>
        \\<!-- a comment > with a bracket -->
        \\<materialx version="1.39" colorspace="lin_rec709">
        \\  <open_pbr_surface name="shader" type="surfaceshader">
        \\    <input name="base_color" type="color3" value="0.5, 0.25, 0.125" />
        \\    <input name="base_metalness" type="float" value="0.5" />
        \\    <input name="coat_weight" type="float" value="0.75" />
        \\    <input name="geometry_thin_walled" type="boolean" value="true" />
        \\  </open_pbr_surface>
        \\  <surfacematerial name="Painted" type="material">
        \\    <input name="surfaceshader" type="surfaceshader" nodename="shader" />
        \\  </surfacematerial>
        \\</materialx>
    );
    try testing.expectEqual(@as(usize, 1), surfaces.len);
    const look = surfaces[0].look;
    try testing.expectEqualStrings("Painted", surfaces[0].name);
    try testing.expectEqual(.openpbr, look.shading);
    try testing.expectEqual(@as(f32, 0.5), look.metallic);
    try testing.expectEqual(@as(f32, 0.3), look.roughness);
    try testing.expectEqual(@as(f32, 0.75), look.openpbr.coat_weight);
    try testing.expectEqual(@as(f32, 1.6), look.openpbr.coat_ior);
    try testing.expect(look.openpbr.geometry_thin_walled);
    try testing.expectEqual(@as(usize, 0), surfaces[0].notes.len);
    const linear = Color.fromLinear(0.5, 0.25, 0.125, 1);
    try testing.expectApproxEqAbs(linear.r, look.albedo_color.r, 0.0001);
    // No light is given off until its luminance says so.
    try testing.expectEqual(@as(f32, 0), look.openpbr.emission_luminance);
}

test "pictures are followed through a nodegraph, an extract, a multiply and a normal map, beside the document" {
    var memory: std.heap.ArenaAllocator = .init(testing.allocator);
    defer memory.deinit();
    var fake: Fake = .{};
    const surfaces = try readText(memory.allocator(), &fake,
        \\<materialx version="1.39" fileprefix="textures/">
        \\  <nodegraph name="graph">
        \\    <tiledimage name="packed" type="color3">
        \\      <input name="file" type="filename" value="orm.png" />
        \\      <input name="uvtiling" type="vector2" value="2, 3" />
        \\    </tiledimage>
        \\    <extract name="rough" type="float">
        \\      <input name="in" type="color3" nodename="packed" />
        \\      <input name="index" type="integer" value="1" />
        \\    </extract>
        \\    <image name="albedo" type="color3">
        \\      <input name="file" type="filename" value="../albedo.png" colorspace="srgb_texture" />
        \\    </image>
        \\    <multiply name="tinted" type="color3">
        \\      <input name="in1" type="color3" nodename="albedo" />
        \\      <input name="in2" type="color3" value="0.5, 0.5, 0.5" />
        \\    </multiply>
        \\    <image name="bumps" type="vector3"><input name="file" type="filename" value="bumps.png" /></image>
        \\    <normalmap name="bent" type="vector3">
        \\      <input name="in" type="vector3" nodename="bumps" />
        \\      <input name="scale" type="float" value="0.5" />
        \\    </normalmap>
        \\    <output name="out_rough" type="float" nodename="rough" />
        \\    <output name="out_color" type="color3" nodename="tinted" />
        \\    <output name="out_normal" type="vector3" nodename="bent" />
        \\  </nodegraph>
        \\  <open_pbr_surface name="shader" type="surfaceshader">
        \\    <input name="base_color" type="color3" nodegraph="graph" output="out_color" />
        \\    <input name="specular_roughness" type="float" nodegraph="graph" output="out_rough" />
        \\    <input name="geometry_normal" type="vector3" nodegraph="graph" output="out_normal" />
        \\  </open_pbr_surface>
        \\</materialx>
    );
    const look = surfaces[0].look;
    try testing.expectEqual(@as(usize, 0), surfaces[0].notes.len);
    try testing.expectEqual(@as(u32, 3), fake.count);
    try testing.expectEqualStrings("res://paint/albedo.png", fake.paths[0]);
    try testing.expectEqualStrings("res://paint/textures/orm.png", fake.paths[1]);
    try testing.expectEqualStrings("res://paint/textures/bumps.png", fake.paths[2]);
    try testing.expectEqual(Role.normal, fake.roles[2]);
    try testing.expect(!look.albedo_texture.isNone());
    try testing.expectApproxEqAbs(Color.fromLinear(0.5, 0.5, 0.5, 1).r, look.albedo_color.r, 0.0001);
    try testing.expectEqual(.green, look.openpbr.specular_roughness_map.channel);
    // A picture with no number has the number of one, and is read as it is.
    try testing.expectEqual(@as(f32, 1), look.roughness);
    try testing.expectEqual(@as(f32, 0.5), look.normal_scale);
    try testing.expectEqual(@as(f32, 2), look.uv_scale.x);
    try testing.expectEqual(@as(f32, 3), look.uv_scale.y);
}

test "a standard surface is read by MaterialX's translation of it" {
    var memory: std.heap.ArenaAllocator = .init(testing.allocator);
    defer memory.deinit();
    var fake: Fake = .{};
    const surfaces = try readText(memory.allocator(), &fake,
        \\<materialx version="1.39">
        \\  <standard_surface name="shader" type="surfaceshader">
        \\    <input name="metalness" type="float" value="1" />
        \\    <input name="specular" type="float" value="0.25" />
        \\    <input name="sheen" type="float" value="0.5" />
        \\    <input name="sheen_roughness" type="float" value="0.5" />
        \\    <input name="thin_film_thickness" type="float" value="500" />
        \\    <input name="emission" type="float" value="2" />
        \\    <input name="subsurface_scale" type="float" value="3" />
        \\  </standard_surface>
        \\</materialx>
    );
    const open = surfaces[0].look.openpbr;
    try testing.expectEqual(@as(f32, 1), surfaces[0].look.metallic);
    try testing.expectEqual(@as(f32, 0.2), surfaces[0].look.roughness);
    try testing.expectEqual(@as(f32, 1), open.specular_weight);
    try testing.expectEqual(@as(f32, 0.5), open.fuzz_weight);
    try testing.expectApproxEqAbs(@as(f32, 0.7579), open.fuzz_roughness, 0.001);
    try testing.expectEqual(@as(f32, 0.5), open.thin_film_thickness);
    try testing.expectEqual(@as(f32, 1), open.thin_film_weight);
    try testing.expectEqual(@as(f32, 200), open.emission_luminance);
    try testing.expectEqual(@as(f32, 3), open.subsurface_radius);
}

test "a glTF surface and a USD one are read, and what cannot be read is said by name" {
    var memory: std.heap.ArenaAllocator = .init(testing.allocator);
    defer memory.deinit();
    var fake: Fake = .{};
    const surfaces = try readText(memory.allocator(), &fake,
        \\<materialx version="1.39">
        \\  <gltf_pbr name="metal" type="surfaceshader">
        \\    <input name="roughness" type="float" value="0.25" />
        \\    <input name="sheen_color" type="color3" value="1, 0, 0" />
        \\    <input name="iridescence_thickness" type="float" value="400" />
        \\  </gltf_pbr>
        \\  <UsdPreviewSurface name="usd" type="surfaceshader">
        \\    <input name="diffuseColor" type="color3" nodename="noisy" />
        \\    <input name="surprise" type="float" value="1" />
        \\  </UsdPreviewSurface>
        \\  <fractal3d name="noisy" type="color3" />
        \\  <surfacematerial name="M" type="material"><input name="surfaceshader" type="surfaceshader" nodename="metal" /></surfacematerial>
        \\  <surfacematerial name="U" type="material"><input name="surfaceshader" type="surfaceshader" nodename="usd" /></surfacematerial>
        \\</materialx>
    );
    try testing.expectEqual(@as(usize, 2), surfaces.len);
    try testing.expectEqual(@as(f32, 1), surfaces[0].look.metallic);
    try testing.expectEqual(@as(f32, 0.25), surfaces[0].look.roughness);
    try testing.expectEqual(@as(f32, 1), surfaces[0].look.openpbr.fuzz_weight);
    try testing.expectApproxEqAbs(@as(f32, 0.4), surfaces[0].look.openpbr.thin_film_thickness, 0.0001);
    try testing.expectEqual(@as(usize, 2), surfaces[1].notes.len);
    try testing.expect(std.mem.find(u8, surfaces[1].notes[0], "fractal3d") != null);
    try testing.expect(std.mem.find(u8, surfaces[1].notes[1], "surprise") != null);
}

test "what is not a document is refused, a picture outside the project or in tiles is said, and a path names its material" {
    var memory: std.heap.ArenaAllocator = .init(testing.allocator);
    defer memory.deinit();
    var fake: Fake = .{};
    try testing.expectError(error.BadDocument, readText(memory.allocator(), &fake, "<scene></scene>"));
    try testing.expectError(error.BadDocument, readText(memory.allocator(), &fake, "<materialx><open_pbr_surface name=\"a\""));
    try testing.expectError(error.BadDocument, readText(memory.allocator(), &fake, "just words"));
    try testing.expectError(error.NoMaterial, readText(memory.allocator(), &fake, "<materialx version=\"1.39\"></materialx>"));

    const surfaces = try readText(memory.allocator(), &fake,
        \\<materialx version="1.39">
        \\  <image name="far" type="color3"><input name="file" type="filename" value="../../far.png" /></image>
        \\  <image name="tiled" type="float"><input name="file" type="filename" value="a.&lt;UDIM&gt;.png" /></image>
        \\  <open_pbr_surface name="shader" type="surfaceshader">
        \\    <input name="base_color" type="color3" nodename="far" />
        \\    <input name="specular_roughness" type="float" nodename="tiled" />
        \\  </open_pbr_surface>
        \\</materialx>
    );
    try testing.expectEqual(@as(usize, 2), surfaces[0].notes.len);
    try testing.expectEqual(@as(u32, 0), fake.count);

    try testing.expect(isIt("res://a/paint.MTLX#Red"));
    try testing.expect(!isIt("res://a/paint.mat3d"));
    try testing.expectEqualStrings("res://a/paint.mtlx", fileOf("res://a/paint.mtlx#Red"));
    try testing.expectEqualStrings("Red", nameOf("res://a/paint.mtlx#Red").?);
    try testing.expectEqual(@as(?[]const u8, null), nameOf("res://a/paint.mtlx"));
}
