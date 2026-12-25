// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Animation.Animators;

/// <summary>An animator's IK goals: where a hand or a foot is pulled to and how far, and where the head looks, all in
/// the world. They are reached only by an animator with a layer whose IK pass is on, and kept until changed.</summary>
public sealed partial class AnimatorInstance
{
    private AnimatorIk? _ik;

    /// <summary>Whether a layer of its controller has its IK pass on, so its goals are reached.</summary>
    public bool HasIkPass => _ik != null;

    /// <summary>The animator's own, as it is stepped.</summary>
    internal float MaxHeadTurn { set { if (_ik != null) _ik.MaxHeadTurn = value; } }

    /// <summary>The hand or foot pulled toward <paramref name="position"/> in the world, as far as
    /// <paramref name="weight"/>: nought lets it go.</summary>
    public void SetIKPosition(AvatarGoal goal, Vector3 position, float weight)
    {
        if (_ik == null || (uint)goal >= (uint)_ik.Goals.Length) return;
        ref var held = ref _ik.Goals[(int)goal];
        held.Position = position;
        held.PositionWeight = Math.Clamp(weight, 0, 1);
    }

    /// <summary>The hand or foot turned toward <paramref name="rotation"/> in the world, as far as
    /// <paramref name="weight"/>.</summary>
    public void SetIKRotation(AvatarGoal goal, Quaternion rotation, float weight)
    {
        if (_ik == null || (uint)goal >= (uint)_ik.Goals.Length) return;
        ref var held = ref _ik.Goals[(int)goal];
        held.Rotation = Quaternion.Normalize(rotation);
        held.RotationWeight = Math.Clamp(weight, 0, 1);
    }

    /// <summary>The head turned toward <paramref name="target"/> in the world, as far as <paramref name="weight"/>, no
    /// farther than <see cref="Animator.MaxHeadTurn"/>.</summary>
    public void SetLookAt(Vector3 target, float weight)
    {
        if (_ik == null) return;
        _ik.LookAt = target;
        _ik.LookWeight = Math.Clamp(weight, 0, 1);
    }

    private void MakeIk()
    {
        foreach (var layer in Graph.Layers)
            if (layer.IkPass)
            {
                _ik = new AnimatorIk();
                return;
            }
    }

    private void BindIk(AvatarBones bones) => _ik?.Bind(bones, Entity, Rig);

    private void ReadGoals(AvatarBones bones) => _ik!.ReadGoals(bones);

    private void SolveIk() => _ik!.Solve(Rig.Posed);
}
