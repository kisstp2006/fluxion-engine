// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Players;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.Import;

/// <summary>Models put into a world as entities, the way their <c>.anim</c> libraries name them: an entity for each
/// node that is no bone, a <see cref="Skeleton3D"/> on the entity each skeleton is on, a <see cref="BoneAttachment3D"/>
/// for a bone something hangs from, morph weights for a mesh with morphs, and on the root the avatar's person,
/// expressions, look and springs and a player of the model's clips. With the 3D renderer on, each mesh is drawn, a
/// skinned one bent by its skeleton's pose, and the root has the sphere around the model.</summary>
public static class ModelScenes
{
    /// <summary>The model's entities under a root called <paramref name="name"/>; the model's parts must be in the
    /// resources, as a model loaded through them is, or as <see cref="ModelRig.AddTo"/> keeps them.</summary>
    public static Entity Spawn(GameWorld world, ModelResource model, string name)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(model);
        var rig = model.Rig;
        var nodes = rig.Nodes;
        var root = world.Spawn(new Transform3D());
        root.Name = name;
        var needed = Needed(model, rig);
        var entities = new Entity?[nodes.Count];
        for (var node = 0; node < nodes.Count; node++)
            if (needed[node]) EntityOf(world, model, rig, root, node, entities, needed, 0);
        foreach (var skeleton in rig.Skeletons)
            if (skeleton.Node < 0) root.Add(Skeleton3D.Of(skeleton.Handle));
        if (rig.Humanoid is not null)
        {
            root.Add(Avatar3D.Of(rig.HumanoidHandle));
            root.Add(new Expressions3D { Set = rig.ExpressionsHandle });
            root.Add(new LookAt3D());
            if (rig.Humanoid.Springs.Count > 0) root.Add(new SpringBones3D());
        }
        if (rig.Library is not null) root.Add(AnimationPlayer.Of(rig.LibraryHandle));
        if (model.DrawnMeshes.Length > 0) Draw(model, root, entities);
        return root;
    }

    /// <summary>Each mesh node drawn, a skinned one bent by the pose of the skeleton its skin is of, and the sphere
    /// around the model kept on its root.</summary>
    private static void Draw(ModelResource model, Entity root, Entity?[] entities)
    {
        var rig = model.Rig;
        var nodes = model.Model.Nodes;
        for (var node = 0; node < nodes.Count; node++)
        {
            var mesh = nodes[node].Mesh;
            if (mesh < 0 || mesh >= model.DrawnMeshes.Length || entities[node] is not { } entity) continue;
            entity.Add(MeshInstance3D.Of(model.DrawnMeshes[mesh]));
            var skin = nodes[node].Skin;
            if (skin < 0 || skin >= model.SkinBindings.Length || model.SkinBindings[skin].IsNone) continue;
            var holder = rig.Skeletons[rig.SkeletonOfSkin[skin]].Node;
            if ((holder >= 0 ? entities[holder] : root) is { } skeleton) entity.Add(new ModelSkin3D { Skin = model.SkinBindings[skin], Skeleton = skeleton.Id });
        }
        var bounds = model.Bounds;
        root.Add(new ModelBounds3D { Middle = new Vector3(bounds.X, bounds.Y, bounds.Z), Radius = bounds.W });
    }

    /// <summary>Which nodes are entities: each that is no bone, each skeleton is on, and each bone something hangs
    /// from or draws a mesh.</summary>
    private static bool[] Needed(ModelResource model, ModelRig rig)
    {
        var nodes = rig.Nodes;
        var needed = new bool[nodes.Count];
        for (var node = 0; node < nodes.Count; node++)
        {
            if (!nodes.IsBone(node) || model.Model.Nodes[node].Mesh >= 0) needed[node] = true;
            if (!nodes.IsBone(node) && nodes.Parents[node] is var parent and >= 0) needed[parent] = true;
        }
        foreach (var skeleton in rig.Skeletons)
            if (skeleton.Node >= 0) needed[skeleton.Node] = true;
        return needed;
    }

    private static Entity EntityOf(GameWorld world, ModelResource model, ModelRig rig, Entity root, int node, Entity?[] entities, bool[] needed, int depth)
    {
        if (entities[node] is { } made) return made;
        var nodes = rig.Nodes;
        var parentNode = nodes.EntityParentOf(node);
        var parent = parentNode >= 0 && depth <= nodes.Count ? EntityOf(world, model, rig, root, parentNode, entities, needed, depth + 1) : root;
        var place = nodes.IsBone(node) ? nodes.Rests[node].RelativeTo(parentNode >= 0 ? nodes.Rests[parentNode] : BoneTransform.Identity) : nodes.Locals[node];
        var entity = world.Spawn(new Transform3D { Position = place.Translation, Rotation = place.Rotation, Scale = place.Scale });
        entity.Name = nodes.Names[node];
        entity.SetParent(parent);
        entities[node] = entity;
        if (nodes.IsBone(node)) entity.Add(BoneAttachment3D.Of(nodes.Names[node]));
        foreach (var skeleton in rig.Skeletons)
            if (skeleton.Node == node) entity.Add(Skeleton3D.Of(skeleton.Handle));
        var mesh = model.Model.Nodes[node].Mesh;
        if (mesh >= 0 && rig.Morphs[mesh] is { } morphs) entity.Add(WeightsOf(model, node, mesh, rig.MorphHandles[mesh], morphs.Count));
        return entity;
    }

    /// <summary>A mesh's morph weights: the node's, or the mesh's own where the node says none.</summary>
    private static MorphWeights3D WeightsOf(ModelResource model, int node, int mesh, Core.Resources.Handle<MorphSet> handle, int count)
    {
        var weights = MorphWeights3D.Of(handle);
        var given = model.Model.Nodes[node].Weights;
        var morphs = model.Model.Meshes[mesh].Morphs;
        for (var morph = 0; morph < Math.Min(count, MorphWeights3D.MaxMorphs); morph++)
            weights.Weights[morph] = morph < given.Length ? given[morph] : morphs[morph].Weight;
        return weights;
    }
}
