namespace {{Namespace}};

using Fluxion.Plugins.Physics3D;

/// <summary>Gives the body it is on a push at once: a domino its nudge, a ball its shot.</summary>
public sealed class Kick : Script
{
    /// <summary>How much faster it goes after it, in the directions of the stand it is at.</summary>
    [Unit("m/s")] public Vector3 Speed;
    /// <summary>How much faster it turns after it, about the axis this points along.</summary>
    [Unit("rad/s")] public Vector3 Turn;

    [Connectable]
    public void Give()
    {
        var body = Entity.Get<RigidBody3D>();
        body.Value.Kind = BodyKind3D.Dynamic;
        var stand = Entity.Parent.WorldRotation;
        body.Value.LinearVelocity += Vector3.Transform(Speed, stand);
        body.Value.AngularVelocity += Vector3.Transform(Turn, stand);
    }
}
