// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer3D;
using Fluxion.Xr;

namespace Fluxion.Plugins.XR;

/// <summary>A part of a bare hand's model: a ball at a joint, or, with another joint in <see cref="To"/>, the limb between
/// the two; at the palm's joint, the palm.</summary>
[Component(Name = "XrHandPart3D", SnakeCaseFields = true)]
internal struct XrHandPart3D
{
    public HandJoint From, To;
}

/// <summary>Draws the player's bare hands where an <see cref="XrControllerModel3D"/> would draw a controller, while the
/// headset sees the hand and nothing else draws it: a ball at each joint as thick as the finger is there, and the limbs
/// between them.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
[RunAfter(typeof(DrawXrControllers))]
internal sealed class DrawXrHands(ResourceManager resources) : GameSystem
{
    private const int Segments = 20, Rings = 10;
    private const float SkinGrey = 0.42f, SkinRoughness = 0.65f;
    /// <summary>How thick the palm is beside its joint's radius, and how far from the wrist to the fingers' roots it goes.</summary>
    private const float PalmThickness = 0.9f, PalmLength = 0.55f;

    private readonly List<(Entity Controller, uint Layers)> _without = [];
    private XrTracking3D _tracking = null!;
    private Handle<Mesh3D> _ball, _limb;
    private Handle<Material> _skin;

    protected override void OnAdded() => _tracking = World.ModuleOrAdd<XrTracking3D>();

    protected override void Update()
    {
        foreach (var chunk in World.Entities.Query<XrControllerModel3D, XrController3D>())
            for (var row = 0; row < chunk.Length; row++)
            {
                var controller = World.EntityOf(chunk.Entities[row]);
                if (_tracking.Hand(chunk.Column<XrController3D>(1)[row].Hand).Bare && !HasParts(controller))
                    _without.Add((controller, chunk.Column<XrControllerModel3D>(0)[row].RenderLayers));
            }
        foreach (var (controller, layers) in _without) AddParts(controller, layers);
        _without.Clear();

        foreach (var chunk in World.Entities.Query<XrHandPart3D, Transform3D, MeshInstance3D, Material3D>())
        {
            var parts = chunk.Column<XrHandPart3D>(0);
            var places = chunk.Column<Transform3D>(1);
            var meshes = chunk.Column<MeshInstance3D>(2);
            var materials = chunk.Column<Material3D>(3);
            for (var row = 0; row < parts.Length; row++)
            {
                var controller = World.EntityOf(chunk.Entities[row]).Parent;
                if (!controller.TryGet<XrController3D>(out var held)) continue;
                var joints = _tracking.Joints(held.Value.Hand);
                meshes[row].Visible = _tracking.Hand(held.Value.Hand).Bare && !_tracking.HandsDrawn && !joints.IsEmpty;
                if (!meshes[row].Visible) continue;
                places[row] = Within(controller.Get<Transform3D>().Value, PlaceOf(parts[row], joints));
                materials[row].Material = controller.TryGet<XrControllerModel3D>(out var model) && !model.Value.HandMaterial.IsNone ? model.Value.HandMaterial : _skin;
            }
        }
    }

    /// <summary>Where a part is in the play space: its ball or its limb, both a metre in radius and in length, as big as the
    /// hand has it.</summary>
    private static Transform3D PlaceOf(XrHandPart3D part, ReadOnlySpan<HandJointPlace> joints)
    {
        ref readonly var from = ref joints[(int)part.From];
        if (part.From == HandJoint.Palm)
        {
            var across = Vector3.Distance(joints[(int)HandJoint.IndexProximal].Pose.Position, joints[(int)HandJoint.LittleProximal].Pose.Position) / 2;
            var along = Vector3.Distance(joints[(int)HandJoint.Wrist].Pose.Position, joints[(int)HandJoint.MiddleProximal].Pose.Position) * PalmLength;
            return new Transform3D { Position = from.Pose.Position, Rotation = from.Pose.Orientation, Scale = new Vector3(across + from.Radius / 2, from.Radius * PalmThickness, along) };
        }
        if (part.From == part.To) return new Transform3D { Position = from.Pose.Position, Rotation = from.Pose.Orientation, Scale = new Vector3(from.Radius) };
        ref readonly var to = ref joints[(int)part.To];
        var way = to.Pose.Position - from.Pose.Position;
        var radius = MathF.Min(from.Radius, to.Radius);
        // The limb's length is its y: a turn that looks along the way, its y laid down to it.
        return new Transform3D
        {
            Position = (from.Pose.Position + to.Pose.Position) / 2, Scale = new Vector3(radius, way.Length(), radius),
            Rotation = Turning.Facing(way) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2),
        };
    }

    /// <summary>A place in the play space as a child of a controller there has it.</summary>
    private static Transform3D Within(in Transform3D controller, in Transform3D place)
    {
        var back = Quaternion.Conjugate(controller.Rotation);
        return place with { Position = Vector3.Transform(place.Position - controller.Position, back), Rotation = Quaternion.Normalize(back * place.Rotation) };
    }

    private static bool HasParts(Entity controller)
    {
        foreach (var child in controller.Children)
            if (child.Has<XrHandPart3D>()) return true;
        return false;
    }

    private void AddParts(Entity controller, uint layers)
    {
        if (_ball.IsNone)
        {
            const string name = "xr hand";
            _skin = resources.Add(name, new Material { Name = name, Color = new Vector4(SkinGrey, SkinGrey, SkinGrey, 1), Roughness = SkinRoughness });
            _ball = resources.Add($"{name} ball", Mesh3D.Sphere(1, Segments, Rings, _skin));
            _limb = resources.Add($"{name} limb", Mesh3D.Cylinder(1, 1, Segments, _skin));
        }
        for (var joint = HandJoint.Palm; joint <= HandJoint.LittleTip; joint++)
        {
            Add(joint, joint, _ball);
            // The fingers start at the wrist; each other joint hangs from the one before it.
            if (joint > HandJoint.Wrist) Add(StartsFinger(joint) ? HandJoint.Wrist : joint - 1, joint, _limb);
        }

        void Add(HandJoint from, HandJoint to, Handle<Mesh3D> mesh) =>
            World.Spawn(new Transform3D(), new XrHandPart3D { From = from, To = to }, MeshInstance3D.Of(mesh) with { RenderLayers = layers, GiMode = GiMode3D.Off, Visible = false }, Material3D.Of(_skin))
                 .SetParent(controller);
    }

    private static bool StartsFinger(HandJoint joint) => joint is HandJoint.ThumbMetacarpal or HandJoint.IndexMetacarpal or HandJoint.MiddleMetacarpal
        or HandJoint.RingMetacarpal or HandJoint.LittleMetacarpal;
}
