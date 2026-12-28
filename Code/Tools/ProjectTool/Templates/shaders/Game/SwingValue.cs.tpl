namespace {{Namespace}};

using Fluxion.Renderer3D;

/// <summary>Lets one value of a material's shader go up and down, slowly at both ends. Take the script off, and the value is yours to set in
/// the material's file.</summary>
public sealed class SwingValue : Script
{
    /// <summary>The material whose shader has the value.</summary>
    public Handle<Material> Material;
    /// <summary>What the shader calls it.</summary>
    public string Value = "";
    /// <summary>Where it turns below and above.</summary>
    public float Lowest, Highest = 1;
    /// <summary>How long it is on its way there and back.</summary>
    [Range(1, 60), Unit("s")] public float Seconds = 12;
    /// <summary>How soon it is on its way again after the player had it: how much is left after a second is e to the minus this.</summary>
    [Range(0.5, 20)] public float Quickness = 3;

    private ValueByHand? _hand;

    protected override void OnStart() => _hand = Entity.GetScript<ValueByHand>();

    protected override void OnUpdate(float delta)
    {
        if (_hand is { IsTaken: true }) return;
        // It begins half way, going up.
        var share = 0.5f + 0.5f * MathF.Sin((float)Time.Elapsed * MathF.Tau / Seconds);
        var now = Application.Resources.Read(Material, default, Value).X;
        var next = float.Lerp(now, float.Lerp(Lowest, Highest, share), 1 - MathF.Exp(-Quickness * delta));
        Application.Resources.Give(Material, default, Value, new Vector4(next, 0, 0, 0));
    }
}
