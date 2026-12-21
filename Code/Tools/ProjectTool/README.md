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

Both tools use the engine they were built with by default. Choose another checkout with **Engine path**, `--engine` or `FLUXION_ENGINE`. Visual Studio needs the engine and its dependencies on disk. The generated solution records their project paths at creation time. If you move the game separately, update those paths as described in the game's README.

## Adding a starter or module

1. Register a `Starter` in [Templates/catalog.xml](Templates/catalog.xml). The first starter is the default. List the required module IDs in `Requires`, separated by commas.
2. Add a `Templates/<id>/` folder. Its files override [Templates/common](Templates/common) at matching output paths. At minimum supply `Game/MainState.cs.tpl`. Put the wizard preview in `Templates/Artwork/<id>.png`. The current icons are transparent 128 × 128 PNGs.
3. Use `.tpl` for UTF-8 text with placeholders. The generator strips the suffix and expands tokens once. Use `{{Namespace}}` in C# or filenames, `{{Title}}` and `{{ControlsLiteral}}` as quoted C# strings, and `{{Controls}}` for plain text. All other files are copied verbatim. Each file in `Assets/` gets a new `.uid` if it has none.
4. To offer another plugin, add a `Module` with its exact runtime ID and engine-relative `Project` path. Its optional `Requires` names other runtime modules. Build references are discovered separately from the engine's project files. Selecting a module adds it to the plugins project and enables it in `project.fluxion`.

Check the file list with `fluxion new Check --template <id> --dry-run` and build a fresh solution to verify the starter. Catalog, starter and PNG changes are picked up when the tools next start.
