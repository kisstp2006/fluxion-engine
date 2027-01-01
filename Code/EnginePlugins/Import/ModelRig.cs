// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Resources;
using Fluxion.Import;

namespace Fluxion.Plugins.Import;

/// <summary>A skeleton of a model: the bones of every skin whose skeleton is on one node, kept on its entity.</summary>
public sealed record ModelSkeleton(int Node, Skeleton Skeleton)
{
    public Handle<Skeleton> Handle { get; internal set; }
    /// <summary>About where the meshes it bends are; null for none.</summary>
    internal BodyShape? Body { get; set; }
}

/// <summary>What a model plays its animations with, made on the loading thread: its skeletons, its meshes' morphs,
/// its person and its expressions for an avatar, and its clips as an animation library.</summary>
public sealed class ModelRig
{
    public const string RigPart = "rig";
    public const string ExpressionsPart = "expressions";
    public const string MorphsPart = "morphs";

    internal ModelRig(ImportedModel model, string? clips, float scale, string source, int[]? humanBones = null)
    {
        Nodes = new ModelNodes(model);
        (Skeletons, SkeletonOfSkin) = SkeletonsOf(model, Nodes);
        Morphs = new MorphSet?[model.Meshes.Count];
        MorphHandles = new Handle<MorphSet>[Morphs.Length];
        for (var mesh = 0; mesh < Morphs.Length; mesh++)
        {
            var morphs = model.Meshes[mesh].Morphs;
            if (morphs.Count == 0) continue;
            var names = new string[morphs.Count];
            for (var morph = 0; morph < names.Length; morph++) names[morph] = morphs[morph].Name;
            Morphs[mesh] = new MorphSet(names);
        }
        if (clips is not null) Library = AnimationFile.Read(clips, source);
        if (model.Avatar is not { } avatar)
        {
            // A model that is no VRM is a person where its .import names its bones, its hips among them.
            if (humanBones is { Length: > 0 } named)
            {
                var made = HumanoidOf(named, Nodes, Quaternion.Identity, new AvatarMeta { Name = source });
                if (made.PlaceOf(HumanBone.Hips) is not null) Humanoid = made;
            }
            return;
        }
        Humanoid = HumanoidOf(avatar.HumanBones, Nodes, avatar.Front.Z < 0 ? Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) : Quaternion.Identity,
            AvatarReader.MetaOf(avatar));
        Expressions = ExpressionsOf(avatar, Nodes);
        AvatarReader.Read(avatar, Humanoid, Nodes, scale);
    }

    public ModelNodes Nodes { get; }
    public IReadOnlyList<ModelSkeleton> Skeletons { get; }
    /// <summary>Each skin's place among <see cref="Skeletons"/>.</summary>
    public int[] SkeletonOfSkin { get; }
    /// <summary>Each mesh's morphs by name; null for a mesh with none.</summary>
    public MorphSet?[] Morphs { get; }
    public HumanoidRig? Humanoid { get; }
    public ExpressionSet? Expressions { get; }
    public AnimationLibrary? Library { get; }

    public Handle<MorphSet>[] MorphHandles { get; }
    public Handle<HumanoidRig> HumanoidHandle { get; private set; }
    public Handle<ExpressionSet> ExpressionsHandle { get; private set; }
    public Handle<AnimationLibrary> LibraryHandle { get; private set; }

    /// <summary>Every part's name past the model's, as the asset database keeps it.</summary>
    public IEnumerable<string> PartNames()
    {
        for (var mesh = 0; mesh < Morphs.Length; mesh++)
            if (Morphs[mesh] is not null) yield return ModelResource.PartName(MorphsPart, mesh);
        if (Humanoid is not null) yield return RigPart;
        if (Expressions is not null) yield return ExpressionsPart;
    }

    /// <summary>Keeps each part in <paramref name="resources"/> under <paramref name="path"/>, a <c>#</c> and its
    /// name, where a scene finds it by its id.</summary>
    public void AddTo(ResourceManager resources, string path, ModelResource model)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(model);
        var prefix = path + Core.Assets.AssetDatabase.PartSeparator;
        for (var skin = 0; skin < SkeletonOfSkin.Length; skin++)
        {
            var skeleton = Skeletons[SkeletonOfSkin[skin]];
            var handle = resources.Add(prefix + ModelResource.PartName(ModelResource.SkeletonPart, skin), skeleton.Skeleton);
            if (skeleton.Handle.IsNone) skeleton.Handle = handle;
        }
        foreach (var skeleton in Skeletons)
            if (skeleton.Handle.IsNone) skeleton.Handle = resources.Add(prefix + "skeleton/" + skeleton.Node, skeleton.Skeleton);
        for (var mesh = 0; mesh < Morphs.Length; mesh++)
            if (Morphs[mesh] is { } morphs) MorphHandles[mesh] = resources.Add(prefix + ModelResource.PartName(MorphsPart, mesh), morphs);
        if (Humanoid is not null) HumanoidHandle = resources.Add(prefix + RigPart, Humanoid);
        if (Expressions is not null) ExpressionsHandle = resources.Add(prefix + ExpressionsPart, Expressions);
        if (Library is not null) LibraryHandle = resources.Add(prefix + ModelResource.AnimationsPart, Library);
        if (model.Animations is { } text) resources.Add(prefix + ModelResource.AnimationsPart, new TextResource(text));
    }

    /// <summary>The place in its skeleton of each joint of a skin; -1 for one it has not.</summary>
    internal int[] BonesOf(ImportedModel model, int skin)
    {
        var skeleton = Skeletons[SkeletonOfSkin[skin]].Skeleton;
        var joints = model.Skins[skin].Joints;
        var bones = new int[joints.Length];
        for (var joint = 0; joint < joints.Length; joint++)
            bones[joint] = joints[joint] < (uint)Nodes.Count ? skeleton.Find(Nodes.Names[(int)joints[joint]]) : -1;
        return bones;
    }

    /// <summary>A skeleton for each node skins' skeletons are on: their bones, each from the first skin it is a bone of,
    /// with that skin's rest and inverse bind.</summary>
    private static (IReadOnlyList<ModelSkeleton>, int[]) SkeletonsOf(ImportedModel model, ModelNodes nodes)
    {
        var groups = new List<(int Node, List<int> Bones)>();
        var skeletonOfSkin = new int[model.Skins.Count];
        for (var skin = 0; skin < model.Skins.Count; skin++)
        {
            var node = nodes.SkeletonOfSkin[skin];
            var group = groups.FindIndex(held => held.Node == node);
            if (group < 0)
            {
                group = groups.Count;
                groups.Add((node, []));
            }
            skeletonOfSkin[skin] = group;
            foreach (var joint in model.Skins[skin].Joints)
                if (nodes.BoneSkin[joint] == skin) groups[group].Bones.Add((int)joint);
        }
        var skeletons = new ModelSkeleton[groups.Count];
        for (var group = 0; group < groups.Count; group++)
        {
            var (node, members) = groups[group];
            var placeOf = new Dictionary<int, int>(members.Count);
            for (var at = 0; at < members.Count; at++) placeOf[members[at]] = at;
            var bones = new Bone[members.Count];
            for (var at = 0; at < members.Count; at++)
            {
                var bone = members[at];
                var skin = model.Skins[nodes.BoneSkin[bone]];
                var joint = nodes.JointOf[bone];
                var parent = nodes.ParentBones[bone] is var above and >= 0 && placeOf.TryGetValue(above, out var place) ? place : -1;
                var rest = skin.BoneRests[joint];
                bones[at] = new Bone(nodes.Names[bone], parent)
                {
                    Rest = parent >= 0 || nodes.ParentBones[bone] < 0
                        ? new BoneTransform(rest.Translation, rest.Rotation, rest.Scale)
                        : nodes.Rests[bone].RelativeTo(node >= 0 ? nodes.Rests[node] : BoneTransform.Identity),
                    InverseBind = skin.InverseBinds[joint],
                };
            }
            skeletons[group] = new ModelSkeleton(node, new Skeleton(bones));
        }
        return (skeletons, skeletonOfSkin);
    }

    /// <summary>A person of the model's nodes, the node of each of its bones by <paramref name="humanBones"/>: each where
    /// the scene puts it, turned as it is in the model at rest.</summary>
    private static HumanoidRig HumanoidOf(ReadOnlySpan<int> humanBones, ModelNodes nodes, Quaternion facing, AvatarMeta meta)
    {
        var rig = new HumanoidRig { Facing = facing, Meta = meta };
        for (var at = 0; at < humanBones.Length; at++)
        {
            var node = humanBones[at];
            if (node < 0 || node >= nodes.Count || !HumanBones.TryParse(ImportedModel.HumanBoneName(at), out var bone)) continue;
            var (path, name) = nodes.PlaceOf(node);
            rig.SetBone(bone, new BonePlace(path, name), new Animation.Humanoid.BoneRest(nodes.Rests[node].Rotation, nodes.ParentRestOf(node).Rotation));
            if (bone == HumanBone.Hips)
            {
                rig.HipsRest = nodes.Rests[node].Translation;
                rig.HipsParent = nodes.ParentRestOf(node);
            }
            else if (bone == HumanBone.Head) rig.HeadRest = nodes.Rests[node].Rotation;
            else if (bone is HumanBone.LeftEye or HumanBone.RightEye)
            {
                var eye = new EyeBone(new BonePlace(path, name), nodes.Rests[node].Rotation, nodes.ParentRestOf(node).Rotation);
                if (bone == HumanBone.LeftEye) rig.LeftEye = eye;
                else rig.RightEye = eye;
            }
        }
        return rig;
    }

    /// <summary>The avatar's expressions, its presets first: the morphs each draws, and what its VRM says of its
    /// overrides.</summary>
    private static ExpressionSet ExpressionsOf(ModelAvatar avatar, ModelNodes nodes)
    {
        var expressions = new List<Expression>();
        foreach (var held in avatar.Expressions)
        {
            var morphs = new List<MorphBind>();
            foreach (var morph in held.Morphs)
                if (morph.Node < nodes.Count) morphs.Add(new MorphBind(nodes.Paths[morph.Node], (int)morph.Morph, morph.Weight));
            expressions.Add(new Expression(held.Name)
            {
                Preset = held.Preset >= 0 && ExpressionSet.TryPreset(held.Name, out var preset) ? preset : null,
                Binary = held.Binary,
                Morphs = [.. morphs],
                OverrideBlink = (ExpressionOverride)held.OverrideBlink,
                OverrideLookAt = (ExpressionOverride)held.OverrideLookAt,
                OverrideMouth = (ExpressionOverride)held.OverrideMouth,
            });
            if (expressions.Count - (expressions.Count(expression => expression.Preset is not null)) >= Expressions3D.MaxCustom) break;
        }
        return new ExpressionSet(expressions);
    }
}
