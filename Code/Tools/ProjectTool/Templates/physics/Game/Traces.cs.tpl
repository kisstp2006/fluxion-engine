namespace {{Namespace}};

using Fluxion.Core.Spatial;
using Fluxion.Plugins.Physics3D;
using Fluxion.Renderer3D;

/// <summary>Leaves a mark wherever the body it is on was at a step of the physics, as long as it is fast and there are marks left.</summary>
public sealed class Traces : Script
{
    /// <summary>What the marks are below, in the scene's tree.</summary>
    public Entity Marks;
    /// <summary>Slower than this it leaves none.</summary>
    [Range(0, 100), Unit("m/s")] public float Least = 20;

    private int _next;

    protected override void OnStart() => TakeAway();

    [Connectable]
    public void TakeAway()
    {
        _next = 0;
        foreach (var mark in Marks.Children) mark.Get<MeshInstance3D>().Value.Visible = false;
    }

    protected override void OnFixedUpdate(float delta)
    {
        if (_next == Marks.Children.Count || Entity.Get<RigidBody3D>().Value.LinearVelocity.Length() < Least) return;
        var mark = Marks.Children[_next++];
        mark.WorldPosition = Entity.WorldPosition;
        mark.Get<MeshInstance3D>().Value.Visible = true;
    }
}
