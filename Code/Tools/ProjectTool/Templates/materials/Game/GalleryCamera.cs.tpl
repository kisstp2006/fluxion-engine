namespace {{Namespace}};

using System.ComponentModel;
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Platform;
using Fluxion.Plugins.UI;

/// <summary>Shows the whole gallery, or goes round one stand of it: from stand to stand by the actions left, right, up and
/// down, about it by dragging, and nearer by the wheel.</summary>
public sealed class GalleryCamera : Script
{
    /// <summary>What the stands are below, in the scene's tree.</summary>
    public Entity Stands;
    /// <summary>The stand it goes to first.</summary>
    public Entity First;
    /// <summary>The words about the stand that is looked at.</summary>
    public Component<Label> Title, MadeOf, Source;
    /// <summary>What the gallery is called while all of it is seen.</summary>
    public string Gallery = "Material Gallery";

    /// <summary>How far from a stand it goes.</summary>
    [Category("One stand"), Range(0.8, 5), Unit("m")] public float Distance = 2.1f;
    [Category("One stand"), Range(0.8, 5), Unit("m")] public float Nearest = 0.95f;
    [Category("One stand"), Range(0.8, 8), Unit("m")] public float Farthest = 3.2f;
    /// <summary>How high over a stand's foot it looks.</summary>
    [Category("One stand"), Range(0, 2), Unit("m")] public float Middle = 0.58f;
    /// <summary>How steeply it looks down at a stand to begin with.</summary>
    [Category("One stand"), Range(-0.2, 1.4), Unit("°")] public float Climb = float.DegreesToRadians(12);
    /// <summary>How far it turns while the mouse goes a pixel.</summary>
    [Category("One stand"), Range(0.05, 1), Unit("°")] public float TurnPerPixel = float.DegreesToRadians(0.35f);
    /// <summary>How soon it is where it goes: how much of the way is left after a second is e to the minus this.</summary>
    [Range(1, 20)] public float Quickness = 6;

    private Entity _seen;
    private Transform3D _overview;
    private float _turn, _climb, _distance;

    protected override void OnStart()
    {
        // Where the scene has it, the whole gallery is seen.
        _overview = Entity.Get<Transform3D>().Value;
        See(default);
    }

    protected override void OnUpdate(float delta)
    {
        if (Input.Actions["overview"].JustPressed) See(_seen.IsAlive ? default : First);
        else if (Way() is { } way) See(_seen.IsAlive ? Next(way, _seen) : First);

        ref var camera = ref Entity.Get<Transform3D>().Value;
        var wanted = _overview;
        if (_seen.IsAlive)
        {
            if (Input.Mouse.IsDown(MouseButton.Left))
            {
                _turn -= Input.Mouse.Delta.X * TurnPerPixel;
                _climb = Math.Clamp(_climb + Input.Mouse.Delta.Y * TurnPerPixel, -0.2f, 1.4f);
            }
            _distance = Math.Clamp(_distance * MathF.Pow(0.9f, Input.Mouse.Wheel.Y), Nearest, Farthest);
            var turned = Quaternion.CreateFromYawPitchRoll(_turn, -_climb, 0);
            wanted.Rotation = turned;
            wanted.Position = Spot(_seen) + new Vector3(0, Middle, 0) + Vector3.Transform(Vector3.UnitZ, turned) * _distance;
        }
        var part = 1 - MathF.Exp(-Quickness * delta);
        camera.Position = Vector3.Lerp(camera.Position, wanted.Position, part);
        camera.Rotation = Quaternion.Slerp(camera.Rotation, wanted.Rotation, part);
    }

    private Vector3? Way()
    {
        var actions = Input.Actions;
        return actions["left"].JustPressed ? -Vector3.UnitX : actions["right"].JustPressed ? Vector3.UnitX :
            actions["up"].JustPressed ? -Vector3.UnitZ : actions["down"].JustPressed ? Vector3.UnitZ : null;
    }

    private static Vector3 Spot(Entity stand) => stand.Get<Transform3D>().Value.Position;

    /// <summary>The stand nearest to <paramref name="from"/> that lies in a way, or <paramref name="from"/> itself where none does.</summary>
    private Entity Next(Vector3 way, Entity from)
    {
        var (nearest, least) = (from, float.MaxValue);
        foreach (var stand in Stands.Children)
        {
            var to = Spot(stand) - Spot(from);
            to.Y = 0;
            // As far as it is, and farther the more it lies aside of the way.
            var along = Vector3.Dot(to, way);
            var far = to.Length() * 3 - along * 2;
            if (along > 0.1f && far < least) (nearest, least) = (stand, far);
        }
        return nearest;
    }

    private void See(Entity stand)
    {
        _seen = stand;
        (_turn, _climb, _distance) = (0, Climb, Distance);
        Say(stand.IsAlive ? stand.GetScript<Stand>() : null);
    }

    private void Say(Stand? stand)
    {
        Title.Entity.SetUiText(stand?.Title ?? Gallery);
        MadeOf.Entity.SetUiText(stand?.MadeOf ?? $"{Input.Actions["right"].Describe()}   See one after the other          {Input.Actions["overview"].Describe()}   Come back here");
        Source.Entity.SetUiText(stand?.Source ?? "");
    }
}
