// Tries the plugin without a window: dotnet run --project Tests
using {{Namespace}};

const int StepsInSecond = 60;
const float Quarter = MathF.PI / 2, Near = 0.001f;

using var world = new GameWorld();
world.AddSystem<TurnObjects>();
var turning = world.Spawn();
turning.Add(new Transform3D());
turning.Add(new Turning { Speed = Quarter });
var still = world.Spawn();
still.Add(new Transform3D());

for (var step = 0; step < StepsInSecond; step++)
{
    world.Time.StepOnce();
    world.Step();
}

// After a second, a quarter of a turn: what pointed to the right points away from the camera.
var right = Vector3.Transform(Vector3.UnitX, turning.Get<Transform3D>().Value.Rotation);
Check(Vector3.Distance(right, -Vector3.UnitZ) < Near, $"It should have made a quarter of a turn, and what pointed to the right points to {right}.");
Check(still.Get<Transform3D>().Value.Rotation.IsIdentity, "What has no Turning should stand still.");
Console.WriteLine("The plugin works.");

static void Check(bool isSo, string otherwise)
{
    if (isSo) return;
    Console.Error.WriteLine(otherwise);
    Environment.Exit(1);
}
