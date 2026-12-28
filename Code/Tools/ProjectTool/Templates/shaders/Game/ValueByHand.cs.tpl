namespace {{Namespace}};

using Fluxion.Core.Graphics;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;

/// <summary>Gives one value of the stand's shader into the player's hand: while the camera is here, the slider on the screen moves it. What it
/// is called and how far it goes stands in the shader's file.</summary>
public sealed class ValueByHand : Script
{
    /// <summary>The material whose shader has the value.</summary>
    public Handle<Material> Material;
    /// <summary>Or the pass over the whole picture whose shader has it.</summary>
    public Handle<PicturePass> Pass;
    /// <summary>What the shader calls it.</summary>
    public string Value = "";

    private Stand? _stand;

    /// <summary>The player has moved it since the camera came.</summary>
    public bool IsTaken { get; private set; }
    /// <summary>What the shader's file says of it; nothing until the shader is read.</summary>
    public ShaderFileValue? Described => Application.Resources.ValueOf(Material, Pass, Value);
    /// <summary>What it is now.</summary>
    public float Now => Application.Resources.Read(Material, Pass, Value).X;

    protected override void OnStart() => _stand = Entity.GetScript<Stand>();

    protected override void OnUpdate(float delta) => IsTaken &= _stand is { IsSeen: true };

    public void Give(float value)
    {
        IsTaken = true;
        Application.Resources.Give(Material, Pass, Value, new Vector4(value, 0, 0, 0));
    }
}
