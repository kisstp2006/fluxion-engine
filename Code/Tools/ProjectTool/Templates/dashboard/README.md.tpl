# {{Namespace}}

{{Controls}}

```sh
dotnet build "{{Namespace}}.slnx"
dotnet run --project Game
```

This desktop application uses Fluxion ImmediateUI and works offline. Run it from the CLI with `fluxion run .`.

- `Game/Program.cs` starts the window. Replace `Game/icon.ico` and rebuild to change its icon.
- `Game/Dashboard.cs` contains navigation, filtering, pagination and the editor. `Game/Appearance.cs` holds the palette, typography and drawing helpers.
- `Game/ProjectStore.cs` reads the example data from `Assets/Projects.tsv`. Each line contains a project name, an owner and an integer percentage separated by tabs.
- The first saved edit creates a personal copy at `user://projects.tsv`. Use `--user <folder>` for another workspace. The original examples stay untouched.
- The enabled modules are in `project.fluxion`. If you move the engine, check the paths in `Directory.Build.props` and in the solution.
