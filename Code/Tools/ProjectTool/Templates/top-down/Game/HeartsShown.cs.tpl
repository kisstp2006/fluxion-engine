using Fluxion.Plugins.UI;

namespace {{Namespace}};

/// <summary>Shows how many hearts the machine has left: each child is one, full or empty, so there have to be as many as Most of its Life. The one that was lost or won jumps.</summary>
public sealed class HeartsShown : Script
{
    /// <summary>How large a heart gets when it jumps.</summary>
    [Range(1, 5)] public float Jumps = 1.7f;
    /// <summary>About how long it takes to be itself again.</summary>
    [Unit("s"), Range(0.01, 2)] public float JumpTime = 0.12f;

    private int _shown = -1;

    /// <summary>What a life that changes calls, by a connection in the scene.</summary>
    [Connectable]
    public void Show(int left)
    {
        var place = 0;
        foreach (var heart in Entity.Children)
        {
            var (isFull, wasFull) = (place < left, place < _shown);
            // The left half of the picture is a full heart, the right one an empty one.
            ref var region = ref heart.Get<TextureRect>().Value.Region;
            (region.U0, region.U1) = isFull ? (0f, 0.5f) : (0.5f, 1f);
            if (_shown >= 0 && isFull != wasFull) heart.Get<Control>().Value.Scale = Jumps;
            place++;
        }
        _shown = left;
    }

    protected override void OnUpdate(float delta)
    {
        foreach (var heart in Entity.Children)
        {
            ref var scale = ref heart.Get<Control>().Value.Scale;
            scale = 1 + (scale - 1) * MathF.Exp(-delta / JumpTime);
        }
    }
}
