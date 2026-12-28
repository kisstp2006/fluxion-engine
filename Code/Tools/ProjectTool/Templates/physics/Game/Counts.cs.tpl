namespace {{Namespace}};

/// <summary>Counts up and down as it is told, and says so once it has them all.</summary>
public sealed class Counts : Script
{
    /// <summary>How many there are.</summary>
    [Range(1, 100)] public int All = 3;

    /// <summary>It has them all.</summary>
    [Message] public readonly record struct Complete;
    /// <summary>One is missing again.</summary>
    [Message] public readonly record struct Missing;

    private int _count;

    [Connectable]
    public void Add()
    {
        if (++_count == All) Send(new Complete());
    }

    [Connectable]
    public void TakeAway()
    {
        if (_count-- == All) Send(new Missing());
    }
}
