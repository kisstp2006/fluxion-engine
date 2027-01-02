# {{Title}}

`package.json` says what the plugin is given out as, and `LICENSE` what others may do with it.

- `Engine/` runs in the game. It is compiled with the game's other plugins.
- `Editor/` runs in the Fluxion editor. It is a C# project of its own, which the editor builds.
- `Assets/` has what its scenes use, each file with its `.uid`.
- `Example/` has scenes to try it in.

Each of these folders can be left out. To make one file of the plugin, run `fluxion plugin pack Plugins/{{Namespace}}` in the project, or use *Export package* in the editor.
