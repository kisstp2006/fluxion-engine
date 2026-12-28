namespace {{Namespace}};

/// <summary>A page of the tour.</summary>
public interface IPage
{
    /// <summary>What the list calls it.</summary>
    string Title { get; }

    /// <summary>Draws it. This is called once in each frame while the page is open.</summary>
    void Draw();
}
