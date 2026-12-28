namespace {{Namespace}};

using Fluxion.Plugins.Audio;
using Fluxion.Plugins.UI;

/// <summary>Has two keys start what is at the stand the camera is at, and set it up again; where all stands are seen, all of them are set up.
/// It tells the player so as well.</summary>
public sealed class Keys : Script
{
    /// <summary>The balls that are thrown, which go back too.</summary>
    public Entity Balls;
    /// <summary>What is said of the keys.</summary>
    public Entity Start, Again, Steer;
    /// <summary>The line of the card that says nothing where all stands are seen.</summary>
    public Component<Label> Source;
    /// <summary>What is heard as things go back.</summary>
    public Component<AudioPlayer> Sound;

    private const string SetsUpAll = "Set everything up", SetsUp = "Set it up again";

    protected override void OnUpdate(float delta)
    {
        var seen = SeenNow();
        if (Input.Actions["start"].JustPressed) seen?.Begin();
        if (Input.Actions["again"].JustPressed)
        {
            if (Sound.Exists) Sound.Value.Play();
            foreach (var each in World.AllScripts<Experiment>())
                if (seen is null || each == seen || each.Entity == Balls) each.SetUp();
        }
        Start.GetScript<KeyHint>()!.Say(seen?.Does ?? "");
        Steer.GetScript<KeyHint>()!.Say(seen?.Steers ?? "");
        Source.Entity.Get<Control>().Value.Visible = seen is not null;
        Again.GetScript<KeyHint>()!.Say(seen is null ? SetsUpAll : SetsUp);
    }

    private Experiment? SeenNow()
    {
        foreach (var stand in World.AllScripts<Stand>())
            if (stand.IsSeen) return stand.Entity.GetScript<Experiment>();
        return null;
    }
}
