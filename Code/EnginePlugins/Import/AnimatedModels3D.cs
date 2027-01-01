// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Animation.Animators;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.Import;

/// <summary>How a model's skin bends its meshes by its skeleton's pose: the skeleton's bone for each of the skin's
/// joints (none for a joint it has not), and each joint's inverse bind.</summary>
public sealed class SkinBinding(int[] bones, Matrix4x4[] inverseBinds)
{
    public ReadOnlySpan<int> Bones => bones;
    public ReadOnlySpan<Matrix4x4> InverseBinds => inverseBinds;
    /// <summary>About where all that the skeleton bends is.</summary>
    internal BodyShape? Body { get; init; }
}

/// <summary>A model's mesh bent by a skeleton: how its skin binds it, and the entity whose <see cref="Skeleton3D"/>
/// poses it.</summary>
[Component(Name = "ModelSkin3D", SnakeCaseFields = true)]
public struct ModelSkin3D
{
    public Handle<SkinBinding> Skin;
    public EntityId Skeleton;
}

/// <summary>The sphere around a model's meshes as they stand at rest, in its root's space: what tells an animator on
/// the root whether the model was on screen.</summary>
[Component(Name = "ModelBounds3D", SnakeCaseFields = true)]
public struct ModelBounds3D
{
    [Result] public Vector3 Middle;
    [Result] public float Radius;
    /// <summary>How many times the sphere its animations are taken to reach: within that it counts as on screen.</summary>
    [Usual(1, 10)] public float CullMargin = UsualCullMargin;

    internal const float UsualCullMargin = 1.5f;

    public ModelBounds3D() { }
}

/// <summary>A model's meshes, pictures and materials for the 3D renderer kept beside its other parts, with how its
/// skins bind and the sphere around it.</summary>
internal static class ModelDrawings
{
    private const string SkinPart = "skin";

    public static void Keep(ModelResource model, ModelDrawing3D drawing, ResourceManager resources, string prefix)
    {
        var given = new Handle<Material>[model.GivenMaterials.Length];
        for (var material = 0; material < given.Length; material++)
        {
            if (model.GivenMaterials[material] is not { Path: { } path, Read: { } read }) continue;
            given[material] = resources.Load<Material>(path, read);
            if (resources.ErrorOf(given[material]) is { } problem) Log.Warning($"{prefix}: A material from the import settings could not be loaded. A default material is used: {problem}");
        }
        model.DrawnMeshes = drawing.Keep(model.Model, resources, prefix, given);
        model.GivenMaterials = [];
        model.Drawing = null;
        var rig = model.Rig;
        var nodes = rig.Nodes;
        var imported = model.Model;
        var bindings = new Handle<SkinBinding>[imported.Skins.Count];
        for (var skin = 0; skin < bindings.Length; skin++)
        {
            var skeleton = rig.Skeletons[rig.SkeletonOfSkin[skin]];
            if (skeleton.Handle.IsNone) continue;
            bindings[skin] = resources.Add(prefix + ModelResource.PartName(SkinPart, skin),
                new SkinBinding(rig.BonesOf(imported, skin), imported.Skins[skin].InverseBinds.ToArray()) { Body = skeleton.Body });
        }
        model.SkinBindings = bindings;
        var around = new Vector4(0, 0, 0, -1);
        for (var node = 0; node < imported.Nodes.Count; node++)
        {
            var mesh = imported.Nodes[node].Mesh;
            if (mesh < 0 || mesh >= drawing.Meshes.Count) continue;
            var bounds = drawing.Meshes[mesh].Bounds;
            var rest = nodes.Rests[node];
            var middle = Vector3.Transform(new Vector3(bounds.X, bounds.Y, bounds.Z), rest.ToMatrix());
            around = Around(around, new Vector4(middle, bounds.W * MathF.Max(MathF.Abs(rest.Scale.X), MathF.Max(MathF.Abs(rest.Scale.Y), MathF.Abs(rest.Scale.Z)))));
        }
        model.Bounds = around.W < 0 ? Vector4.Zero : around;
    }

    /// <summary>The smallest sphere around two, a radius below nought being none.</summary>
    private static Vector4 Around(Vector4 first, Vector4 second)
    {
        if (first.W < 0) return second;
        var (firstMiddle, secondMiddle) = (new Vector3(first.X, first.Y, first.Z), new Vector3(second.X, second.Y, second.Z));
        var apart = Vector3.Distance(firstMiddle, secondMiddle);
        if (apart + second.W <= first.W) return first;
        if (apart + first.W <= second.W) return second;
        var radius = (apart + first.W + second.W) / 2;
        var middle = firstMiddle + (secondMiddle - firstMiddle) * ((radius - first.W) / apart);
        return new Vector4(middle, radius);
    }
}

/// <summary>A world's posed models handed to the 3D renderer once a frame, after the last poses: each skinned mesh's
/// bones where its skeleton's pose moved or it moved from its skeleton, each morphed mesh's weights where they changed,
/// and where its body is; and each animator told whether its model was on screen in the last frame drawn, and where that
/// was seen from.</summary>
public sealed class AnimatedModels3D : WorldModule
{
    private const int FrustumPlanes = 6;
    private const int FirstEntities = 64;

    private struct Handed
    {
        public EntityId Owner;
        public int Revision;
        public Matrix4x4 Relative;
        /// <summary>How the skin bound it: another once its model was read again.</summary>
        public SkinBinding? Binding;
    }

    private readonly Vector4[] _planes = new Vector4[FrustumPlanes];
    private Handed[] _handed = new Handed[FirstEntities];
    private readonly HashSet<EntityId> _told = [];
    private Deformations3D _deformations = null!;
    private Bodies3D _bodies = null!;
    private SkeletonPoses _poses = null!;
    private Transforms3D _transforms = null!;
    private ushort _transformId, _skeletonId;

    /// <summary>What a skin's binding and a mesh are found through: given by the Import plugin's service as the world is
    /// made, with the 3D renderer on; none hands nothing over.</summary>
    public ResourceManager? Resources { get; set; }

    protected override void Initialize()
    {
        _deformations = World.ModuleOrAdd<Deformations3D>();
        _bodies = World.ModuleOrAdd<Bodies3D>();
        _poses = World.ModuleOrAdd<SkeletonPoses>();
        _transforms = World.ModuleOrAdd<Transforms3D>();
        _transformId = World.Entities.Id<Transform3D>();
        _skeletonId = World.Entities.Id<Skeleton3D>();
        _deformations.Asked += HandNow;
    }

    public void Update()
    {
        if (Resources is not { } resources) return;
        Bend(resources);
        Morph(resources);
        TellBodies(resources);
        Show();
    }

    /// <summary>What is posed now, though no frame went by.</summary>
    private void HandNow()
    {
        if (Resources is not { } resources) return;
        _poses.Update();
        Bend(resources);
        Morph(resources);
    }

    /// <summary>Each joint's matrix in the mesh's own space: its inverse bind, its bone in its skeleton's space, and that
    /// space in the mesh's, so the mesh's own place, which a skin leaves out, is undone.</summary>
    private void Bend(ResourceManager resources)
    {
        var alpha = World.Time.Alpha;
        foreach (var chunk in World.Entities.Query<ModelSkin3D, Transform3D>())
        {
            var skins = chunk.Column<ModelSkin3D>(0);
            var locals = chunk.Column<Transform3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < entities.Length; row++)
            {
                ref readonly var skin = ref skins[row];
                if (_poses.Of(skin.Skeleton) is not { } pose || resources.Get(skin.Skin) is not { } binding) continue;
                ref var skeletonLocal = ref World.Entities.Find<Transform3D>(skin.Skeleton, _transformId);
                if (Unsafe.IsNullRef(ref skeletonLocal) || !_transforms.TryResolve(skin.Skeleton, skeletonLocal, alpha, out var skeletonPlaced)
                    || !_transforms.TryResolve(entities[row], locals[row], alpha, out var placed) || !Matrix4x4.Invert(placed.Matrix, out var fromWorld)) continue;
                var relative = skeletonPlaced.Matrix * fromWorld;
                ref var handed = ref HandedTo(entities[row]);
                if (handed.Revision == pose.Revision && handed.Relative == relative && handed.Binding == binding) continue;
                var globals = pose.Globals;
                var joints = binding.Bones;
                var inverseBinds = binding.InverseBinds;
                var bones = _deformations.Bones(entities[row], joints.Length);
                for (var joint = 0; joint < bones.Length; joint++)
                    bones[joint] = inverseBinds[joint] * ((uint)joints[joint] < (uint)globals.Length ? globals[joints[joint]] : Matrix4x4.Identity) * relative;
                (handed.Revision, handed.Relative, handed.Binding) = (pose.Revision, relative, binding);
            }
        }
    }

    /// <summary>Where the body of each figure is that has a mesh to be seen, once for all of its meshes.</summary>
    private void TellBodies(ResourceManager resources)
    {
        _bodies.Begin();
        _told.Clear();
        var alpha = World.Time.Alpha;
        foreach (var chunk in World.Entities.Query<ModelSkin3D, MeshInstance3D>())
        {
            var skins = chunk.Column<ModelSkin3D>(0);
            var drawn = chunk.Column<MeshInstance3D>(1);
            for (var row = 0; row < skins.Length; row++)
            {
                var figure = skins[row].Skeleton;
                if (!drawn[row].Visible || resources.Get(skins[row].Skin)?.Body is not { } body || !_told.Add(figure) || _poses.Of(figure) is not { } pose) continue;
                ref var skeleton = ref World.Entities.Find<Skeleton3D>(figure, _skeletonId);
                ref var local = ref World.Entities.Find<Transform3D>(figure, _transformId);
                if (Unsafe.IsNullRef(ref skeleton) || !skeleton.AmbientShadow || Unsafe.IsNullRef(ref local)) continue;
                if (_transforms.TryResolve(figure, local, alpha, out var placed)) body.Tell(_bodies, pose.Globals, placed.Matrix);
            }
        }
    }

    private void Morph(ResourceManager resources)
    {
        foreach (var chunk in World.Entities.Query<MorphWeights3D, MeshInstance3D>())
        {
            var weights = chunk.Column<MorphWeights3D>(0);
            var instances = chunk.Column<MeshInstance3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < entities.Length; row++)
            {
                if (resources.Get(instances[row].Mesh) is not { MorphCount: > 0 } mesh) continue;
                ReadOnlySpan<float> all = weights[row].Weights;
                _deformations.SetMorphWeights(entities[row], all[..Math.Min(mesh.MorphCount, MorphWeights3D.MaxMorphs)]);
            }
        }
    }

    /// <summary>Each animator on a model's root on screen when the sphere its model reaches in was inside what the
    /// camera saw, and the animators' viewer where it saw from.</summary>
    private void Show()
    {
        if (!World.TryGetModule<Scene3D>(out var scene) || scene.Seen is not { } seen || !World.TryGetModule<AnimatorWorld>(out var animators)) return;
        animators.Viewer = seen.Eye;
        CameraView3D.Planes(seen.PlainViewProjection, _planes);
        var alpha = World.Time.Alpha;
        foreach (var chunk in World.Entities.Query<Animator, ModelBounds3D, Transform3D>())
        {
            var shown = chunk.Column<Animator>(0);
            var bounds = chunk.Column<ModelBounds3D>(1);
            var locals = chunk.Column<Transform3D>(2);
            var entities = chunk.Entities;
            for (var row = 0; row < entities.Length; row++)
            {
                if (!_transforms.TryResolve(entities[row], locals[row], alpha, out var placed)) continue;
                var middle = Vector3.Transform(bounds[row].Middle, placed.Matrix);
                var scale = MathF.Max(MathF.Abs(placed.Scale.X), MathF.Max(MathF.Abs(placed.Scale.Y), MathF.Abs(placed.Scale.Z)));
                shown[row].Visible = Inside(middle, bounds[row].Radius * bounds[row].CullMargin * scale);
            }
        }
    }

    private bool Inside(Vector3 middle, float radius)
    {
        foreach (var plane in _planes)
            if (Vector3.Dot(new Vector3(plane.X, plane.Y, plane.Z), middle) + plane.W < -radius) return false;
        return true;
    }

    private ref Handed HandedTo(EntityId entity)
    {
        var index = (int)entity.Index;
        if (index >= _handed.Length) Array.Resize(ref _handed, Math.Max(index + 1, _handed.Length * 2));
        ref var handed = ref _handed[index];
        if (handed.Owner != entity) handed = new Handed { Owner = entity, Revision = int.MinValue };
        return ref handed;
    }
}

/// <summary>Posed models handed to the 3D renderer once the frame's last poses are worked out.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineLast, Pause = PauseBehavior.Always)]
[RunsStill]
[RunAfter(typeof(PoseSkeletonsLate))]
public sealed class HandModelsToRenderer3D : GameSystem
{
    private AnimatedModels3D _models = null!;

    protected override void OnAdded() => _models = World.ModuleOrAdd<AnimatedModels3D>();

    protected override void Update() => _models.Update();
}
