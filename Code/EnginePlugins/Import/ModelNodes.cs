// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Skeletons;
using Fluxion.Import;

namespace Fluxion.Plugins.Import;

/// <summary>A model's nodes as its scene puts them together, the way its <c>.anim</c> library names them: a bone hangs
/// from the entity of its skin's skeleton, by its name, and every other node from its parent's entity. Each node's
/// path from the model's root, its place under its parent, and where it is in the model at rest.</summary>
public sealed class ModelNodes
{
    public const int None = ImportedModel.None;
    private const char PathSeparator = '/';

    public ModelNodes(ImportedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        Count = model.Nodes.Count;
        Names = new string[Count];
        Parents = new int[Count];
        Locals = new BoneTransform[Count];
        for (var node = 0; node < Count; node++)
        {
            var held = model.Nodes[node];
            Names[node] = held.Name;
            Parents[node] = held.Parent;
            Locals[node] = new BoneTransform(held.Translation, held.Rotation, held.Scale);
        }
        BoneSkin = new int[Count];
        Array.Fill(BoneSkin, None);
        JointOf = new int[Count];
        for (var skin = model.Skins.Count - 1; skin >= 0; skin--)
        {
            var joints = model.Skins[skin].Joints;
            for (var joint = 0; joint < joints.Length; joint++)
                if (joints[joint] < Count) (BoneSkin[joints[joint]], JointOf[joints[joint]]) = (skin, joint);
        }
        SkeletonOfSkin = new int[model.Skins.Count];
        for (var skin = 0; skin < SkeletonOfSkin.Length; skin++) SkeletonOfSkin[skin] = SkeletonNodeOf(model, model.Skins[skin]);
        ParentBones = new int[Count];
        for (var node = 0; node < Count; node++)
            ParentBones[node] = BoneSkin[node] is var skin and >= 0 && model.Skins[skin].BoneParents[JointOf[node]] is var parent and >= 0
                ? (int)model.Skins[skin].Joints[parent] : None;
        Rests = new BoneTransform[Count];
        var placed = new bool[Count];
        for (var node = 0; node < Count; node++) RestOf(node, placed, 0);
        Paths = new string[Count];
        for (var node = 0; node < Count; node++) Paths[node] = PathOf(node);
    }

    public int Count { get; }
    public string[] Names { get; }
    /// <summary>Each node's parent node in the file, or <see cref="None"/>.</summary>
    public int[] Parents { get; }
    /// <summary>Each node's place under its parent, as the file has it.</summary>
    public BoneTransform[] Locals { get; }
    /// <summary>Each node's place in the model at rest.</summary>
    public BoneTransform[] Rests { get; }
    /// <summary>The first skin each node is a bone of, or <see cref="None"/>.</summary>
    public int[] BoneSkin { get; }
    /// <summary>A bone's place among its skin's joints.</summary>
    public int[] JointOf { get; }
    /// <summary>The node each skin's skeleton is on, the one its first top bone hangs from, or <see cref="None"/>
    /// for the model's root.</summary>
    public int[] SkeletonOfSkin { get; }
    /// <summary>The bone a bone's place is from, in its skin; <see cref="None"/> for a top bone or a node.</summary>
    public int[] ParentBones { get; }
    /// <summary>Each node's entity's path from the model's root.</summary>
    public string[] Paths { get; }

    public bool IsBone(int node) => BoneSkin[node] != None;

    /// <summary>The node whose skeleton a bone is in, or <see cref="None"/> for the root's.</summary>
    public int SkeletonNodeOf(int bone) => SkeletonOfSkin[BoneSkin[bone]];

    /// <summary>The node a node's entity hangs from: a bone's skeleton's, another's parent; <see cref="None"/> for
    /// the root.</summary>
    public int EntityParentOf(int node) => IsBone(node) ? SkeletonNodeOf(node) : Parents[node];

    /// <summary>Where what a node's turn and place are from is, at rest: a bone's parent bone or skeleton, another's
    /// parent; the model's root for none.</summary>
    public BoneTransform ParentRestOf(int node)
    {
        var above = IsBone(node) ? ParentBones[node] is var bone and >= 0 ? bone : SkeletonNodeOf(node) : Parents[node];
        return above == None ? BoneTransform.Identity : Rests[above];
    }

    /// <summary>The skeleton's path and the bone's name for a bone; the entity's path alone for a node.</summary>
    public (string Path, string Bone) PlaceOf(int node) =>
        IsBone(node) ? (SkeletonNodeOf(node) is var skeleton and >= 0 ? Paths[skeleton] : "", Names[node]) : (Paths[node], "");

    private BoneTransform RestOf(int node, bool[] placed, int depth)
    {
        if (placed[node]) return Rests[node];
        var parent = Parents[node];
        Rests[node] = parent >= 0 && depth <= Count ? Locals[node].In(RestOf(parent, placed, depth + 1)) : Locals[node];
        placed[node] = true;
        return Rests[node];
    }

    private string PathOf(int node)
    {
        var names = new List<string>();
        for (var at = node; at >= 0 && names.Count <= Count; at = EntityParentOf(at)) names.Add(Names[at]);
        names.Reverse();
        return string.Join(PathSeparator, names);
    }

    private static int SkeletonNodeOf(ImportedModel model, ModelSkin skin)
    {
        var joints = skin.Joints;
        foreach (var joint in joints)
        {
            var top = true;
            for (int up = model.Nodes[(int)joint].Parent, steps = 0; up >= 0 && steps <= model.Nodes.Count; up = model.Nodes[up].Parent, steps++)
                if (joints.Contains((uint)up))
                {
                    top = false;
                    break;
                }
            if (top) return model.Nodes[(int)joint].Parent;
        }
        return None;
    }
}
