using Fluxion.Plugins.UI;

namespace {{Namespace}};

/// <summary>Says for a moment which wave comes, large over the garden, and keeps saying it small in a corner.</summary>
public sealed class Announcer : Script, IStartsAgain
{
    /// <summary>What it says. {0} is the number of the wave.</summary>
    public string Words = "Wave {0}";
    /// <summary>Where it stays to be read, small.</summary>
    public Component<Label> Kept;
    /// <summary>How long it is seen.</summary>
    [Unit("s"), Range(0.1, 20)] public float SeenTime = 1.8f;
    /// <summary>How long it takes to come and to go.</summary>
    [Unit("s"), Range(0.01, 5)] public float FadeTime = 0.25f;
    /// <summary>How much larger it is when it comes.</summary>
    [Range(1, 5)] public float FromSize = 1.6f;

    private float _age = float.MaxValue;

    public void StartAgain()
    {
        _age = float.MaxValue;
        Kept.Entity.SetUiText("");
    }

    /// <summary>What a wave that begins calls, by a connection in the scene.</summary>
    [Connectable]
    public void Say(int number)
    {
        _age = 0;
        foreach (var label in (Entity[])[Entity, Kept.Entity]) label.SetUiText(string.Format(Words, number));
    }

    protected override void OnUpdate(float delta)
    {
        _age += delta;
        var come = Math.Clamp(_age / FadeTime, 0, 1);
        var stays = Math.Clamp((SeenTime - _age) / FadeTime, 0, 1);
        Entity.Get<UiAppearance>().Value.Tint.A = come * stays;
        Entity.Get<Control>().Value.Scale = float.Lerp(FromSize, 1, 1 - (1 - come) * (1 - come));
    }
}
