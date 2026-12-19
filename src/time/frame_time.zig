// SPDX-License-Identifier: MIT OR Apache-2.0

//! How long the last frame took, and the fixed step.
//!
//! Inside `.fixed`, `delta` is one fixed step; everywhere else it is the
//! frame's length. Anything that integrates belongs in `.fixed`, so that it
//! gives the same answer on every machine.
//!
//! The clock comes from `std.Io`, passed down from `main`. An `App` without
//! one steps by a fixed amount instead, which is what a test wants.

const std = @import("std");
const builtin = @import("builtin");

const Time = @This();

/// Where a frame's length comes from.
pub const Source = union(enum) {
    /// The monotonic clock. What a game uses.
    clock: std.Io,
    /// Every frame is this many seconds long. What tests and `--capture` use.
    fixed: f32,
};

source: Source,

/// When the last frame was, if there is a clock.
last: std.Io.Timestamp = .zero,

/// The seconds the running stage covers: one fixed step inside `.fixed`, the
/// last frame everywhere else - scaled by `scale`, clamped by `max_delta`.
delta: f32 = 0,

/// `delta` before `scale`. What a pause menu animates on.
unscaled_delta: f32 = 0,

/// Seconds since the first frame, scaled. `f64`, because an `f32` can no
/// longer tell a sixtieth of a second apart after about a day.
elapsed: f64 = 0,

/// How many frames have been through the loop.
frame: u64 = 0,

/// Frames a second over the last whole second: what a counter on screen
/// shows. Nought until a second has gone by. See `fps` for the last frame's.
frames_per_second: f32 = 0,
/// The frames and the seconds counted toward the next `frames_per_second`.
counted_frames: u32 = 0,
counted_seconds: f32 = 0,

/// 0.5 is slow motion, 0 is paused. Scales the fixed steps too.
scale: f32 = 1,

/// How long one `.fixed` step is.
fixed_delta: f32 = 1.0 / 60.0,

/// The longest a frame may claim to have been, so a stall slows the world
/// for a moment instead of moving everything through the walls.
max_delta: f32 = 0.25,

/// Time not yet spent on a whole fixed step.
accumulator: f32 = 0,

/// The most fixed steps one frame may run. Past it the backlog is dropped, so
/// a slow machine runs slow instead of never catching up.
max_fixed_steps: u32 = 8,

max_fps: ?f32 = null,

/// The most frames a second while no window of the program has the
/// keyboard: a game or a tool left in the background. Null for no cap past
/// `max_fps`.
background_fps: ?f32 = null,

/// The frames a second while nothing happens: no key, button, pointer or
/// window news for `idle_after` seconds, and nothing that asked to be drawn
/// on with `stayAwake`. For a program that changes only when something is
/// done to it - an editor, a menu - which then waits for the next thing
/// rather than drawing the same picture again; whatever happens is drawn
/// at once. Null draws every frame, as a game does.
idle_fps: ?f32 = null,

/// How long after the last thing that happened every frame is still drawn,
/// for what it set going to come to rest.
idle_after: f32 = 0.5,

/// Until when every frame is drawn, `idle_fps` or not: see `stayAwake`.
awake_until: std.Io.Timestamp = .zero,

next_frame: std.Io.Timestamp = .zero,

/// Set by `stepOnce`, and spent by the next frame.
step_once: bool = false,

/// Set by `restart`, and spent by the next frame.
restarting: bool = false,

pub fn init(source: Source) Time {
    return .{ .source = source };
}

/// Make the next frame exactly one fixed step long, whatever the clock says
/// and even with `scale` at zero: a paused game moved on by one step, for a
/// Step button in an editor or a debugger.
pub fn stepOnce(self: *Time) void {
    self.step_once = true;
}

/// Forget when the last frame was, so the next one measures nothing from
/// the clock: after the program was in the background, the time it was away
/// is not a frame. A fixed source is the same length regardless.
pub fn restart(self: *Time) void {
    self.restarting = true;
}

/// Read the clock and work out this frame's length. Called once a frame, by
/// `App.step`.
pub fn tick(self: *Time) void {
    const restarting = self.restarting;
    self.restarting = false;
    var raw = switch (self.source) {
        .fixed => |seconds| seconds,
        .clock => |io| blk: {
            const now: std.Io.Timestamp = .now(io, .awake);
            defer self.last = now;
            // The first frame has nothing to measure from, and counting the
            // start-up would move everything before anything is on screen.
            if (self.frame == 0 or restarting) break :blk 0;
            const ns = self.last.durationTo(now).nanoseconds;
            break :blk @as(f32, @floatFromInt(@as(i64, @intCast(ns)))) / std.time.ns_per_s;
        },
    };
    var scale = self.scale;
    if (self.step_once) {
        self.step_once = false;
        raw = self.fixed_delta;
        scale = 1;
    }

    self.unscaled_delta = @min(raw, self.max_delta);
    self.delta = self.unscaled_delta * scale;
    self.elapsed += self.delta;
    self.frame += 1;
    self.accumulator += self.delta;

    self.counted_frames += 1;
    self.counted_seconds += raw;
    if (self.counted_seconds >= 1) {
        self.frames_per_second = @as(f32, @floatFromInt(self.counted_frames)) / self.counted_seconds;
        self.counted_frames = 0;
        self.counted_seconds = 0;
    }
}

/// Take one whole fixed step out of the accumulator, or null if there is not
/// one.
pub fn takeFixedStep(self: *Time) ?f32 {
    if (self.accumulator < self.fixed_delta) return null;
    self.accumulator -= self.fixed_delta;
    return self.fixed_delta;
}

/// Throw away a backlog too big to work through. See `max_fixed_steps`.
pub fn dropBacklog(self: *Time) void {
    const most = self.fixed_delta * @as(f32, @floatFromInt(self.max_fixed_steps));
    if (self.accumulator > most) self.accumulator = most;
}

/// Where the frame sits between two fixed steps, from zero to one: what
/// interpolated transforms are blended by.
pub fn alpha(self: Time) f32 {
    return std.math.clamp(self.accumulator / self.fixed_delta, 0, 1);
}

/// Frames per second, from the last frame alone. Not smoothed, so a single
/// slow frame shows.
pub fn fps(self: Time) f32 {
    if (self.unscaled_delta <= 0) return 0;
    return 1 / self.unscaled_delta;
}

/// Draw every frame for `seconds` more, whatever `idle_fps` says: something
/// happened, or something is moving by itself. Never shortens what an
/// earlier call asked for.
pub fn stayAwake(self: *Time, seconds: f32) void {
    const io = switch (self.source) {
        .clock => |io| io,
        .fixed => return,
    };
    const until = std.Io.Timestamp.now(io, .awake).addDuration(.fromNanoseconds(@intFromFloat(@max(seconds, 0) * std.time.ns_per_s)));
    if (self.awake_until.durationTo(until).nanoseconds > 0) self.awake_until = until;
}

/// How long the next frame may wait for something to happen, in
/// milliseconds: a frame of `idle_fps`, once nothing has for `idle_after`
/// seconds. Null while every frame is drawn - with no `idle_fps`, on a
/// clock that is not the wall's, or while awake.
pub fn idleWait(self: *const Time) ?u32 {
    const held = self.idle_fps orelse return null;
    if (held <= 0) return null;
    const io = switch (self.source) {
        .clock => |io| io,
        .fixed => return null,
    };
    if (std.Io.Timestamp.now(io, .awake).durationTo(self.awake_until).nanoseconds > 0) return null;
    return @intFromFloat(@max(1, 1000 / held));
}

pub fn sleepUntilNextFrame(self: *Time, target_fps: f32) std.Io.Cancelable!void {
    if (target_fps <= 0) return;
    const io = switch (self.source) {
        .clock => |io| io,
        .fixed => return,
    };
    if (!self.advanceFrameDeadline(.now(io, .awake), target_fps)) return;
    finerTimer();
    // A sleep ends on the system's next tick, which can be a millisecond or
    // more after it was asked to: slept to just before the deadline, and the
    // rest given back a slice at a time, so a frame held to 120 a second is
    // 8.3 ms and not whatever the tick rounds it to.
    const early = self.next_frame.subDuration(.fromNanoseconds(spin_margin_ns));
    if (std.Io.Timestamp.now(io, .awake).durationTo(early).nanoseconds > 0) {
        try early.withClock(.awake).wait(io);
    }
    while (std.Io.Timestamp.now(io, .awake).durationTo(self.next_frame).nanoseconds > 0) {
        if (comptime builtin.single_threaded) break;
        std.Thread.yield() catch break;
    }
}

/// How long before a frame's deadline a sleep is woken, to wait out the rest
/// without one: about what a sleep overshoots by at a millisecond's timer.
const spin_margin_ns = 1_500_000;

/// Windows wakes a sleeping thread on its timer's tick, which is 15.6 ms
/// unless a process asks for a finer one: without this a 2 ms sleep takes
/// 15 and every frame limit lands near 64 a second. Asked once, for the
/// whole process, the first time a frame is held; nothing elsewhere.
fn finerTimer() void {
    if (comptime builtin.os.tag != .windows) return;
    const asked = struct {
        var done: bool = false;
    };
    if (asked.done) return;
    asked.done = true;
    var current: u32 = 0;
    // In hundreds of nanoseconds: one millisecond.
    _ = NtSetTimerResolution(10_000, 1, &current);
}

extern "ntdll" fn NtSetTimerResolution(desired: u32, set: u8, current: *u32) callconv(.winapi) i32;

/// For a loop that may not wait - a page's, called once an animation frame:
/// whether a frame held to `target_fps` is due now, moving the deadline on
/// when it is. A quarter of a frame early is due, since the page's frames
/// come when the display's do, not when this one's deadline is.
pub fn frameIsDue(self: *Time, target_fps: f32) bool {
    if (target_fps <= 0) return true;
    const io = switch (self.source) {
        .clock => |io| io,
        .fixed => return true,
    };
    return self.dueAt(.now(io, .awake), target_fps);
}

fn dueAt(self: *Time, now: std.Io.Timestamp, target_fps: f32) bool {
    const period: i96 = @intFromFloat(std.time.ns_per_s / target_fps);
    if (now.durationTo(self.next_frame).nanoseconds > @divTrunc(period, 4)) return false;
    // The next a period after this one was due, keeping the beat - or after
    // now, for one that fell a whole period behind.
    self.next_frame = self.next_frame.addDuration(.fromNanoseconds(period));
    if (self.next_frame.durationTo(now).nanoseconds > 0) self.next_frame = now.addDuration(.fromNanoseconds(period));
    return true;
}

fn advanceFrameDeadline(self: *Time, now: std.Io.Timestamp, target_fps: f32) bool {
    self.next_frame = self.next_frame.addDuration(.fromNanoseconds(@intFromFloat(std.time.ns_per_s / target_fps)));
    const late_by = self.next_frame.durationTo(now).nanoseconds;
    if (late_by > @as(i96, @intFromFloat(self.max_delta * std.time.ns_per_s))) self.next_frame = now;
    return late_by < 0;
}

test "a fixed source makes every frame the same length" {
    var time: Time = .init(.{ .fixed = 1.0 / 60.0 });
    for (0..60) |_| time.tick();

    try std.testing.expectEqual(@as(u64, 60), time.frame);
    try std.testing.expectApproxEqAbs(@as(f64, 1), time.elapsed, 0.0001);
}

test "the accumulator hands out whole steps and keeps the remainder" {
    var time: Time = .init(.{ .fixed = 0.025 });
    time.fixed_delta = 0.01;
    time.tick();

    var steps: u32 = 0;
    while (time.takeFixedStep()) |_| steps += 1;

    try std.testing.expectEqual(@as(u32, 2), steps);
    try std.testing.expectApproxEqAbs(@as(f32, 0.005), time.accumulator, 0.0001);
}

test "the frame after a restart measures nothing, however long the program was away" {
    var time = Time.init(.{ .clock = std.testing.io });
    time.tick();

    // Away far longer than any frame: clamped, as a stall is.
    time.last = .zero;
    time.tick();
    try std.testing.expectEqual(time.max_delta, time.unscaled_delta);

    // Away as long again, and back through `restart`: no frame at all.
    time.last = .zero;
    time.restart();
    time.tick();
    try std.testing.expectEqual(@as(f32, 0), time.unscaled_delta);
    try std.testing.expect(!time.restarting);
}

test "a stalled frame is clamped rather than teleporting everything" {
    var time: Time = .init(.{ .fixed = 3 });
    time.tick();
    try std.testing.expectEqual(time.max_delta, time.delta);
}

test "scale slows the simulation and leaves the unscaled delta alone" {
    var time: Time = .init(.{ .fixed = 0.1 });
    time.scale = 0.5;
    time.tick();

    try std.testing.expectApproxEqAbs(@as(f32, 0.05), time.delta, 0.0001);
    try std.testing.expectApproxEqAbs(@as(f32, 0.1), time.unscaled_delta, 0.0001);
}

test "a paused clock moves on by exactly one fixed step when asked" {
    var time: Time = .init(.{ .fixed = 1.0 / 60.0 });
    time.scale = 0;
    time.tick();
    try std.testing.expect(time.takeFixedStep() == null);

    time.stepOnce();
    time.tick();
    try std.testing.expectEqual(time.fixed_delta, time.delta);
    try std.testing.expect(time.takeFixedStep() != null);
    try std.testing.expect(time.takeFixedStep() == null);

    time.tick();
    try std.testing.expectEqual(@as(f32, 0), time.delta);
}

test "a frame cap spaces the frames out" {
    var time: Time = .init(.{ .clock = std.testing.io });
    const start: std.Io.Timestamp = .now(std.testing.io, .awake);
    for (0..5) |_| try time.sleepUntilNextFrame(200);

    const waited = start.durationTo(.now(std.testing.io, .awake));
    try std.testing.expect(waited.nanoseconds >= 15 * std.time.ns_per_ms);
}

test "a late frame is caught up with, and a stall starts the schedule again" {
    var time: Time = .init(.{ .fixed = 0 });
    const ms = std.time.ns_per_ms;

    try std.testing.expect(!time.advanceFrameDeadline(.fromNanoseconds(1000 * ms), 100));
    try std.testing.expectEqual(1000 * ms, time.next_frame.nanoseconds);

    try std.testing.expect(time.advanceFrameDeadline(.fromNanoseconds(1002 * ms), 100));
    try std.testing.expect(!time.advanceFrameDeadline(.fromNanoseconds(1025 * ms), 100));
    try std.testing.expectEqual(1020 * ms, time.next_frame.nanoseconds);
    try std.testing.expect(time.advanceFrameDeadline(.fromNanoseconds(1026 * ms), 100));

    try std.testing.expect(!time.advanceFrameDeadline(.fromNanoseconds(2000 * ms), 100));
    try std.testing.expectEqual(2000 * ms, time.next_frame.nanoseconds);
}

test "on a page, a frame held to 30 a second runs every other one of 60" {
    var time: Time = .init(.{ .fixed = 0 });
    const ms = std.time.ns_per_ms;
    var ran: u32 = 0;
    // A display's frames, a sixtieth of a second apart, a little late or early.
    for (0..60) |i| {
        const jitter: i96 = if (i % 3 == 0) ms else -ms;
        if (time.dueAt(.fromNanoseconds(1000 * ms + @as(i96, @intCast(i)) * 16_667_000 + jitter), 30)) ran += 1;
    }
    try std.testing.expectEqual(@as(u32, 30), ran);
    // No cap, and every frame runs.
    try std.testing.expect(time.frameIsDue(0));
}

test "a fixed clock, or a cap of zero, never sleeps" {
    var fixed: Time = .init(.{ .fixed = 1.0 / 60.0 });
    try fixed.sleepUntilNextFrame(0.001);
    var uncapped: Time = .init(.{ .clock = std.testing.io });
    try uncapped.sleepUntilNextFrame(0);

    try std.testing.expectEqual(std.Io.Timestamp.zero, fixed.next_frame);
    try std.testing.expectEqual(std.Io.Timestamp.zero, uncapped.next_frame);
}
