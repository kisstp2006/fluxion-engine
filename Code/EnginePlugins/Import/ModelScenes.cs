// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Players;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Import;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.Import;

/// <summary>Models put into a world as entities, the way their <c>.anim</c> libraries name them: an entity for each
/// node that is no bone, a <see cref="Skeleton3D"/> on the entity each skeleton is on, a <see cref="BoneAttachment3D"/>
/// for a bone something hangs from, morph weights for a mesh with morphs, and on the root the avatar's person,
/// expressions, look and springs and a player of the model's clips. With the 3D renderer on, each mesh is drawn, a
/// skinned one bent by its skeleton's pose, and the root has the sphere around the model; a model with MToon surfaces is
/// a toon character, its head bone an entity for its face's light.</summary>
public static class ModelScenes
{
    /// <summary>The model's entities under a root called <paramref name="name"/>; the model's parts must be in the
    /// resources, as a model loaded through them is, or as <see cref="ModelRig.AddTo"/> keeps them.</summary>
    public static Entity Spawn(GameWorld world, ModelResource model, string name)
    {
        var root = RootOf(world, model);
        foreach (var _ in Fill(world, model, root, name)) { }
        return root;
    }

    /// <summary><see cref="Spawn"/> over as many frames as the game likes: the root is there at once, and each
    /// <see cref="ModelSpawning.Continue"/> takes more of the model's meshes and pictures onto the graphics card, and then
    /// makes more of what hangs from the root.</summary>
    public static ModelSpawning SpawnInSteps(GameWorld world, ModelResource model, string name)
    {
        var root = RootOf(world, model);
        return new ModelSpawning(root, model, Make(world, model, root, name));
    }

    private static Entity RootOf(GameWorld world, ModelResource model)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(model);
        return world.Spawn(new Transform3D());
    }

    /// <summary>Makes a model of an entity that is there: it is called <paramref name="name"/> and the model hangs from it. Each
    /// step makes a node, whole with its mesh, and gives how much of the model is made.</summary>
    internal static IEnumerable<float> Fill(GameWorld world, ModelResource model, Entity root, string name)
    {
        model.BeginMaking();
        try
        {
            foreach (var made in Make(world, model, root, name)) yield return made;
        }
        finally
        {
            model.EndMaking();
        }
    }

    private static IEnumerable<float> Make(GameWorld world, ModelResource model, Entity root, string name)
    {
        root.Name = name;
        root.Add(new Transform3D());
        var rig = model.Rig;
        var nodes = rig.Nodes;
        var steps = (float)nodes.Count;
        var needed = Needed(model, rig);
        var head = ToonHeadNode(model);
        if (head >= 0) needed[head] = true;
        var entities = new Entity?[nodes.Count];
        for (var node = 0; node < nodes.Count; node++)
        {
            if (!needed[node]) continue;
            EntityOf(world, model, rig, root, node, entities, needed, 0);
            yield return node / steps;
        }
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
        if (model.DrawnMeshes.Length > 0)
        {
            var bounds = model.Bounds;
            root.Add(new ModelBounds3D { Middle = new Vector3(bounds.X, bounds.Y, bounds.Z), Radius = bounds.W, CullMargin = model.CullMargin });
        }
        if (IsToon(model)) root.Add(ToonCharacterOf(model, head >= 0 && entities[head] is { } headEntity ? headEntity.Id : EntityId.None));
    }

    private static bool IsToon(ModelResource model)
    {
        if (model.Shading is ModelShading.Pbr or ModelShading.Openpbr) return false;
        foreach (var material in model.Model.Materials)
            if (material.HasMtoon) return true;
        return false;
    }

    /// <summary>The node of a toon avatar's head bone, where import found the shape of its head; -1 for none.</summary>
    private static int ToonHeadNode(ModelResource model)
    {
        if (model.Model.Avatar is not { } avatar || avatar.Head.Found == 0 || !IsToon(model)) return -1;
        var bones = avatar.HumanBones;
        for (var at = 0; at < bones.Length; at++)
            if (HumanBones.TryParse(ImportedModel.HumanBoneName(at), out var bone) && bone == HumanBone.Head)
                return bones[at] >= 0 && bones[at] < model.Rig.Nodes.Count ? bones[at] : -1;
        return -1;
    }

    /// <summary>A toon character as tall as the model stands, its head's ellipsoid in its head bone's space.</summary>
    private static ToonCharacter3D ToonCharacterOf(ModelResource model, EntityId head)
    {
        var bounds = model.Bounds;
        var character = new ToonCharacter3D { Height = MathF.Max(2 * bounds.Y, bounds.W) };
        if (head.IsNone || model.Model.Avatar is not { } avatar) return character;
        var shape = avatar.Head;
        return character with { Head = head, HeadCenter = shape.Center, HeadRotation = shape.Rotation, HeadRadii = shape.Radii };
    }

    /// <summary>Has the node's entity draw its mesh, if it has one, a skinned one bent by the pose of the skeleton its skin is of.</summary>
    private static void Draw(GameWorld world, ModelResource model, Entity root, int node, Entity entity, Entity?[] entities, bool[] needed)
    {
        var rig = model.Rig;
        var drawn = model.Model.Nodes[node];
        if (drawn.Mesh < 0 || drawn.Mesh >= model.DrawnMeshes.Length) return;
        entity.Add(MeshInstance3D.Of(model.DrawnMeshes[drawn.Mesh]) with { CastShadow = model.CastShadow });
        if (drawn.Skin < 0 || drawn.Skin >= model.SkinBindings.Length || model.SkinBindings[drawn.Skin].IsNone) return;
        var holder = rig.Skeletons[rig.SkeletonOfSkin[drawn.Skin]].Node;
        var skeleton = holder >= 0 ? EntityOf(world, model, rig, root, holder, entities, needed, 0) : root;
        entity.Add(new ModelSkin3D { Skin = model.SkinBindings[drawn.Skin], Skeleton = skeleton.Id });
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
        entity.SetParent(parent);
        entity.Name = nodes.Names[node];
        entities[node] = entity;
        if (nodes.IsBone(node)) entity.Add(BoneAttachment3D.Of(nodes.Names[node]));
        foreach (var skeleton in rig.Skeletons)
            if (skeleton.Node == node) entity.Add(Skeleton3D.Of(skeleton.Handle));
        var mesh = model.Model.Nodes[node].Mesh;
        if (mesh >= 0 && rig.Morphs[mesh] is { } morphs) entity.Add(WeightsOf(model, node, mesh, rig.MorphHandles[mesh], morphs.Count));
        Draw(world, model, root, node, entity, entities, needed);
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
