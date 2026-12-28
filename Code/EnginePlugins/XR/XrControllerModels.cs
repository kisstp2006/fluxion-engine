// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.XR;

/// <summary>Draws a controller of the engine's own where an <see cref="XrController3D"/> beside it is held, its trigger,
/// grip, stick and buttons moving with the player's fingers, while the headset tracks the hand; and the bare hand, where the
/// headset sees one that holds none. The controller's
/// <see cref="XrController3D.Pose"/> is to be <see cref="XrHandPose.Grip"/>.</summary>
[Component(Name = "XrControllerModel3D", SnakeCaseFields = true)]
public struct XrControllerModel3D
{
    /// <summary>The layers it is drawn on, for cameras to leave out.</summary>
    [SavedAs("layers"), LayersOf(Core.Project.LayerKind.Render3D)] public uint RenderLayers = 1;
    /// <summary>A mesh of the game's own held in the hand in place of the engine's controller, in the same space: its handle along z, the
    /// thumb's end at -z, the back of the hand's side at +y. Nothing on it moves with the fingers.</summary>
    public Handle<Mesh3D> Mesh;
    /// <summary>What a bare hand is made of; none for the engine's grey.</summary>
    public Handle<Material> HandMaterial;

    public XrControllerModel3D() { }
}

/// <summary>A moving part of a controller's model.</summary>
[Component(Name = "XrControllerPart3D", SnakeCaseFields = true)]
internal struct XrControllerPart3D
{
    public XrControllerPart Part;
}

internal enum XrControllerPart : byte { Body, Trigger, Grip, Stick, Primary, Secondary }

/// <summary>
/// The controller's meshes, made once and shared by both hands: a tapered handle, a round head with a stick and two buttons,
/// a trigger, a grip and the ring the headset finds it by. Lengths are in metres, in the space OpenXR gives a held
/// controller: the handle along z, the thumb's end at -z, the back of the hand's side at +y.
/// </summary>
internal sealed class XrControllerMeshes
{
    /// <summary>Where the trigger and the grip are from the middle of the hand, and the stick and the buttons on the head's
    /// face, across and up.</summary>
    private static readonly Vector3 TriggerPlace = new(0, -0.021f, -0.030f);
    private const float GripUp = -0.004f, GripBack = 0.012f;
    private static readonly Vector2 StickPlace = new(-0.009f, 0.004f), PrimaryPlace = new(0.009f, -0.007f), SecondaryPlace = new(0.012f, 0.005f);
    /// <summary>A little blue in the greys, as plastic has.</summary>
    private const float Coolness = 1.04f;
    private const float HandleRadius = 0.0165f, HandleTaper = 0.0135f, HandleTop = -0.028f, HandleEnd = 0.075f;
    private const float HeadRadius = 0.0235f, HeadHeight = 0.012f, HeadEdge = 0.003f;
    private const float RingRadius = 0.046f, RingTube = 0.0042f;
    private const float StickRadius = 0.0075f, StickNeck = 0.004f, StickHeight = 0.009f;
    private const float ButtonRadius = 0.0048f, ButtonHeight = 0.004f;
    private const int Segments = 32, SmallSegments = 20;
    private static readonly Vector3 TriggerSize = new(0.013f, 0.012f, 0.020f), GripSize = new(0.012f, 0.008f, 0.026f);

    /// <summary>The head's face leans back toward the thumb.</summary>
    private static readonly Quaternion FaceLean = Quaternion.CreateFromAxisAngle(Vector3.UnitX, float.DegreesToRadians(-62));
    private static readonly Vector3 HeadMiddle = new(0, 0.004f, -0.036f), RingMiddle = new(0, -0.006f, -0.058f);

    /// <summary>How far each part moves: the trigger turns, the grip and the buttons sink, the stick leans.</summary>
    private const float TriggerTurn = 0.35f, GripSinks = 0.003f, ButtonSinks = 0.0015f, StickLeans = 0.35f;

    private readonly Handle<Mesh3D>[] _meshes;

    public XrControllerMeshes(ResourceManager resources)
    {
        Handle<Material> Surface(string name, float grey, float roughness)
        {
            name = $"xr controller {name}";
            return resources.Add(name, new Material { Name = name, Color = new Vector4(grey, grey, grey * Coolness, 1), Roughness = roughness });
        }

        var (shell, soft, light) = (Surface("shell", 0.045f, 0.45f), Surface("grip", 0.02f, 0.8f), Surface("button", 0.32f, 0.4f));
        // A lathe's axis is y; the handle's is z, its top at the thumb.
        var alongHandle = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2);
        var length = HandleEnd - HandleTop;
        var body = Mesh3D.Joined(
            (Mesh3D.Lathe([new(0, 0), new(HandleTaper * 0.7f, 0.001f), new(HandleTaper, 0.006f), new(HandleRadius, length * 0.7f), new(HandleRadius, length), new(0, length)],
                          Segments, material: soft), new Transform3D { Position = new Vector3(0, 0, HandleEnd), Rotation = alongHandle }),
            (Rounded(HeadRadius, HeadHeight, HeadEdge, Segments, shell), new Transform3D { Position = HeadMiddle, Rotation = FaceLean }),
            (Mesh3D.Torus(RingRadius, RingTube, material: shell), new Transform3D { Position = RingMiddle, Rotation = FaceLean }));
        var stick = Mesh3D.Lathe([new(StickNeck, 0), new(StickNeck, StickHeight * 0.6f), new(StickRadius, StickHeight * 0.75f), new(StickRadius, StickHeight), new(StickRadius * 0.6f, StickHeight * 0.9f), new(0, StickHeight * 0.85f)],
                                 SmallSegments, material: soft);
        var button = Rounded(ButtonRadius, ButtonHeight, ButtonHeight / 4, SmallSegments, light);
        Mesh3D[] parts = [body, Mesh3D.Box(TriggerSize, shell), Mesh3D.Box(GripSize, shell), stick, button, button];
        _meshes = [.. parts.Select((mesh, part) => resources.Add($"xr controller {(XrControllerPart)part}", mesh))];
    }

    /// <summary>A flat disc whose rims are cut off.</summary>
    private static Mesh3D Rounded(float radius, float height, float edge, int segments, Handle<Material> material)
    {
        var half = height / 2;
        return Mesh3D.Lathe([new(0, -half), new(radius - edge, -half), new(radius, edge - half), new(radius, half - edge), new(radius - edge, half), new(0, half)],
                            segments, crease: MathF.PI / 3, material: material);
    }

    public Handle<Mesh3D> this[XrControllerPart part] => _meshes[(int)part];

    /// <summary>Where a part is on the controller with the player's fingers where <paramref name="hand"/> says. The left
    /// controller is the right one mirrored.</summary>
    public static Transform3D PlaceOf(XrControllerPart part, XrHand side, in XrHandInput hand)
    {
        var outward = side == XrHand.Left ? -1 : 1;
        Transform3D OnFace(Vector2 at, float sunk, Quaternion lean) => new()
        {
            Position = HeadMiddle + Vector3.Transform(new Vector3(at.X * outward, HeadHeight / 2 - sunk, -at.Y), FaceLean), Rotation = FaceLean * lean,
        };
        return part switch
        {
            XrControllerPart.Trigger => new() { Position = TriggerPlace, Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, TriggerTurn * hand.Trigger) },
            XrControllerPart.Grip => Transform3D.At(-outward * (HandleRadius - GripSinks * hand.Squeeze), GripUp, GripBack),
            XrControllerPart.Stick => OnFace(StickPlace, 0, Quaternion.CreateFromYawPitchRoll(0, -hand.Stick.Y * StickLeans, -hand.Stick.X * StickLeans)),
            XrControllerPart.Primary => OnFace(PrimaryPlace, hand.Primary ? ButtonSinks : 0, Quaternion.Identity),
            XrControllerPart.Secondary => OnFace(SecondaryPlace, hand.Secondary ? ButtonSinks : 0, Quaternion.Identity),
            _ => new(),
        };
    }
}

/// <summary>Gives each <see cref="XrControllerModel3D"/> its parts, and moves them with the player's fingers.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
internal sealed class DrawXrControllers(ResourceManager resources) : GameSystem
{
    private readonly List<(Entity Controller, uint Layers)> _bare = [];
    private XrTracking3D _tracking = null!;
    private XrControllerMeshes? _made;

    private XrControllerMeshes Meshes => _made ??= new XrControllerMeshes(resources);

    protected override void OnAdded() => _tracking = World.ModuleOrAdd<XrTracking3D>();

    protected override void Update()
    {
        foreach (var chunk in World.Entities.Query<XrControllerModel3D, XrController3D>())
            for (var row = 0; row < chunk.Length; row++)
            {
                var controller = World.EntityOf(chunk.Entities[row]);
                if (!HasParts<XrControllerPart3D>(controller)) _bare.Add((controller, chunk.Column<XrControllerModel3D>(0)[row].RenderLayers));
            }
        foreach (var (controller, layers) in _bare)
        {
            RemoveOldParts(controller);
            AddParts(controller, layers);
        }
        _bare.Clear();

        foreach (var chunk in World.Entities.Query<XrControllerPart3D, Transform3D, MeshInstance3D>())
        {
            var parts = chunk.Column<XrControllerPart3D>(0);
            var places = chunk.Column<Transform3D>(1);
            var meshes = chunk.Column<MeshInstance3D>(2);
            for (var row = 0; row < parts.Length; row++)
            {
                var held = World.EntityOf(chunk.Entities[row]).Parent;
                if (!held.TryGet<XrController3D>(out var controller)) continue;
                var own = held.TryGet<XrControllerModel3D>(out var model) ? model.Value.Mesh : default;
                var isBody = parts[row].Part == XrControllerPart.Body;
                if (isBody) meshes[row].Mesh = own.IsNone ? Meshes[XrControllerPart.Body] : own;
                var hand = controller.Value.Hand;
                meshes[row].Visible = controller.Value.Tracked && !_tracking.Hand(hand).Bare && (isBody || own.IsNone);
                places[row] = XrControllerMeshes.PlaceOf(parts[row].Part, hand, _tracking.Hand(hand));
            }
        }
    }

    /// <summary>Whether a controller has its parts of a kind. Those that it was read with, from a scene of an older version which
    /// saved them, are not counted: they have no meshes.</summary>
    internal static bool HasParts<TPart>(Entity controller) where TPart : unmanaged
    {
        foreach (var child in controller.Children)
            if (child.Has<TPart>()) return !child.IsSaved;
        return false;
    }

    /// <summary>Takes away the parts that such a controller was read with, those of its bare hand too, whether or not the hand is bare now.</summary>
    private static void RemoveOldParts(Entity controller)
    {
        foreach (var child in controller.Children)
            if (child.Has<XrControllerPart3D>() || child.Has<XrHandPart3D>()) child.Despawn();
    }

    private void AddParts(Entity controller, uint layers)
    {
        for (var part = XrControllerPart.Body; part <= XrControllerPart.Secondary; part++)
        {
            var mesh = MeshInstance3D.Of(Meshes[part]) with { RenderLayers = layers, GiMode = GiMode3D.Off, Visible = false };
            var made = World.Spawn(new Transform3D(), new XrControllerPart3D { Part = part }, mesh);
            made.IsSaved = false;
            made.SetParent(controller);
        }
    }
}
