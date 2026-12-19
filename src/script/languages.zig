// SPDX-License-Identifier: MIT OR Apache-2.0

//! The languages a game's scripts are written in, by the endings of their
//! files: what a `Script` can name, what `App.loadScript` reads with which
//! runtime, and what a file's kind is (`AssetKind.script`).
//!
//! A language is not a runtime. Flux is the Flux VM's own; a language drawn
//! as a graph and compiled to Flux is a language of the same VM, given a
//! `translate` that makes its file Flux. A language with a runtime of its
//! own - Zig compiled into the game - names that one. See `runtime.zig`.
//!
//! One table for the program: a file's kind is asked by its ending where no
//! app is at hand. Flux is in it from the start, and graphs - `.fxgraph`,
//! see `graph_language.zig` - from `App.useScripts` on. A program adds its
//! own the same way:
//!
//! ```zig
//! try fx.script.languages.add(.{
//!     .id = "sketch",
//!     .label = "Sketch",
//!     .extensions = &.{".sketch"},
//!     .runtime = "flux",
//!     .translate = sketchToFlux,
//! });
//! ```

const std = @import("std");
const Allocator = std.mem.Allocator;

/// A language's file made into the text of its runtime's own language.
pub const Translate = *const fn (gpa: Allocator, path: []const u8, bytes: []const u8) anyerror![]u8;

pub const Language = struct {
    /// What it is named by: `flux`.
    id: []const u8,
    /// What it is called where it is shown: "Flux script".
    label: []const u8,
    /// What its files end in, with the dot: `.flux`.
    extensions: []const []const u8,
    /// The id of the runtime that runs it: `flux`, the Flux VM's.
    runtime: []const u8,
    /// Its file made into the text of the runtime's own language, for a
    /// language that is not the runtime's own - a graph made into Flux. The
    /// text is `gpa`'s. Null for the runtime's own.
    translate: ?Translate = null,

    /// Whether `path` is one of its files.
    pub fn has(self: *const Language, path: []const u8) bool {
        const ending = std.Io.Dir.path.extension(path);
        for (self.extensions) |known| {
            if (std.ascii.eqlIgnoreCase(ending, known)) return true;
        }
        return false;
    }
};

/// Flux, the Flux VM's own.
pub const flux: Language = .{ .id = "flux", .label = "Flux script", .extensions = &.{".flux"}, .runtime = "flux" };

/// The most languages, and endings of theirs all told, the table holds.
pub const max_languages = 16;
pub const max_extensions = 32;

var table: [max_languages]Language = .{flux} ++ @as([max_languages - 1]Language, undefined);
var count: usize = 1;
var flat: [max_extensions][]const u8 = .{".flux"} ++ @as([max_extensions - 1][]const u8, undefined);
var flat_count: usize = 1;

pub const Error = error{
    /// A language of that id is in the table already.
    LanguageTaken,
    /// Another language's files end so already.
    ExtensionTaken,
    /// The table is full.
    TooManyLanguages,
};

/// Every language, in the order they were added: Flux first.
pub fn all() []const Language {
    return table[0..count];
}

/// Every ending of every language's: what `AssetKind.script` is.
pub fn extensions() []const []const u8 {
    return flat[0..flat_count];
}

/// Add a language. Its id and its endings are its own.
pub fn add(language: Language) Error!void {
    if (named(language.id) != null) return error.LanguageTaken;
    for (language.extensions) |ending| {
        for (extensions()) |known| if (std.ascii.eqlIgnoreCase(ending, known)) return error.ExtensionTaken;
    }
    if (count == max_languages or flat_count + language.extensions.len > max_extensions) return error.TooManyLanguages;
    table[count] = language;
    count += 1;
    for (language.extensions) |ending| {
        flat[flat_count] = ending;
        flat_count += 1;
    }
}

/// Take a language out of the table again: a test's, or a plugin's going.
/// Flux stays.
pub fn remove(id: []const u8) void {
    var at: usize = 1;
    while (at < count) : (at += 1) {
        if (!std.mem.eql(u8, table[at].id, id)) continue;
        std.mem.copyForwards(Language, table[at .. count - 1], table[at + 1 .. count]);
        count -= 1;
        break;
    }
    flat_count = 0;
    for (all()) |language| for (language.extensions) |ending| {
        flat[flat_count] = ending;
        flat_count += 1;
    };
}

pub fn named(id: []const u8) ?*const Language {
    for (all()) |*language| {
        if (std.mem.eql(u8, language.id, id)) return language;
    }
    return null;
}

/// The language whose file `path` is, by its ending; null for none.
pub fn ofPath(path: []const u8) ?*const Language {
    for (all()) |*language| {
        if (language.has(path)) return language;
    }
    return null;
}

const testing = std.testing;

test "a file's language is its ending's, a language added is found by it, and one taken out is not" {
    try testing.expectEqualStrings("flux", ofPath("res://scripts/Door.FLUX").?.id);
    try testing.expect(ofPath("res://notes.md") == null);
    const before = extensions().len;

    try add(.{ .id = "sketch", .label = "Sketch", .extensions = &.{".sketch"}, .runtime = "flux" });
    defer remove("sketch");
    try testing.expectEqualStrings("sketch", ofPath("res://scripts/door.sketch").?.id);
    try testing.expectEqual(before + 1, extensions().len);
    try testing.expectError(error.LanguageTaken, add(.{ .id = "sketch", .label = "", .extensions = &.{}, .runtime = "flux" }));
    try testing.expectError(error.ExtensionTaken, add(.{ .id = "other", .label = "", .extensions = &.{".flux"}, .runtime = "other" }));

    remove("sketch");
    try testing.expect(ofPath("res://scripts/door.sketch") == null);
    try testing.expectEqual(before, extensions().len);
}
