Look first at `scenes/main.json` in the editor: the garden, its lamps, the hatches and the machine all stand there. What comes and goes while one plays, the critters, shots, hearts and bits, are scenes of their own in `scenes/`.

- **How a round goes** is the `List` of `Waves`, on `Critters`: one entry for each wave, with how many of each kind come, how quickly and out of how many hatches. Put twenty mice into the first one and play.
- **What a critter is like** stands in its scene. Open `scenes/tortoise.json` and change `Speed`, or `Most` of its `Life`; give `scenes/mouse.json` a `Stay Away` of 4 and a `Spitter`, and it is a new kind.
- **How the machine drives, dashes and shoots** stands on `Machine`, in tiles and seconds. Set `Glide Time` to 1.5 for a garden of ice, or `Shots A Second` to 20. For more hearts raise `Most` of its `Life`, and copy a heart below `Hearts` in the interface for each.
- **How critters find their way** is `Game/WayField.cs`, which is worth reading: one list of numbers, worked out from the machine outwards, shows the way to all of them at once.
- **The walls** are the tile map `Walls`. Paint with any stone or any leaves: `Game/WallEdges.cs` gives each tile the picture that fits its neighbours, and ways, shots and light go round the new wall by themselves. A hatch or a lamp is a scene: copy one and move it.
- **The light** is worked out by `Game/Dusk.cs` on `Walls`, tile by tile, with the shadows of the walls in it. Put a `Glow` on anything, and it lights up what is around it; change `Sky`, `Sun` and `Shadows`, and it is noon.
- **What is heard and seen when something happens** are connections: choose `Machine`, `Shots` or `Critters` and look at where `Fired`, `Hit` and `Popped` go. Smoke, sparks and shots are copies that take turns, which `Game/Pool.cs` keeps ready.
- **What a heart or a bolt does** is `Game/Pickup.cs`, and how often one is left behind stands on `Things left behind`.
