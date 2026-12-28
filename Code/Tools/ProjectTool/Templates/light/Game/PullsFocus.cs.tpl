namespace {{Namespace}};

using Fluxion.Renderer3D;

/// <summary>Has the camera look sharply at something near and at something far in turn, while its stand is looked at.</summary>
public sealed class PullsFocus : Script
{
    /// <summary>What is near.</summary>
    public Entity Near;
    /// <summary>What is far.</summary>
    public Entity Far;
    /// <summary>How long each of them is sharp.</summary>
    [Range(0, 10), Unit("s")] public float Rest = 2.2f;
    /// <summary>How long it takes from the one to the other.</summary>
    [Range(0.1, 5), Unit("s")] public float Way = 1.1f;

    private float _time;

    protected override void OnUpdate(float delta)
    {
        if (World.FindScript<TourCamera>() is not { Entity: var camera }) return;
        if (!Entity.GetScript<Stand>()!.IsSeen || !camera.TryGet<DepthOfField3D>(out var lens))
        {
            _time = 0;
            return;
        }
        _time += delta;
        // Near for a while, over to the far one, there for a while, and back.
        var half = Rest + Way;
        var (turn, within) = ((int)(_time / half), _time % half);
        var way = Math.Clamp((within - Rest) / Way, 0, 1);
        var eased = way * way * (3 - 2 * way);
        lens.Value.FocusDistance = float.Lerp(DepthOf(Near), DepthOf(Far), turn % 2 == 0 ? eased : 1 - eased);

        float DepthOf(Entity thing) => Vector3.Dot(thing.WorldPosition - camera.WorldPosition, Vector3.Transform(-Vector3.UnitZ, camera.Get<Transform3D>().Value.Rotation));
    }
}
