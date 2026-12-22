// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Plugins.Import;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.XRBody;

/// <summary>
/// Keeps an avatar's head out of its wearer's eyes, as VRM's first person says: a mesh of the head is drawn for everyone
/// else alone, and one of the head and the body together is drawn whole for everyone else and once more without the head
/// for the wearer. The meshes without a head are made on another thread.
/// </summary>
internal sealed class OwnEyesView
{
    private const int JointsPerVertex = 4, Corners = 3;

    private readonly List<(Entity Whole, Task<Mesh3D?> Headless)> _making = [];

    /// <summary>Whether every mesh is as the wearer is to see it.</summary>
    public bool IsReady => _making.Count == 0;

    /// <summary>Puts the avatar's meshes on the layers of who is to see them.</summary>
    public OwnEyesView(Entity avatar, HumanoidRig rig, SkeletonPose pose, ResourceManager resources)
    {
        var head = rig.PlaceOf(HumanBone.Head) is { } place ? pose.Skeleton.Find(place.Bone) : -1;
        var ofHead = BonesUnder(pose.Skeleton, head);
        Sort(avatar, false);

        void Sort(Entity entity, bool onHead)
        {
            onHead |= entity.TryGet<BoneAttachment3D>(out var attached) && pose.Skeleton.Find(attached.Value.BoneName) is var bone and >= 0 && ofHead[bone];
            if (entity.TryGet<MeshInstance3D>(out var drawn))
            {
                var kind = KindOf(rig, avatar, entity);
                if (kind == FirstPersonKind.ThirdPersonOnly || (kind == FirstPersonKind.Auto && onHead)) drawn.Value.Layers = RenderLayers3D.OthersEyes;
                else if (kind == FirstPersonKind.FirstPersonOnly) (drawn.Value.Layers, drawn.Value.CastShadow) = (RenderLayers3D.OwnEyes, false);
                else if (kind == FirstPersonKind.Auto && entity.TryGet<ModelSkin3D>(out var skin) && resources.Get(drawn.Value.Mesh) is { Joints: not null } mesh &&
                         resources.Get(skin.Value.Skin) is { } binding)
                {
                    drawn.Value.Layers = RenderLayers3D.OthersEyes;
                    _making.Add((entity, Task.Run(() => WithoutHead(mesh, binding, ofHead))));
                }
            }
            foreach (var child in entity.Children) Sort(child, onHead);
        }
    }

    /// <summary>Draws the meshes that were finished since for the wearer.</summary>
    public void Update(GameWorld world, ResourceManager resources)
    {
        for (var at = _making.Count - 1; at >= 0; at--)
        {
            var (whole, headless) = _making[at];
            if (!headless.IsCompleted) continue;
            _making.RemoveAt(at);
            if (!whole.IsAlive || headless.Result is not { } mesh) continue;
            var drawn = whole.Get<MeshInstance3D>().Value;
            var own = world.Spawn(whole.Get<Core.Spatial.Transform3D>().Value, whole.Get<ModelSkin3D>().Value,
                drawn with { Mesh = resources.Add($"{resources.PathOf(drawn.Mesh)} without its head", mesh), Layers = RenderLayers3D.OwnEyes, CastShadow = false });
            own.Name = $"{whole.Name} for its wearer";
            own.SetParent(whole.Parent);
        }
    }

    private static FirstPersonKind KindOf(HumanoidRig rig, Entity avatar, Entity mesh)
    {
        foreach (var said in rig.FirstPerson)
            if (avatar.World.Tree.FindPath(avatar.Id, said.Path) == mesh.Id) return said.Kind;
        return FirstPersonKind.Auto;
    }

    /// <summary>The bones that hang from one, itself among them.</summary>
    private static bool[] BonesUnder(Skeleton skeleton, int top)
    {
        var under = new bool[skeleton.Count];
        foreach (var bone in skeleton.Order) under[bone] = bone == top || (skeleton.Bones[bone].Parent is var parent and >= 0 && under[parent]);
        return under;
    }

    /// <summary>The mesh without the triangles any of whose corners the head moves; null when none are left. It shares the
    /// whole mesh's vertices.</summary>
    internal static Mesh3D? WithoutHead(Mesh3D mesh, SkinBinding binding, bool[] ofHead)
    {
        var moved = new bool[mesh.Positions.Length];
        for (var vertex = 0; vertex < moved.Length; vertex++)
            for (var joint = 0; joint < JointsPerVertex; joint++)
                moved[vertex] |= mesh.Weights![vertex][joint] > 0 && binding.Bones[mesh.Joints![vertex * JointsPerVertex + joint]] is var bone and >= 0 && ofHead[bone];

        var indices = new List<uint>(mesh.Indices.Length);
        var surfaces = new List<MeshSurface3D>(mesh.Surfaces.Length);
        foreach (var surface in mesh.Surfaces)
        {
            var first = indices.Count;
            for (var at = surface.FirstIndex; at < surface.FirstIndex + surface.IndexCount; at += Corners)
            {
                var (a, b, c) = (mesh.Indices[at], mesh.Indices[at + 1], mesh.Indices[at + 2]);
                if (!moved[a] && !moved[b] && !moved[c]) indices.AddRange([a, b, c]);
            }
            if (indices.Count > first) surfaces.Add(surface with { FirstIndex = first, IndexCount = indices.Count - first });
        }
        if (indices.Count == 0) return null;
        var headless = new Mesh3D(mesh.Positions, mesh.Normals, mesh.Uvs, [.. indices], [.. surfaces])
        {
            Name = $"{mesh.Name} without its head", Joints = mesh.Joints, Weights = mesh.Weights, OutlineNormals = mesh.OutlineNormals,
        };
        // Asked for here, so that they are cut on this thread and not in the first frame that draws it.
        _ = headless.Meshlets;
        return headless;
    }
}
