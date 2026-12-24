namespace {{Namespace}};

using System.Numerics;
using Fluxion.Platform;
using Fluxion.Renderer2D;

/// <summary>Moves what it is on with WASD or the arrow keys.</summary>
public sealed class Mover : Script
{
    private static readonly AxisBinding Horizontal = AxisBinding.Keys(Key.A, Key.D).OrKeys(Key.Left, Key.Right);
    private static readonly AxisBinding Vertical = AxisBinding.Keys(Key.W, Key.S).OrKeys(Key.Up, Key.Down);

    /// <summary>How fast it moves.</summary>
    [Range(0, 1000), Unit("px/s")] public float Speed = 260;
    /// <summary>It stays inside what this camera shows. With none it may go anywhere.</summary>
    public Component<Camera2D> Camera;

    protected override void OnUpdate(float delta)
    {
        var direction = new Vector2(Input.AxisOf(Horizontal), Input.AxisOf(Vertical));
        if (direction.LengthSquared() > 1) direction = Vector2.Normalize(direction);

        ref var place = ref Entity.Get<Transform2D>().Value;
        place.Position += direction * Speed * delta;
        if (!Camera.Exists) return;

        // The transform is at the center, so leave half a sprite at each edge.
        var sprite = Entity.Get<Sprite2D>().Value;
        var camera = Camera.Value;
        var toEdge = (new Vector2(camera.FitWidth, camera.FitHeight) / camera.Zoom - new Vector2(sprite.Width, sprite.Height)) / 2;
        var middle = Camera.Entity.Get<Transform2D>().Value.Position;
        place.Position = Vector2.Clamp(place.Position, middle - toEdge, middle + toEdge);
    }
}
