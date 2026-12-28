namespace {{Namespace}};

using Fluxion.Core.Spatial;
using Fluxion.Plugins.Physics3D;

/// <summary>What a hinge does at the moment, worked out from the two bodies it holds together, and a push that turns the one against
/// the other. A joint only holds: what moves it is a script's.</summary>
public static class Hinge
{
    extension(Component<Joint3D> joint)
    {
        /// <summary>The way its axis points in the world.</summary>
        public Vector3 Axis => Vector3.Transform(Vector3.UnitZ, joint.Entity.WorldRotation * joint.Value.Rotation);

        /// <summary>How far it is turned from where both of its frames are the same.</summary>
        public float Angle
        {
            get
            {
                var other = joint.Other.IsNone ? Quaternion.Identity : joint.Other.WorldRotation;
                var turned = Quaternion.Inverse(other * joint.Value.ConnectedRotation) * joint.Entity.WorldRotation * joint.Value.Rotation;
                return MathF.IEEERemainder(2 * MathF.Atan2(turned.Z, turned.W), MathF.Tau);
            }
        }

        /// <summary>How fast it turns, in radians a second.</summary>
        public float Spin
        {
            get
            {
                var spin = joint.Entity.Get<RigidBody3D>().Value.AngularVelocity;
                if (joint.Other.TryGet<RigidBody3D>(out var other)) spin -= other.Value.AngularVelocity;
                return Vector3.Dot(spin, joint.Axis);
            }
        }

        /// <summary>Turns it with a push of so many newton metres until the next step. The other body is pushed the other way, as by a motor
        /// that is screwed onto it.</summary>
        public void Push(float torque)
        {
            var push = joint.Axis * torque;
            joint.Entity.ApplyTorque(push);
            if (joint.Other.TryGet<RigidBody3D>(out var other)) other.ApplyTorque(-push);
        }

        private Entity Other => new(joint.Entity.World, joint.Value.Connected);
    }
}
