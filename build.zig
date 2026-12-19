// SPDX-License-Identifier: MIT OR Apache-2.0

const std = @import("std");

pub fn build(b: *std.Build) void {
    // Declared whatever is built, so a package asking for them is heard.
    _ = featuresOption(b);
    const target = androidVersioned(b, b.standardTargetOptions(.{}));
    const optimize = b.standardOptimizeOption(.{});
    const rhi_source = b.option([]const u8, "rhi-source", "Build the engine's RHI from this checkout instead of its pin");
    const llvm = b.option(bool, "llvm", "Compile the Zig code with LLVM (default: for an optimised build, or one for another processor than x86-64; a debug build for x86-64 is made by Zig's own, much faster, code generator)");
    const e = engine(b, target, optimize, true, rhi_source);
    const mod = e.mod;
    const ecs = e.ecs;
    const rhi = e.rhi;
    const platform = e.platform;
    const image = e.image;
    const typeface = e.typeface;
    const debugdraw = e.debugdraw;
    const smooth = e.smooth;
    const ui = e.ui;
    const physics = e.physics;
    const script = e.script;
    const audio = e.audio;
    const vfs = e.vfs;
    const net = e.net;

    // zig build test
    //
    // Every one of these runs with no window and no GPU: `App.init` with
    // `.headless` opens the `none` backend, which accepts every call and
    // draws none of them, and steps the schedule from a clock the test
    // supplies. A build server has no display and must still be able to say
    // whether the frame is right.
    const tests = b.addTest(.{
        .name = "fluxion-engine-tests",
        .root_module = mod,
        .filters = if (b.option([]const u8, "test-filter", "Run only the engine tests whose names contain this text")) |filter| &.{filter} else &.{},
    });
    compileWith(tests, llvm);
    const run_tests = b.addRunArtifact(tests);
    b.step("test-core", "Run the engine's own tests, without the examples and the other modules'").dependOn(&run_tests.step);
    const test_step = b.step("test", "Run the engine test suite");
    test_step.dependOn(&run_tests.step);
    const lightmapper_tests = b.addTest(.{
        .name = "fluxion-lightmapper-tests",
        .root_module = e.lightmapper,
    });
    compileWith(lightmapper_tests, llvm);
    test_step.dependOn(&b.addRunArtifact(lightmapper_tests).step);
    const navmesh_tests = b.addTest(.{
        .name = "fluxion-navmesh-tests",
        .root_module = e.navmesh,
    });
    compileWith(navmesh_tests, llvm);
    test_step.dependOn(&b.addRunArtifact(navmesh_tests).step);
    const csg_tests = b.addTest(.{
        .name = "fluxion-csg-tests",
        .root_module = e.csg,
    });
    compileWith(csg_tests, llvm);
    test_step.dependOn(&b.addRunArtifact(csg_tests).step);
    const simplify_tests = b.addTest(.{
        .name = "fluxion-simplify-tests",
        .root_module = e.simplify,
    });
    compileWith(simplify_tests, llvm);
    test_step.dependOn(&b.addRunArtifact(simplify_tests).step);

    const ndk = b.option([]const u8, "android-ndk", "The Android NDK, for a build for Android (default: ANDROID_NDK_HOME, then the newest in the Android SDK's ndk folder)");
    const program = runtime(b, e, target, optimize, ndk, false);
    compileWith(program, llvm);
    const android = target.result.abi.isAndroid();
    const web = target.result.cpu.arch.isWasm();
    b.installArtifact(program);
    b.step("runtime-only", "Build and install only the game runtime").dependOn(&b.addInstallArtifact(program, .{}).step);
    test_step.dependOn(&program.step);
    // A dedicated server's build of it, for a desktop: see runtime/main.zig.
    if (!android and !web) {
        const server = runtime(b, e, target, optimize, null, true);
        compileWith(server, llvm);
        b.installArtifact(server);
        b.step("server-only", "Build and install only the dedicated server").dependOn(&b.addInstallArtifact(server, .{}).step);
    }
    // And for a browser, whatever the target: a change that breaks the page's
    // build is found where the change is made.
    if (!web) {
        const browser = b.resolveTargetQuery(.{ .cpu_arch = .wasm32, .os_tag = .wasi, .cpu_features_add = std.Target.wasm.featureSet(&.{.simd128}) });
        test_step.dependOn(&runtime(b, engine(b, browser, .small, false, rhi_source), browser, .small, null, false).step);
    }

    // What a page needs around the runtime's module, a folder the export
    // copies beside it: runtime/web - the page, fluxion.js, the font - and
    // the libraries' glues, at the commits built in here (the WebGL one the
    // rhi's).
    const page_files = b.addWriteFiles();
    _ = page_files.addCopyDirectory(b.path("runtime/web"), "", .{});
    _ = page_files.addCopyFile(platform.namedLazyPath("fluxion-platform.js"), "fluxion-platform.js");
    _ = page_files.addCopyFile(rhi.builder.dependency("fluxion_webgl", .{ .target = target, .optimize = optimize }).namedLazyPath("glue"), "fluxion-webgl.js");
    _ = page_files.addCopyFile(audio.namedLazyPath("fluxion-audio.js"), "fluxion-audio.js");
    _ = page_files.addCopyFile(net.namedLazyPath("fluxion-net.js"), "fluxion-net.js");
    b.addNamedLazyPath("web", page_files.getDirectory());

    // The notices the libraries built into the runtime ask a program made
    // from them to carry - what an export writes beside a game as
    // LICENSES.txt - a file each, the engine's first: the runtime is under it.
    // The Boost licence and CC0 the rest are under ask for none. stb_vorbis,
    // the Ogg decoder in fluxion-audio, is used under the Unlicense, which
    // asks for nothing either; it is named all the same.
    const notices = b.addWriteFiles();
    _ = notices.addCopyFile(b.path("LICENSE-MIT"), "fluxion-engine.txt");
    const noticed = [_]struct { []const u8, *std.Build.Dependency }{
        .{ "fluxion-ecs", ecs },         .{ "fluxion-rhi", rhi },             .{ "fluxion-image", image },
        .{ "fluxion-font", typeface },   .{ "fluxion-debugdraw", debugdraw }, .{ "fluxion-ui", ui },
        .{ "fluxion-physics", physics }, .{ "fluxion-script", script },       .{ "fluxion-vfs", vfs },
        .{ "fluxion-net", net },         .{ "fluxion-smooth", smooth },
    };
    for (noticed) |entry| _ = notices.addCopyFile(entry[1].path("LICENSE"), b.fmt("{s}.txt", .{entry[0]}));
    _ = notices.addCopyFile(audio.namedLazyPath("stb_vorbis.txt"), "stb_vorbis.txt");
    _ = notices.addCopyFile(zigLicense(b), "zig-standard-library.txt");
    b.addNamedLazyPath("notices", notices.getDirectory());

    // zig build docs -> zig-out/docs
    const docs_lib = b.addLibrary(.{
        .name = "fluxion-engine",
        .root_module = mod,
    });
    const install_docs = b.addInstallDirectory(.{
        .source_dir = docs_lib.getEmittedDocs(),
        .install_dir = .prefix,
        .install_subdir = "docs",
    });
    const docs_step = b.step("docs", "Generate API documentation into zig-out/docs");
    docs_step.dependOn(&install_docs.step);

    // -------------------------------------------------------------------
    // Examples
    // -------------------------------------------------------------------

    const examples = [_]struct {
        name: []const u8,
        step: []const u8,
        about: []const u8,
    }{
        .{
            .name = "pong",
            .step = "example-pong",
            .about = "A game: two paddles, a ball, and a scoreboard drawn over them",
        },
        .{
            .name = "creatures",
            .step = "example-creatures",
            .about = "A sprite sheet, animation, and things attached to other things",
        },
        .{
            .name = "crates",
            .step = "example-crates",
            .about = "Rigid bodies: crates, a ramp, a ball on a rod, and a basket that counts",
        },
        .{
            .name = "tiles",
            .step = "example-tiles",
            .about = "Tile maps: a level from a tile set, every way a tile turns, a turned map, and crates standing on the tiles",
        },
        .{
            .name = "shapes",
            .step = "example-shapes",
            .about = "The 3D layer: shapes made from numbers, a camera going round them, the sun",
        },
        .{
            .name = "stress",
            .step = "example-stress",
            .about = "A building of rooms full of things, walked through: what the 3D layer leaves out, measured",
        },
        .{
            .name = "shadows",
            .step = "example-shadows",
            .about = "What a shadow has to get right, set out to be measured: a box on the floor, a can, a pole, a ball, the edge of a point light's faces, under each kind of light",
        },
        .{
            .name = "light",
            .step = "example-light",
            .about = "The light from everywhere: a room baked, a probe volume - baked or realtime - and a reflection probe",
        },
    };

    const example_step = b.step("examples", "Build every example");
    var shadows_example: ?*std.Build.Step.Compile = null;
    // An Android program is the runtime's library, and a page's its module:
    // none of these is one.
    if (!android and !web) for (examples) |example| {
        const exe_mod = b.createModule(.{
            .root_source_file = b.path(b.fmt("examples/{s}.zig", .{example.name})),
            .target = target,
            .optimize = optimize,
            .single_threaded = e.single_threaded,
            .imports = &.{
                .{ .name = "fluxion_engine", .module = mod },
            },
        });
        const exe = b.addExecutable(.{
            .name = example.name,
            .root_module = exe_mod,
        });
        compileWith(exe, llvm);
        b.installArtifact(exe);
        if (std.mem.eql(u8, example.name, "shadows")) shadows_example = exe;
        const install = b.addInstallArtifact(exe, .{});
        example_step.dependOn(&install.step);
        // One example alone, built and installed without the rest.
        b.step(b.fmt("{s}-only", .{example.name}), b.fmt("Build and install only the {s} example", .{example.name})).dependOn(&install.step);
        // The tests compile them too, so a change to the engine that breaks
        // one is found where the change is made.
        test_step.dependOn(&exe.step);

        const run = b.addRunArtifact(exe);
        run.step.dependOn(b.getInstallStep());
        run.addPassthruArgs();
        b.step(example.step, example.about).dependOn(&run.step);
    };

    // zig build bench-core: what the C# core's bench measures of the tree and
    // a headless frame, done by this engine, to hold the two side by side.
    if (!android and !web) {
        const bench_core = b.addExecutable(.{
            .name = "core-bench",
            .root_module = b.createModule(.{
                .root_source_file = b.path("tools/Bench/core_bench.zig"),
                .target = target,
                .optimize = optimize,
                .imports = &.{.{ .name = "fluxion_engine", .module = mod }},
            }),
        });
        compileWith(bench_core, llvm);
        b.step("bench-core", "Measure the tree, names, paths and a headless frame, as the C# core's bench does").dependOn(&b.addRunArtifact(bench_core).step);

        // zig build bench-tiles: what the C# tiles bench measures, done by this engine.
        const bench_tiles = b.addExecutable(.{
            .name = "tiles-bench",
            .root_module = b.createModule(.{
                .root_source_file = b.path("tools/Bench/tiles_bench.zig"),
                .target = target,
                .optimize = optimize,
                .imports = &.{.{ .name = "fluxion_engine", .module = mod }},
            }),
        });
        compileWith(bench_tiles, llvm);
        b.step("bench-tiles", "Measure cells painted and read, tile bodies made and frames of tiles, as the C# tiles bench does").dependOn(&b.addRunArtifact(bench_tiles).step);

        // zig build bench-3d: what the C# 3D world bench measures, done by this engine.
        const bench_3d = b.addExecutable(.{
            .name = "world3d-bench",
            .root_module = b.createModule(.{
                .root_source_file = b.path("tools/Bench/world3d_bench.zig"),
                .target = target,
                .optimize = optimize,
                .imports = &.{.{ .name = "fluxion_engine", .module = mod }},
            }),
        });
        compileWith(bench_3d, llvm);
        b.step("bench-3d", "Measure boxes falling, rays, a navigation bake, ways and walking agents, as the C# 3D world bench does").dependOn(&b.addRunArtifact(bench_3d).step);

        // zig build bench-animation: what the C# animation bench measures,
        // done by this engine: a thousand characters' blend spaces and layers.
        const bench_animation = b.addExecutable(.{
            .name = "animation-bench",
            .root_module = b.createModule(.{
                .root_source_file = b.path("tools/Bench/animation_bench.zig"),
                .target = target,
                .optimize = optimize,
                .imports = &.{.{ .name = "fluxion_engine", .module = mod }},
            }),
        });
        compileWith(bench_animation, llvm);
        b.step("bench-animation", "Measure a thousand characters playing blend spaces with masked layers, as the C# animation bench does").dependOn(&b.addRunArtifact(bench_animation).step);

        // zig build bench-import -- [--summary <dir>] <model>...: what reading
        // a model costs this engine, to hold beside fluxion-import's bench.
        const bench_import = b.addExecutable(.{
            .name = "import-bench",
            .root_module = b.createModule(.{
                .root_source_file = b.path("tools/Bench/import_bench.zig"),
                .target = target,
                .optimize = optimize,
                .imports = &.{.{ .name = "fluxion_engine", .module = mod }},
            }),
        });
        compileWith(bench_import, llvm);
        const run_bench_import = b.addRunArtifact(bench_import);
        run_bench_import.addPassthruArgs();
        b.step("bench-import", "Measure reading models, and write what was read beside fluxion-import's").dependOn(&run_bench_import.step);
    }

    // zig build visual-test: the shadows example drawn under each kind of
    // light on each backend this machine has, each picture held against its
    // reference in tests/visual - a shadow gone, moved or turned over fails
    // it, an edge a little softer does not. `-Dvisual-backends` names the
    // backends; `-Dvisual-update` makes the references anew from what is
    // drawn.
    const visual_step = b.step("visual-test", "Draw the shadows example under each light on each backend here, and hold each picture to its reference in tests/visual");
    if (shadows_example) |shadows| {
        const host = b.graph.host;
        const compare = b.addExecutable(.{
            .name = "compare-pictures",
            .root_module = b.createModule(.{
                .root_source_file = b.path("tools/compare_pictures.zig"),
                .target = host,
                .optimize = .safe,
                .imports = &.{.{ .name = "fluxion_image", .module = b.dependency("fluxion_image", .{ .target = host, .optimize = .safe }).module("fluxion_image") }},
            }),
        });
        const compare_tests = b.addTest(.{ .root_module = compare.root_module });
        test_step.dependOn(&b.addRunArtifact(compare_tests).step);
        const default_backends = if (target.result.os.tag == .windows) "d3d11,d3d12,gl,gles,vulkan" else "gl,gles,vulkan";
        const backends = b.option([]const u8, "visual-backends", "The backends zig build visual-test draws with, joined by commas") orelse default_backends;
        const update = b.option(bool, "visual-update", "Make zig build visual-test's references anew from what it draws") orelse false;
        var names = std.mem.tokenizeScalar(u8, backends, ',');
        while (names.next()) |backend| for ([_][]const u8{ "point", "spot", "sun", "all" }) |light| {
            const draw = b.addRunArtifact(shadows);
            draw.has_side_effects = true;
            draw.setEnvironmentVariable("FLUXION_SHADOW_LIGHT", light);
            draw.addArgs(&.{ "--backend", backend, "--width", "640", "--height", "360", "--frames", "120", "--capture" });
            const drawn = draw.addOutputFileArg2(b.fmt("{s}-{s}.png", .{ light, backend }), .{});
            const check = b.addRunArtifact(compare);
            check.has_side_effects = true;
            check.addArg(b.root.joinString(b.allocator, b.fmt("tests/visual/shadows-{s}.png", .{light})) catch @panic("out of memory"));
            check.addFileArg2(drawn, .{});
            check.addArg(b.fmt("shadows, {s} light, {s}", .{ light, backend }));
            if (update) check.addArg("--update");
            visual_step.dependOn(&check.step);
        };
    }
}

/// Have `compile`'s Zig code made by LLVM as `-Dllvm` asks, or by default
/// only where LLVM pays or must: an optimised build, whose code it makes
/// faster, and one for another processor than x86-64, which Zig's own code
/// generator makes nothing - or not well enough - for. A debug build for
/// x86-64 is made by Zig's own, and its linker: much sooner.
/// One for Android keeps the LLVM and LLD `useAndroidNdk` asks for; C and
/// C++ are compiled by Clang whichever it is.
fn compileWith(compile: *std.Build.Step.Compile, asked: ?bool) void {
    const target = compile.rootModuleTarget();
    if (target.abi.isAndroid()) return;
    const llvm = asked orelse ((compile.root_module.optimize orelse .debug) != .debug or target.cpu.arch != .x86_64);
    compile.use_llvm = llvm;
    compile.use_lld = llvm;
}

/// The engine's module for `target`, and the packages it is made of. The
/// build's own target's is the one a dependant imports (`exported`); another
/// is for a check - the browser's, built by the tests.
fn engine(b: *std.Build, target: std.Build.ResolvedTarget, optimize: std.lang.Optimize, exported: bool, rhi_source: ?[]const u8) Engine {
    // A browser runs the program on the page's one thread: built without
    // threads, it has no atomics to ask for (wasm32 without them has none).
    const single_threaded: ?bool = if (target.result.cpu.arch.isWasm()) true else null;

    const ecs = b.dependency("fluxion_ecs", .{ .target = target, .optimize = optimize });
    const rhi = b.dependency("fluxion_rhi", .{ .target = target, .optimize = optimize });
    // Override only the engine's RHI while developing it. `--fork` replaces
    // every historical RHI pin in the tree, which Zig 0.16 then rejects as
    // several build modules owning the same file. Keep the pinned imports
    // and one Device type shared by the renderers below.
    if (rhi_source) |source| {
        const root = b.pathJoin(&.{ source, "src/root.zig" });
        rhi.module("fluxion_rhi").root_source_file = if (std.Io.Dir.path.isAbsolute(root)) b.graph.cwdRelativePath(root) else b.path(root);
    }
    const platform = b.dependency("fluxion_platform", .{ .target = target, .optimize = optimize });
    const image = b.dependency("fluxion_image", .{ .target = target, .optimize = optimize });
    const typeface = b.dependency("fluxion_font", .{ .target = target, .optimize = optimize });
    const shader = b.dependency("fluxion_shader", .{ .target = target, .optimize = optimize });
    const math = b.dependency("fluxion_math", .{ .target = target, .optimize = optimize });
    const id = b.dependency("fluxion_id", .{ .target = target, .optimize = optimize });
    // Its renderer is built below from its source with this package's rhi and
    // shader: the package does not publish one.
    const debugdraw = b.dependency("fluxion_debugdraw", .{ .target = target, .optimize = optimize });
    // Its GPU side too, built below.
    const smooth = b.dependency("fluxion_smooth", .{ .target = target, .optimize = optimize });
    const ui = b.dependency("fluxion_ui", .{ .target = target, .optimize = optimize });
    const json = b.dependency("fluxion_json", .{ .target = target, .optimize = optimize });
    const physics = b.dependency("fluxion_physics", .{ .target = target, .optimize = optimize });
    const physics3d = b.dependency("fluxion_physics3d", .{ .target = target, .optimize = optimize });
    const reflect = b.dependency("fluxion_reflect", .{ .target = target, .optimize = optimize });
    const script = b.dependency("fluxion_script", .{ .target = target, .optimize = optimize });
    const graph_package = b.dependency("fluxion_graph", .{ .target = target, .optimize = optimize });
    const audio = b.dependency("fluxion_audio", .{ .target = target, .optimize = optimize });
    if (target.result.abi.isAndroid()) {
        // Its C imports read the NDK's headers, which want to know the
        // Android they are for; Zig's own C front end does not say, as the
        // NDK's compiler does from the target.
        const level = b.fmt("{d}", .{target.result.os.version_range.linux.android});
        audio.module("fluxion_audio").addCMacro("__ANDROID_API__", level);
        audio.module("fluxion_audio").addCMacro("__ANDROID_MIN_SDK_VERSION__", level);
    }
    const vfs = b.dependency("fluxion_vfs", .{ .target = target, .optimize = optimize });
    const net = b.dependency("fluxion_net", .{ .target = target, .optimize = optimize });
    const session = b.dependency("fluxion_session", .{ .target = target, .optimize = optimize });

    // The two renderers below are built from their packages' source with this
    // package's rhi, font and shader, so that a `Device` stays one type:
    // fluxion-ui and fluxion-debugdraw pin their own, at commits of their
    // choosing, which need not be this package's.
    const ui_rhi = b.createModule(.{
        .root_source_file = ui.path("src/render/rhi.zig"),
        .target = target,
        .optimize = optimize,
        .imports = &.{
            .{ .name = "fluxion_ui", .module = ui.module("fluxion_ui") },
            .{ .name = "fluxion_rhi", .module = rhi.module("fluxion_rhi") },
            .{ .name = "fluxion_font", .module = typeface.module("fluxion_font") },
            .{ .name = "fluxion_shader", .module = shader.module("fluxion_shader") },
        },
    });
    const debugdraw_rhi = b.createModule(.{
        .root_source_file = debugdraw.path("src/render/rhi.zig"),
        .target = target,
        .optimize = optimize,
        .imports = &.{
            .{ .name = "fluxion_debugdraw", .module = debugdraw.module("fluxion_debugdraw") },
            .{ .name = "fluxion_math", .module = math.module("fluxion_math") },
            .{ .name = "fluxion_rhi", .module = rhi.module("fluxion_rhi") },
            .{ .name = "fluxion_shader", .module = shader.module("fluxion_shader") },
        },
    });

    const smooth_rhi = b.createModule(.{
        .root_source_file = smooth.path("src/render/rhi.zig"),
        .target = target,
        .optimize = optimize,
        .imports = &.{
            .{ .name = "fluxion_smooth", .module = smooth.module("fluxion_smooth") },
            .{ .name = "fluxion_rhi", .module = rhi.module("fluxion_rhi") },
            .{ .name = "fluxion_shader", .module = shader.module("fluxion_shader") },
        },
    });

    // The lightmap baker traces rays, which is nearly all of a bake's time:
    // built for speed whatever the engine is built as. It needs nothing but
    // the standard library.
    const lightmapper = b.createModule(.{
        .root_source_file = b.path("src/bake/lightmapper.zig"),
        .target = target,
        .optimize = .fast,
        .single_threaded = single_threaded,
    });

    // The navigation mesh baker and the way across one: the same, for a bake
    // of a level is nearly all rasterizing.
    const navmesh = b.createModule(.{
        .root_source_file = b.path("src/navmesh/root.zig"),
        .target = target,
        .optimize = .fast,
        .single_threaded = single_threaded,
    });

    // Solids joined and cut: the same, for a level of them is remade as
    // its pieces are dragged.
    const csg = b.createModule(.{
        .root_source_file = b.path("src/csg/root.zig"),
        .target = target,
        .optimize = .fast,
        .single_threaded = single_threaded,
    });

    // A mesh made of fewer triangles, for its levels of detail.
    const simplify = b.createModule(.{
        .root_source_file = b.path("src/simplify/root.zig"),
        .target = target,
        .optimize = .fast,
        .single_threaded = single_threaded,
    });

    // Nothing here is lazy, and that is the difference between an engine and
    // the libraries under it. A library keeps its window, its file reading
    // and its renderer behind `lazy` so a consumer never downloads what it
    // does not use; an engine uses all of it by definition, and a game that
    // depends on this wants every one of them.
    // Over this package's fluxion-json and fluxion-script, so a `json.Value`
    // and a VM are one type each.
    const graph = b.createModule(.{
        .root_source_file = graph_package.path("src/root.zig"),
        .target = target,
        .optimize = optimize,
        .imports = &.{
            .{ .name = "fluxion_json", .module = json.module("fluxion_json") },
            .{ .name = "fluxion_script", .module = script.module("fluxion_script") },
        },
    });

    const mod_options: std.Build.Module.CreateOptions = .{
        .root_source_file = b.path("src/root.zig"),
        .target = target,
        .optimize = optimize,
        .single_threaded = single_threaded,
        .imports = &.{
            .{ .name = "fluxion_ecs", .module = ecs.module("fluxion_ecs") },
            .{ .name = "fluxion_rhi", .module = rhi.module("fluxion_rhi") },
            .{ .name = "fluxion_platform", .module = platform.module("fluxion_platform") },
            .{ .name = "fluxion_image", .module = image.module("fluxion_image") },
            .{ .name = "fluxion_font", .module = typeface.module("fluxion_font") },
            .{ .name = "fluxion_shader", .module = shader.module("fluxion_shader") },
            .{ .name = "fluxion_math", .module = math.module("fluxion_math") },
            .{ .name = "fluxion_id", .module = id.module("fluxion_id") },
            .{ .name = "fluxion_debugdraw", .module = debugdraw.module("fluxion_debugdraw") },
            .{ .name = "fluxion_debugdraw_rhi", .module = debugdraw_rhi },
            .{ .name = "fluxion_smooth", .module = smooth.module("fluxion_smooth") },
            .{ .name = "fluxion_smooth_rhi", .module = smooth_rhi },
            .{ .name = "fluxion_ui", .module = ui.module("fluxion_ui") },
            .{ .name = "fluxion_ui_rhi", .module = ui_rhi },
            .{ .name = "fluxion_json", .module = json.module("fluxion_json") },
            .{ .name = "fluxion_physics", .module = physics.module("fluxion_physics") },
            .{ .name = "fluxion_physics3d", .module = physics3d.module("fluxion_physics3d") },
            .{ .name = "fluxion_reflect", .module = reflect.module("fluxion_reflect") },
            .{ .name = "fluxion_script", .module = script.module("fluxion_script") },
            .{ .name = "fluxion_graph", .module = graph },
            .{ .name = "fluxion_audio", .module = audio.module("fluxion_audio") },
            .{ .name = "fluxion_vfs", .module = vfs.module("fluxion_vfs") },
            .{ .name = "fluxion_net", .module = net.module("fluxion_net") },
            .{ .name = "fluxion_session", .module = session.module("fluxion_session") },
            .{ .name = "fluxion_lightmapper", .module = lightmapper },
            .{ .name = "fluxion_navmesh", .module = navmesh },
            .{ .name = "fluxion_csg", .module = csg },
            .{ .name = "fluxion_simplify", .module = simplify },
        },
    };
    const mod = if (exported) b.addModule("fluxion_engine", mod_options) else b.createModule(mod_options);

    // What the doc comments say of the types' members, for the scripts'
    // compiler to show: see tools/member_docs.zig.
    const member_docs = b.addExecutable(.{
        .name = "member_docs",
        .root_module = b.createModule(.{
            .root_source_file = b.path("tools/member_docs.zig"),
            .target = b.graph.host,
        }),
    });
    const write_docs = b.addRunArtifact(member_docs);
    const docs_zig = write_docs.addOutputFileArg2("member_docs.zig", .{});
    addSources(b, write_docs);
    mod.addAnonymousImport("member_docs", .{ .root_source_file = docs_zig });

    // The engine's version, said in one place - `build.zig.zon` - for a
    // plugin's manifest to be checked against.
    const engine_options = b.addOptions();
    engine_options.addOption([]const u8, "version", @import("build.zig.zon").version);
    const left = featuresOption(b);
    engine_options.addOption(bool, "has_3d", left.three_d);
    engine_options.addOption(bool, "has_web", left.web);
    mod.addImport("engine_options", engine_options.createModule());

    return .{
        .mod = mod,
        .ecs = ecs,
        .rhi = rhi,
        .platform = platform,
        .image = image,
        .typeface = typeface,
        .debugdraw = debugdraw,
        .smooth = smooth,
        .ui = ui,
        .physics = physics,
        .script = script,
        .audio = audio,
        .vfs = vfs,
        .net = net,
        .lightmapper = lightmapper,
        .navmesh = navmesh,
        .csg = csg,
        .simplify = simplify,
        .single_threaded = single_threaded,
    };
}

const Engine = struct {
    mod: *std.Build.Module,
    ecs: *std.Build.Dependency,
    rhi: *std.Build.Dependency,
    platform: *std.Build.Dependency,
    image: *std.Build.Dependency,
    typeface: *std.Build.Dependency,
    debugdraw: *std.Build.Dependency,
    smooth: *std.Build.Dependency,
    ui: *std.Build.Dependency,
    physics: *std.Build.Dependency,
    script: *std.Build.Dependency,
    audio: *std.Build.Dependency,
    vfs: *std.Build.Dependency,
    net: *std.Build.Dependency,
    lightmapper: *std.Build.Module,
    navmesh: *std.Build.Module,
    csg: *std.Build.Module,
    simplify: *std.Build.Module,
    single_threaded: ?bool,
};

/// The program a game is shipped as, from `mod`: see runtime/main.zig. On
/// Android it is the library the platform's activity loads, the APK's
/// libmain.so; in a browser, the page's module. A release build on Windows
/// opens a window and no console; the export can still turn a game's into
/// one with a console. With `server`, `fluxion-server`: a dedicated server's
/// build - no window, no sound, its console the terminal - always with one.
fn runtime(b: *std.Build, e: Engine, target: std.Build.ResolvedTarget, optimize: std.lang.Optimize, ndk: ?[]const u8, server: bool) *std.Build.Step.Compile {
    const built = b.addOptions();
    built.addOption(bool, "server", server);
    const runtime_mod = b.createModule(.{
        .root_source_file = b.path("runtime/main.zig"),
        .target = target,
        .optimize = optimize,
        .single_threaded = e.single_threaded,
        // A game as it ships carries no debug information: a debug build
        // is the one to find a fault with.
        // `-Dstrip=false` keeps it, for a profiler to name what is slow.
        .strip = stripOption(b) orelse (optimize == .fast or optimize == .small),
        .imports = &.{
            .{ .name = "fluxion_engine", .module = e.mod },
            .{ .name = "runtime_options", .module = built.createModule() },
        },
    });
    const android = target.result.abi.isAndroid();
    const program = if (server)
        b.addExecutable(.{ .name = "fluxion-server", .root_module = runtime_mod })
    else if (android)
        b.addLibrary(.{ .name = "main", .linkage = .dynamic, .root_module = runtime_mod })
    else
        b.addExecutable(.{ .name = "fluxion-runtime", .root_module = runtime_mod });
    if (android) useAndroidNdk(b, program, ndk);
    if (target.result.os.tag == .windows and optimize != .debug and !server) program.subsystem = .windows;
    // In the program's own export table, where the card makers' drivers look
    // for what the engine exports to be drawn on the fast card: see root.zig.
    if (target.result.os.tag == .windows) program.dll_export_fns = true;
    if (target.result.cpu.arch.isWasm()) {
        // A page's module, for wasm32-wasi: no `main` - the page calls
        // `init`, `frame` and `deinit` - its exports kept, and a reactor,
        // whose C library `_initialize` sets up before the first call.
        program.entry = .disabled;
        program.rdynamic = true;
        program.wasi_exec_model = .reactor;
    }
    return program;
}

/// The lowest Android the runtime is for: 10. The platform's activity is
/// compiled for it too.
pub const android_api = 29;

/// `target`, for Android with `android_api` as its version when it names
/// none: newer NDKs' headers refuse a target without one.
fn androidVersioned(b: *std.Build, target: std.Build.ResolvedTarget) std.Build.ResolvedTarget {
    if (!target.result.abi.isAndroid() or target.query.android_api_level != null) return target;
    var query = target.query;
    query.android_api_level = android_api;
    return b.resolveTargetQuery(query);
}

/// Zig's own licence, for the standard library built into the runtime:
/// beside the `zig` executable in Zig's own download, and where a system's
/// package of Zig keeps its licences.
fn zigLicense(b: *std.Build) std.Build.LazyPath {
    const bin = std.Io.Dir.path.dirname(b.graph.zig_exe) orelse ".";
    const places = [_][]const u8{
        b.pathJoin(&.{ bin, "LICENSE" }),
        b.pathJoin(&.{ bin, "..", "share", "licenses", "zig", "LICENSE" }),
        b.pathJoin(&.{ bin, "..", "share", "doc", "zig", "LICENSE" }),
        "/usr/share/licenses/zig/LICENSE",
        "/usr/share/doc/zig/LICENSE",
    };
    for (places) |place| {
        if (lookFor(b, place, .file)) return b.graph.cwdRelativePath(place);
    }
    return b.graph.cwdRelativePath(places[0]);
}

/// Whether `path` is there. The build keeps its configuration from one run to
/// the next, so the look is a dependency of it: a file that is there by
/// itself, a folder by what it holds, and a path that is not there by the
/// nearest folder above it that is, where it would appear. A look at a path
/// that is not there does not make every run configure the build again.
/// Public for a build that looks for the Android SDK as the engine does.
pub fn lookFor(b: *std.Build, path: []const u8, kind: enum { file, folder }) bool {
    const io = b.graph.io;
    const at = std.Io.Dir.path.resolveAlloc(b.allocator, &.{path}) catch @panic("OOM");
    if (std.Io.Dir.cwd().access(io, at, .{})) |_| {
        switch (kind) {
            .file => b.dependOnFileMetadata(b.graph.cwdRelativePath(at)),
            .folder => b.dependOnDirectoryContents(b.graph.cwdRelativePath(at)),
        }
        return true;
    } else |_| {}
    var above = std.Io.Dir.path.dirname(at);
    while (above) |folder| : (above = std.Io.Dir.path.dirname(folder)) {
        std.Io.Dir.cwd().access(io, folder, .{}) catch continue;
        b.dependOnDirectoryContents(b.graph.cwdRelativePath(folder));
        break;
    }
    return false;
}

/// Build `library` against the Android NDK's C library and system
/// libraries, for the Android it is compiled for. A build with no NDK to find
/// fails, and says where it looked.
fn useAndroidNdk(b: *std.Build, library: *std.Build.Step.Compile, asked: ?[]const u8) void {
    const ndk = asked orelse findAndroidNdk(b) orelse {
        library.step.dependOn(&b.addFail("a build for Android needs the Android NDK: -Dandroid-ndk=<path>, ANDROID_NDK_HOME, or one installed in the Android SDK").step);
        return;
    };
    const host = switch (b.graph.host.result.os.tag) {
        .windows => "windows-x86_64",
        .macos => "darwin-x86_64",
        else => "linux-x86_64",
    };
    const target = library.rootModuleTarget();
    const triple = switch (target.cpu.arch) {
        .aarch64 => "aarch64-linux-android",
        .x86_64 => "x86_64-linux-android",
        .arm => "arm-linux-androideabi",
        .x86 => "i686-linux-android",
        else => {
            library.step.dependOn(&b.addFail("the Android NDK has no C library for this processor").step);
            return;
        },
    };
    const sysroot = b.pathJoin(&.{ ndk, "toolchains", "llvm", "prebuilt", host, "sysroot", "usr" });
    const libraries = b.pathJoin(&.{ sysroot, "lib", triple, b.fmt("{d}", .{android_api}) });
    const libc = b.addWriteFiles().add("android.libc", b.fmt(
        \\include_dir={s}
        \\sys_include_dir={s}
        \\cc_dir={s}
        \\crt_dir={s}
        \\msvc_lib_dir=
        \\kernel32_lib_dir=
        \\darwin_sdk_dir=
        \\
    , .{ b.pathJoin(&.{ sysroot, "include" }), b.pathJoin(&.{ sysroot, "include", triple }), libraries, libraries }));
    library.setLibCFile(libc);
    translateWithNdk(b, library.root_module, &.{ b.pathJoin(&.{ sysroot, "include" }), b.pathJoin(&.{ sysroot, "include", triple }) });
    // A device may have pages of 16 KB, and maps the library's segments by
    // them: none may be laid on a smaller step.
    library.link_z_max_page_size = 16 << 10;
    library.link_z_common_page_size = 16 << 10;
    library.root_module.addLibraryPath(b.graph.cwdRelativePath(libraries));
    library.root_module.linkSystemLibrary("log", .{});
    // LLVM and LLD, for a debug build too: Zig's own x86_64 code generator
    // and linker, which one would take, lay the segments on 4 KB and out of
    // order, and Android's loader refuses the library.
    library.use_llvm = true;
    library.use_lld = true;
}

/// Have the headers the libraries translate for `root` read from the NDK's
/// `include` folders. A translation takes no libc file, and given the libc it
/// reads this machine's headers, which are not an Android program's: Linux's
/// for an arm64 one ask for files only a 32-bit x86 system has.
fn translateWithNdk(b: *std.Build, root: *std.Build.Module, include: []const []const u8) void {
    for (root.getGraph().modules) |module| {
        const source = module.root_source_file orelse continue;
        if (source != .generated) continue;
        const step = b.graph.generated_files.items[@backingInt(source.generated.index)];
        const translate = step.cast(std.Build.Step.TranslateC) orelse continue;
        translate.link_libc = false;
        for (include) |folder| translate.addSystemIncludePath(b.graph.cwdRelativePath(folder));
        // The Android version the program is for, which Clang takes from the
        // target's name and the translation does not: since NDK 28 the
        // headers stop at once without it ("Unversioned target triples are
        // not supported!").
        const api = b.fmt("{d}", .{android_api});
        translate.defineCMacro("__ANDROID_MIN_SDK_VERSION__", api);
        translate.defineCMacro("__ANDROID_API__", api);
    }
}

/// The Android NDK the environment names, or the newest one in the Android
/// SDK. Public for a build that builds the runtime for Android as a
/// dependency, and would rather leave it out than fail with none.
pub fn findAndroidNdk(b: *std.Build) ?[]const u8 {
    if (b.graph.environ_map.get("ANDROID_NDK_HOME")) |ndk| return ndk;
    const folder = b.pathJoin(&.{ findAndroidSdk(b) orelse return null, "ndk" });
    return b.pathJoin(&.{ folder, newestVersion(b, folder, "") orelse return null });
}

/// The Android SDK the environment names, or the one its installer puts in
/// the user's folder, if it is there.
pub fn findAndroidSdk(b: *std.Build) ?[]const u8 {
    const env = &b.graph.environ_map;
    const sdk = env.get("ANDROID_HOME") orelse env.get("ANDROID_SDK_ROOT") orelse switch (b.graph.host.result.os.tag) {
        .windows => b.pathJoin(&.{ env.get("LOCALAPPDATA") orelse return null, "Android", "Sdk" }),
        .macos => b.pathJoin(&.{ env.get("HOME") orelse return null, "Library", "Android", "sdk" }),
        else => b.pathJoin(&.{ env.get("HOME") orelse return null, "Android", "Sdk" }),
    };
    if (!lookFor(b, sdk, .folder)) return null;
    return sdk;
}

/// The name of the folder in `folder` with the highest version after
/// `prefix` - `27.2.12479018` of the NDKs, `android-36` of the SDK's
/// platforms - or null when there is none. A version may have one, two or
/// three numbers.
pub fn newestVersion(b: *std.Build, folder: []const u8, prefix: []const u8) ?[]const u8 {
    const io = b.graph.io;
    if (!lookFor(b, folder, .folder)) return null;
    var dir = std.Io.Dir.cwd().openDir(io, folder, .{ .iterate = true }) catch return null;
    defer dir.close(io);
    var newest: ?[]const u8 = null;
    var newest_version: std.SemanticVersion = undefined;
    var it = dir.iterate();
    while (it.next(io) catch return null) |entry| {
        if (entry.kind != .directory or !std.mem.startsWith(u8, entry.name, prefix)) continue;
        const version = looseVersion(entry.name[prefix.len..]) orelse continue;
        if (newest != null and version.order(newest_version) != .gt) continue;
        newest = b.graph.dupeString(entry.name);
        newest_version = version;
    }
    return newest;
}

fn looseVersion(text: []const u8) ?std.SemanticVersion {
    var parts: [3]usize = .{ 0, 0, 0 };
    var it = std.mem.splitScalar(u8, text, '.');
    for (&parts) |*part| {
        const piece = it.next() orelse break;
        part.* = std.fmt.parseInt(usize, piece, 10) catch return null;
    }
    if (it.next() != null) return null;
    return .{ .major = parts[0], .minor = parts[1], .patch = parts[2] };
}

/// Every source file of the engine but its tests, as the arguments of `run`.
/// The build keeps its configuration from one run to the next, so every
/// folder walked is a dependency of it: a file added or taken away in any of
/// them makes the list again.
fn addSources(b: *std.Build, run: *std.Build.Step.Run) void {
    const io = b.graph.io;
    var dir = b.root.openDir(io, "src", .{ .iterate = true }) catch |err| std.debug.panic("src: {t}", .{err});
    defer dir.close(io);
    b.dependOnDirectoryContents(b.path("src"));
    var walker = dir.walk(b.allocator) catch @panic("out of memory");
    defer walker.deinit();
    while (walker.next(io) catch |err| std.debug.panic("src: {t}", .{err})) |entry| {
        const path = b.allocator.dupe(u8, entry.path) catch @panic("out of memory");
        std.mem.replaceScalar(u8, path, '\\', '/');
        if (entry.kind == .directory) {
            b.dependOnDirectoryContents(b.path(b.fmt("src/{s}", .{path})));
            continue;
        }
        if (entry.kind != .file or !std.mem.endsWith(u8, entry.path, ".zig") or std.mem.endsWith(u8, entry.path, "_test.zig")) continue;
        run.addFileArg2(b.path(b.fmt("src/{s}", .{path})), .{});
    }
}

/// What the engine is built with, all of it unless asked otherwise:
/// `-D3d=false` leaves the 3D world out - its drawing, its physics, its
/// models, navigation and solids - and `-Dweb=false` the game's web
/// requests and the TLS they go over, for a smaller game of a project that
/// has no need of them. See `Features` in src/root.zig.
const Features = struct { three_d: bool = true, web: bool = true };

/// `-D3d` and `-Dweb`, declared once for each build of the package -
/// another's, as an editor builds several runtimes, declares its own.
fn featuresOption(b: *std.Build) Features {
    const Memo = struct {
        var asked: ?*std.Build = null;
        var value: Features = .{};
    };
    if (Memo.asked != b) {
        Memo.asked = b;
        Memo.value = .{
            .three_d = b.option(bool, "3d", "Build the 3D world in: its drawing, physics, models, navigation and solids (default: true)") orelse true,
            .web = b.option(bool, "web", "Build the game's web requests in, and the TLS they go over (default: true)") orelse true,
        };
    }
    return Memo.value;
}

/// `-Dstrip`, declared once however many runtimes are built.
fn stripOption(b: *std.Build) ?bool {
    const Memo = struct {
        var asked = false;
        var value: ?bool = null;
    };
    if (!Memo.asked) {
        Memo.asked = true;
        Memo.value = b.option(bool, "strip", "Leave the runtime's debug information out (default: in fast and small builds)");
    }
    return Memo.value;
}
