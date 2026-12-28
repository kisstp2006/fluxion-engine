// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.XRInteraction;

/// <summary>Shows where a teleport is aimed: beads along its arc and a ring where it lands, in one colour where the player
/// can stand and in another where they cannot.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineFirst)]
internal sealed class DrawTeleport3D(ResourceManager resources) : GameSystem
{
    private const int Beads = 32;
    private const float BeadRadius = 0.012f, RingRadius = 0.28f, RingTube = 0.014f, RingLift = 0.02f;
    /// <summary>Few triangles are enough for a bead this small.</summary>
    private const int BeadSegments = 10, BeadRings = 6;

    private readonly Entity[] _beads = new Entity[Beads];
    private Entity _ring;
    private TeleportAim3D _aim = null!;
    private Material _can = null!, _cannot = null!;
    private Material3D _landing, _blocked;
    private bool _shown;

    protected override void OnAdded() => _aim = World.ModuleOrAdd<TeleportAim3D>();

    protected override void Update()
    {
        var shown = _aim.Aiming && _aim.IsShown;
        if (!shown && !_shown) return;
        if (!_ring.IsAlive) Make();
        _shown = shown;
        (_can.Color, _cannot.Color) = (_aim.ArcColor.Linear, _aim.BlockedColor.Linear);
        var material = _aim.CanLand ? _landing : _blocked;
        for (var bead = 0; bead < Beads; bead++) Show(_beads[bead], _shown, material, Transform3D.At(_shown ? Along((bead + 1f) / (Beads + 1)) : default));
        Show(_ring, _shown && _aim.CanLand, material, new Transform3D
        {
            Position = _aim.Target + _aim.Floor * RingLift, Rotation = Upright(_aim.Floor),
        });
    }

    private static void Show(Entity entity, bool shown, Material3D material, Transform3D place)
    {
        entity.Get<MeshInstance3D>().Value.Visible = shown;
        if (!shown) return;
        entity.Get<Material3D>().Value = material;
        entity.Get<Transform3D>().Value = place;
    }

    /// <summary>The point a share of the way along the arc, by its points, which are as far apart in time.</summary>
    private Vector3 Along(float share)
    {
        var arc = _aim.Arc;
        var at = share * (arc.Length - 1);
        var point = Math.Min((int)at, arc.Length - 2);
        return arc.Length < 2 ? arc[0] : Vector3.Lerp(arc[point], arc[point + 1], at - point);
    }

    /// <summary>The turn that stands y along <paramref name="up"/>.</summary>
    private static Quaternion Upright(Vector3 up)
    {
        var axis = Vector3.Cross(Vector3.UnitY, up);
        // A floor that faces straight up needs none.
        return axis.LengthSquared() < 1e-8f ? Quaternion.Identity
            : Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.Acos(Math.Clamp(up.Y, -1, 1)));
    }

    private void Make()
    {
        Handle<Material> Glow(string name, out Material made) => resources.Add(name, made = new Material { Name = name, Unlit = true });
        var (can, cannot) = (Glow("teleport can land", out _can), Glow("teleport cannot land", out _cannot));
        (_landing, _blocked) = (Material3D.Of(can), Material3D.Of(cannot));
        var bead = resources.Add("teleport bead", Mesh3D.Sphere(BeadRadius, BeadSegments, BeadRings, can));
        var ring = resources.Add("teleport ring", Mesh3D.Torus(RingRadius, RingTube, material: can));
        Entity Hidden(Handle<Mesh3D> mesh)
        {
            var shown = World.Spawn(new Transform3D(), MeshInstance3D.Of(mesh) with { Visible = false, CastShadow = false, GiMode = GiMode3D.Off }, _landing);
            shown.IsSaved = false;
            return shown;
        }
        for (var at = 0; at < Beads; at++) _beads[at] = Hidden(bead);
        _ring = Hidden(ring);
    }
}
