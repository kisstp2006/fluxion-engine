# {{Namespace}}

{{Controls}}

```sh
dotnet build "{{Namespace}}.slnx"
dotnet run --project Game
```

You can also start the app with `fluxion run .`. The `Game/` and `Plugins/` directories follow the CLI's project layout.

- `Game/Program.cs` opens a desktop window and registers the board directly with the ImmediateUI plugin. This app needs no game state or scene.
- `Game/TaskBoard.cs` contains the view. `Game/TaskStore.cs` saves each change to `user://tasks.txt` in the application's per-user data folder. Pass `--user <folder>` to select another location.
- Replace `Game/icon.ico` and rebuild to change the Windows executable and window icons. Restart any running instance.
- `project.fluxion` lists the enabled plugins. `Directory.Build.props` locates the engine. If the engine moves, update its paths here and in the solution.
