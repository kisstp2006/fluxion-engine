<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset=".github/images/fluxion-logo-white.png">
    <img src=".github/images/fluxion-logo-black.png" width="460" alt="Fluxion">
  </picture>
</p>

<h1 align="center">Fluxion Engine</h1>

<p align="center">
  <strong>A window, a world, and the loop between them.</strong><br>
  A game engine in C# for .NET 10.
</p>

<p align="center"><a href="#-what-is-here">What is here</a> · <a href="#-the-engine">The engine</a> · <a href="#-scenes">Scenes</a> · <a href="#-licence">Licence</a></p>

<table>
  <tr>
    <td width="50%"><img src=".github/images/game-sister-location.png" alt="Sister Location Test: a dark control room lit by a desk lamp, a plush on the desk under three static-filled monitors, and a black and white floor"></td>
    <td width="50%"><img src=".github/images/game-sunlit-riverside.png" alt="Sunlit Riverside: a riverside promenade in summer sun, benches and trees on the paving, houses and parked cars beyond, and the river in front"></td>
  </tr>
  <tr>
    <td width="50%"><img src=".github/images/game-jolly.png" alt="Jolly: Anniversary Edition starting: Made with Fluxion over a grainy camera feed, the corners of the camera's frame and ENGINE ROOM in the top right"></td>
    <td width="50%"><img src=".github/images/third-person.png" alt="The Third Person template: a small robot on a sunny island in the sky, a windmill and a lamp tower behind it"></td>
  </tr>
</table>

<p align="center"><sub>Made with Fluxion: Sister Location Test, Sunlit Riverside and Jolly: Anniversary Edition; and the Third Person template.</sub></p>

## 🧱 What is here

The engine is in development: Windows, .NET 10, and ready to be compiled ahead of time.

| Folder | What is in it |
| --- | --- |
| `Code/Engine` | The engine's core, its 2D and 3D renderers, and animation |
| `Code/EnginePlugins` | Its plugins: sound, debug drawing, the tool interface, import, timelines, navigation, 2D and 3D physics, ragdolls, CSG shapes, scripting, the game's interface, subtitles, and XR with the player's hands and body |
| `Code/Samples` | Two large scenes to look round; the samples are [templates](#-samples) |
| `Code/Tools` | The `fluxion` command line, the project wizard, the source generators, the test runner and the benches; tools for the renderer's tables, icons and pictures; and the libraries an editor stands on, listed [below](#-libraries-for-tools) |
| `UnitTests`, `Data/Base` | Its tests, and its shaders |
| `Fluxion.slnx`, `Fluxion.props` | The solution, and what a game's projects import to build against the engine |

## 🟣 The engine

- **The core:** a world of entities and modules, systems in ordered phases with a fixed step, messages, input with actions and controllers, assets by UUID, scenes and plugins.
- **Scenes** open at once or over many frames, hidden from every system until all of it is there, and a 3D renderer can be opened in steps beside a window that goes on. A scene also holds connections: which message of a thing calls which method of another, with no code between them.
- **Assets** say how they are brought in by an `.import` file beside each, in JSON, over the presets it goes on from. Pictures, models and scripts that change are read again while the game runs, under the handles they have.
- **2D:** sprites in one instanced draw per texture, text, sprite animation, tile maps, and cameras that fit the field to the window.
- **3D** on Direct3D 11, Direct3D 12 and Vulkan, through the fluxion-rhi library: meshlets culled on the GPU, shadows, a sky with clouds, volumetric fog, flat mirrors, probe GI, cluster LOD, decals, MToon and toon materials, and AgX tone mapping.
- **XR:** OpenXR headsets through the fluxion-xr library, with a seated rig, both hands, and the left eye mirrored in the window. With no headset the game stays on the monitor and the log says why. Two plugins add walking, teleporting, picking up and throwing, and the player's own VRM avatar as their body.
- **The rest, as plugins:** 2D and 3D physics, characters that go limp, shapes joined and cut out of each other (CSG), navigation, sound, glTF, VRM and FBX import through fluxion-import, animation with VRM's expressions and spring bones, timelines that move whatever a scene holds and play its clips, sprites and sounds, whose tracks follow one another, shake and flicker, C# scripts reloaded as they are saved, the game's interface, subtitles of the sounds that are heard, and a developer console.

### 📦 Build

It needs Windows, the .NET 10 SDK, and the libraries it is built on, each a
repository of its own: `fluxion-audio`, `-debugdraw`, `-ecs`, `-font`, `-graph`,
`-gui`, `-id`, `-image`, `-import`, `-physics`, `-physics3d`, `-platform`,
`-reflect`, `-rhi`, `-scripting`, `-shader`, `-smooth`, `-ui`, `-vfs` and `-xr`.
Those with a native core build it first, as fluxion-rhi does with `zig build native`.
They are looked for beside this checkout, in the folder that holds it;
`-p:FluxionDeps=<folder>/` (with its trailing slash) points at another. Building
`Code/Tools/ProjectTool` with it once notes the folder in `Fluxion.local.props`
beside the engine, which git leaves out: every later build finds the libraries
there, and so does a game that is opened in Visual Studio.

```bash
dotnet build Fluxion.slnx -c Release
dotnet build Code/Tools/ProjectTool -c Release -p:FluxionDeps=<folder>/
```

### 👾 Samples

Each sample is a template: a project of your own to play, take apart and go on from.

| Template | What it is |
| --- | --- |
| `platformer` | A small level to run and jump through: a tile map, one-way boards, critters, checkpoints and a camera that looks ahead |
| `top-down` | Waves of wind-up critters in a walled yard, which find their way round the walls |
| `third-person` | A robot on an island in the sky: a camera that goes round it, moving platforms and lights to bring home |
| `room` | First person: walk, open a door, light a lamp, carry a crate |
| `vr` | A plain room to start a game for a headset from, also walked with mouse and keys |
| `cards` | A memory game made of the game interface alone |
| `materials` | A gallery of materials: plain, of nodes, toon and by hand |
| `shaders` | Twenty-four shaders, one idea each, to read and to change |
| `light` | Lamps, shadows, light from everywhere, fog, mirrors and the camera's own effects, each switched off and on |
| `physics` | Towers, hinges, a chain, a doll, a cart and wind: what bodies and joints do |
| `timeline` | Night falls over a small house: sun, lamp, door, light and sound moved by one timeline |
| `ui-tour`, `immediate-tour` | The game interface and the one for tools, each explained on six small pages |

`fluxion new --list` names them all, with the small ones to start from.

```bash
dotnet run --project Code/Tools/ProjectTool -c Release -- new "Island of Lights" ../Island --template third-person
dotnet run --project ../Island/Game -c Release
dotnet run --project ../Island/Game -c Release -- --backend vulkan --frames 300 --capture island.png
```

`Code/Samples` holds the two large models that are looked round, on the monitor or in a headset: see [Scenes](#-scenes).

A game takes `--backend d3d11|d3d12|vulkan`, `--size WxH`, `--frames N`,
`--capture FILE.png`, `--stats FILE.json`, `--cache FOLDER`, `--headless` and `--plugin NAME`.
The file of `--stats` says what the frames cost, and what each part of them took on the thread and on the graphics card.
A game takes Direct3D 12 by itself where the 3D renderer is on, and Direct3D 11 where it is not.

### 🧪 Tests

Each project under `UnitTests` is a console program that fails when a check does not hold. `run-tests` builds
and runs them side by side: those that what you changed since the last push can reach, or all of them:

```bash
dotnet run --project Code/Tools/RunTests -c Release                  # what your changes reach
dotnet run --project Code/Tools/RunTests -c Release -- --near        # the short ones of them, between two steps
dotnet run --project Code/Tools/RunTests -c Release -- all           # everything, before a push
dotnet run --project Code/Tools/RunTests -c Release -- --failed      # what failed the last time
dotnet run --project Code/Tools/RunTests -c Release -- --only 3D --groups toon,decals
```

It follows the references between the projects, so a change to the 3D physics runs the tests of what is built
on it alone. A change to the 3D renderer is drawn on Direct3D 12, and on Vulkan, Direct3D 11 and the processor
too where shaders or the way to the graphics card changed; `all` always runs those. `--near` runs a few groups of
the 3D renderer's tests and those `--groups` names, leaves out the long runs whose own files did not change, and says
what it left out. `--list` only says what would run. One alone:

```bash
dotnet run --project UnitTests/CoreTest/Fluxion.Core.Tests -c Release
dotnet run --project UnitTests/EnginePluginsTest/XR/Fluxion.XRPlugin.Tests -c Release
dotnet run --project UnitTests/RendererTest/Fluxion.Renderer3D.Tests -c Release -- quick
```

The 3D renderer's tests draw on every GPU and path the machine has; `quick` takes the
first GPU of each backend on its compute path alone, `FLUXION_TEST_GPU=0` takes WARP alone, and
`FLUXION_TEST_GROUPS` names groups. The CI builds everything on Windows for each push and pull request,
and runs the tests that need no GPU or headset, the 3D renderer's quick tier on WARP among them.

### 🖼️ Icons

`Icons` has 426 icons as characters of one font, which the tool interface and a game's own interface both draw text
with: `$"{Icons.Rocket} Play"` is a button's text. They are the public domain [System UIcons](https://systemuicons.com/)
by Corey Ginnivan, with a few of the engine's own in the same lines. To add one, put its SVG under `Data/Base/Icons` and
run the tool that makes the font and the names:

```bash
dotnet run --project Code/Tools/IconFontMaker -c Release -- Data/Base/Icons --code Code/Engine/Core/Graphics/Icons.Names.cs
```

### 🃏 The pictures and sounds of the samples

The sample games come with pictures and sounds that a small tool of the engine draws and plays into files. To change one,
change its code there and write them again:

```bash
dotnet run --project Code/Tools/SampleMaker -c Release -- Code/Tools/ProjectTool/Templates
```

### 🎮 A game of your own

```bash
dotnet run --project Code/Tools/ProjectWizard -c Release
dotnet run --project Code/Tools/ProjectTool -c Release -- new MyGame
dotnet run --project Code/Tools/ProjectTool -c Release -- run MyGame
dotnet run --project Code/Tools/ProjectTool -c Release -- export ../MyGame-copy --project MyGame
```

The wizard makes a game from a window: pick a starter, a folder and the engine's modules. `new` does the same
from the terminal, `new --list` naming the starters and modules. Both make the game's folder: its project file,
main scene, solution, and Game and Plugins projects. They name the engine's version and its modules as packages;
made from here they are built with this source, and `fluxion use` changes between the two. A starter is a scene
with short scripts on the things in it, whose values and connections are changed in the editor. `run` builds and
runs it, reloading its C# as it changes and reading pictures, sounds and every other asset again as they are saved.
The engine and its libraries are built optimised even where the game is built to be debugged, so a game runs as fast
while it is made; `-p:FluxionEngineConfiguration=Debug` builds them to be stepped through too. `export` makes a copy that runs on another computer: the program with .NET,
compiled ahead where this computer has the package for it, the scenes and assets, what a first start would wait for
(shaders, pictures and meshes made ahead), and the licences, in a folder of its own.

### 🧰 Libraries for tools

What an editor of games stands on, each a library of its own under `Code/Tools`:

| Folder | What it does |
| --- | --- |
| `Assets` | Knows what names what in a project's files, moves and copies files with what names them, and cuts a sheet into frames |
| `SceneText` | Edits scenes and other JSON files as text: only what is changed is written anew, with undo and a journal of unsaved work |
| `Play` | Builds and starts a project's game, or lets in one that a C# IDE started, and hears and steers it while it runs |
| `PlayJoin` | Lets a game started from an IDE join the editor that has its project open |
| `PlayPicture` | Shows the picture of a running game in another program, as the editor does in its view, without copying it, and sends the game what the person does there |
| `PluginKernel` | Finds, orders, starts and guards the plugins a program is made of |
| `Export` | Makes the copy of a game that runs on another computer, for `fluxion export` as well |

## 🌆 Scenes

`Scenes/download-sponza.bat` and `Scenes/download-bistro.bat` fetch Crytek
Sponza and Amazon Lumberyard Bistro into folders beside them that Git ignores,
and the `Sponza` and `Bistro` samples look round them on the monitor or in a
headset. [Scenes/README.md](Scenes/README.md) has the sizes, the controls and
the models' licences.

## 📜 Licence

The engine is licensed MIT OR Apache-2.0, at your choice: see
[`LICENSE-MIT`](LICENSE-MIT) and [`LICENSE-APACHE`](LICENSE-APACHE).
Parts others made keep their own licences. [`Data/Base/Credits`](Data/Base/Credits) lists each with its author,
its licence and what the engine has it for; a running game shows the list under **Help > About Fluxion** in the tool
menu (F9), and `EngineCredits` gives it to a game's own credits. The Core tests fail on a font, a library or a
`ThirdParty` folder that has no credit.
