Open `scenes/main.json` in the editor, and then `Assets/NightFalls.timeline`: all that happens on this evening stands in that one file. Drag the time to and fro, and night falls and lifts again. The scene itself stays as it is.

- **Sooner or later:** drag the two keys of `Turn` under `Door` to the right, and it opens later. Its sound and the light of the room behind it have tracks of their own: take them along.
- **How it gets there** is the way from one key to the next. Pick `Strength` under `Sun`, and its curve is below the keys: the sun stays strong for long and then goes quickly. Pick one of its two keys, and pull at the handle that it shows.
- **The lamp flickers** as `Lamp light` is switched on and off a few times, with nothing between the two. Give it another key or two.
- **A wind that nobody keyed:** right-click `Turn` under `Door`, choose *Add shake*, and the door trembles as it opens. The inspector says how much and how fast.
- **A name for a moment:** press M where the door opens, and there is a marker that other keys snap to. A script can go to it by its name.
- **Record a move of your own:** go to 2 seconds, press *Record what is changed* (Ctrl+R) and move `Bench` in the view a little. Go to 4 seconds, move it farther, and press Ctrl+R once more. The bench has a track now.
- **What a timeline cannot do itself** it tells a script: its marks `day` and `night` go to `Stars`, and `Game/Stars.cs` has the stars come out one after another. Copy a star, and there is one more.
- **What plays it** is `Night falls`, which has a `Timeline Player`. It begins by itself, as `Autoplay` is on, and `Game/PlayAgain.cs` plays it again at a press of the space bar.
