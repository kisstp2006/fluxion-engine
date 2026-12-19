// SPDX-License-Identifier: MIT OR Apache-2.0

//! What scenes can hold - every component registered, each under the name a
//! scene gives it - and the components a scene held that nothing here is
//! registered as, kept with their entities to be written back.

const std = @import("std");
const Allocator = std.mem.Allocator;

const ecs = @import("fluxion_ecs");
const json = @import("fluxion_json");
const reflect = @import("fluxion_reflect");

const attr = @import("../reflect/attr.zig");
const signals = @import("../core/signals.zig");
const scene_read = @import("scene_read.zig");
const scene_write = @import("scene_write.zig");
const App = @import("../App.zig");

const Entity = ecs.Entity;
const World = ecs.World;
const ComponentId = ecs.component.Id;
const Saving = scene_write.Saving;
const writeComponent = scene_write.writeComponent;
const Loading = scene_read.Loading;
const readComponent = scene_read.readComponent;

/// One of an entity's components, as `Registry.componentsOf` lists them.
pub const ComponentValue = struct {
    /// What a scene calls it.
    name: []const u8,
    value: reflect.Value,
};

pub const ComponentError = error{
    /// No component is registered under that name. See
    /// `App.registerComponents`.
    NoSuchComponent,
    /// The entity has been despawned, or never was.
    NoSuchEntity,
    /// The component is one that is never switched off: see
    /// `attr.AlwaysOn`.
    AlwaysOn,
} || World.Error;

/// What scenes can hold, and what each component is called in one.
pub const Registry = struct {
    entries: std.ArrayList(Entry) = .empty,
    /// Where in `entries` each type is, by its reflected id: a script finds
    /// a component by its type at every use.
    by_type: std.AutoHashMapUnmanaged(u64, u32) = .empty,

    pub const Error = error{
        /// Another type is registered under that name. Declare
        /// `pub const scene_name` on one of them - or, when it is their
        /// `reflect_name`s that are the same, change one.
        ComponentNameTaken,
    } || Allocator.Error;

    pub const Entry = struct {
        name: []const u8,
        key: ecs.component.Key,
        /// What the component is made of, for a value of it whose type is
        /// known only at run time. See `App.componentOf`.
        type: *const reflect.Type,
        /// What it can say: its `pub const signals`. See `App.signal`.
        signals: []const signals.Decl,
        /// Whether an entity that has it is left out of every scene: its
        /// type says `attr.Unsaved`.
        unsaved: bool,
        /// Whether it can be switched off: its type does not say
        /// `attr.AlwaysOn`.
        switchable: bool,
        idIn: *const fn (world: *World) World.Error!ComponentId,
        findIdIn: *const fn (world: *const World) ?ComponentId,
        /// Put one holding its defaults on an entity, or overwrite the one
        /// it has with them.
        addTo: *const fn (world: *World, entity: Entity) (World.Error || error{NoSuchEntity})!void,
        removeFrom: *const fn (world: *World, entity: Entity) World.Error!void,
        write: *const fn (s: *Saving, w: *json.Writer, cell: *const anyopaque) json.Writer.Error!void,
        read: *const fn (l: *Loading, cell: *anyopaque) anyerror!void,

        fn of(comptime T: type, name: []const u8) Entry {
            const Shim = struct {
                /// Its declared defaults, and zero where it declares none: a
                /// component added by hand has to start from something.
                const initial: T = reflect.initialValue(T) orelse std.mem.zeroes(T);

                fn idIn(world: *World) World.Error!ComponentId {
                    return world.idOf(T);
                }
                fn findIdIn(world: *const World) ?ComponentId {
                    return world.findId(T);
                }
                fn addTo(world: *World, entity: Entity) (World.Error || error{NoSuchEntity})!void {
                    return world.add(entity, initial);
                }
                fn removeFrom(world: *World, entity: Entity) World.Error!void {
                    return world.remove(entity, T);
                }
                fn write(saving: *Saving, w: *json.Writer, cell: *const anyopaque) json.Writer.Error!void {
                    const world = &saving.app.world;
                    if (world.isAlive(saving.entity)) saving.component_on = !world.isDisabled(saving.entity, T);
                    defer saving.component_on = null;
                    return writeComponent(saving, w, T, @ptrCast(@alignCast(cell)));
                }
                fn read(loading: *Loading, cell: *anyopaque) anyerror!void {
                    loading.component = loading.app.world.findId(T);
                    defer loading.component = null;
                    return readComponent(loading, T, @ptrCast(@alignCast(cell)));
                }
            };
            return .{
                .name = name,
                .key = ecs.component.keyOf(T),
                .type = reflect.typeOf(T),
                .signals = signals.declsOf(T),
                .unsaved = comptime saysType(T, attr.Unsaved),
                .switchable = comptime !saysType(T, attr.AlwaysOn),
                .idIn = Shim.idIn,
                .findIdIn = Shim.findIdIn,
                .addTo = Shim.addTo,
                .removeFrom = Shim.removeFrom,
                .write = Shim.write,
                .read = Shim.read,
            };
        }

        /// The component this stands for on `entity`, as a value whose type
        /// is known only at run time: read and written in place, switched
        /// on or off. Null when the entity has none.
        pub fn valueOn(self: *const Entry, world: *World, entity: Entity) ?reflect.Value {
            const id = self.findIdIn(world) orelse return null;
            const cell = world.cellOfEvenDisabled(entity, id) orelse return null;
            return .init(self.type, cell);
        }

        /// Whether the entity's is switched on; null when it has none.
        pub fn enabledOn(self: *const Entry, world: *const World, entity: Entity) ?bool {
            const id = self.findIdIn(world) orelse return null;
            if (world.isDisabledOn(entity, id)) return false;
            return if (world.hasId(entity, id)) true else null;
        }

        /// Switch the entity's on or off: see `scene/switching.zig`.
        pub fn setEnabledOn(self: *const Entry, world: *World, entity: Entity, on: bool) ComponentError!void {
            if (!world.isAlive(entity)) return error.NoSuchEntity;
            if (!self.switchable and !on) return error.AlwaysOn;
            const id = try self.idIn(world);
            try world.setEnabledId(entity, id, on);
        }
    };

    /// Whether `entity` is left out of every scene: it has a component whose
    /// type says `attr.Unsaved` - a map's chunk, which its map writes.
    pub fn keepsOut(self: *const Registry, world: *World, entity: Entity) bool {
        for (self.entries.items) |*entry| {
            if (entry.unsaved and entry.valueOn(world, entity) != null) return true;
        }
        return false;
    }

    pub fn deinit(self: *Registry, gpa: Allocator) void {
        self.entries.deinit(gpa);
        self.by_type.deinit(gpa);
    }

    /// Let scenes hold `T`s, under `name`, which must outlive the registry.
    /// A type registered again is left as it was.
    pub fn add(self: *Registry, gpa: Allocator, comptime T: type, name: []const u8) Error!void {
        const key = ecs.component.keyOf(T);
        for (self.entries.items) |entry| {
            if (entry.key == key) return;
            if (std.mem.eql(u8, entry.name, name)) return error.ComponentNameTaken;
        }
        const entry: Entry = .of(T, name);
        try self.by_type.put(gpa, entry.type.id, @intCast(self.entries.items.len));
        errdefer _ = self.by_type.remove(entry.type.id);
        try self.entries.append(gpa, entry);
    }

    pub fn find(self: *const Registry, name: []const u8) ?*const Entry {
        for (self.entries.items) |*entry| {
            if (std.mem.eql(u8, entry.name, name)) return entry;
        }
        return null;
    }

    /// The one registered for the type `t`.
    pub fn findType(self: *const Registry, t: *const reflect.Type) ?*const Entry {
        const at = self.by_type.get(t.id) orelse return null;
        const entry = &self.entries.items[at];
        return if (entry.type.same(t)) entry else null;
    }

    /// The component called `name` on an entity: see `App.componentOf`.
    pub fn componentOf(self: *const Registry, world: *World, entity: Entity, name: []const u8) ?reflect.Value {
        const entry = self.find(name) orelse return null;
        return entry.valueOn(world, entity);
    }

    /// The component of type `t` on an entity.
    pub fn componentOfType(self: *const Registry, world: *World, entity: Entity, t: *const reflect.Type) ?reflect.Value {
        const entry = self.findType(t) orelse return null;
        return entry.valueOn(world, entity);
    }

    /// Every registered component an entity has, in the order they were
    /// registered, as many as `found` holds.
    pub fn componentsOf(self: *const Registry, world: *World, entity: Entity, found: []ComponentValue) []ComponentValue {
        var count: usize = 0;
        for (self.entries.items) |*entry| {
            if (count == found.len) break;
            const value = entry.valueOn(world, entity) orelse continue;
            found[count] = .{ .name = entry.name, .value = value };
            count += 1;
        }
        return found[0..count];
    }

    /// Whether `names`, registered components' names, are in the order they
    /// were registered in.
    pub fn inOrder(self: *const Registry, names: []const []const u8) bool {
        var last: usize = 0;
        for (names, 0..) |name, i| {
            const at = self.indexOf(name) orelse continue;
            if (i > 0 and at < last) return false;
            last = at;
        }
        return true;
    }

    fn indexOf(self: *const Registry, name: []const u8) ?usize {
        for (self.entries.items, 0..) |*entry, at| if (std.mem.eql(u8, entry.name, name)) return at;
        return null;
    }

    /// Put the component called `name` on an entity, holding its defaults,
    /// and hand it back; one it has already is handed back as it is.
    pub fn addNamed(self: *const Registry, world: *World, entity: Entity, name: []const u8) ComponentError!reflect.Value {
        const entry = self.find(name) orelse return error.NoSuchComponent;
        if (entry.valueOn(world, entity)) |held| return held;
        try entry.addTo(world, entity);
        return entry.valueOn(world, entity).?;
    }
};

/// Components scenes held that nothing here is registered as, each kept with
/// its entity as the scene had it and written back with it when a scene is
/// saved. A value is kept as compact JSON, which holds a number to its last
/// digit whether the scene was JSON or CBOR. A string is kept as a string:
/// a UUID in one naming an entity is not pointed anywhere new, as a
/// registered component's `Entity` is when a scene is loaded twice.
pub const Unknown = struct {
    /// Each entity's, in the order its scene had them. An array map, so that
    /// `forgetDead` can walk it by index while removing from it.
    by_entity: std.array_hash_map.Auto(Entity, std.ArrayList(Component)) = .empty,

    pub const Component = struct {
        name: []const u8,
        /// Its value, as compact JSON.
        value: []const u8,
    };

    pub fn deinit(self: *Unknown, gpa: Allocator) void {
        for (self.by_entity.values()) |*list| freeAll(gpa, list);
        self.by_entity.deinit(gpa);
    }

    /// Every one forgotten: the world was cleared.
    pub fn clear(self: *Unknown, app: *App) void {
        for (self.by_entity.values()) |*list| freeAll(app.gpa, list);
        self.by_entity.clearRetainingCapacity();
    }

    /// An entity's, in the order its scene had them.
    pub fn of(self: *const Unknown, entity: Entity) []const Component {
        const list = self.by_entity.getPtr(entity) orelse return &.{};
        return list.items;
    }

    /// Keep one for `entity`. It takes `name` and `value`, which `gpa`
    /// made, once it has returned.
    pub fn keep(self: *Unknown, gpa: Allocator, entity: Entity, name: []const u8, value: []const u8) Allocator.Error!void {
        const slot = try self.by_entity.getOrPut(gpa, entity);
        if (!slot.found_existing) slot.value_ptr.* = .empty;
        try slot.value_ptr.append(gpa, .{ .name = name, .value = value });
    }

    /// Forget the one called `name` of an entity's. Whether there was one.
    pub fn remove(self: *Unknown, gpa: Allocator, entity: Entity, name: []const u8) bool {
        const list = self.by_entity.getPtr(entity) orelse return false;
        for (list.items, 0..) |kept, at| {
            if (!std.mem.eql(u8, kept.name, name)) continue;
            gpa.free(kept.name);
            gpa.free(kept.value);
            _ = list.orderedRemove(at);
            return true;
        }
        return false;
    }

    /// Forget those of every entity that has died. Once a frame, as the
    /// names are.
    pub fn forgetDead(self: *Unknown, app: *App) void {
        // Backwards, so the entry a swap-remove moves into the gap has
        // already been looked at.
        var at = self.by_entity.count();
        while (at > 0) {
            at -= 1;
            if (app.world.isAlive(self.by_entity.keys()[at])) continue;
            freeAll(app.gpa, &self.by_entity.values()[at]);
            self.by_entity.swapRemoveAt(at);
        }
    }

    fn freeAll(gpa: Allocator, list: *std.ArrayList(Component)) void {
        for (list.items) |kept| {
            gpa.free(kept.name);
            gpa.free(kept.value);
        }
        list.deinit(gpa);
    }
};

/// The order an entity's components are listed in, where it is not the
/// order they were registered in: the order an editor's user put them in. A
/// scene keeps it as the order it writes them in, and reading one gives it
/// back, so it needs no field of its own. The names are the registry's,
/// which last as long as it does.
pub const ComponentOrder = struct {
    /// An array map, so that `forgetDead` can walk it by index while
    /// removing from it.
    by_entity: std.array_hash_map.Auto(Entity, std.ArrayList([]const u8)) = .empty,

    pub fn deinit(self: *ComponentOrder, gpa: Allocator) void {
        for (self.by_entity.values()) |*list| list.deinit(gpa);
        self.by_entity.deinit(gpa);
    }

    /// Every one forgotten: the world was cleared.
    pub fn clear(self: *ComponentOrder, app: *App) void {
        for (self.by_entity.values()) |*list| list.deinit(app.gpa);
        self.by_entity.clearRetainingCapacity();
    }

    /// The names an entity's components are listed in first, in that
    /// order; none for one in the registry's order.
    pub fn of(self: *const ComponentOrder, entity: Entity) []const []const u8 {
        const list = self.by_entity.getPtr(entity) orelse return &.{};
        return list.items;
    }

    /// List `entity`'s components as `names` says, the registry's own names.
    pub fn set(self: *ComponentOrder, gpa: Allocator, entity: Entity, names: []const []const u8) Allocator.Error!void {
        const slot = try self.by_entity.getOrPut(gpa, entity);
        if (!slot.found_existing) slot.value_ptr.* = .empty;
        slot.value_ptr.clearRetainingCapacity();
        try slot.value_ptr.appendSlice(gpa, names);
    }

    /// List `entity`'s components in the registry's order again.
    pub fn forget(self: *ComponentOrder, gpa: Allocator, entity: Entity) void {
        const at = self.by_entity.getIndex(entity) orelse return;
        self.by_entity.values()[at].deinit(gpa);
        self.by_entity.swapRemoveAt(at);
    }

    /// `listed`, an entity's components in the registry's order, put in
    /// the entity's: those it names first, as it names them, and the rest
    /// after, as they were.
    pub fn sort(self: *const ComponentOrder, entity: Entity, listed: []ComponentValue) void {
        const order = self.of(entity);
        if (order.len == 0) return;
        const rankOf = struct {
            fn rank(names: []const []const u8, name: []const u8, at: usize) usize {
                for (names, 0..) |named, i| if (std.mem.eql(u8, named, name)) return i;
                return names.len + at;
            }
        }.rank;
        // As they came: the rank of one not named is after every named one,
        // and in the order it was listed.
        var ranks: [64]usize = undefined;
        const count = @min(listed.len, ranks.len);
        for (listed[0..count], 0..) |component, at| ranks[at] = rankOf(order, component.name, at);
        // Few enough to sort by inserting, which keeps equals in place.
        var i: usize = 1;
        while (i < count) : (i += 1) {
            var j = i;
            while (j > 0 and ranks[j - 1] > ranks[j]) : (j -= 1) {
                std.mem.swap(usize, &ranks[j - 1], &ranks[j]);
                std.mem.swap(ComponentValue, &listed[j - 1], &listed[j]);
            }
        }
    }

    /// Forget the order of every entity that has died. Once a frame, as the
    /// names are.
    pub fn forgetDead(self: *ComponentOrder, app: *App) void {
        var at = self.by_entity.count();
        while (at > 0) {
            at -= 1;
            if (app.world.isAlive(self.by_entity.keys()[at])) continue;
            self.by_entity.values()[at].deinit(app.gpa);
            self.by_entity.swapRemoveAt(at);
        }
    }
};

/// One whole value from `r` into `w`, token by token: a number as the digits
/// it was read as, a string as its text.
pub fn copyValue(r: *json.Reader, w: *json.Writer) (json.Reader.Error || json.Writer.Error)!void {
    var depth: usize = 0;
    while (true) {
        switch ((try r.next()) orelse return error.SyntaxError) {
            .object_begin => {
                try w.beginObject();
                depth += 1;
            },
            .array_begin => {
                try w.beginArray();
                depth += 1;
            },
            .object_end => {
                try w.endObject();
                depth -= 1;
            },
            .array_end => {
                try w.endArray();
                depth -= 1;
            },
            .key => |name| try w.key(name),
            .string => |text| try w.writeString(text),
            .number => |number| try w.writeNumber(number),
            .bool => |value| try w.writeBool(value),
            .null => try w.writeNull(),
        }
        if (depth == 0) return;
    }
}

/// What `T` is called in a scene, and by `App.componentOf`: its `scene_name`
/// if it declares one, then its `reflect_name`, and otherwise its type name
/// without the path in front - `Wander`, not `creatures.Wander`.
pub fn nameOf(comptime T: type) []const u8 {
    switch (@typeInfo(T)) {
        .@"struct", .@"union", .@"enum" => {
            if (@hasDecl(T, "scene_name")) return T.scene_name;
            if (@hasDecl(T, "reflect_name")) return T.reflect_name;
        },
        else => {},
    }
    const full = @typeName(T);
    const end = std.mem.findScalar(u8, full, '(') orelse full.len;
    const start = if (std.mem.findScalarLast(u8, full[0..end], '.')) |dot| dot + 1 else 0;
    return full[start..];
}

/// Whether `T` says `attr.Unsaved` of itself.
fn saysType(comptime T: type, comptime Attribute: type) bool {
    if (!@hasDecl(T, "reflect_attributes")) return false;
    inline for (T.reflect_attributes) |attribute| {
        if (@TypeOf(attribute) == Attribute) return true;
    }
    return false;
}
