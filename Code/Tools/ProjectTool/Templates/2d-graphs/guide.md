Three small graphs make this game, and no line of C#. Open one from `Game/` in the editor:

- **`Game/Balloon.fxgraph`** goes the way the keys say in each frame, and stays inside the picture. Its `speed` is a value: pick the balloon in the scene and change it there.
- **`Game/Star.fxgraph`** waits until the player is near, and then slides to its slot. Another number at `reach` lets a star be caught from farther away. Copy a star in the scene, and there is one more to collect.
- **`Game/Round.fxgraph`** waits until no star is left and says so. *R* opens the scene anew, *Esc* ends the game.

Press *Play* with a graph open and pick what is to be followed: the wires light up as it runs. Change something while the game goes on and save: it runs the new graph at once.

The starter *2D Balloon* is nearly the same game in C#: open both to see how one thing is said in the two ways.
