// SPDX-License-Identifier: MIT OR Apache-2.0

//! One thing the player did, as one value of its own kind: a key, a mouse
//! button, the pointer moving, the wheel turning, a finger on a touch screen
//! and the gestures fingers make, a controller's button and its sticks.
//! What a script's `input(self, event)` and `unhandled_input` are handed -
//! asked which with `is`:
//!
//! ```
//! fn input(self, event: InputEvent) {
//!     if (event.isActionPressed("jump")) self.jump();
//!     if (event is MouseButtonEvent and event.pressed) print(event.button, event.position);
//! }
//! ```
//!
//! The pointer's own - a button, motion, the wheel - are also what picking
//! hands to whatever is under it as `input_event`. This frame's are
//! `app.input.pointerEvents()`, in the order they happened.

const std = @import("std");
const testing = std.testing;

const math = @import("fluxion_math");
const platform = @import("fluxion_platform");
const flux = @import("fluxion_script");

const actions = @import("actions.zig");
const attr = @import("../reflect/attr.zig");

const Vec2 = math.Vec2;

/// Which mouse buttons are held, one bit each, in `platform.MouseButton`'s
/// order.
pub const ButtonMask = packed struct(u8) {
    left: bool = false,
    right: bool = false,
    middle: bool = false,
    button_4: bool = false,
    button_5: bool = false,
    button_6: bool = false,
    button_7: bool = false,
    button_8: bool = false,

    pub const reflect_name = "ButtonMask";

    pub const none: ButtonMask = .{};

    pub fn has(self: ButtonMask, button: platform.MouseButton) bool {
        const i = button.index() orelse return false;
        return (@as(u8, @bitCast(self)) >> @as(u3, @intCast(i))) & 1 != 0;
    }

    pub fn with(self: ButtonMask, button: platform.MouseButton, down: bool) ButtonMask {
        const i = button.index() orelse return self;
        const bit = @as(u8, 1) << @as(u3, @intCast(i));
        const bits = @as(u8, @bitCast(self));
        return @bitCast(if (down) bits | bit else bits & ~bit);
    }

    pub fn any(self: ButtonMask) bool {
        return @as(u8, @bitCast(self)) != 0;
    }
};

/// A key going down, coming up, or held long enough to repeat.
pub const KeyEvent = struct {
    /// The key where it sits on a US keyboard, whatever the player's layout
    /// calls it: a game's WASD.
    key: platform.Key = .unknown,
    /// The key the player's layout names it: what "press E" means.
    virtual_key: platform.Key = .unknown,
    /// Going down, or a repeat; false as it comes up.
    pressed: bool = false,
    /// Held long enough that the system repeats it. Down, as the first was.
    echo: bool = false,
    /// The keys held with it: shift, control, alt, super, and the locks.
    mods: platform.Mods = .{},

    pub const reflect_name = "KeyEvent";
};

/// A mouse button pressed or let go.
pub const MouseButtonEvent = struct {
    /// Which: `left`, `right`, `middle`, and the side buttons.
    button: platform.MouseButton = .left,
    /// Going down; false as it comes up.
    pressed: bool = false,
    /// The second press of a double click, by the system's own rule.
    double_click: bool = false,
    /// Where the pointer is, in the game area's pixels, as `app.pointerOnScreen()`
    /// says; `app.screenToWorld` takes it into the world.
    position: Vec2 = .zero,
    /// What is held after it.
    buttons: ButtonMask = .none,
    /// The keys held with it: shift, control, alt, super, and the locks.
    mods: platform.Mods = .{},

    pub const reflect_name = "MouseButtonEvent";
};

/// The pointer moved: one a frame, with the frame's moving added up.
pub const MouseMotionEvent = struct {
    /// In the game area's pixels.
    position: Vec2 = .zero,
    /// How far it moved to get there: what turns a camera, the pointer
    /// held still by `app.setCursor(.captured)`.
    relative: Vec2 = .zero,
    /// The mouse buttons held while it moved: a drag.
    buttons: ButtonMask = .none,
    /// The keys held with it: shift, control, alt, super, and the locks.
    mods: platform.Mods = .{},

    pub const reflect_name = "MouseMotionEvent";
};

/// The wheel turned.
pub const WheelEvent = struct {
    /// How many notches, up and right positive.
    delta: Vec2 = .zero,
    /// Where the pointer is, in the game area's pixels.
    position: Vec2 = .zero,
    /// The mouse buttons held as it turned.
    buttons: ButtonMask = .none,
    /// The keys held with it: shift, control, alt, super, and the locks.
    mods: platform.Mods = .{},

    pub const reflect_name = "WheelEvent";
};

/// A finger touched a touch screen, or was lifted from it.
pub const TouchEvent = struct {
    /// Which finger: the same number from the frame it touches to the frame
    /// it is lifted. See `Input.Touch`.
    finger: u32 = 0,
    /// Touched, or lifted.
    pressed: bool = false,
    /// Lifted by the system rather than the player - a gesture of its own,
    /// the app sent away: whatever the finger was doing should not happen.
    canceled: bool = false,
    /// In the game area's pixels, as a mouse button's.
    position: Vec2 = .zero,
    /// How hard it presses, from nought to one.
    pressure: f32 = 1,

    pub const reflect_name = "TouchEvent";
};

/// A finger moved on a touch screen: one a frame for each finger, with its
/// moving added up.
pub const TouchMotionEvent = struct {
    /// Which finger, as its `TouchEvent` said.
    finger: u32 = 0,
    /// In the game area's pixels.
    position: Vec2 = .zero,
    /// How far it moved to get there.
    relative: Vec2 = .zero,
    /// How hard it presses, from nought to one.
    pressure: f32 = 1,

    pub const reflect_name = "TouchMotionEvent";
};

/// A finger touched and was lifted soon, near where it touched; or did it
/// again soon after, near the last: `count` says how many in a row.
pub const TapEvent = struct {
    /// Which finger, as its `TouchEvent` said.
    finger: u32 = 0,
    /// Where it was lifted, in the game area's pixels.
    position: Vec2 = .zero,
    /// 1 for a tap, 2 for a double tap, and on.
    count: u32 = 1,

    pub const reflect_name = "TapEvent";
};

/// A finger held still long enough: said once, while it is still down.
pub const LongPressEvent = struct {
    /// Which finger, as its `TouchEvent` said.
    finger: u32 = 0,
    /// Where it is held, in the game area's pixels.
    position: Vec2 = .zero,

    pub const reflect_name = "LongPressEvent";
};

/// A finger flicked across the screen: lifted far from where it touched,
/// while it was going fast.
pub const SwipeEvent = struct {
    /// Which finger, as its `TouchEvent` said.
    finger: u32 = 0,
    /// Where it touched.
    start: Vec2 = .zero,
    /// Where it was lifted.
    position: Vec2 = .zero,
    /// How fast it was going, in the game area's pixels a second.
    velocity: Vec2 = .zero,
    /// Which way: the larger part of `velocity`.
    direction: Direction = .right,

    pub const Direction = enum { left, right, up, down };

    pub const reflect_name = "SwipeEvent";
};

/// Two fingers spread apart or drew together.
pub const PinchEvent = struct {
    /// Halfway between them, in the game area's pixels.
    center: Vec2 = .zero,
    /// How much farther apart they are than at the last one: what a zoom
    /// is multiplied by.
    factor: f32 = 1,
    /// How much farther apart they are than when the second touched.
    scale: f32 = 1,

    pub const reflect_name = "PinchEvent";
};

/// Two fingers moved across the screen together.
pub const PanEvent = struct {
    /// Halfway between them, in the game area's pixels.
    center: Vec2 = .zero,
    /// How far their middle moved.
    relative: Vec2 = .zero,

    pub const reflect_name = "PanEvent";
};

/// Two fingers turned about each other.
pub const RotateEvent = struct {
    /// Halfway between them, in the game area's pixels.
    center: Vec2 = .zero,
    /// Radians since the last one, clockwise on the screen positive.
    angle: f32 = 0,
    /// Radians since the second touched.
    total: f32 = 0,

    pub const reflect_name = "RotateEvent";
};

/// A controller's button pressed or let go.
pub const PadButtonEvent = struct {
    /// Which: `a`, `b`, the shoulders, the pad's arrows, `start`.
    button: platform.GamepadButton = .a,
    /// Which controller: its slot, from 0.
    pad: u8 = 0,
    /// Going down; false as it comes up.
    pressed: bool = false,

    pub const reflect_name = "PadButtonEvent";
};

/// A controller's stick or trigger moved: one a frame for each that did,
/// with where it is now. What a game that steers by a stick reads each
/// frame anyway is `app.padAxis`.
pub const PadAxisEvent = struct {
    /// Which: a stick's `left_x` or `left_y`, `right_x`, `right_y`, or a
    /// trigger.
    axis: platform.GamepadAxis = .left_x,
    /// Which controller: its slot, from 0.
    pad: u8 = 0,
    /// From -1 to 1 for a stick, left and up negative; from 0 to 1 for a
    /// trigger. No dead zone: an action's `deadzone` is the actions'.
    value: f32 = 0,

    pub const reflect_name = "PadAxisEvent";
};

/// One thing the player did. See the top of the file.
pub const InputEvent = union(enum) {
    key: KeyEvent,
    mouse_button: MouseButtonEvent,
    mouse_motion: MouseMotionEvent,
    wheel: WheelEvent,
    touch: TouchEvent,
    touch_motion: TouchMotionEvent,
    tap: TapEvent,
    long_press: LongPressEvent,
    swipe: SwipeEvent,
    pinch: PinchEvent,
    pan: PanEvent,
    rotate: RotateEvent,
    pad_button: PadButtonEvent,
    pad_axis: PadAxisEvent,

    pub const reflect_name = "InputEvent";
    pub const reflect_methods = .{
        .isAction = .{attr.Params{ .names = &.{ "vm", "action" } }},
        .isActionPressed = .{attr.Params{ .names = &.{ "vm", "action" } }},
        .isActionReleased = .{attr.Params{ .names = &.{ "vm", "action" } }},
        .describe = .{attr.Params{ .names = &.{"vm"} }},
        .isPressed = .{attr.Params{ .names = &.{"button"} }},
        .isReleased = .{attr.Params{ .names = &.{"button"} }},
        .isKeyPressed = .{attr.Params{ .names = &.{"key"} }},
        .isKeyReleased = .{attr.Params{ .names = &.{"key"} }},
    };

    /// Whether it is one of the action's inputs.
    pub fn isAction(self: *const InputEvent, vm: *flux.Vm, action: []const u8) bool {
        return self.sets(&script.appOf(vm).input.actions, action);
    }

    /// Whether it is one of the action's inputs going down - not a repeat.
    /// A stick's motion is the action's, when it is pushed the way the action
    /// binds, but goes neither down nor up: `app.actionJustPressed` says
    /// when it went past the dead zone.
    pub fn isActionPressed(self: *const InputEvent, vm: *flux.Vm, action: []const u8) bool {
        return self.isDown() and !self.isEcho() and self.isAction(vm, action);
    }

    /// Whether it is one of the action's inputs coming up.
    pub fn isActionReleased(self: *const InputEvent, vm: *flux.Vm, action: []const u8) bool {
        return self.isButton() and !self.isDown() and self.isAction(vm, action);
    }

    /// What the player pressed, in words: `Space`, `Left Mouse`, `Pad A`.
    /// Empty for motion and the wheel.
    pub fn describe(self: *const InputEvent, vm: *flux.Vm) []const u8 {
        const bound = self.binding() orelse return "";
        return script.describe(vm, bound);
    }

    /// Whether it is the mouse button `button` being pressed: what a
    /// handler of the pointer asks first.
    ///
    /// ```zig
    /// if (event.isPressed(.left)) open(app, self);
    /// ```
    pub fn isPressed(self: *const InputEvent, button: platform.MouseButton) bool {
        return switch (self.*) {
            .mouse_button => |b| b.pressed and b.button == button,
            else => false,
        };
    }

    /// Whether it is the mouse button `button` coming up.
    pub fn isReleased(self: *const InputEvent, button: platform.MouseButton) bool {
        return switch (self.*) {
            .mouse_button => |b| !b.pressed and b.button == button,
            else => false,
        };
    }

    /// Whether it is the key `key` going down - not a repeat: the key where
    /// it sits, as `app.keyDown` asks.
    ///
    /// ```
    /// if (event.isKeyPressed(Key.escape)) self.pause();
    /// ```
    pub fn isKeyPressed(self: *const InputEvent, key: platform.Key) bool {
        return switch (self.*) {
            .key => |k| k.pressed and !k.echo and k.key == key,
            else => false,
        };
    }

    /// Whether it is the key `key` coming up.
    pub fn isKeyReleased(self: *const InputEvent, key: platform.Key) bool {
        return switch (self.*) {
            .key => |k| !k.pressed and k.key == key,
            else => false,
        };
    }

    /// Where the pointer or the finger is, for their events; null for a
    /// key's and a controller's.
    pub fn position(self: InputEvent) ?Vec2 {
        return switch (self) {
            .mouse_button => |b| b.position,
            .mouse_motion => |m| m.position,
            .wheel => |w| w.position,
            .touch => |t| t.position,
            .touch_motion => |t| t.position,
            .tap => |t| t.position,
            .long_press => |p| p.position,
            .swipe => |s| s.position,
            .pinch => |p| p.center,
            .pan => |p| p.center,
            .rotate => |r| r.center,
            .key, .pad_button, .pad_axis => null,
        };
    }

    /// The same event with the pointer somewhere else: an entity's own space.
    pub fn at(self: InputEvent, place: Vec2) InputEvent {
        var moved = self;
        switch (moved) {
            .mouse_button => |*b| b.position = place,
            .mouse_motion => |*m| m.position = place,
            .wheel => |*w| w.position = place,
            .touch => |*t| t.position = place,
            .touch_motion => |*t| t.position = place,
            .tap => |*t| t.position = place,
            .long_press => |*p| p.position = place,
            .swipe => |*s| s.position = place,
            .pinch => |*p| p.center = place,
            .pan => |*p| p.center = place,
            .rotate => |*r| r.center = place,
            .key, .pad_button, .pad_axis => {},
        }
        return moved;
    }

    /// The finger a touch screen's event or one finger's gesture is about;
    /// null for any other.
    pub fn finger(self: InputEvent) ?u32 {
        return switch (self) {
            .touch => |t| t.finger,
            .touch_motion => |t| t.finger,
            .tap => |t| t.finger,
            .long_press => |p| p.finger,
            .swipe => |s| s.finger,
            else => null,
        };
    }

    /// Whether it is the pointer's own: a mouse button, its motion, the
    /// wheel - what picking hears.
    pub fn fromPointer(self: InputEvent) bool {
        return switch (self) {
            .mouse_button, .mouse_motion, .wheel => true,
            else => false,
        };
    }

    pub fn buttons(self: InputEvent) ButtonMask {
        return switch (self) {
            .mouse_button => |b| b.buttons,
            .mouse_motion => |m| m.buttons,
            .wheel => |w| w.buttons,
            .key, .touch, .touch_motion, .tap, .long_press, .swipe, .pinch, .pan, .rotate, .pad_button, .pad_axis => .none,
        };
    }

    pub fn mods(self: InputEvent) platform.Mods {
        return switch (self) {
            .key => |k| k.mods,
            .mouse_button => |b| b.mods,
            .mouse_motion => |m| m.mods,
            .wheel => |w| w.mods,
            .touch, .touch_motion, .tap, .long_press, .swipe, .pinch, .pan, .rotate, .pad_button, .pad_axis => .{},
        };
    }

    /// The input it is, as an action binds it: what `app.bindAction` gives
    /// the action. A stick pushed at least halfway is the stick that way.
    /// Null for motion, the wheel and a finger - a finger holds an action
    /// through a `TouchButton`.
    pub fn binding(self: InputEvent) ?actions.Binding {
        return switch (self) {
            .key => |k| .keyOf(k.key),
            .mouse_button => |b| .mouseButtonOf(b.button),
            .pad_button => |p| .padButtonOf(p.button),
            .pad_axis => |a| if (@abs(a.value) >= 0.5) .padAxisOf(a.axis, if (a.value < 0) .negative else .positive) else null,
            .mouse_motion, .wheel, .touch, .touch_motion, .tap, .long_press, .swipe, .pinch, .pan, .rotate => null,
        };
    }

    fn isDown(self: *const InputEvent) bool {
        return switch (self.*) {
            .key => |k| k.pressed,
            .mouse_button => |b| b.pressed,
            .pad_button => |p| p.pressed,
            .touch => |t| t.pressed,
            .mouse_motion, .wheel, .touch_motion, .tap, .long_press, .swipe, .pinch, .pan, .rotate, .pad_axis => false,
        };
    }

    /// Whether it is something that goes down and comes up: a key, a mouse
    /// button, a controller's button.
    fn isButton(self: *const InputEvent) bool {
        return switch (self.*) {
            .key, .mouse_button, .pad_button => true,
            else => false,
        };
    }

    fn isEcho(self: *const InputEvent) bool {
        return self.* == .key and self.key.echo;
    }

    /// Whether it is one of `action`'s inputs in `map`.
    pub fn sets(self: *const InputEvent, map: *const actions.Actions, action: []const u8) bool {
        const entry = map.findConst(action) orelse return false;
        for (entry.bindings.items) |bound| {
            if (self.is(bound)) return true;
        }
        return false;
    }

    fn is(self: *const InputEvent, bound: actions.Binding) bool {
        return switch (bound) {
            .key => |held| self.* == .key and (if (held.physical) held.key == self.key.key else held.key == self.key.virtual_key),
            .mouse_button => |held| self.* == .mouse_button and held.button == self.mouse_button.button,
            .pad_button => |held| self.* == .pad_button and held.button == self.pad_button.button and (held.pad == null or held.pad.? == self.pad_button.pad),
            .pad_axis => |held| self.* == .pad_axis and held.axis == self.pad_axis.axis and
                (held.pad == null or held.pad.? == self.pad_axis.pad) and
                (if (held.direction == .negative) self.pad_axis.value < 0 else self.pad_axis.value > 0),
        };
    }
};

const script = @import("../script/script.zig");

test "a mask holds the button it was given, and lets it go" {
    var mask: ButtonMask = .none;
    try testing.expect(!mask.any());
    mask = mask.with(.left, true).with(.button_4, true);
    try testing.expect(mask.has(.left));
    try testing.expect(mask.has(.button_4));
    try testing.expect(!mask.has(.right));
    try testing.expect(mask.left and mask.button_4);
    mask = mask.with(.left, false);
    try testing.expect(!mask.has(.left));
    try testing.expect(mask.any());
}

test "an event says what it is, whichever kind it is" {
    const moved: InputEvent = .{ .mouse_motion = .{ .position = .init(4, 5), .relative = .init(1, 0) } };
    try testing.expectEqual(@as(f32, 4), moved.position().?.x);
    try testing.expect(!moved.isPressed(.left));

    const clicked: InputEvent = .{ .mouse_button = .{
        .button = .left,
        .pressed = true,
        .position = .init(4, 5),
        .buttons = ButtonMask.none.with(.left, true),
    } };
    try testing.expect(clicked.isPressed(.left));
    try testing.expect(!clicked.isReleased(.left));
    try testing.expect(clicked.buttons().has(.left));
    try testing.expectEqual(@as(f32, 9), clicked.at(.init(9, 9)).position().?.x);

    const touched: InputEvent = .{ .touch = .{ .finger = 3, .pressed = true, .position = .init(7, 8) } };
    try testing.expectEqual(@as(?u32, 3), touched.finger());
    try testing.expectEqual(@as(f32, 8), touched.position().?.y);
    try testing.expect(touched.binding() == null);
    try testing.expect(moved.finger() == null);

    const key: InputEvent = .{ .key = .{ .key = .space, .pressed = true } };
    try testing.expect(key.position() == null);
    try testing.expect(key.binding().?.eql(.keyOf(.space)));
    try testing.expect((InputEvent{ .wheel = .{ .delta = .init(0, 1) } }).binding() == null);
}
