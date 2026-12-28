Look first at `scenes/main.json` in the editor: the island, the tower, the lights, the clouds and the sun all stand there. What there is more than one of is a scene of its own in `scenes/`: copy a `Light`, a `Lantern` or a `Tree` and move it.

- **How the figure runs and jumps** stands on `Hero` in the inspector, in metres and seconds. Set `Jump Height` to 4, or `Late Jump` to 0, and play. `Game/Hero.cs` is all that moves it.
- **How it looks while it does** is worked out by `Game/Gait.cs`, without an animation made before: open `scenes/hero.json`, choose `Looks` and change `Leg Swing`, `Lean In Turns` or `Squash`. Its parts are ordinary things that hang from each other: put a hat on `Head`. `Scarf`, `Blinks` and `Cheer` are short scripts to begin with.
- **The camera** is `Game/CameraArm.cs` on `Camera`. Set `Follows` to 2, and it lags behind; set `Stopped By` to 0, and it goes through walls.
- **What moves** needs `Game/Shuttle.cs` or `Game/Turns.cs`, and a kinematic body beside it: the physics carries whoever stands on it. Where a platform goes is its `Way`.
- **What happens when** are connections: choose `Tower` and look at where `Lit` goes. That is the whole end of the game: the sun sinks and the lanterns are lit, a sound plays, the camera goes to `Far view`, and the card comes.
- **A ninth light** is a copy of another, and needs one more place on the tower: copy a `Seat`, below `Seats`. The numbers on the screen count what is there. It may hang from the raft as well.
- **The grass and its paths** are one shader, `Assets/Shaders/Ground.shader3d`. It reads where the paths are from the picture `Assets/Paths.png`: paint a white one, and there is a path.
- **Steps are easier to run on with a slope over them**: `Slope for the feet`, below `Steps`, is a collider that is not seen. The camera does not mind it, as it is on another layer.
