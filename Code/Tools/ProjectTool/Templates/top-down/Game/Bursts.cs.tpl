using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Has critters fall into bits. The bursts are the copies of the pool beside it.</summary>
public sealed class Bursts : Script
{
    /// <summary>What a critter that falls apart calls, by a connection in the scene.</summary>
    [Connectable]
    public void Throw(Vector2 at, Vector2 way, Color tin) => Entity.GetScript<Pool>()!.Take().GetScript<Burst>()!.Throw(at, way, tin);
}
