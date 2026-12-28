namespace {{Namespace}};

using System.ComponentModel;
using Fluxion.Platform;
using Fluxion.Plugins.UI;

/// <summary>Shows all that is on show, or goes round one stand of it: from stand to stand by the actions left, right, up and
/// down, about it by dragging, and nearer by the wheel. Where the project has the actions look_left, look_right, look_up, look_down,
/// nearer and farther, a controller does that too.</summary>
public sealed class TourCamera : Script
{
    /// <summary>What the stands are below, in the scene's tree, however deep.</summary>
    public Entity Stands;
    /// <summary>The stand it goes to first.</summary>
    public Entity First;
    /// <summary>The words about the stand that is looked at.</summary>
    public Component<Label> Title, About, Source;
    /// <summary>What is said while all of it is seen.</summary>
    public string Overview = "";

    /// <summary>How far from a stand it goes.</summary>
    [Category("One stand"), Range(0.8, 20), Unit("m")] public float Distance = 2.1f;
    /// <summary>How near the wheel brings it, as a share of that.</summary>
    [Category("One stand"), Range(0.1, 1)] public float Nearest = 0.45f;
    /// <summary>How far away the wheel brings it, as a share of that.</summary>
    [Category("One stand"), Range(1, 4)] public float Farthest = 1.5f;
    /// <summary>How high over a stand's foot it looks.</summary>
    [Category("One stand"), Range(0, 5), Unit("m")] public float Middle = 0.58f;
    /// <summary>How steeply it looks down at a stand to begin with.</summary>
    [Category("One stand"), Range(-0.2, 1.4), Unit("°")] public float Climb = float.DegreesToRadians(12);
    /// <summary>How far round a stand it goes to either side; all the way round where this is half a turn.</summary>
    [Category("One stand"), Range(0.1, 3.142), Unit("°")] public float MostTurn = MathF.PI;
    /// <summary>How steeply it looks down at the most.</summary>
    [Category("One stand"), Range(0, 1.4), Unit("°")] public float MostClimb = 1.4f;
    /// <summary>How far it turns while the mouse goes a pixel.</summary>
    [Category("One stand"), Range(0.05, 1), Unit("°")] public float TurnPerPixel = float.DegreesToRadians(0.35f);
    /// <summary>How far it turns in a second while the actions for looking round are held.</summary>
    [Category("One stand"), Range(0.2, 6), Unit("°")] public float TurnPerSecond = float.DegreesToRadians(110);
    /// <summary>Two corners of the room, which it does not leave; where they are the same, it goes anywhere.</summary>
    [Category("Room"), Unit("m")] public Vector3 RoomFrom, RoomTo;
    /// <summary>How soon it is where it goes: how much of the way is left after a second is e to the minus this.</summary>
    [Range(1, 20)] public float Quickness = 6;

    private const float LowestClimb = -0.2f;
    // How much of the distance is left after a notch of the wheel, and how many of them a held action is.
    private const float LeftOfANotch = 0.9f, NotchesASecond = 10;

    private Transform3D _overview;
    private float _turn, _climb, _distance;
    private bool _isPulled;

    /// <summary>The stand it is at; none while all of them are seen.</summary>
    public Stand? Seen { get; private set; }

    protected override void OnStart()
    {
        // Where the scene has it, all of the stands are seen.
        _overview = Entity.Get<Transform3D>().Value;
        See(null);
    }

    protected override void OnUpdate(float delta)
    {
        if (Input.Actions["overview"].JustPressed) See(Seen is null ? First.GetScript<Stand>() : null);
        else if (Way() is { } way) See(Seen is null ? First.GetScript<Stand>() : Next(way, Seen));

        ref var camera = ref Entity.Get<Transform3D>().Value;
        var wanted = Seen is null ? _overview : PlaceAt(Seen, delta);
        var part = 1 - MathF.Exp(-Quickness * delta);
        camera.Position = Vector3.Lerp(camera.Position, wanted.Position, part);
        camera.Rotation = Quaternion.Slerp(camera.Rotation, wanted.Rotation, part);
    }

    protected override void OnUnhandledInput(InputEvent input)
    {
        // Only a press that the interface did not have: one on a slider does not pull the picture round.
        if (input is MouseButtonEvent { Button: MouseButton.Left } press) _isPulled = press.Pressed;
    }

    /// <summary>Where it looks at a stand from, after what the player did in this frame.</summary>
    private Transform3D PlaceAt(Stand stand, float delta)
    {
        _isPulled &= Input.Mouse.IsDown(MouseButton.Left);
        var pulled = _isPulled ? Input.Mouse.Delta * TurnPerPixel : default;
        var usual = DistanceOf(stand);
        var middle = stand.Entity.WorldPosition + Vector3.UnitY * (stand.Middle > 0 ? stand.Middle : Middle);
        var turn = _turn - pulled.X + (Held("look_left") - Held("look_right")) * TurnPerSecond * delta;
        var climb = _climb + pulled.Y + (Held("look_up") - Held("look_down")) * TurnPerSecond * delta;
        // First round, and then up or down: at a wall it goes on along it.
        TurnTo(MostTurn < MathF.PI ? Math.Clamp(turn, -MostTurn, MostTurn) : turn, _climb, middle, usual * Nearest);
        TurnTo(_turn, Math.Clamp(climb, LowestClimb, MostClimb), middle, usual * Nearest);
        var notches = Input.Mouse.Wheel.Y + (Held("nearer") - Held("farther")) * NotchesASecond * delta;
        _distance = Math.Clamp(_distance * MathF.Pow(LeftOfANotch, notches), usual * Nearest, usual * Farthest);

        var place = _overview;
        place.Rotation = Turned(_turn, _climb);
        var back = Vector3.Transform(Vector3.UnitZ, place.Rotation);
        place.Position = middle + back * MathF.Min(_distance, UpToTheWall(middle, back));
        return place;
    }

    private static Quaternion Turned(float turn, float climb) => Quaternion.CreateFromYawPitchRoll(turn, -climb, 0);

    /// <summary>Turns there, but not to where a wall would push it nearer to the stand than <paramref name="least"/>, and so into it.</summary>
    private void TurnTo(float turn, float climb, Vector3 middle, float least)
    {
        var (now, then) = (Room(_turn, _climb), Room(turn, climb));
        if (then >= least || then >= now) (_turn, _climb) = (turn, climb);

        float Room(float round, float up) => UpToTheWall(middle, Vector3.Transform(Vector3.UnitZ, Turned(round, up)));
    }

    private float Held(string action) => Input.Actions.Find(action)?.Strength ?? 0;

    /// <summary>How far one can go from a place in the room until its wall.</summary>
    private float UpToTheWall(Vector3 from, Vector3 along)
    {
        var far = float.MaxValue;
        if (RoomFrom == RoomTo) return far;
        for (var axis = 0; axis < 3; axis++)
            if (along[axis] != 0) far = MathF.Min(far, ((along[axis] < 0 ? RoomFrom : RoomTo)[axis] - from[axis]) / along[axis]);
        return MathF.Max(far, 0);
    }

    private Vector3? Way()
    {
        var actions = Input.Actions;
        return actions["left"].JustPressed ? -Vector3.UnitX : actions["right"].JustPressed ? Vector3.UnitX :
            actions["up"].JustPressed ? -Vector3.UnitZ : actions["down"].JustPressed ? Vector3.UnitZ : null;
    }

    private float DistanceOf(Stand stand) => stand.Distance > 0 ? stand.Distance : Distance;

    /// <summary>The stand nearest to <paramref name="from"/> that lies in a way, or <paramref name="from"/> itself where none does.</summary>
    private Stand Next(Vector3 way, Stand from)
    {
        var (nearest, least) = (from, float.MaxValue);
        foreach (var stand in StandsBelow(Stands))
        {
            var to = stand.Entity.WorldPosition - from.Entity.WorldPosition;
            to.Y = 0;
            // As far as it is, and farther the more it lies aside of the way.
            var along = Vector3.Dot(to, way);
            var far = to.Length() * 3 - along * 2;
            if (along > 0.1f && far < least) (nearest, least) = (stand, far);
        }
        return nearest;
    }

    private static IEnumerable<Stand> StandsBelow(Entity entity)
    {
        foreach (var child in entity.Children)
        {
            if (child.GetScript<Stand>() is { } stand) yield return stand;
            foreach (var below in StandsBelow(child)) yield return below;
        }
    }

    /// <summary>Goes to a stand, or to where all of them are seen.</summary>
    public void See(Stand? stand)
    {
        if (Seen is not null) Seen.IsSeen = false;
        if (stand is not null) stand.IsSeen = true;
        Seen = stand;
        (_turn, _climb, _distance) = (0, stand is { Climb: > 0 } ? stand.Climb : Climb, stand is null ? Distance : DistanceOf(stand));
        Tell(stand);
    }

    /// <summary>Has the words speak of a stand, or of all of them.</summary>
    public void Tell(Stand? stand)
    {
        Title.Entity.SetUiText(stand?.Title ?? Overview);
        About.Entity.SetUiText(stand?.About ?? $"{Key("left")}, {Key("right")}, {Key("up")}, {Key("down")}   From one to the next          {Key("overview")}   Back to this view");
        Source.Entity.SetUiText(stand?.Source ?? "");

        string Key(string action) => Input.Actions[action].Describe();
    }
}
