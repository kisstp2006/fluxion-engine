namespace {{Namespace}};

using Fluxion.Plugins.Physics3D;

/// <summary>Lets go of a body that is held, and of all that are below it in the scene's tree. In the scene they are kinematic: they stay
/// where they are, however heavy they are. From then on they are dynamic: they fall.</summary>
public sealed class LetsGo : Script
{
    [Connectable] public void LetGo() => Free(Entity);

    private static void Free(Entity entity)
    {
        if (entity.TryGet<RigidBody3D>(out var body)) body.Value.Kind = BodyKind3D.Dynamic;
        foreach (var child in entity.Children) Free(child);
    }
}
