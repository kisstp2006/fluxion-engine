<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset=".github/images/fluxion-logo-white.png">
    <img src=".github/images/fluxion-logo-black.png" width="460" alt="Fluxion">
  </picture>
</p>

<h1 align="center">Fluxion Engine</h1>

<p align="center">
  <strong>A window, a world, and the loop between them.</strong><br>
  A game engine in C# for .NET 10, and beside it the Zig engine the games below were made with.
</p>

<p align="center"><a href="#-what-is-here">What is here</a> · <a href="#-the-c-engine">The C# engine</a> · <a href="#-the-zig-engine">The Zig engine</a> · <a href="#-scenes">Scenes</a> · <a href="#-licence">Licence</a></p>

<table>
  <tr>
    <td width="50%"><img src=".github/images/game-sister-location.png" alt="Sister Location Test: a dark control room lit by a desk lamp, a plush on the desk under three static-filled monitors, and a black and white floor"></td>
    <td width="50%"><img src=".github/images/game-sunlit-riverside.png" alt="Sunlit Riverside: a riverside promenade in summer sun, benches and trees on the paving, houses and parked cars beyond, and the river in front"></td>
  </tr>
  <tr>
    <td width="50%"><img src=".github/images/game-jolly.png" alt="Jolly: Anniversary Edition starting: Made with Fluxion over a grainy camera feed, the corners of the camera's frame and ENGINE ROOM in the top right"></td>
    <td width="50%"><img src=".github/images/creatures.png" alt="The creatures example: fourteen creatures with their names over them, the one the player steers ringed, and a heads-up line in the corner"></td>
  </tr>
</table>

<p align="center"><sub>Sister Location Test, Sunlit Riverside, Jolly: Anniversary Edition, and the creatures example.</sub></p>

## 🧱 What is here

Two engines in one repository. **The C# engine** is the one in development:
Windows, .NET 10, and ready to be compiled ahead of time. **The Zig engine** is
the earlier one, and the games above ship on it.

| Folder | What is in it |
| --- | --- |
| `Code/Engine` | The C# engine's core, its 2D and 3D renderers, and animation |
| `Code/EnginePlugins` | Its plugins: sound, debug drawing, the tool interface, import, navigation, 2D and 3D physics, scripting, the game's interface, XR |
| `Code/Samples`, `Code/Tools` | Its samples; the `fluxion` command line, the source generators, and tools for the renderer's tables and pictures |
| `UnitTests`, `Data/Base` | Its tests, and its shaders |
| `Fluxion.slnx`, `Fluxion.props` | The solution, and what a game's projects import to build against the engine |
| `src`, `build.zig`, `build.zig.zon` | The Zig engine and its build; `src/App.zig` holds every call a game makes |
| `examples`, `runtime`, `tests/visual` | Its examples, the program a shipped game runs, and its reference pictures |
| `tools` | The Zig build's tools, and both engines' benchmarks |

## 🟣 The C# engine

- **The core:** a world of entities and modules, systems in ordered phases with a fixed step, messages, input with actions and controllers, assets by UUID, scenes and plugins.
- **2D:** sprites in one instanced draw per texture, text, sprite animation, tile maps, and cameras that fit the field to the window.
- **3D** on Direct3D 11, Direct3D 12 and Vulkan, through the fluxion-rhi library: meshlets culled on the GPU, shadows, a sky with clouds, volumetric fog, probe GI, cluster LOD, decals, MToon and toon materials, and AgX tone mapping.
- **XR:** OpenXR headsets through the fluxion-xr library, with a seated rig, both hands, and the left eye mirrored in the window. With no headset the game stays on the monitor and the log says why.
- **The rest, as plugins:** 2D and 3D physics, navigation, sound, glTF, VRM and FBX import through fluxion-import, animation with VRM's expressions and spring bones, C# scripts reloaded as they are saved, the game's interface, and a developer console.

### 📦 Build

It needs Windows, the .NET 10 SDK, and the libraries it is built on, each a
repository of its own: `fluxion-audio`, `-debugdraw`, `-ecs`, `-font`, `-graph`,
`-gui`, `-id`, `-image`, `-import`, `-physics`, `-physics3d`, `-platform`,
`-reflect`, `-rhi`, `-scripting`, `-shader`, `-smooth`, `-ui`, `-vfs` and `-xr`.
Those with a native core build it first, as fluxion-rhi does with `zig build native`.
They are looked for beside this checkout, in the folder that holds it;
`-p:FluxionDeps=<folder>/` (with its trailing slash) points at another:

```bash
dotnet build Fluxion.slnx -c Release
dotnet build Code/Samples/Pong -c Release -p:FluxionDeps=<folder>/
```

### 👾 Samples

| Sample | What it shows |
| --- | --- |
| `Pong` | A whole game: two paddles, a ball and a scoreboard, with components of its own |
| `Creatures` | A sprite sheet, animation, things riding on other things, and a camera that follows |
| `Crates` | 2D physics: crates, a ramp, a ball on a rod, and a basket that counts what falls in |
| `Tiles` | Tile maps: a level painted from a tile set, every way a tile turns, and crates on the tiles |
| `VrRoom` | A room to stand in with a headset on, or to watch on the monitor without one |
| `Sponza`, `Bistro` | Two large models to look round, on the monitor or in a headset: see [Scenes](#-scenes) |

```bash
dotnet run --project Code/Samples/Pong -c Release
dotnet run --project Code/Samples/Pong -c Release -- --backend vulkan
dotnet run --project Code/Samples/VrRoom -c Release -- --frames 300 --capture room.png
```

A game takes `--backend d3d11|d3d12|vulkan`, `--size WxH`, `--frames N`,
`--capture FILE.png`, `--stats FILE.json`, `--headless` and `--plugin NAME`.
Direct3D 11 is the default, and Direct3D 12 for Sponza and Bistro.

### 🧪 Tests

Each project under `UnitTests` is a console program that fails when a check does not hold:

```bash
dotnet run --project UnitTests/CoreTest/Fluxion.Core.Tests -c Release
dotnet run --project UnitTests/EnginePluginsTest/XR/Fluxion.XRPlugin.Tests -c Release
dotnet run --project UnitTests/RendererTest/Fluxion.Renderer3D.Tests -c Release -- quick
```

The 3D renderer's tests draw on every GPU and path the machine has; `quick` takes the
first GPU of each backend on its compute path alone, and `FLUXION_TEST_GROUPS` names groups.

### 🎮 A game of your own

```bash
dotnet run --project Code/Tools/ProjectTool -c Release -- new MyGame
dotnet run --project Code/Tools/ProjectTool -c Release -- run MyGame
```

`new` makes the game's folder: its project file, main scene, solution, and Game and Plugins
projects built against this engine. `run` builds and runs it, reloading its C# as it changes.

## ⚡ The Zig engine

A game engine for Zig 0.17: an ECS in the middle, a 2D and a 3D renderer, an
interface layer, 2D and 3D physics, navigation, sound, Flux scripts and visual
scripts, networked play, and scenes kept as JSON or CBOR. It draws with
Direct3D 11 or 12, Vulkan or OpenGL, and a shipped game is one pack that
`runtime/` opens on Windows, Linux, Android or in a browser.

<table>
  <tr>
    <td width="33%"><img src=".github/images/pong.png" alt="pong: two bats, a ball, a dashed line down the middle and the score in small squares"></td>
    <td width="33%"><img src=".github/images/crates.png" alt="crates: a pile of crates, a ramp, a ball on a rod, a sensor basket with two balls in it and a red ray"></td>
    <td width="33%"><img src=".github/images/shapes.png" alt="shapes: a floor, a box, a sphere, a cylinder, a capsule and an unshaded box, a see-through pane in front, and words over it all"></td>
  </tr>
</table>

Its examples: `pong`, `creatures`, `crates` and `tiles` show the 2D layer, a game and
physics; `shapes`, `light`, `shadows` and `stress` the 3D layer, its light from everywhere,
its shadows and its cost. Each runs as `zig build example-<name>`.

### 📦 Install, build and test

```bash
zig fetch --save git+https://github.com/kisstp2006/fluxion-engine
```

```zig
const fluxion = b.dependency("fluxion_engine", .{ .target = target, .optimize = optimize });
exe_mod.addImport("fluxion_engine", fluxion.module("fluxion_engine"));
```

The libraries under it come with it, each pinned in `build.zig.zon`.

```bash
zig build                                   # the runtime and every example, into zig-out/bin
zig build example-pong                      # Direct3D 11 on Windows, OpenGL elsewhere
zig build example-pong -- --backend gl --frames 420 --capture pong.png
zig build test                              # every test, with no window and no GPU
zig build test -Drhi-source=<folder>        # the same, with the RHI from a checkout in place of its pin
zig build test-core -Dtest-filter=tile      # the engine's own tests, only those named so
zig build visual-test                       # the shadows example held to tests/visual
zig build docs                              # the API's documentation, into zig-out/docs
zig build -Dtarget=x86_64-linux-gnu.2.31    # a Linux runtime, from any system
zig build -Dtarget=aarch64-linux-android    # an Android one, with the Android NDK
zig build -Dtarget=wasm32-wasi -Dcpu=generic+simd128 -Doptimize=ReleaseSmall   # a page's module
```

## 🌆 Scenes

`Scenes/download-sponza.bat` and `Scenes/download-bistro.bat` fetch Crytek
Sponza and Amazon Lumberyard Bistro into folders beside them that Git ignores,
and the `Sponza` and `Bistro` samples look round them on the monitor or in a
headset. [Scenes/README.md](Scenes/README.md) has the sizes, the controls and
the models' licences.

## 📜 Licence

The engine is licensed MIT OR Apache-2.0, at your choice: see
[`LICENSE-MIT`](LICENSE-MIT) and [`LICENSE-APACHE`](LICENSE-APACHE).
Third-party parts keep their own notices.
