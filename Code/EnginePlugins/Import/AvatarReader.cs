// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Humanoid;
using Fluxion.Import;

namespace Fluxion.Plugins.Import;

/// <summary>What a VRM, 0.x or 1.0, says of its avatar past its bones and expressions: what may be done with it, how it
/// looks at things, who sees which mesh, its spring bones and their colliders, and its node constraints.</summary>
internal static class AvatarReader
{
    /// <summary>How far past the last bone of a chain with no tail its tail is, in metres.</summary>
    private const float EndTailLength = 0.07f;

    public static AvatarMeta MetaOf(ModelAvatar avatar) => new()
    {
        Name = avatar.Name,
        Version = avatar.AvatarVersion,
        SpecVersion = avatar.SpecVersion,
        Authors = avatar.Authors,
        Copyright = avatar.Copyright,
        Contact = avatar.Contact,
        References = avatar.References,
        ThirdPartyLicenses = avatar.ThirdPartyLicenses,
        LicenseName = avatar.LicenseName,
        LicenseUrl = avatar.LicenseUrl,
        OtherLicenseUrl = avatar.OtherLicenseUrl,
        OtherPermissionUrl = avatar.OtherPermissionUrl,
        Users = (AllowedUsers)(avatar.Users.Value ?? AvatarUsers.OnlyAuthor),
        Commerce = (AllowedCommerce)(avatar.Commerce.Value ?? AvatarCommerce.PersonalNonProfit),
        Modification = (AllowedModification)(avatar.Modification.Value ?? AvatarModification.Prohibited),
        Redistribution = avatar.Redistribution.Value ?? false,
        CreditNeeded = !(avatar.UseWithoutCredit.Value ?? false),
        ViolentUse = avatar.ViolentUse.Value,
        SexualUse = avatar.SexualUse.Value,
        PoliticalOrReligiousUse = avatar.PoliticalOrReligiousUse.Value,
        AntisocialOrHatefulUse = avatar.AntisocialOrHatefulUse.Value,
    };

    /// <summary>The look, first person, springs and constraints of <paramref name="avatar"/> into <paramref name="rig"/>;
    /// <paramref name="scale"/> is how many times its size the model was read.</summary>
    public static void Read(ModelAvatar avatar, HumanoidRig rig, ModelNodes nodes, float scale)
    {
        var look = avatar.LookAt;
        rig.LookAt = new LookAtMaps
        {
            Kind = look.ByExpression ? LookAtKind.Expression : LookAtKind.Bone,
            Offset = look.Offset,
            HorizontalInner = MapOf(look.HorizontalInner),
            HorizontalOuter = MapOf(look.HorizontalOuter),
            VerticalDown = MapOf(look.VerticalDown),
            VerticalUp = MapOf(look.VerticalUp),
        };
        foreach (var seen in avatar.FirstPerson) rig.FirstPerson.Add(new FirstPersonMesh(nodes.Paths[seen.Node], (FirstPersonKind)seen.Kind));
        foreach (var collider in avatar.Colliders)
            rig.Colliders.Add(new SpringCollider(PlaceOf(collider.Node, nodes), collider.Radius) { Offset = collider.Offset, Tail = collider.IsCapsule ? collider.Tail : null });
        // The nearest to the root first: a spring on another's joint hangs from where that one is.
        foreach (var spring in avatar.Springs.Where(spring => spring.Joints.Length > 0).OrderBy(spring => DepthOf(spring.Joints[0].Node, nodes)))
            rig.Springs.Add(SpringOf(spring, avatar, nodes, scale));
        foreach (var constraint in avatar.Constraints)
            rig.Constraints.Add(new NodeConstraint((ConstraintKind)constraint.Kind, PlaceOf(constraint.Node, nodes), PlaceOf(constraint.Source, nodes))
            {
                Axis = (ConstraintAxis)constraint.Axis,
                Weight = constraint.Weight,
                SourceRest = nodes.Locals[constraint.Source].Rotation,
                DestinationRest = nodes.Locals[constraint.Node].Rotation,
            });
    }

    private static Spring SpringOf(AvatarSpring spring, ModelAvatar avatar, ModelNodes nodes, float scale)
    {
        var joints = new SpringJoint[spring.Joints.Length];
        for (var at = 0; at < joints.Length; at++)
        {
            var joint = spring.Joints[at];
            var rest = nodes.Rests[joint.Node];
            var tail = joint.Tail == ImportedModel.None ? EndTailOf((int)joint.Node, nodes, scale) : rest.ApplyInverse(nodes.Rests[joint.Tail].Translation);
            joints[at] = new SpringJoint(PlaceOf(joint.Node, nodes), tail)
            {
                Rest = nodes.Locals[joint.Node].Rotation,
                HitRadius = joint.HitRadius,
                Stiffness = joint.Stiffness,
                GravityPower = joint.GravityPower,
                GravityDirection = joint.GravityDirection,
                Drag = joint.Drag,
            };
        }
        var colliders = new List<int>();
        foreach (var group in spring.ColliderGroups)
            foreach (var collider in avatar.ColliderGroups[(int)group].Colliders)
                if (!colliders.Contains((int)collider)) colliders.Add((int)collider);
        return new Spring(spring.Name, joints)
        {
            Colliders = [.. colliders],
            Center = spring.Center == ImportedModel.None ? null : PlaceOf((uint)spring.Center, nodes),
        };
    }

    /// <summary>A point a little past a joint that swings to none, along the way from what it hangs from to it, in its own
    /// space.</summary>
    private static Vector3 EndTailOf(int node, ModelNodes nodes, float scale)
    {
        var place = nodes.Rests[node];
        var way = place.Translation - nodes.ParentRestOf(node).Translation;
        var along = way.LengthSquared() > 0 ? Vector3.Normalize(way) : Vector3.UnitY;
        return place.ApplyInverse(place.Translation + along * (EndTailLength * scale));
    }

    private static int DepthOf(uint node, ModelNodes nodes)
    {
        var depth = 0;
        for (var above = nodes.Parents[node]; above != ModelNodes.None; above = nodes.Parents[above]) depth++;
        return depth;
    }

    private static BonePlace PlaceOf(uint node, ModelNodes nodes)
    {
        var (path, bone) = nodes.PlaceOf((int)node);
        return new BonePlace(path, bone);
    }

    private static RangeMap MapOf(AvatarRange range) => new(range.InputMax, range.OutputScale);
}
