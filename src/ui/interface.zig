// SPDX-License-Identifier: MIT OR Apache-2.0

//! The interface layer: fluxion-ui, fed from `Input` before the game's
//! systems run, laid out by `.ui` systems, and drawn over the 2D layer.
//!
//! ```zig
//! fn pauseMenu(app: *App) !void {
//!     app.ui.open(.{ .id = "resume", .padding = .all(12), .focus = .{} });
//!     defer app.ui.close();
//!     app.ui.text("Resume", .{ .font_size = 24 });
//!     if (app.ui.justReleased()) app.time.scale = 1;
//! }
//! ```

const std = @import("std");
const fx_meta = @import("../fx_meta.zig");
const testing = std.testing;
const Allocator = std.mem.Allocator;

const ui = @import("fluxion_ui");
const ui_rhi = @import("fluxion_ui_rhi");
const rhi = @import("fluxion_rhi");
const platform = @import("fluxion_platform");
const typeface = @import("fluxion_font");

const Assets = @import("../assets/assets.zig");
const GlyphAtlas = @import("../render/GlyphAtlas.zig");
const Clipboard = @import("../platform/clipboard.zig");
const Input = @import("../input/input.zig");

const Interface = @This();
const log = std.log.scoped(.fluxion_engine);

/// How far one line of the system's wheel setting scrolls, in the
/// interface's own lengths: at the usual three lines a notch, the forty
/// pixels a notch has always scrolled. See `scroll_lines`.
pub const pixels_per_line: f32 = 40.0 / 3.0;

/// How much of the window a notch scrolls when the system scrolls a page at a
/// time: all of it less an eighth, as a browser does, so a line of what was
/// showing is still showing.
pub const page_fraction: f32 = 0.875;

/// How many fonts the interface can have: `font`, and the ones `addFont`
/// gives it.
pub const max_fonts = 16;

/// What the interface is drawn and measured in when a style names no other
/// font: index 0. `.none` is the default font, as for a `Text2D`.
font: Assets.FontHandle = .none,

/// The interface's other fonts, in the order `addFont` gave them: index 1 is
/// the first.
other_fonts: [max_fonts - 1]Assets.FontHandle = @splat(.none),
other_font_count: u16 = 0,

/// This frame's faces, by index: what the layout measures in and the
/// renderer draws in, one table so the two agree. `App` fills it from `font`
/// and `other_fonts` at the top of every frame, and again before drawing.
faces: Faces = .{},

/// Multiplies every length in the interface: what it is laid out at this
/// frame, `zoom` times `display_scale`, worked out by `App` at the top of
/// every frame. Read it - to size what a system draws beside the interface -
/// and set `zoom`. See `ui.Surface.scale`.
scale: f32 = 1,

/// The game's own multiplier for the interface, on top of the display's:
/// an "interface size" setting.
zoom: f32 = 1,

/// Pixels per logical unit of the display the window is on: 1 on an
/// ordinary display, 1.5 or 2 on a HiDPI one, and 1 with no window. Kept by
/// `App` from the window - at the start, and whenever the window moves to a
/// monitor with another - while `follow_display` is on.
display_scale: f32 = 1,

/// Whether the interface grows with the display, as the system's own
/// windows do. Off for a game that sizes its interface by the window alone.
follow_display: bool = true,

/// Whether the interface turns the platform's text input on while one of
/// its text inputs has the keyboard, and off when none has. Off for a game
/// that turns it on for a text box of its own. See `applyTextInput`.
owns_text_input: bool = true,

/// What the interface last asked text input to be.
typing: bool = false,

/// Where it last told the input method the caret was.
caret_area: ?platform.text.Area = null,

/// Whether the system has refused a caret's place once: told of it once.
caret_refused: bool = false,

/// A print of what the platform last had of the input with the keyboard -
/// told it, or heard from its bar - so it is told again only when the game
/// changed it: its text, caret and kind, and apart from them, its look -
/// which is said each frame only as the interface is declared, after a bar's
/// change is put in. See `tellField`.
field_told: ?u64 = null,
look_told: ?u64 = null,

/// What the input with the keyboard shows while empty, and how a phone's bar
/// above its keyboard is to look for it: said each frame by what declared
/// it - a `LineEdit`, from its theme - and null for an input that says
/// nothing, which the bar shows in its own look.
field_style: ?FieldStyle = null,

/// What the system scrolls text by for a notch of the wheel, as `App` last
/// asked it: lines, or a page. See `pixels_per_line`.
scroll_lines: platform.ScrollLines = .{},

/// How far in from each edge of the framebuffer the interface keeps: a
/// phone's notch and gesture bar, a page's safe area. Filled from the
/// system every frame while `follow_safe_area` is on.
safe_area: ui.Padding = .none,

/// Whether the safe area follows the system's. Off, the game says what it
/// is - for a program that would rather draw into the notch itself.
follow_safe_area: bool = true,

/// What an image's texture number means. Borrowed: it has to outlive the
/// frames drawn from it.
textures: []const rhi.Texture = &.{},

renderer: ?ui_rhi.Renderer = null,
/// What draws a box the interface leaves for the program: a control's
/// material. See `ui_rhi.CustomDraw`.
custom: ?ui_rhi.CustomDraw = null,
/// The `Assets.font_reloads` the renderer's glyphs were drawn at: a font
/// read again keeps its address, so its face alone cannot say.
font_reloads: u32 = 0,

/// This frame's, from `ui.end`.
commands: []const ui.RenderCommand = &.{},

/// Unscaled seconds since the first frame: what animated text moves on.
seconds: f64 = 0,

/// A tap still being shown: see `pointerDown`.
tap: Tap = .none,

const Tap = enum {
    none,
    /// Shown down last frame, and up this one.
    up_next,
    /// Another tap came while one was coming up, and is shown down this one.
    down_next,
};

pub fn deinit(self: *Interface) void {
    if (self.renderer) |*renderer| renderer.deinit();
    self.* = undefined;
}

/// See `field_style`.
pub const FieldStyle = struct {
    hint: []const u8 = "",
    look: ?platform.text.Look = null,
};

/// The faces a frame's text is in, by the index a style's `font` gives,
/// and after them the ones every run falls back on - the system's emoji
/// fonts, see `Assets.loadEmojiFonts`.
pub const Faces = struct {
    items: [max_fonts + Assets.max_fallback_fonts]*const typeface.Font = undefined,
    /// How many a style can name, from `font` on.
    len: u16 = 0,
    /// How many after those are fallbacks.
    fallbacks: u16 = 0,

    /// The face a run with this index is in: its own, or the first for an
    /// index past the end, as the renderer draws it.
    pub fn faceFor(self: *const Faces, index: u16) *const typeface.Font {
        return self.items[if (index < self.len) index else 0];
    }

    /// Every face, the fallbacks last: the renderer's table.
    pub fn slice(self: *const Faces) []const *const typeface.Font {
        return self.items[0 .. self.len + self.fallbacks];
    }

    pub fn isEmpty(self: *const Faces) bool {
        return self.len == 0;
    }

    /// A run's face and the fallbacks after it, in `out`: what Fluxion Font's
    /// `fallback` chooses between.
    pub fn chain(self: *const Faces, index: u16, out: *[1 + Assets.max_fallback_fonts]*const typeface.Font) []const *const typeface.Font {
        out[0] = self.faceFor(index);
        for (self.items[self.len..][0..self.fallbacks], out[1..][0..self.fallbacks]) |face, *link| link.* = face;
        return out[0 .. 1 + self.fallbacks];
    }
};

/// Give the interface another font, and get back the index a style names it
/// by. For a code editor's monospaced font beside the interface's own:
///
/// ```zig
/// const mono = try app.assets.loadSystemFont(.{ .mono = true });
/// const code = try app.interface.addFont(mono);
/// app.ui.text(source, .{ .font = code, .font_size = 14 });
/// ```
///
/// `font` is index 0. A font given already gets back the index it has. A
/// style whose index names no font, or a font that has since been let go of,
/// is measured and drawn in `font`.
pub fn addFont(self: *Interface, handle: Assets.FontHandle) error{TooManyFonts}!u16 {
    if (std.meta.eql(handle, self.font)) return 0;
    for (self.other_fonts[0..self.other_font_count], 1..) |held, index| {
        if (std.meta.eql(held, handle)) return @intCast(index);
    }
    if (self.other_font_count == self.other_fonts.len) return error.TooManyFonts;
    self.other_fonts[self.other_font_count] = handle;
    self.other_font_count += 1;
    return self.other_font_count;
}

/// This frame's faces, filled into `faces` from the fonts: `font` first,
/// then each `addFont` gave it, then the ones every run falls back on. A
/// font that has been let go of takes the first face's place, so the indices
/// after it stay where they are. None at all when `font` has no face, which
/// lays the interface out and draws no text.
pub fn fillFaces(self: *Interface, assets: *Assets) *const Faces {
    const faces = &self.faces;
    faces.len = 0;
    faces.fallbacks = 0;
    const first = &(assets.fontOf(self.font) orelse return faces).face;
    faces.items[0] = first;
    const others = self.other_fonts[0..self.other_font_count];
    for (others, faces.items[1..][0..others.len]) |handle, *face| {
        face.* = if (assets.fontOf(handle)) |font| &font.face else first;
    }
    faces.len = @intCast(1 + others.len);
    var fallbacks: [Assets.max_fallback_fonts]*Assets.Font = undefined;
    for (assets.fallbacks(&fallbacks)) |font| {
        faces.items[faces.len + faces.fallbacks] = &font.face;
        faces.fallbacks += 1;
    }
    return faces;
}

/// How an interface element is pinned to a point in the world: see
/// `openAt`.
pub const WorldPlacement = struct {
    anchor_x: ui.AlignX = .center,
    anchor_y: ui.AlignY = .bottom,
    offset: ui.geometry.Vec2 = .{ .x = 0, .y = 0 },
    z_index: i16 = 0,
    /// Whether it is cut off at the edge of the screen's safe area.
    clip: bool = false,
};

/// Open an element floating over `screen`, a point of the screen in pixels,
/// pinned there as `placement` says. Closed like any `ui.open`.
pub fn openAt(self: *const Interface, layout: *ui.Ui, screen: ui.geometry.Vec2, declaration: ui.Declaration, placement: WorldPlacement) void {
    const scale = if (self.scale > 0) self.scale else 1;
    var placed = declaration;
    placed.floating = .{
        .attach = .root,
        .anchor = .{
            .element_x = placement.anchor_x,
            .element_y = placement.anchor_y,
        },
        .offset = .{
            .x = screen.x / scale + placement.offset.x,
            .y = screen.y / scale + placement.offset.y,
        },
        .z_index = placement.z_index,
        .clip = if (placement.clip) .target else .none,
    };
    layout.open(placed);
}

/// The surface this frame is laid out on.
pub fn surface(self: *const Interface, width: f32, height: f32) ui.Surface {
    return .{ .size = .init(width, height), .scale = self.scale, .safe_area = self.safe_area };
}

/// Hand this frame's input to the interface, before any system asks it
/// anything. A wheel the interface scrolled with is taken out of `input`;
/// one turned with Shift held scrolls sideways, and one turned with Ctrl
/// held is a zoom's, left for whoever zooms.
///
/// Tab moves the focus. The arrows, a d-pad and the left stick move it only
/// once something has it, so a game keeps them until a menu takes the
/// focus. Characters and editing keys reach a text input that has the focus,
/// copying and pasting through `clipboard`; Enter, Space and a pad's A press
/// whatever else has it. An element that takes every key (`Focus.keys =
/// .all`: a code editor, a field that finishes a path on Tab) keeps them
/// all: nothing moves the focus from it, and a text input among them is
/// still edited.
pub fn feed(
    self: *Interface,
    gpa: Allocator,
    layout: *ui.Ui,
    input: *Input,
    clipboard: *Clipboard,
    dt: f32,
) Allocator.Error!void {
    const down = self.pointerDown(input);
    const off = input.pointer.locked or (!input.pointer.inside and !down);
    try self.feedAt(gpa, layout, input, clipboard, dt, if (off) .{ .x = -1, .y = -1, .down = false } else .{ .x = input.pointer.x, .y = input.pointer.y, .down = down });
}

/// Where the interface's pointer is, in its pixels, and whether it is down.
pub const Pointer = struct { x: f32, y: f32, down: bool };

/// `feed`, with the pointer somewhere else than the window's: on a picture a
/// mesh shows.
pub fn feedAt(
    self: *Interface,
    gpa: Allocator,
    layout: *ui.Ui,
    input: *Input,
    clipboard: *Clipboard,
    dt: f32,
    pointer: Pointer,
) Allocator.Error!void {
    layout.tick(dt);
    self.seconds += dt;
    // Said again by this frame's declarations.
    self.field_style = null;

    layout.setShift(input.mods.shift);
    layout.setPointer(pointer.x, pointer.y, pointer.down);

    for (input.typedThisFrame()) |typed| try receive(gpa, layout, clipboard, typed);
    // A phone's bar above its keyboard: the whole text as it has it, and
    // then whether it was put away.
    if (input.field_edited) |edited| {
        layout.replaceFocusedText(edited.text, edited.selection_start, edited.selection_end);
        // The bar has this already: not told back to it.
        if (self.fieldOf(layout)) |field| self.field_told = fieldKey(field);
    }
    if (input.field_done) |submitted| {
        if (submitted) layout.submitFocused();
        layout.clearFocus();
    }

    if ((input.wheel.x != 0 or input.wheel.y != 0) and !input.mods.control) {
        // The wheel counts up as positive, and a scroll moves the content: a
        // turn towards the reader goes on down, or with Shift to the right.
        const x, const y = if (input.mods.shift and input.wheel.x == 0) .{ -input.wheel.y, 0 } else .{ input.wheel.x, input.wheel.y };
        const across, const up = self.wheelDistance(x, y, layout.surface.height);
        if (layout.scrollHovered(across, -up)) input.wheel = .{};
    }

    // The focus moves by the `ui_*` actions, held to repeat, once it is on
    // something that takes it - until then the arrows are the game's. While
    // a field has the keys for typing, only a controller moves it.
    const typing = layout.wantsKeyboard();
    layout.holdNavigation(if (layout.navigable()) heldDirection(input, typing) else null);
    layout.setActivate(input.actionDown("ui_accept") and !typing);
}

/// Whether the interface sees the left button down this frame. The
/// interface sees one state a frame, so a tap - down and up again within
/// one frame, as a touchpad's or a quick click can be - is shown down for
/// that frame and up for the next; a second tap while the first comes up
/// waits a frame of its own.
fn pointerDown(self: *Interface, input: *const Input) bool {
    const held = input.buttonDown(.left);
    const tapped = input.buttonJustPressed(.left) and !held;
    switch (self.tap) {
        .none => {
            if (tapped) self.tap = .up_next;
            return held or tapped;
        },
        .up_next => {
            self.tap = if (tapped) .down_next else .none;
            return false;
        },
        .down_next => {
            self.tap = if (held) .none else .up_next;
            return true;
        },
    }
}

/// How far a turn of the wheel scrolls, in pixels, sideways and up: notches
/// times the system's characters and lines at the interface's scale, or
/// times a page of `height`. Signed as the wheel is.
fn wheelDistance(self: *const Interface, notches_x: f32, notches_y: f32, height: f32) [2]f32 {
    const line = pixels_per_line * self.scale;
    const across = notches_x * self.scroll_lines.x * line;
    const up = if (self.scroll_lines.page)
        notches_y * height * page_fraction
    else
        notches_y * self.scroll_lines.y * line;
    return .{ across, up };
}

fn receive(gpa: Allocator, layout: *ui.Ui, clipboard: *Clipboard, typed: Input.Typed) Allocator.Error!void {
    switch (typed) {
        .character => |codepoint| {
            var utf8: [4]u8 = undefined;
            const length = std.unicode.utf8Encode(codepoint, &utf8) catch return;
            layout.typeText(utf8[0..length]);
        },
        .key => |k| {
            if (k.key == .tab) {
                _ = layout.navigate(if (k.mods.shift) .previous else .next);
            } else if (layout.wantsKeyboard()) {
                try edit(gpa, layout, clipboard, k);
            }
        },
    }
}

/// A clipboard that says no costs the paste or the copy, not the frame.
fn edit(gpa: Allocator, layout: *ui.Ui, clipboard: *Clipboard, k: platform.event.KeyEvent) Allocator.Error!void {
    if (k.virtual == .v and command(k)) {
        const pasted = clipboard.read() catch |err| switch (err) {
            error.OutOfMemory => return error.OutOfMemory,
            else => return log.warn("could not paste: {t}", .{err}),
        };
        _ = layout.textAction(.{ .paste = pasted });
        return;
    }
    const action = textAction(k) orelse return;
    const taken = layout.textAction(action) orelse return;
    clipboard.set(gpa, taken) catch |err| switch (err) {
        error.OutOfMemory => return error.OutOfMemory,
        else => log.warn("could not copy: {t}", .{err}),
    };
}

/// The keys no layout moves by where they are, and the letters by the name
/// the layout gives them: ctrl+Z is the Z the reader can see.
fn textAction(k: platform.event.KeyEvent) ?ui.text_input.Action {
    const shift = k.mods.shift;
    const ctrl = command(k);
    switch (k.key) {
        .left => return .moveTo(if (ctrl) .word_left else .left, shift),
        .right => return .moveTo(if (ctrl) .word_right else .right, shift),
        .up => return .moveTo(.up, shift),
        .down => return .moveTo(.down, shift),
        .home => return .moveTo(if (ctrl) .text_start else .start, shift),
        .end => return .moveTo(if (ctrl) .text_end else .end, shift),
        .backspace => return if (ctrl) .backspace_word else .backspace,
        .delete => return if (ctrl) .delete_word else .delete,
        .enter, .kp_enter => return .submit,
        else => {},
    }
    if (!ctrl) return null;
    return switch (k.virtual) {
        .a => .select_all,
        .c => .copy,
        .x => .cut,
        .z => if (shift) .redo else .undo,
        .y => .redo,
        else => null,
    };
}

/// Control held as a command, with alt or without. AltGr is not control: the
/// platform reports it as `alt_graph` on every system, so AltGr and V types
/// `@` on a Hungarian keyboard, and control and alt and V still pastes.
pub fn command(k: platform.event.KeyEvent) bool {
    return k.mods.control;
}

/// The way `ui_left`, `ui_right`, `ui_up` and `ui_down` point, the
/// strongest of them; `typing` leaves out what the keyboard holds.
fn heldDirection(input: *const Input, typing: bool) ?ui.Navigation {
    const names = [_]struct { []const u8, ui.Navigation }{
        .{ "ui_up", .up },
        .{ "ui_down", .down },
        .{ "ui_left", .left },
        .{ "ui_right", .right },
    };
    var best: ?ui.Navigation = null;
    var most: f32 = 0;
    for (names) |each| {
        const entry = input.actions.findConst(each[0]) orelse continue;
        const strength = if (typing) entry.state.strength_off_keys else entry.state.strength;
        if (strength > most) {
            most = strength;
            best = each[1];
        }
    }
    return best;
}

/// Measure the interface's text the way the renderer draws it: each run in
/// the face its style's `font` names in `faces`. `faces` holds one at least,
/// and outlives the layout.
pub fn measurer(faces: *const Faces) ui.Measurer {
    return .{ .context = faces, .measureFn = measure, .lineHeightFn = lineHeight };
}

fn measure(context: ?*const anyopaque, run: []const u8, style: ui.TextStyle) ui.text.Size {
    const faces = facesOf(context);
    var chain: [1 + Assets.max_fallback_fonts]*const typeface.Font = undefined;
    const size: f32 = @floatFromInt(style.font_size);
    const width = typeface.fallback.measure(faces.chain(style.font, &chain), size, run) catch 0;
    // Spaced letters take their spacing once after every character, as the
    // renderer draws them: a heading in spaced capitals is as wide as it
    // looks, and what comes after it does not run into it.
    const spacing: f32 = @floatFromInt(style.letter_spacing);
    const characters: f32 = if (style.letter_spacing == 0) 0 else @floatFromInt(std.unicode.utf8CountCodepoints(run) catch run.len);
    return .{ .width = width + spacing * characters, .height = faces.faceFor(style.font).at(size).lineHeight() };
}

fn lineHeight(context: ?*const anyopaque, style: ui.TextStyle) f32 {
    return facesOf(context).faceFor(style.font).at(@floatFromInt(style.font_size)).lineHeight();
}

fn facesOf(context: ?*const anyopaque) *const Faces {
    return @ptrCast(@alignCast(context.?));
}

/// Draw this frame's interface over what `target` already holds, each run in
/// the face its index names in `faces`. With no faces it is laid out and not
/// drawn, as a `Text2D` with no font is.
pub fn draw(
    self: *Interface,
    gpa: Allocator,
    device: *rhi.Device,
    faces: *const Faces,
    target: rhi.RenderTarget,
    width: f32,
    height: f32,
) !void {
    if (self.commands.len == 0 or faces.isEmpty()) return;

    const renderer = try self.rendererFor(gpa, device, faces.items[0]);
    // Every frame: the renderer forgets the glyphs of a slot whose face is
    // not the one it was, and keeps the rest.
    try renderer.setFaces(faces.slice());
    var slots: [Assets.max_fallback_fonts]u16 = undefined;
    for (slots[0..faces.fallbacks], faces.len..) |*slot, at| slot.* = @intCast(at);
    try renderer.setFallbacks(slots[0..faces.fallbacks]);
    renderer.setTextures(self.textures);
    renderer.setTime(self.seconds);
    try renderer.drawWith(target, .init(width, height), self.commands, null, self.custom);
}

/// Forget the glyphs of every face, so each is rasterised again from the
/// face as it is now: for a font read again in place, which keeps its
/// address, so `setFaces` cannot see that it changed. The renderer and its
/// texture stay.
pub fn forgetGlyphs(self: *Interface) void {
    const renderer = if (self.renderer) |*held| held else return;
    for (0..max_fonts + Assets.max_fallback_fonts) |slot| renderer.forgetFace(@intCast(slot));
}

fn rendererFor(self: *Interface, gpa: Allocator, device: *rhi.Device, first: *const typeface.Font) !*ui_rhi.Renderer {
    if (self.renderer) |*renderer| return renderer;
    self.renderer = try .init(gpa, device, first);
    // A font that keeps its emoji as pictures - Android's flags - is read
    // with the engine's PNG decoder.
    self.renderer.?.setColorOptions(.{ .decode_png = GlyphAtlas.decodePicture });
    return &self.renderer.?;
}

/// Turn the platform's text input on while one of the interface's text
/// inputs has the keyboard - the soft keyboard on a phone or a page, and an
/// input method's composition on a desktop - and off when none has, so an
/// input method never sits between a game and its keys. And tell the input
/// method where the caret is, so its composition and its list of candidates
/// sit beside the text rather than across it. Each only when it changes, and
/// neither with `owns_text_input` off.
pub fn applyTextInput(self: *Interface, layout: *ui.Ui, window: platform.Window) void {
    if (!self.owns_text_input) return;
    const wanted = layout.wantsKeyboard();
    if (wanted != self.typing) {
        // Asked once per change, so a system that refuses is told once.
        self.typing = wanted;
        self.caret_area = null;
        self.field_told = null;
        self.look_told = null;
        window.setTextInput(wanted) catch |err| {
            log.warn("could not turn text input {s}: {t}", .{ if (wanted) "on" else "off", err });
        };
    }
    if (!wanted) return;
    self.tellField(layout, window);

    const at = layout.caret() orelse return;
    const area = caretArea(at) orelse return;
    if (self.caret_area) |told| {
        if (std.meta.eql(told, area)) return;
    }
    self.caret_area = area;
    window.setTextInputArea(area) catch |err| {
        if (!self.caret_refused) log.warn("could not say where the caret is: {t}", .{err});
        self.caret_refused = true;
    };
}

/// What the input with the keyboard holds, told to a platform that shows it
/// somewhere of its own - a phone's bar above its keyboard - whenever it is
/// not what the platform last had: a new input, or one the game changed.
fn tellField(self: *Interface, layout: *ui.Ui, window: platform.Window) void {
    const field = self.fieldToTell(layout) orelse return;
    window.setTextInputField(field) catch |err| {
        log.warn("could not show the text field: {t}", .{err});
    };
}

/// The input with the keyboard, when it is not what the platform last had;
/// null when it is.
fn fieldToTell(self: *Interface, layout: *ui.Ui) ?platform.text.Field {
    const field = self.fieldOf(layout) orelse return null;
    const key = fieldKey(field);
    const look = lookKey(field);
    if (self.field_told == key and self.look_told == look) return null;
    self.field_told = key;
    self.look_told = look;
    return field;
}

/// The input with the keyboard, as `platform.text.Field` says one: its text,
/// its caret or selection, what kind of field it is, and how it looks.
fn fieldOf(self: *const Interface, layout: *ui.Ui) ?platform.text.Field {
    const edit_of = layout.focusedEdit() orelse return null;
    const style: FieldStyle = self.field_style orelse .{};
    return .{
        .text = edit_of.value(),
        .selection_start = edit_of.anchor orelse edit_of.cursor,
        .selection_end = edit_of.cursor,
        .password = edit_of.password,
        .multiline = edit_of.multiline,
        .max_length = edit_of.max_length orelse 0,
        .hint = style.hint,
        .look = style.look,
    };
}

/// A print of what a field holds and what kind it is.
fn fieldKey(field: platform.text.Field) u64 {
    var hasher = std.hash.Wyhash.init(0);
    hasher.update(field.text);
    std.hash.autoHash(&hasher, field.selection_start);
    std.hash.autoHash(&hasher, field.selection_end);
    std.hash.autoHash(&hasher, field.password);
    std.hash.autoHash(&hasher, field.multiline);
    std.hash.autoHash(&hasher, field.max_length);
    return hasher.final();
}

/// A print of how a field looks: its placeholder and its look.
fn lookKey(field: platform.text.Field) u64 {
    var hasher = std.hash.Wyhash.init(0);
    hasher.update(field.hint);
    std.hash.autoHash(&hasher, field.look != null);
    if (field.look) |look| {
        inline for (.{ look.field, look.button }) |box| {
            inline for (fx_meta.fields(platform.text.Box)) |part| std.hash.autoHash(&hasher, @as(u32, @bitCast(@field(box, part.name))));
        }
        std.hash.autoHash(&hasher, look.bar);
        std.hash.autoHash(&hasher, look.hint_color);
        std.hash.autoHash(&hasher, @as(u32, @bitCast(look.font_size)));
        std.hash.autoHash(&hasher, @intFromPtr(look.font.ptr));
        std.hash.autoHash(&hasher, look.font.len);
    }
    return hasher.final();
}

/// The caret's box in whole pixels round it, or null for one no window could
/// be told of: a layout gone wrong is a caret not placed, never a crash. The
/// framebuffer's pixels, which the platform places an input method by on
/// every backend, as it reports the pointer in them.
fn caretArea(at: ui.BoundingBox) ?platform.text.Area {
    const limit: f32 = 1 << 30;
    for ([_]f32{ at.x, at.y, at.width, at.height }) |value| {
        if (!std.math.isFinite(value) or @abs(value) >= limit) return null;
    }
    return .{
        .x = @intFromFloat(@floor(at.x)),
        .y = @intFromFloat(@floor(at.y)),
        .width = @intFromFloat(@max(0, @ceil(at.width))),
        .height = @intFromFloat(@max(0, @ceil(at.height))),
    };
}

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

fn keyOn(physical: platform.Key, virtual: platform.Key, mods: platform.Mods) platform.Event {
    return .{ .key = .{
        .window = .none,
        .key = physical,
        .virtual = virtual,
        .scancode = @fromBackingInt(0),
        .action = .press,
        .mods = mods,
    } };
}

fn keyDown(key: platform.Key, mods: platform.Mods) platform.Event {
    return keyOn(key, key, mods);
}

fn keyUp(key: platform.Key) platform.Event {
    var event = keyOn(key, key, .{});
    event.key.action = .release;
    return event;
}

fn character(codepoint: u21) platform.Event {
    return .{ .char = .{ .window = .none, .codepoint = codepoint, .mods = .{} } };
}

fn pointerAt(x: f64, y: f64) platform.Event {
    return .{ .cursor = .{ .window = .none, .x = x, .y = y, .dx = 0, .dy = 0 } };
}

fn leftButton(action: platform.Action, x: f64, y: f64) platform.Event {
    return .{ .mouse_button = .{ .window = .none, .button = .left, .action = action, .mods = .{}, .x = x, .y = y } };
}

fn wheelTurned(notches: f64) platform.Event {
    return .{ .scroll = .{ .window = .none, .x = 0, .y = notches, .mods = .{} } };
}

const Fixture = struct {
    layout: ui.Ui,
    interface: Interface = .{},
    input: Input = .{},
    /// The program's own, as with no window: a test never overwrites what
    /// the person running it had copied.
    clipboard: Clipboard = .{},

    fn init() Fixture {
        var layout: ui.Ui = .init(testing.allocator);
        layout.setMeasurer(.monospace(0.5, 1));
        var input: Input = .{};
        input.actions.reset(testing.allocator, &.{}) catch @panic("out of memory");
        return .{ .layout = layout, .input = input };
    }

    fn deinit(self: *Fixture) void {
        self.input.deinit(testing.allocator);
        self.interface.deinit();
        self.clipboard.deinit(testing.allocator);
        self.layout.deinit();
    }

    fn feed(self: *Fixture, dt: f32) !void {
        self.input.updateActions();
        try self.interface.feed(testing.allocator, &self.layout, &self.input, &self.clipboard, dt);
    }

    fn frame(self: *Fixture, declare: *const fn (*ui.Ui) void) !void {
        try self.feed(1.0 / 60.0);
        self.input.beginFrame();
        self.layout.begin(.init(200, 100));
        self.layout.open(.{});
        declare(&self.layout);
        self.layout.close();
        _ = try self.layout.end();
    }
};

fn nameField(layout: *ui.Ui) void {
    layout.textInput(.{ .id = "name", .width = .fixed(120) }, .{});
}

fn twoButtons(layout: *ui.Ui) void {
    layout.open(.{ .direction = .top_to_bottom });
    defer layout.close();
    layout.empty(.{ .id = "play", .width = .fixed(80), .height = .fixed(20), .focus = .{} });
    layout.empty(.{ .id = "quit", .width = .fixed(80), .height = .fixed(20), .focus = .{} });
}

/// A button that counts its clicks: the pointer coming up on it.
const Clicks = struct {
    var count: u32 = 0;

    fn button(layout: *ui.Ui) void {
        layout.open(.{ .id = "play", .width = .fixed(80), .height = .fixed(20) });
        if (layout.justReleased()) count += 1;
        layout.close();
    }
};

fn wideRow(layout: *ui.Ui) void {
    layout.open(.{ .direction = .top_to_bottom });
    defer layout.close();
    layout.open(.{ .id = "row", .width = .fixed(100), .height = .fixed(20), .clip = .scrollX });
    for (0..10) |_| layout.empty(.{ .width = .fixed(40), .height = .fixed(20), .background_color = .white });
    layout.close();
    longList(layout);
}

fn longList(layout: *ui.Ui) void {
    layout.open(.{ .id = "list", .width = .fixed(100), .height = .fixed(50), .clip = .scrollY, .direction = .top_to_bottom });
    defer layout.close();
    for (0..10) |_| layout.empty(.{ .width = .fixed(100), .height = .fixed(20), .background_color = .white });
}

test "typing reaches the text input that has the focus" {
    var fixture: Fixture = .init();
    defer fixture.deinit();

    try fixture.frame(nameField);
    fixture.layout.setFocus("name");
    fixture.input.apply(character('h'));
    fixture.input.apply(character('i'));
    try fixture.frame(nameField);

    try testing.expectEqualStrings("hi", fixture.layout.textValueOf("name").?);
}

test "a phone's bar puts its whole text in the input with the keyboard, and its Done answers and lets go" {
    var fixture: Fixture = .init();
    defer fixture.deinit();

    try fixture.frame(nameField);
    fixture.layout.setFocus("name");
    fixture.input.apply(character('h'));
    try fixture.frame(nameField);

    // The bar has the whole text, and its caret after "he".
    fixture.input.field_edited = .{ .text = "hello", .selection_start = 2, .selection_end = 2 };
    try fixture.frame(nameField);
    try testing.expectEqualStrings("hello", fixture.layout.textValueOf("name").?);
    try testing.expectEqual(@as(usize, 2), fixture.layout.focusedEdit().?.cursor);
    // What the bar has is not told back to it.
    try testing.expectEqual(fieldKey(fixture.interface.fieldOf(&fixture.layout).?), fixture.interface.field_told.?);

    // Told the bar once, in its look; a change from the bar is not told back,
    // though its look is said again only after the change is put in.
    const style: FieldStyle = .{ .hint = "Name", .look = .{} };
    fixture.interface.field_style = style;
    try testing.expect(fixture.interface.fieldToTell(&fixture.layout) != null);
    try testing.expect(fixture.interface.fieldToTell(&fixture.layout) == null);
    fixture.input.field_edited = .{ .text = "hello!", .selection_start = 6, .selection_end = 6 };
    try fixture.frame(nameField);
    fixture.interface.field_style = style;
    try testing.expect(fixture.interface.fieldToTell(&fixture.layout) == null);
    // One the game made is told.
    fixture.layout.setTextValue("name", "hi");
    try testing.expectEqualStrings("hi", fixture.interface.fieldToTell(&fixture.layout).?.text);

    // Its Done: answered, as Enter answers, and the keyboard let go of.
    fixture.input.apply(.{ .text_done = .{ .window = .none, .submitted = true } });
    try fixture.frame(nameField);
    try testing.expect(fixture.layout.textSubmitted("name"));
    try testing.expect(!fixture.layout.isFocused("name"));
    try testing.expectEqualStrings("hi", fixture.layout.textValueOf("name").?);
}

fn pathField(layout: *ui.Ui) void {
    layout.textInput(.{ .id = "path", .width = .fixed(120), .focus = .{ .keys = .all } }, .{});
    twoButtons(layout);
}

test "a text input that takes every key keeps Tab, and is edited as any other" {
    var fixture: Fixture = .init();
    defer fixture.deinit();

    try fixture.frame(pathField);
    fixture.layout.setFocus("path");
    fixture.input.apply(character('a'));
    fixture.input.apply(character('b'));
    fixture.input.apply(keyDown(.tab, .{}));
    fixture.input.apply(keyDown(.backspace, .{}));
    try fixture.frame(pathField);

    try testing.expect(fixture.layout.isFocused("path"));
    try testing.expectEqualStrings("a", fixture.layout.textValueOf("path").?);
}

test "what Ctrl+C takes, Ctrl+V puts back" {
    var fixture: Fixture = .init();
    defer fixture.deinit();

    try fixture.frame(nameField);
    fixture.layout.setFocus("name");
    fixture.input.apply(character('a'));
    fixture.input.apply(character('b'));
    fixture.input.apply(keyDown(.a, .{ .control = true }));
    fixture.input.apply(keyDown(.c, .{ .control = true }));
    fixture.input.apply(keyDown(.end, .{}));
    fixture.input.apply(keyDown(.v, .{ .control = true }));
    try fixture.frame(nameField);

    try testing.expectEqualStrings("abab", fixture.layout.textValueOf("name").?);
}

test "shortcuts follow the letters the layout shows, and AltGr is not one" {
    var fixture: Fixture = .init();
    defer fixture.deinit();

    try fixture.frame(nameField);
    fixture.layout.setFocus("name");
    fixture.input.apply(character('a'));
    fixture.input.apply(keyDown(.a, .{ .control = true }));
    fixture.input.apply(keyDown(.c, .{ .control = true }));
    fixture.input.apply(keyDown(.end, .{}));
    fixture.input.apply(keyOn(.v, .v, .{ .alt_graph = true }));
    try fixture.frame(nameField);
    try testing.expectEqualStrings("a", fixture.layout.textValueOf("name").?);

    fixture.input.apply(keyOn(.y, .z, .{ .control = true }));
    try fixture.frame(nameField);
    try testing.expectEqualStrings("", fixture.layout.textValueOf("name").?);
}

test "control is a command with alt held too" {
    var fixture: Fixture = .init();
    defer fixture.deinit();

    try fixture.frame(nameField);
    fixture.layout.setFocus("name");
    fixture.input.apply(character('a'));
    fixture.input.apply(keyDown(.a, .{ .control = true }));
    fixture.input.apply(keyDown(.c, .{ .control = true }));
    fixture.input.apply(keyDown(.end, .{}));
    fixture.input.apply(keyOn(.v, .v, .{ .control = true, .alt = true }));
    try fixture.frame(nameField);
    try testing.expectEqualStrings("aa", fixture.layout.textValueOf("name").?);
}

test "the arrows are the game's until the interface has the focus" {
    var fixture: Fixture = .init();
    defer fixture.deinit();

    try fixture.frame(twoButtons);
    fixture.input.apply(keyDown(.down, .{}));
    try fixture.frame(twoButtons);
    try testing.expect(!fixture.layout.isFocused("play"));
    try testing.expect(!fixture.layout.isFocused("quit"));
    fixture.input.apply(keyUp(.down));

    fixture.input.apply(keyDown(.tab, .{}));
    try fixture.frame(twoButtons);
    try testing.expect(fixture.layout.isFocused("play"));

    fixture.input.apply(keyDown(.down, .{}));
    try fixture.frame(twoButtons);
    try testing.expect(fixture.layout.isFocused("quit"));
}

test "a click pressed and released in one frame is a click, and so is another in the next frame" {
    var fixture: Fixture = .init();
    defer fixture.deinit();
    Clicks.count = 0;

    fixture.input.apply(pointerAt(10, 10));
    try fixture.frame(Clicks.button);

    // Down and up before the frame: shown down in it, and up in the next.
    fixture.input.apply(leftButton(.press, 10, 10));
    fixture.input.apply(leftButton(.release, 10, 10));
    try fixture.frame(Clicks.button);
    try testing.expectEqual(@as(u32, 0), Clicks.count);
    try fixture.frame(Clicks.button);
    try testing.expectEqual(@as(u32, 1), Clicks.count);

    // Two such taps in frames running: the second waits until the first has
    // come up, and each is a click.
    for (0..2) |_| {
        fixture.input.apply(leftButton(.press, 10, 10));
        fixture.input.apply(leftButton(.release, 10, 10));
        try fixture.frame(Clicks.button);
    }
    try fixture.frame(Clicks.button);
    try fixture.frame(Clicks.button);
    try testing.expectEqual(@as(u32, 3), Clicks.count);

    // A press held over frames is one click, when it comes up.
    fixture.input.apply(leftButton(.press, 10, 10));
    try fixture.frame(Clicks.button);
    try fixture.frame(Clicks.button);
    fixture.input.apply(leftButton(.release, 10, 10));
    try fixture.frame(Clicks.button);
    try testing.expectEqual(@as(u32, 4), Clicks.count);
}

test "a wheel the interface scrolled with does not reach the game" {
    var fixture: Fixture = .init();
    defer fixture.deinit();

    try fixture.frame(longList);
    fixture.input.apply(pointerAt(10, 10));
    fixture.input.apply(wheelTurned(-1));
    try fixture.feed(0);
    try testing.expectEqual(@as(f32, 0), fixture.input.wheel.y);

    fixture.input.apply(pointerAt(150, 80));
    fixture.input.apply(wheelTurned(-1));
    try fixture.feed(0);
    try testing.expectEqual(@as(f32, -1), fixture.input.wheel.y);
}

test "a wheel turned with Ctrl held is a zoom's: no list scrolls with it" {
    var fixture: Fixture = .init();
    defer fixture.deinit();

    try fixture.frame(longList);
    fixture.input.apply(pointerAt(10, 10));
    fixture.input.apply(.{ .scroll = .{ .window = .none, .x = 0, .y = -1, .mods = .{ .control = true } } });
    try fixture.feed(0);
    try testing.expectEqual(@as(f32, -1), fixture.input.wheel.y);
    try testing.expectEqual(@as(f32, 0), fixture.layout.scrollOf("list").?.position.y);
}

test "a wheel turned with Shift held scrolls sideways, and is left where nothing goes sideways" {
    var fixture: Fixture = .init();
    defer fixture.deinit();

    try fixture.frame(wideRow);
    const shifted: platform.Event = .{ .scroll = .{ .window = .none, .x = 0, .y = -1, .mods = .{ .shift = true } } };
    fixture.input.apply(pointerAt(10, 10));
    fixture.input.apply(shifted);
    try fixture.feed(0);
    try testing.expectEqual(@as(f32, 0), fixture.input.wheel.y);
    try testing.expect(fixture.layout.scrollOf("row").?.position.x > 0);

    // The list below scrolls only up and down.
    fixture.input.beginFrame();
    fixture.input.apply(pointerAt(10, 40));
    fixture.input.apply(shifted);
    try fixture.feed(0);
    try testing.expectEqual(@as(f32, -1), fixture.input.wheel.y);
    try testing.expectEqual(@as(f32, 0), fixture.layout.scrollOf("list").?.position.y);
}

test "a notch scrolls the lines the system says, at the interface's scale, or a page" {
    const Case = struct { lines: platform.ScrollLines = .{}, scale: f32 = 1, moved: f32 };
    for ([_]Case{
        // The usual three lines: the forty pixels a notch always was.
        .{ .moved = 40 },
        .{ .lines = .{ .y = 6 }, .moved = 80 },
        .{ .scale = 2, .moved = 80 },
        // A page at a time: the surface's hundred pixels, less an eighth.
        .{ .lines = .{ .y = 1, .page = true }, .moved = 87.5 },
    }) |case| {
        var fixture: Fixture = .init();
        defer fixture.deinit();
        fixture.interface.scroll_lines = case.lines;
        fixture.interface.scale = case.scale;

        try fixture.frame(longList);
        fixture.input.apply(pointerAt(10, 10));
        fixture.input.apply(wheelTurned(-1));
        try fixture.feed(0);
        try testing.expectApproxEqAbs(case.moved, fixture.layout.scrollOf("list").?.position.y, 0.001);
    }
}

test "the caret is told in whole pixels round it, and a caret with no place is not told" {
    const area = caretArea(.{ .x = 10.6, .y = 20.2, .width = 1.5, .height = 17.1 }).?;
    try testing.expectEqual(platform.text.Area{ .x = 10, .y = 20, .width = 2, .height = 18 }, area);

    try testing.expect(caretArea(.{ .x = std.math.nan(f32), .y = 0, .width = 1, .height = 1 }) == null);
    try testing.expect(caretArea(.{ .x = 0, .y = std.math.inf(f32), .width = 1, .height = 1 }) == null);
    try testing.expect(caretArea(.{ .x = 0, .y = 0, .width = 1e30, .height = 1 }) == null);
}

test "the caret of the text input with the keyboard is where the input method is told" {
    var fixture: Fixture = .init();
    defer fixture.deinit();

    try fixture.frame(nameField);
    try testing.expect(fixture.layout.caret() == null);
    fixture.layout.setFocus("name");
    try fixture.frame(nameField);
    const at = fixture.layout.caret().?;
    try testing.expect(caretArea(at) != null);
}

test "a locked pointer points at nothing in the interface" {
    var fixture: Fixture = .init();
    defer fixture.deinit();

    try fixture.frame(longList);
    fixture.input.apply(pointerAt(10, 10));
    fixture.input.pointer.locked = true;
    try fixture.feed(0);
    try testing.expect(!fixture.layout.wantsPointer());

    fixture.input.pointer.locked = false;
    try fixture.feed(0);
    try testing.expect(fixture.layout.wantsPointer());
}

test "the interface pastes what the game put on the clipboard, and the game reads what it copied" {
    var fixture: Fixture = .init();
    defer fixture.deinit();

    try fixture.frame(nameField);
    fixture.layout.setFocus("name");
    try fixture.clipboard.set(testing.allocator, "Kovács");
    fixture.input.apply(keyDown(.v, .{ .control = true }));
    try fixture.frame(nameField);
    try testing.expectEqualStrings("Kovács", fixture.layout.textValueOf("name").?);

    fixture.input.apply(keyDown(.left, .{ .shift = true }));
    fixture.input.apply(keyDown(.left, .{ .shift = true }));
    fixture.input.apply(keyDown(.x, .{ .control = true }));
    try fixture.frame(nameField);
    try testing.expectEqualStrings("Ková", fixture.layout.textValueOf("name").?);
    try testing.expectEqualStrings("cs", try fixture.clipboard.read());
}
