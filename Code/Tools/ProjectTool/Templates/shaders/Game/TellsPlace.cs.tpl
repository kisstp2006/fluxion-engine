namespace {{Namespace}};

using Fluxion.Renderer2D;
using Fluxion.Renderer3D;

/// <summary>Tells a shader where the entity it is on is: grass where to bend away from, rings where to begin. A shader knows nothing of the
/// things in the scene but what it is told.</summary>
public sealed class TellsPlace : Script
{
    /// <summary>The material whose shader is told.</summary>
    public Handle<Material> Material;
    /// <summary>Or the pass over the whole picture whose shader is told.</summary>
    public Handle<PicturePass> Pass;
    /// <summary>What the shader calls the place.</summary>
    public string Value = "";

    protected override void OnUpdate(float delta) => Application.Resources.Give(Material, Pass, Value, new Vector4(Entity.WorldPosition, 0));
}
