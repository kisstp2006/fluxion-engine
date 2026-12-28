namespace {{Namespace}};

using Fluxion.Core.Spatial;
using Fluxion.Renderer3D;

/// <summary>Lets go of a little dust where the thing it is below was hit. In the scene, the message of that thing's knocks is connected to
/// <see cref="Give"/>.</summary>
public sealed class Puffs : Script
{
    /// <summary>How many grains the hardest knock raises.</summary>
    [Range(0, 60)] public int Most = 14;
    /// <summary>A knock softer than this, from 0 to 1, raises none.</summary>
    [Range(0, 1)] public float Least = 0.3f;
    /// <summary>How far the thing's skin is from its middle.</summary>
    [Range(0, 2), Unit("m")] public float Radius = 0.16f;

    [Connectable]
    public void Give(float force, Vector3 push)
    {
        if (force < Least) return;
        // What it hit is where the push came from.
        Entity.SetWorldPlace(Entity.Parent.WorldPosition - Vector3.Normalize(push) * Radius, Quaternion.Identity);
        World.Module<Particles3DWorld>().Burst(Entity, (uint)MathF.Round(Most * force));
    }
}
