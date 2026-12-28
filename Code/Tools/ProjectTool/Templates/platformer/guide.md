Look first at `scenes/main.json` in the editor: the level, its coins, beetles, flags and the platform all stand there, and each of them is a scene of its own in `scenes/`. Copy one and move it.

- **How the runner feels** stands on `Runner` in the inspector, in tiles and seconds. Set `Jump Height` to 5, or `Late Press` to 0, and play. `Game/Runner.cs` works out the pull of the ground from them.
- **The ground** is the tile map `Ground`. Paint with any tile of earth: `Game/GroundEdges.cs` gives each the edges and the grass it needs when the game begins, and the camera ends where the ground does. Which tiles are boards and which hurt stands in `Assets/Ground.tileset`.
- **Where the platform goes** is its `Way`, on `Platform` in the scene, and `Game/Platform.cs` takes along who stands on it.
- **What is heard and seen when something happens** are connections: choose `Runner` and look at where `Jumped`, `Landed` and `Hurt` go.
- **The evening** comes with the way to the door: `Late` on `Sun`, `Hills` and the others behind the level is the colour that each has by then.
- **A beetle of your own:** open `scenes/beetle.json`, change `Speed` and `Bounce Height`, or give it another picture in `Assets/Beetle.frames`. Then go back to `scenes/main.json` and play: a beetle alone has no ground to walk on.
- **A new thing that waits for the runner** needs `Touch` and a script with a method for it to call. `Game/Coin.cs` is a short one to begin with.
