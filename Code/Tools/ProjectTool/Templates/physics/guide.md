Look first at `scenes/stands/` in the editor: each stand of the yard is a scene of its own, and `scenes/main.json` only puts them beside each other. Open one, change a number, and play.

- **How heavy, how slippery, how bouncy** a thing is stands on its `Collider3D`: `Density`, `Friction` and `Bounce`. `scenes/stands/bounce-and-grip.json` has nothing but that. Give the bricks of `scenes/brick.json` a `Density` of 3000, and let the iron ball of the chain go once more.
- **Hinges and chains** are `Joint3D`s. A joint only holds: what turns it is a script. `Game/Motor.cs` keeps a speed, `Game/HingeSpring.cs` wants to be at an angle, and both ask `Game/Hinge.cs` how it is turned now. Take the motor from the turnstile and put it on the door, and have the two connections at the root of `scenes/stands/hinges.json` that called the turnstile's call the door's.
- **The cart** is five bodies and four hinges, and `Game/Cart.cs` tells its motors how fast to turn. Set `Fastest` on the cart to 25, and see whether it still takes the bend.
- **Where nothing weighs anything**, and where the wind blows, is an `Area3D` with `Game/Field.cs`. Copy `Without weight` out of `scenes/stands/fields.json`, make its `Collider3D` as big as the tower, and roll the iron ball.
- **What happens when** are connections: choose the root of a stand, and look at where `Started` goes. To have a stand do something else, connect it to something else.
- **Setting it up again** is `Game/Experiment.cs`. It remembers every body that is below it, so what you add to a stand goes back too.
- **Very fast balls** are why there is `Game/LooksAhead.cs`: the ghosts at the stand `Fast balls` show what goes wrong without it.
- **A stand of your own**: copy `scenes/stands/tower.json`, put it below `Stands` in `scenes/main.json`, and the camera finds it.
