namespace {{Namespace}};

/// <summary>Can carry lights: those it found follow it in a line, each behind the one before.</summary>
public sealed class LightBearer : Script
{
    /// <summary>One more was found. In the scene, this is connected to the line on top of the screen.</summary>
    [Message] public readonly record struct FoundOne(int Found);

    /// <summary>Where the first of them wants to be, from the foot of the bearer.</summary>
    public Vector3 Shoulder = new(0, 1.35f, 0);

    private readonly List<LostLight> _carried = [];
    private int _found;

    /// <summary>Has a light come along.</summary>
    public void Take(LostLight light)
    {
        var isFirst = _carried.Count == 0;
        var ahead = isFirst ? Entity : _carried[^1].Entity;
        light.Follow(ahead.Get<Transform3D>(), isFirst ? Shoulder : Vector3.Zero, _found);
        _carried.Add(light);
        _found++;
        Send(new FoundOne(_found));
    }

    /// <summary>Gives the last of its lights away; null when it has none.</summary>
    public LostLight? GiveOne()
    {
        if (_carried.Count == 0) return null;
        var light = _carried[^1];
        _carried.RemoveAt(_carried.Count - 1);
        return light;
    }
}
