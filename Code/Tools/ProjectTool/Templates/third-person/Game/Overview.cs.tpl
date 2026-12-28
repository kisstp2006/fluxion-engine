namespace {{Namespace}};

/// <summary>Takes the camera far away, to look at the whole island, and back to the figure. It is the camera's last script, so that it
/// has the last word on where the camera is.</summary>
public sealed class Overview : Script
{
    /// <summary>Stands where the camera is to stand then. Whatever turns it takes the camera along.</summary>
    public Component<Transform3D> Place;
    /// <summary>How long it is on its way.</summary>
    [Range(0.1, 20), Unit("s")] public float Takes = 4;

    private float _share;
    private bool _isAway;

    /// <summary>In the scene, this is connected to the tower.</summary>
    [Connectable]
    public void Leave() => _isAway = true;

    /// <summary>In the scene, this is connected to the end of the card.</summary>
    [Connectable]
    public void ComeBack() => _isAway = false;

    protected override void OnUpdate(float delta)
    {
        _share = Math.Clamp(_share + (_isAway ? delta : -delta) / Takes, 0, 1);
        if (_share == 0 || !Place.Exists) return;
        var soft = Smooth.Step(_share);
        var there = Place.Entity.WorldPlace;
        ref var camera = ref Entity.Get<Transform3D>().Value;
        camera.Position = Vector3.Lerp(camera.Position, there.Position, soft);
        camera.Rotation = Quaternion.Slerp(camera.Rotation, there.Rotation, soft);
        // From there the figure is seen too, however near the camera was to it.
        Entity.GetScript<CameraArm>()?.ShowFigure(true);
    }
}
