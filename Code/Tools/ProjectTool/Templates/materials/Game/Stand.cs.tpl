namespace {{Namespace}};

/// <summary>What the gallery says of a material on show. The material itself is given to the stand in the scene.</summary>
public sealed class Stand : Script
{
    /// <summary>The material's name.</summary>
    public string Title = "";
    /// <summary>How it is made, in a sentence.</summary>
    public string MadeOf = "";
    /// <summary>Whose work it is, and under which licence.</summary>
    public string Source = "";
}
