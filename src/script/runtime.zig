// SPDX-License-Identifier: MIT OR Apache-2.0

//! What runs a game's scripts, as the engine sees it: a `Runtime`, called
//! through `Calls`, with nothing of any language's in between. The Flux VM
//! is one (`Scripts`, made by `App.useScripts`); a program adds another with
//! `App.addScriptRuntime`. Each language names the runtime that runs it:
//! see `languages.zig`.
//!
//! What crosses is the engine's: an entity, a `reflect.Value` for a
//! signal's argument, a `property.Value` for a tween's, a `json.Value` for a
//! field's default - the way a scene writes it - and a `ScriptField` for
//! what a script's struct shows an editor.
//!
//! A runtime keeps its own files and hands out handles of its own
//! (`Local`); the app makes them a `ScriptHandle` by adding which runtime's
//! they are, and gives them back the same way. A runtime makes and steps the
//! instances of the entities whose `Script` holds one of its handles, and
//! leaves the rest to theirs.

const std = @import("std");
const Allocator = std.mem.Allocator;

const ecs = @import("fluxion_ecs");
const json = @import("fluxion_json");
const reflect = @import("fluxion_reflect");

const signals = @import("../core/signals.zig");
const property = @import("../reflect/property.zig");

const Entity = ecs.Entity;

pub const Runtime = struct {
    /// What a language names it by: `flux`.
    id: []const u8,
    context: *anyopaque,
    calls: *const Calls,
};

/// A runtime's own handle of a file it read.
pub const Local = struct {
    index: u32,
    generation: u32,
};

/// Where in the frame `Calls.pass` is called.
pub const Moment = union(enum) {
    /// Before the game's `.input` systems: the frame's input, to each
    /// script's `input` and `unhandled_input`.
    input,
    /// Before the game's `.fixed` systems, with the step.
    fixed: f32,
    /// Before the game's `.update` systems, with the frame's delta.
    update: f32,
    /// After the game's `.late` systems: the instances of the dead, and of
    /// the entities whose `Script` went, are let go of.
    end_of_frame,
    /// The game is ending: `app.quitting` is said, for a last request or
    /// save. See `App.stop`.
    quitting,
};

/// A script's function the engine holds to call later - a tween's step - in
/// the runtime that made it. What it holds is the runtime's to read.
pub const Callable = struct {
    /// Which of the app's runtimes: see `App.runtimes`.
    runtime: u32,
    held: [16]u8 align(8),
};

/// What the engine calls in a runtime. `context` is `Runtime.context`.
pub const Calls = struct {
    // Files

    /// Read the file at `path` - a `res://` path, or one `Project` spells
    /// another way - or find it read already.
    load: *const fn (context: *anyopaque, path: []const u8) anyerror!Local,
    /// A script from text, not a file: a test's, or a tool's. A name given
    /// before gets the new text.
    add: *const fn (context: *anyopaque, name: []const u8, text: []const u8) anyerror!Local,
    /// Read its file again and put the new code in. Whether there was a
    /// file to read.
    reload: *const fn (context: *anyopaque, file: Local) anyerror!bool,
    /// New code from text, not its file: an editor's unsaved changes.
    setText: *const fn (context: *anyopaque, file: Local, text: []const u8) anyerror!void,
    /// A file read already, by the path or name it was read by.
    find: *const fn (context: *anyopaque, source: []const u8) ?Local,
    /// Where a file was read from, or the name it was given.
    sourceOf: *const fn (context: *anyopaque, file: Local) ?[]const u8,
    /// Every file under `folder` read again.
    readAgainUnder: *const fn (context: *anyopaque, folder: []const u8) Allocator.Error!void,

    // The frame

    pass: *const fn (context: *anyopaque, moment: Moment) Allocator.Error!void,
    /// The world was cleared: every instance let go of.
    clear: *const fn (context: *anyopaque) void,
    destroy: *const fn (context: *anyopaque) void,

    // What an entity's script declares

    /// The signals the entity's script declares, as many as `found` holds.
    signals: *const fn (context: *anyopaque, entity: Entity, found: []signals.Info) []signals.Info,
    /// The methods the entity's script declares, as many as `found` holds.
    methods: *const fn (context: *anyopaque, entity: Entity, found: []signals.MethodInfo) []signals.MethodInfo,
    hasMethod: *const fn (context: *anyopaque, entity: Entity, name: []const u8) bool,
    /// Call a method of the entity's script with a signal's arguments.
    callMethod: *const fn (context: *anyopaque, entity: Entity, name: []const u8, args: []const reflect.Value) anyerror!void,
    /// Emit the runtime's own signal for an engine's signal its scripts
    /// reached, with its arguments: see `Callable.script` in `signals.zig`.
    bridge: *const fn (context: *anyopaque, source: Entity, component: []const u8, name: []const u8, args: []const reflect.Value) anyerror!void,
    /// The fields the entity's script shows an editor, made or not, in
    /// `arena`.
    exportedFields: *const fn (context: *anyopaque, entity: Entity, arena: Allocator) Allocator.Error![]ScriptField,
    /// The same for the struct `struct_name` of `file` - empty for the one
    /// named after the file: a data file's.
    structFields: *const fn (context: *anyopaque, file: Local, struct_name: []const u8, arena: Allocator) Allocator.Error![]ScriptField,

    // Functions the engine holds

    hold: *const fn (context: *anyopaque, callable: Callable) anyerror!void,
    release: *const fn (context: *anyopaque, callable: Callable) void,
    /// Call it now, with a value or with none.
    callNow: *const fn (context: *anyopaque, callable: Callable, value: ?property.Value) void,
};

/// A field a script's struct shows an editor - what it holds, what it
/// starts as, what its annotations say - in any language: what the
/// Inspector shows under a `Script`, and a data file's fields.
pub const ScriptField = struct {
    name: []const u8,
    /// What it holds.
    shape: Shape,
    /// For a list, what its items are; for a map, what its values are.
    element: Shape = .{},
    /// For a map, what its keys are.
    key: Shape = .{},
    /// What it starts as when nothing sets it, as a scene writes a value:
    /// null for one a scene cannot say.
    default: json.Value = .null,
    doc: ?[]const u8 = null,
    /// What its annotations say, by name - `@range(0, 10)` - but whether it
    /// is shown, which every one of these is.
    annotations: []const Annotation = &.{},

    /// The arguments of the annotation `name`, or null where it has none.
    pub fn annotation(self: *const ScriptField, name: []const u8) ?[]const json.Value {
        for (self.annotations) |a| {
            if (std.mem.eql(u8, a.name, name)) return a.args;
        }
        return null;
    }
};

pub const Annotation = struct {
    name: []const u8,
    args: []const json.Value = &.{},
};

pub const Shape = struct {
    kind: Kind = .any,
    /// Null too.
    nullable: bool = false,
    /// The names of an enum's members, for `kind == .enum_member`.
    members: []const []const u8 = &.{},
    /// The engine's type, for `kind == .host`: a file's - see `RefOf` -
    /// or another the engine hands a script.
    host: ?*const reflect.Type = null,
    /// For a list, what its items are; for a map, what its values are and
    /// its keys: a list of lists says so again, as deep as an editor is
    /// told.
    element: ?*const Shape = null,
    key: ?*const Shape = null,
    /// For a struct, what it is called, and its `@export`s.
    name: []const u8 = "",
    fields: []const ScriptField = &.{},
};

pub const Kind = enum { any, int, float, bool, string, vec2, vec3, color, quat, list, map, enum_member, host, instance, function, other };
