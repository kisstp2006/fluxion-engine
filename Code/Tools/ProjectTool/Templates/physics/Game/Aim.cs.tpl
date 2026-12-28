namespace {{Namespace}};

using Fluxion.Core.Spatial;
using Fluxion.Plugins.Physics3D;
using Fluxion.Renderer3D;

/// <summary>A mark on whatever is below the mouse, or where the right stick moves it: what one aims at.</summary>
public sealed class Aim : Script
{
    /// <summary>How far away it lies where there is nothing to lie on.</summary>
    [Range(1, 200), Unit("m")] public float Farthest = 60;
    /// <summary>How fast the stick moves it over the window.</summary>
    [Range(50, 4000), Unit("px/s")] public float StickSpeed = 700;
    /// <summary>How wide the mark is for each metre it is away.</summary>
    [Range(0.005, 0.2)] public float Width = 0.042f;
    /// <summary>How much smaller it is once a throw is as hard as it gets.</summary>
    [Range(0, 1)] public float Shrinks = 0.5f;
    /// <summary>Its colour for a soft throw, and for the hardest.</summary>
    public Color Soft = Color.White, Hard = new(1, 0.3f, 0.12f);

    /// <summary>How hard the throw would be now, from 0 to 1.</summary>
    public float Force { get; set; }

    private Vector2? _pointer;
    private Vector2 _mouse;

    protected override void OnUpdate(float delta)
    {
        var size = World.Module<Scene3D>().SeenSize;
        var actions = Input.Actions;
        var stick = InputAction.Vector(actions["aim_left"], actions["aim_right"], actions["aim_up"], actions["aim_down"]);
        if (stick != default) _pointer = (_pointer ?? size / 2) + stick * StickSpeed * delta;
        else if (Input.Mouse.Position != _mouse) _pointer = _mouse = Input.Mouse.Position;
        if (_pointer is { } pointer) _pointer = Vector2.Clamp(pointer, Vector2.Zero, size);

        if (At() is not { } hit) return;
        var far = Vector3.Distance(hit.Point, hit.From);
        // A decal is shone along its own -z.
        Entity.SetWorldPlace(hit.Point, Quaternion.Identity);
        Entity.LookAt(hit.Point - hit.Normal, MathF.Abs(hit.Normal.Y) > 0.9f ? -Vector3.UnitZ : Vector3.UnitY);
        ref var mark = ref Entity.Get<Decal3D>().Value;
        var width = far * Width * (1 - Shrinks * Force);
        mark.Size = new(width, width, mark.Size.Z);
        mark.Tint = new(float.Lerp(Soft.R, Hard.R, Force), float.Lerp(Soft.G, Hard.G, Force), float.Lerp(Soft.B, Hard.B, Force));
    }

    /// <summary>What is below it, seen from the camera; the last place of the mark where there is none.</summary>
    public Vector3 Point => Entity.WorldPosition;

    private (Vector3 From, Vector3 Point, Vector3 Normal)? At()
    {
        var scene = World.Module<Scene3D>();
        if (scene.RayThrough(_pointer ?? scene.SeenSize / 2) is not var (from, along)) return null;
        var to = from + along * Farthest;
        return World.Module<PhysicsWorld3D>().CastRay(from, to) is { } hit ? (from, hit.Point, hit.Normal) : (from, to, -along);
    }
}
