// SPDX-License-Identifier: MIT OR Apache-2.0

//! What a VRM avatar's meta allows and asks, in words a person reads before
//! the avatar comes into a project: each permission that allows less than
//! the most is a `Restriction`, and what its user has to do - name its
//! author, read more terms elsewhere - an `Obligation`. A permission the
//! file spells as VRM does not is a restriction too: it allows nothing.
//! Plain functions of `vrm.Meta`, for whatever says them: an editor's
//! import dialog, a headless import, an export.
//!
//! What was accepted is kept by `hash`, of the meta as it is read: a file
//! whose meta changes is asked about again.

const std = @import("std");
const testing = std.testing;

const vrm = @import("vrm.zig");

/// A permission of the meta, as `Restriction` names it.
pub const Field = enum {
    avatar_permission,
    allow_excessively_violent_usage,
    allow_excessively_sexual_usage,
    commercial_usage,
    allow_political_or_religious_usage,
    allow_antisocial_or_hate_usage,
    allow_redistribution,
    modification,

    /// What it is about, for a person: "Who may be it".
    pub fn title(self: Field) []const u8 {
        return switch (self) {
            .avatar_permission => "Who may be it",
            .allow_excessively_violent_usage => "Excessive violence",
            .allow_excessively_sexual_usage => "Excessive sexual content",
            .commercial_usage => "Making money with it",
            .allow_political_or_religious_usage => "Political or religious use",
            .allow_antisocial_or_hate_usage => "Antisocial or hateful use",
            .allow_redistribution => "Handing it on",
            .modification => "Changing it",
        };
    }
};

/// A permission that allows less than the most.
pub const Restriction = struct {
    field: Field,
    /// What the meta says of it, as VRM 1.0 spells it - `personalNonProfit`,
    /// `false` - or as the file does, for one VRM does not have.
    value: []const u8,
    /// Whether the file says what VRM does not have, which allows nothing.
    unknown: bool = false,

    /// What it keeps from being done, in words: `buffer` holds them.
    pub fn words(self: Restriction, buffer: []u8) []const u8 {
        if (self.unknown) return std.mem.print(buffer, "{s}: the file says \"{s}\", which VRM does not have, so nothing is allowed", .{ self.field.title(), self.value }) catch self.field.title();
        return switch (self.field) {
            .avatar_permission => if (std.mem.eql(u8, self.value, "onlyAuthor"))
                "Only its author may use it as an avatar"
            else
                "Only those its author licenses apart may use it as an avatar",
            .allow_excessively_violent_usage => "Not for excessively violent use",
            .allow_excessively_sexual_usage => "Not for excessively sexual use",
            .commercial_usage => if (std.mem.eql(u8, self.value, "personalNonProfit"))
                "Not for making money: a person's use, for no profit, only"
            else
                "A person may make money with it; a company may not",
            .allow_political_or_religious_usage => "Not for political or religious use",
            .allow_antisocial_or_hate_usage => "Not for antisocial or hateful use",
            .allow_redistribution => "Not to be handed on: a game exported with it hands it on",
            .modification => if (std.mem.eql(u8, self.value, "prohibited"))
                "Not to be changed"
            else
                "It may be changed, but what is changed may not be handed on",
        };
    }

    /// How it is kept in a model's `.import` beside what was accepted:
    /// `commercial_usage:personalNonProfit`.
    pub fn code(self: Restriction, buffer: []u8) []const u8 {
        return std.mem.print(buffer, "{t}:{s}", .{ self.field, self.value }) catch @tagName(self.field);
    }
};

/// The most restrictions a meta has: one for each `Field`.
pub const most = @typeInfo(Field).@"enum".field_names.len;

/// Each permission of `meta` that allows less than the most, in `Field`'s
/// order, into `buffer`. One 0.x says nothing of is none: what its
/// licence allows is said by the licence.
pub fn restrictions(meta: vrm.Meta, buffer: *[most]Restriction) []Restriction {
    var count: usize = 0;
    const add = struct {
        fn add(into: *[most]Restriction, at: *usize, restriction: Restriction) void {
            into[at.*] = restriction;
            at.* += 1;
        }
    }.add;
    for (std.enums.values(Field)) |field| switch (field) {
        .avatar_permission => if (said(meta.avatar_permission, .everyone)) |held| add(buffer, &count, .{ .field = field, .value = held.value, .unknown = held.unknown }),
        .allow_excessively_violent_usage => if (said(meta.allow_excessively_violent_usage, true)) |held| add(buffer, &count, .{ .field = field, .value = held.value, .unknown = held.unknown }),
        .allow_excessively_sexual_usage => if (said(meta.allow_excessively_sexual_usage, true)) |held| add(buffer, &count, .{ .field = field, .value = held.value, .unknown = held.unknown }),
        .commercial_usage => if (said(meta.commercial_usage, .corporation)) |held| add(buffer, &count, .{ .field = field, .value = held.value, .unknown = held.unknown }),
        .allow_political_or_religious_usage => if (said(meta.allow_political_or_religious_usage, true)) |held| add(buffer, &count, .{ .field = field, .value = held.value, .unknown = held.unknown }),
        .allow_antisocial_or_hate_usage => if (said(meta.allow_antisocial_or_hate_usage, true)) |held| add(buffer, &count, .{ .field = field, .value = held.value, .unknown = held.unknown }),
        .allow_redistribution => if (said(meta.allow_redistribution, true)) |held| add(buffer, &count, .{ .field = field, .value = held.value, .unknown = held.unknown }),
        .modification => if (said(meta.modification, .allow_modification_redistribution)) |held| add(buffer, &count, .{ .field = field, .value = held.value, .unknown = held.unknown }),
    };
    return buffer[0..count];
}

/// What a permission says, where it is not `widest`: null for that, and
/// for one 0.x says nothing of.
fn said(permission: anytype, widest: anytype) ?struct { value: []const u8, unknown: bool } {
    return switch (permission) {
        .is => |held| if (held == widest) null else .{ .value = spelt(held), .unknown = false },
        .unknown => |text| .{ .value = text, .unknown = true },
        .unsaid => null,
    };
}

/// A value as VRM 1.0 spells it.
fn spelt(value: anytype) []const u8 {
    if (@TypeOf(value) == bool) return if (value) "true" else "false";
    return vrm.spelling(value);
}

/// What the avatar's user has to do, or read.
pub const Obligation = enum {
    /// Name its author where it is used.
    credit,
    /// Read the terms its licence goes on with, at `other_license_url`.
    other_licence,
    /// Read what else it allows, at 0.x's `other_permission_url`.
    other_permissions,

    pub fn words(self: Obligation) []const u8 {
        return switch (self) {
            .credit => "Its author is to be named where it is used",
            .other_licence => "Its licence goes on at a page of its own: read it",
            .other_permissions => "What else it allows is on a page of its own: read it",
        };
    }
};

/// What `meta` asks of its user, into `buffer`.
pub fn obligations(meta: vrm.Meta, buffer: *[3]Obligation) []Obligation {
    var count: usize = 0;
    if (!meta.credit_notation.eql(.unnecessary)) {
        buffer[count] = .credit;
        count += 1;
    }
    if (meta.other_license_url.len > 0) {
        buffer[count] = .other_licence;
        count += 1;
    }
    if (meta.other_permission_url.len > 0) {
        buffer[count] = .other_permissions;
        count += 1;
    }
    return buffer[0..count];
}

/// Whether `url` may be opened from a meta - which anyone may have
/// written: only a web page's, `http://` or `https://`.
pub fn isOpenable(url: []const u8) bool {
    return std.ascii.startsWithIgnoreCase(url, "https://") or std.ascii.startsWithIgnoreCase(url, "http://");
}

/// A meta's hash, as hex: what was accepted is kept by it, and a meta that
/// says anything else hashes to another.
pub fn hash(meta: vrm.Meta) [32]u8 {
    var sha: std.crypto.hash.sha2.Sha256 = .init(.{});
    const Each = struct {
        fn text(into: *std.crypto.hash.sha2.Sha256, words: []const u8) void {
            var length: [8]u8 = undefined;
            std.mem.writeInt(u64, &length, words.len, .little);
            into.update(&length);
            into.update(words);
        }

        fn permission(into: *std.crypto.hash.sha2.Sha256, value: anytype) void {
            switch (value) {
                .is => |held| text(into, spelt(held)),
                .unknown => |words| {
                    text(into, "?");
                    text(into, words);
                },
                .unsaid => text(into, "-"),
            }
        }
    };
    inline for (.{ meta.name, meta.version, meta.copyright, meta.contact, meta.third_party_licenses, meta.license_url, meta.license_name, meta.other_license_url, meta.other_permission_url }) |words| Each.text(&sha, words);
    for ([_][]const []const u8{ meta.authors, meta.references }) |list| {
        Each.text(&sha, "[");
        for (list) |words| Each.text(&sha, words);
    }
    Each.permission(&sha, meta.avatar_permission);
    Each.permission(&sha, meta.allow_excessively_violent_usage);
    Each.permission(&sha, meta.allow_excessively_sexual_usage);
    Each.permission(&sha, meta.commercial_usage);
    Each.permission(&sha, meta.allow_political_or_religious_usage);
    Each.permission(&sha, meta.allow_antisocial_or_hate_usage);
    Each.permission(&sha, meta.credit_notation);
    Each.permission(&sha, meta.allow_redistribution);
    Each.permission(&sha, meta.modification);
    var digest: [32]u8 = undefined;
    sha.final(&digest);
    return std.fmt.bytesToHex(digest[0..16].*, .lower);
}

// -------------------------------------------------------------------------
// Tests
// -------------------------------------------------------------------------

test "each VRM permission that allows less than the most is a restriction, in words and as kept" {
    const Case = struct { meta: vrm.Meta, codes: []const []const u8 };
    const cases = [_]Case{
        // VRM 1.0's defaults allow the least.
        .{ .meta = .{}, .codes = &.{ "avatar_permission:onlyAuthor", "allow_excessively_violent_usage:false", "allow_excessively_sexual_usage:false", "commercial_usage:personalNonProfit", "allow_political_or_religious_usage:false", "allow_antisocial_or_hate_usage:false", "allow_redistribution:false", "modification:prohibited" } },
        .{ .meta = .{
            .avatar_permission = .{ .is = .everyone },
            .allow_excessively_violent_usage = .{ .is = true },
            .allow_excessively_sexual_usage = .{ .is = true },
            .commercial_usage = .{ .is = .corporation },
            .allow_political_or_religious_usage = .{ .is = true },
            .allow_antisocial_or_hate_usage = .{ .is = true },
            .allow_redistribution = .{ .is = true },
            .modification = .{ .is = .allow_modification_redistribution },
        }, .codes = &.{} },
        .{ .meta = .{
            .avatar_permission = .{ .is = .only_separately_licensed_person },
            .allow_excessively_violent_usage = .{ .is = true },
            .allow_excessively_sexual_usage = .{ .is = true },
            .commercial_usage = .{ .is = .personal_profit },
            .allow_political_or_religious_usage = .unsaid,
            .allow_antisocial_or_hate_usage = .unsaid,
            .allow_redistribution = .{ .unknown = "Other" },
            .modification = .{ .is = .allow_modification },
        }, .codes = &.{ "avatar_permission:onlySeparatelyLicensedPerson", "commercial_usage:personalProfit", "allow_redistribution:Other", "modification:allowModification" } },
    };
    for (cases) |case| {
        var buffer: [most]Restriction = undefined;
        const found = restrictions(case.meta, &buffer);
        try testing.expectEqual(case.codes.len, found.len);
        for (found, case.codes) |restriction, expected| {
            var code_buffer: [96]u8 = undefined;
            try testing.expectEqualStrings(expected, restriction.code(&code_buffer));
            var words_buffer: [256]u8 = undefined;
            try testing.expect(restriction.words(&words_buffer).len > 0);
        }
    }
    var buffer: [most]Restriction = undefined;
    const unknown = restrictions(.{ .commercial_usage = .{ .unknown = "anyone" } }, &buffer);
    var words_buffer: [256]u8 = undefined;
    try testing.expectEqualStrings("Making money with it: the file says \"anyone\", which VRM does not have, so nothing is allowed", unknown[3].words(&words_buffer));
    try testing.expectEqualStrings("A person may make money with it; a company may not", (Restriction{ .field = .commercial_usage, .value = "personalProfit" }).words(&words_buffer));
}

test "what a VRM meta asks of its user, and which of its addresses may be opened" {
    var buffer: [3]Obligation = undefined;
    try testing.expectEqualSlices(Obligation, &.{.credit}, obligations(.{}, &buffer));
    try testing.expectEqualSlices(Obligation, &.{}, obligations(.{ .credit_notation = .{ .is = .unnecessary } }, &buffer));
    try testing.expectEqualSlices(Obligation, &.{ .credit, .other_licence, .other_permissions }, obligations(.{ .other_license_url = "https://example.com/l", .other_permission_url = "https://example.com/p" }, &buffer));
    try testing.expect(isOpenable("https://vrm.dev/licenses/1.0/"));
    try testing.expect(isOpenable("HTTP://example.com"));
    try testing.expect(!isOpenable("file:///C:/Windows/notepad.exe"));
    try testing.expect(!isOpenable("javascript:alert(1)"));
    try testing.expect(!isOpenable("example.com"));
}

test "a VRM meta's hash changes with anything it says" {
    const first = hash(.{ .name = "Doll", .authors = &.{"Ada"} });
    try testing.expectEqualStrings(&first, &hash(.{ .name = "Doll", .authors = &.{"Ada"} }));
    try testing.expect(!std.mem.eql(u8, &first, &hash(.{ .name = "Doll", .authors = &.{"Bo"} })));
    try testing.expect(!std.mem.eql(u8, &first, &hash(.{ .name = "Doll", .authors = &.{"Ada"}, .allow_redistribution = .{ .is = true } })));
    // A name moved into the authors is not the same meta.
    try testing.expect(!std.mem.eql(u8, &hash(.{ .name = "AdaDoll" }), &hash(.{ .name = "Ada", .version = "Doll" })));
}
