# {{Namespace}}

Build and run from this directory with the .NET SDK.

```sh
dotnet build "{{Namespace}}.slnx"
dotnet run --project Game
```

With the Fluxion CLI on your PATH, `fluxion run .` also reloads C# changes while you play.

- `Game/Program.cs` starts the application. `Game/MainState.cs` is the first game state.
- To change the Windows executable and window icons, replace `Game/icon.ico` with your own ICO file and rebuild the game. Restart `fluxion run` if it is open. Include 16, 32, 48 and 256 pixel sizes for sharp icons.
- `scenes/main.json` is the starting scene. Move each asset together with its `.uid` file.
- Put game-specific plugins in `Plugins/<Name>/` under the namespace `{{Namespace}}.Plugins.<Name>`.
- `project.fluxion` selects the starting scene and enables plugins by name.
- `Directory.Build.props` locates the engine. If it moves, set `FLUXION_ENGINE` to its absolute folder to build `Game/Game.csproj`.
- The solution lists the engine projects that Visual Studio needs for restore. Keep the same relative folder layout or update the paths under `/Fluxion/` in `{{Namespace}}.slnx` after a move.

{{Controls}}
