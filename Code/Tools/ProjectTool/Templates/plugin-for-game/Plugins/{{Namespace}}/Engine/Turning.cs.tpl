namespace {{Namespace}};

/// <summary>An object that turns about an axis of its own.</summary>
[Component]
public struct Turning
{
    /// <summary>What it turns about, as it sees it itself.</summary>
    public Vector3 Axis = Vector3.UnitY;
    /// <summary>How far it turns in a second; the other way below nought.</summary>
    [Unit("°/s"), Range(-2 * MathF.PI, 2 * MathF.PI)] public float Speed = MathF.PI / 4;

    public Turning() { }
}

/// <summary>Turns every object that has a <see cref="Turning"/>, in the same steps as the physics.</summary>
[RunIn(Phase.Fixed)]
public sealed class TurnObjects : GameSystem
{
    protected override void Update()
    {
        foreach (var chunk in World.Entities.Query<Turning, Transform3D>())
        {
            var turns = chunk.Column<Turning>(0);
            var places = chunk.Column<Transform3D>(1);
            for (var row = 0; row < turns.Length; row++)
            {
                if (turns[row].Axis == Vector3.Zero) continue;
                var turn = Quaternion.CreateFromAxisAngle(Vector3.Normalize(turns[row].Axis), turns[row].Speed * Time.Delta);
                places[row].Rotation = Quaternion.Normalize(places[row].Rotation * turn);
            }
        }
    }
}
