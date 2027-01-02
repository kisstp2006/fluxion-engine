# Creating C# games

From the engine folder, start the **Project Wizard** for a graphical setup using Fluxion's ImmediateUI. Pick a starter and a parent folder, review the suggested namespace and add optional modules. After creation, choose **Open solution** to use the registered `.slnx` editor.

```sh
dotnet run --project Code/Tools/ProjectWizard
```

Use the **CLI** for scripts or a terminal. The wizard and CLI read the same catalog and produce the same project layout. The following commands list the available starters and modules, preview a project, then create it.

```sh
dotnet run --project Code/Tools/ProjectTool -- new --list
dotnet run --project Code/Tools/ProjectTool -- new "Night Flight" "../NightFlight" --template 2d --modules Audio,Physics2D --dry-run
dotnet run --project Code/Tools/ProjectTool -- new "Night Flight" "../NightFlight" --template 2d --modules Audio,Physics2D
dotnet build "../NightFlight/NightFlight.slnx"
dotnet run --project "../NightFlight/Game"
```

With the CLI on your PATH, use `fluxion new --help` for all options. For example, `fluxion new Square --template 2d-basic` creates a movable square without image files. Use `--namespace` to choose a C# identifier independently of the display title. The destination must be new or empty. When omitted, it defaults to the namespace under the current directory.

Each game has its own `Game/icon.ico`. Replace that file and rebuild to change the Windows executable and window icons for just that game. The wizard uses the original icon from the common template.

Choose an engine with **Change engine** or `fluxion new --engine <folder>`. Otherwise both tools check `FLUXION_ENGINE`, then search above the tool and the current directory for an engine: a folder of its source, with `Fluxion.props`, or an installed one, with `engine.json`. If you copy a tool outside the checkout, run it from the engine directory or specify an engine.

## The engine of a project

A project names the version of its engine, `FluxionVersion` in its `Directory.Build.props`, and the engine's modules by their packages, as `<PackageReference Include="Fluxion.Renderer2D" />`. An installed engine lies in `%LOCALAPPDATA%\Fluxion\Engines\<version>` and is found by that number; the variable `FluxionEngines` names another folder than `Engines`. Its packages are all in it, so a project builds without the internet.

`fluxion use source <engine> [<project>]` has a project built with the engine's source, which can then be changed and stepped through. It writes two files that are for this computer alone and that the project's `.gitignore` names: `Fluxion.local.props` with the folder, and `<Name>.Source.slnx`, which lists the engine's projects beside the project's own. `fluxion use packages [<version>] [<project>]` goes back to an installed engine, of another version where one is named. A project that is made with the engine's source begins with both files.

A project made before projects named a version has the engine's folder in its `Directory.Build.props` and is built as before.

## Plugins of a project

A plugin is a folder in the project's `Plugins`: `Engine` with code for the game, `Editor` with a project for the editor, `Assets`, and an `Example` that a game does not need. `fluxion new Turntable --template plugin` makes a project to write one in, with a room to try it, and `fluxion plugin new Talk --project <folder>` begins one in a project that is there. With `--option game` or `--option editor` it has one half only. A plugin needs no package: it runs where its folder is, and its folder can be copied.

`fluxion plugin pack <folder>` makes one file of it to be given out, `<id>-<version>.fxpackage`, which is a zip. The `package.json` in the plugin's folder says its name, id, version, author, license and whether that must be accepted. Code goes along as source, compiled or both (`--code`), and `--without Example` leaves a file or folder out. Files that seem to hold a key or the path of your own folder are named, so that you can leave them out. With `--nuget` there is a package for nuget.org too, which you upload yourself.

`fluxion plugin look-into <file>` lists what is in one without installing anything. `fluxion plugin add <file>` installs it, or what is not left out with `--without`, and switches it on. Where the project has another file of that name, yours stays unless `--if-other replace` or `keep-both` is said. `fluxion plugin remove <id>` takes out what was installed, and leaves what you changed since. A plugin's code can do whatever a program on your computer can: install only those whose author you trust.

## Upgrading a project

`fluxion upgrade list <project>` says what has to change for the engine that the tool belongs to: what is changed for you, what is left to do by hand with the file and line, and which plugins need a later version. `fluxion upgrade <project>` copies the project beside itself, changes its code, scenes and the engine's number, builds the game and opens each scene once. `fluxion upgrade back <project>` puts every file back as it was; files that are new since stay. `--without-check` runs no code of the project.

A change of the engine that breaks games comes with a step that mends them: a class in `Code/Tools/Upgrades` that derives from `UpgradeStep`, listed in `UpgradeSteps.All`. It renames members and types by what C# code means, and components, fields and values in the scenes; `ByHand` names the lines that only a person can change.

## CLI checks

From the engine folder, with the engine's dependencies installed, run the integration checks locally or in a build job.

```sh
dotnet run --project UnitTests/ToolsTest/Fluxion.ProjectTool.Tests
```

The checks use temporary directories. They read the active catalog, preview and create every starter, launch each game without a window and verify the code's description and failure exit codes.

`fluxion run <folder> -- --headless --frames 3` runs a short game check. `fluxion describe <folder> --out output/code.json` describes the game's components and scripts, with their fields, defaults, messages and events, and holds the scripting API as its `api` member. It creates the output directory as needed. Omit `--out` for JSON on stdout. Outside a game, `fluxion describe` describes the engine. When the game does not build, its errors go to stderr and into `problems`, and the exit code is 1. The game's code is compiled and loaded in a program of its own, which writes only inside the game's `.fluxion/code`: a script whose constructor does not return, or ends the program, is named with what it did, and the rest is described. Editors follow a game as it is saved through the same program, by `CodeWorker` in `Fluxion.Plugins.Scripting`.

`fluxion scene list <file>` lists a scene's entities, and `fluxion scene set <file> Room/Lamp SpotLight3D/intensity 900` changes one value and leaves the rest of the file as it is, byte for byte. The entity is given by its UUID, its name or a path of names. The value is JSON, so a text needs its quotes: `'"Lamp"'`. In a project, the last ten versions before are in `.fluxion/older`.

`fluxion ide <folder>` gives a project made by an older engine what a new one has for C# IDEs: the launch profiles in `Game/Properties/launchSettings.json` and `.vscode/launch.json`, and in the `.slnx` the engine projects it does not list. Files that are there stay as they are, and a second run changes nothing. A game started by one of these profiles, by F5 or with `dotnet run`, joins the editor that has its project open. .NET runs `Fluxion.PlayJoin` before the game's `Main`, which asks the editor what to start with and returns, so breakpoints are ordinary ones. Every build but an exported one has this assembly. A script reads where the player is to begin from `Application.StartPlace`, which `--at X,Y[,Z[,TURN]]` sets as well.

`fluxion export <folder>` makes a copy of the game that runs on another computer, without the engine or its source: the program built for players with .NET beside it, `project.fluxion`, the scenes and assets with their import files and one list of their ids (`fluxion-assets.list`) in place of the `.uid` files, the plugins the game's projects are built with, and the licences in `Licences/`. The game is the one in the current folder, or in `--project <folder>`. The program has the project's `application.name`, and its `application.icon` where the C# project names no icon. The folder must be new, empty, or an earlier export of the same game, into which only what changed is copied; any other is refused. The export then names every asset that a scene, a material or the project file asks for and the copy lacks, and exits with 1. It lists the files that nothing in the game uses as well, which `export.leave_out` in the project file can leave out. The finished copy is started in its own folder for 60 frames, with nothing to see or hear, and the export exits with 1 when something goes wrong there; `--without-test-start` leaves this out. `--zip` packs the copy into one file too, beside its folder. Code, hidden folders and what a build makes stay behind, except for `.fluxion/secrets.json`, which the game reads. Graphs go compiled, under the paths they have, and what compiles them stays behind; one with a problem ends the export at its node. To leave out more, list it in `project.fluxion`: `"export": { "leave_out": ["Art/Drafts/*", "*.psd"] }`. What a player's first start would wait for goes with the game too, in `made/`: its shaders compiled, its pictures and its meshes as they are drawn. The game's program is run for it with nothing to see, drawing each scene without its scripts, once for each graphics interface the project names: `"export": { "graphics": ["d3d12", "d3d11"] }`, or the one the game is drawn with by itself where it names none. The export says how large that is; an empty list, or `--without-made-ahead`, leaves it out. Where this computer lacks the files of .NET that go with a game, or with `--without-runtime`, the export says which .NET the player installs. What follows `--` goes to `dotnet publish`. Editors use the library `Fluxion.Export` for the same.

The CLI returns 2 for invalid arguments and 1 for project, build or I/O errors. Successful commands return 0. A running game can also return its own exit code.

## Adding a starter or module

1. Make a `Templates/<id>/` folder with a `template.xml` that names it: its `Name`, `Description`, `Group`, `Order` in the list, the `Title` suggested for a project, its `Controls`, and the module IDs it `Requires`, separated by commas. The lowest `Order` is the default. `Application="true"` makes a windowed tool without a scene. A `template.png` beside it is the wizard's picture, a transparent 128 × 128 PNG. A `template.settings.json` holds sections its project file starts with, such as `{ "display": { "width": 780, "height": 580 } }`. A `guide.md` is what the project's README begins with: what there is to see in it, where to begin to read and what to change first. None of the four goes into the project itself. `Shares="tour"` names folders beside the template's own, whose files the project gets as well, for what several templates have alike; a file of the template's own goes before one of the same path in them.
2. The folder's other files override [Templates/common](Templates/common) at matching output paths. What stands in the game stands in `scenes/main.json.tpl`, and what a thing does is a short script, `Game/<Name>.cs.tpl`, which the scene names as `{{Namespace}}.<Name>`. The values a person would change are public fields with a sentence, a `[Range]` and a `[Unit]`; other things are pointed at by fields of the type `Component<T>` or `Entity`; and what one thing has another do is a connection in the scene. `2d` has all of these. `Program.cs` only starts the game, which opens the main scene by itself. With no file of its own a starter is an empty scene.
3. Use `.tpl` for UTF-8 text with placeholders. The project's title is in its `project.fluxion` and heads its README; code takes it from there and does not repeat it. The generator strips the suffix and expands tokens once. Use `{{Namespace}}` in C# or filenames, `{{ControlsLiteral}}` as a quoted C# string, `{{Controls}}` and `{{Title}}` for plain text, and `{{Asset:Assets/Name.png}}` in a scene for the `uid://` of a file the starter brings. All other files are copied verbatim. Each file in `Assets/` gets a new `.uid` if it has none.
4. To offer another plugin, set `FluxionModule` to its exact runtime ID in its `.csproj`, with `FluxionModuleName`, `FluxionModuleGroup` and `FluxionModuleSummary`, and in `FluxionModuleRequires` the other modules it needs. A `module.settings.json` beside the `.csproj` holds sections each new project starts with that turns the module on, such as `{ "physics_2d": { "units_per_metre": 100 } }`; what a template says of the same section goes before it. Projects below `Code/Engine` and `Code/EnginePlugins` are searched. Build references are discovered separately from the engine's project files. Selecting a module adds it to the plugins project and enables it in `project.fluxion`.

The starter `room` is one to read: things in scenes with scripts on them, a lamp, a switch and a crate that are scenes of their own and are used more than once, and connections in place of code that knows other code. Its sounds are made by `dotnet run --project Code/Tools/SampleMaker -- Code/Tools/ProjectTool/Templates`, as are the pictures and sounds of `cards`, and the form that wears the materials of `materials`.

The starter `2d-graphs` is the game of `2d` without a line of C#: three graphs that stand in `Game/` as scripts do, `Balloon.fxgraph`, `Star.fxgraph` and `Round.fxgraph`, which the scene names as `{{Asset:Game/Balloon.fxgraph}}` on a `Fluxion.Plugins.Scripting.GraphScript`, with the values of the graph beside it. The two share their pictures, which are in the folder `balloon`; that is no starter.

The folder `tour` is no starter: it has what the templates that lead one from stand to stand have alike, `Stand`, `TourCamera` and `Quit`. A tour's scene has things with a `Stand` on them and names them in the camera's list.

The starter `materials` is a gallery to look through and to take from: materials of numbers alone, of nodes, toon ones and shaders written by hand, each a file that can be copied into another project. Four of its nodes are ported from Blender's renderer Cycles under the Apache License 2.0, and its studio is a picture in the public domain; its `Assets/Sources.md` says what is whose.

The starter `shaders` is a hall to learn shaders in: twenty-four small ones, each with a file of its own that is commented as a lesson, from masks to passes over the whole picture, and five of them made of nodes as well. Each stand has a value to push by hand, and short scripts show how a game tells a shader what it cannot know. Its models, pictures and sounds are made by the SampleMaker.

The starter `light` is a house by a lake at dusk with a room for each side of light: how large a lamp is, colours that add up, a window, the sun through a blind, light that walls throw back, mist, a mirror, pictures laid on a wall, and what a lens and a film do with all of it. Each room is a scene of its own that shows its subject with it and without it, and on the roof a day goes by over a sundial that tells the time. Its forms and pictures are made by the SampleMaker.

The starter `timeline` is a small one to learn timelines from: one file has the sun set, a lamp flicker, a door open with its sound and its light, and a script told when the stars are to come out.

Check the file list with `fluxion new Check --template <id> --dry-run` and build a fresh solution to verify the starter. Catalog, starter and PNG changes are picked up when the tools next start.
