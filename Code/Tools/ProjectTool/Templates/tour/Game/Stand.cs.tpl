namespace {{Namespace}};

/// <summary>One of the things on show, and what is said of it. What is on it stands below it in the scene's tree.</summary>
public sealed class Stand : Script
{
    /// <summary>What it is called.</summary>
    public string Title = "";
    /// <summary>What there is to see, in a sentence.</summary>
    public string About = "";
    /// <summary>Where to look for it and what to change, or whose work it is.</summary>
    public string Source = "";

    /// <summary>How far it is looked at from; as far as the camera says where this is 0.</summary>
    [Range(0, 20), Unit("m")] public float Distance;
    /// <summary>How high over its foot it is looked at; as high as the camera says where this is 0.</summary>
    [Range(0, 5), Unit("m")] public float Middle;
    /// <summary>How steeply it is looked down at to begin with; as the camera says where this is 0.</summary>
    [Range(0, 1.4), Unit("°")] public float Climb;

    /// <summary>The camera is at it.</summary>
    public bool IsSeen { get; internal set; }
}
