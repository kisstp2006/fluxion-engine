# {{Title}}

{{Controls}}{{Guide}}

## Build and run

In this directory, with the .NET SDK:

```sh
dotnet build "{{Namespace}}.slnx"
dotnet run --project Game
```

In Visual Studio, open `{{Namespace}}.slnx` and press F5; in Rider or Visual Studio Code, open this folder. Where the Fluxion editor has the project open, the game joins it: it plays what is not saved there, and the editor shows its log and can pause and stop it. Breakpoints work as in any program. The launch profiles in `Game/Properties/launchSettings.json` are:

- **Play** starts as the project says. `dotnet run --project Game` takes this one.
- **Play the open scene** starts in the scene that is open in the editor.
- **Play from here** starts in that scene, with the player where the editor's view is.
- **Game alone** has nothing to do with the editor.

With no editor open, the first three play alone too.

With the Fluxion CLI on your PATH, `fluxion run .` also reloads C# changes while you play.

- `scenes/main.json` is the starting scene: open it in the Fluxion editor. Move each asset together with its `.uid` file.
- `Game/Program.cs` only starts the game. What happens in it is in the other files of `Game/`. A class that is a `Script` says what a thing of a scene does: its public fields are set in the inspector, for each thing apart, and what it sends can be connected there to what another does. A class that is a `GameState` runs without a thing.
- To change the Windows executable and window icons, replace `Game/icon.ico` with your own ICO file and rebuild the game. Restart `fluxion run` if it is open. Include 16, 32, 48 and 256 pixel sizes for sharp icons.
- Put game-specific plugins in `Plugins/<Name>/` under the namespace `{{Namespace}}.Plugins.<Name>`. To begin one that other projects can have too, run `fluxion plugin new "<Name>"` here.
- `project.fluxion` selects the starting scene and enables plugins by name.
- `Directory.Build.props` names the version of the engine, `FluxionVersion`. An installed engine of that version is found by itself.
- To build with the engine's source instead, run `fluxion use source <engine folder>` here, and `fluxion use packages` to go back. The first writes `Fluxion.local.props` and `{{Namespace}}.Source.slnx`, which lists the engine's projects as well: open that one in an IDE then. Both are for this computer alone and stay out of Git.
