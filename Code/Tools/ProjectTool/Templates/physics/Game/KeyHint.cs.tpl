namespace {{Namespace}};

using Fluxion.Core.Input;
using Fluxion.Plugins.UI;

/// <summary>Says what a key does: the key on a cap, and a few words beside it.</summary>
public sealed class KeyHint : Script
{
    /// <summary>The action whose key it shows, of the project's input settings.</summary>
    public string Action = "";
    /// <summary>What the cap says instead, for the keyboard and mouse and for a controller.</summary>
    public string Keys = "", Pad = "";
    public Component<Label> Cap, Words;

    /// <summary>Shows it with these words, or hides it where there are none.</summary>
    public void Say(string words)
    {
        Entity.Get<Control>().Value.Visible = words != "";
        Words.Entity.SetUiText(words);
    }

    // The player may change from the keys to a controller at any time.
    protected override void OnUpdate(float delta)
    {
        var own = Input.LastDevice == InputDevice.Pad ? Pad : Keys;
        Cap.Entity.SetUiText(own != "" ? own : Input.Actions[Action].Describe());
    }
}
