namespace {{Namespace}};

using System.ComponentModel;

/// <summary>What a stand is about, to be taken away and put back: what is there with it, what is there without it, and what is said of each.</summary>
public sealed class Comparison : Script
{
    /// <summary>What is there only with it.</summary>
    public Entity[] With = [];
    /// <summary>What is there only without it.</summary>
    public Entity[] Without = [];

    /// <summary>A thing that is switched off itself, whose parts the camera and the world take on while the stand is seen with it. With none they stay as they are.</summary>
    [Category("The whole picture")] public Entity LookWith;
    /// <summary>The same for without it. With none they stay as they are.</summary>
    [Category("The whole picture")] public Entity LookWithout;

    /// <summary>What is said while it is there.</summary>
    [Category("Words")] public string SaidWith = "";
    /// <summary>What is said while it is not.</summary>
    [Category("Words")] public string SaidWithout = "";

    /// <summary>It is there now.</summary>
    public bool IsWith { get; private set; }

    internal Entity Look => IsWith ? LookWith : LookWithout;
    internal string Said => IsWith ? SaidWith : SaidWithout;

    protected override void OnStart() => Show(true);

    /// <summary>Puts it there, or takes it away.</summary>
    public void Show(bool isWith)
    {
        IsWith = isWith;
        for (var thing = 0; thing < With.Length; thing++) With[thing].Enabled = isWith;
        for (var thing = 0; thing < Without.Length; thing++) Without[thing].Enabled = !isWith;
    }
}
