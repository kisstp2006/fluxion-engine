using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Makes a thing give light: the ground, the walls and all that is near get brighter, as <see cref="Dusk"/> works it out.</summary>
public sealed class Glow : Script
{
    /// <summary>What color the light has.</summary>
    public Color Color = Color.White;
    /// <summary>How bright it is.</summary>
    [Range(0, 5)] public float Strength = 1;
    /// <summary>How far it gets.</summary>
    [Unit("tiles"), Range(0.1, 20)] public float Reach = 3;
    /// <summary>How much of it goes only forwards, as from a head lamp.</summary>
    [Range(0, 1)] public float Forwards;
    /// <summary>It never moves nor changes, so it is enough to work it out once. Lamps are such.</summary>
    public bool StandsStill;

    /// <summary>Where it is, and which way it is turned.</summary>
    public Transform2D Place => World.Module<Transforms2D>().TryResolve(Entity.Id, Entity.Get<Transform2D>().Value, World.Time.Alpha, out var place) ? place : default;
    /// <summary>Its color and brightness in one.</summary>
    public Vector3 Light => new Vector3(Color.R, Color.G, Color.B) * Strength;
}
