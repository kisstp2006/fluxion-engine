// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.XR;

namespace Fluxion.Plugins.XRBody;

/// <summary>
/// Steps after a body that moves: each foot stands where it was put until the body has gone too far from it, and then
/// swings to where the body will be when it lands, one foot at a time. Lengths are in metres for a body of a person's usual
/// size, and times its size for another.
/// </summary>
internal sealed class Footsteps
{
    /// <summary>How far from under its hip a foot may stand before it steps, how far once the body rests, and how long that
    /// takes, in seconds.</summary>
    private const float Astray = 0.14f, AstrayAtRest = 0.05f, RestsAfter = 0.35f;
    /// <summary>How far a foot may be turned from the body before it steps, in radians.</summary>
    private const float Twisted = 0.6f;
    /// <summary>How long a step takes, standing and at the fastest, in seconds, and the speed that is, in metres a second.</summary>
    private const float SlowStep = 0.32f, QuickStep = 0.2f, QuickSpeed = 2.5f;
    /// <summary>How high a foot is lifted, and how far its toes point down as it is, in radians.</summary>
    private const float Lift = 0.09f, ToesDown = 0.35f;
    /// <summary>Slower than this the body rests, in metres a second.</summary>
    private const float Resting = 0.1f;
    /// <summary>Farther than this the body did not walk but was put somewhere else.</summary>
    private const float Leap = 1.2f;
    /// <summary>Most of the way through one foot's step the other may start.</summary>
    private const float NextStarts = 0.85f;

    private struct Foot
    {
        public Vector3 From, Now;
        public float FromYaw, Yaw;
        /// <summary>How far through its step, 1 while it stands.</summary>
        public float Step;
    }

    private readonly Foot[] _feet = new Foot[2];
    private bool _standing;
    private float _rested;

    /// <summary>Where a foot is over the floor's plane, and how it is turned: about the upright, then its toes down.</summary>
    public (Vector3 Place, Quaternion Turn) this[XrHand side]
    {
        get
        {
            ref readonly var foot = ref _feet[(int)side];
            return (foot.Now, Quaternion.CreateFromAxisAngle(Vector3.UnitY, foot.Yaw) *
                              Quaternion.CreateFromAxisAngle(Vector3.UnitX, ToesDown * MathF.Sin(foot.Step * MathF.PI)));
        }
    }

    /// <summary>Forgets where the feet stood: they start under the body.</summary>
    public void Reset() => _standing = false;

    /// <summary>The next frame of the feet: <paramref name="left"/> and <paramref name="right"/> are where they would
    /// stand under the body as it is, whose way is <paramref name="yaw"/> and speed <paramref name="velocity"/>.</summary>
    public void Update(Vector3 left, Vector3 right, float yaw, Vector3 velocity, float size, float seconds)
    {
        ReadOnlySpan<Vector3> homes = [left, right];
        var speed = velocity.Length();
        _rested = speed < Resting * size ? _rested + seconds : 0;
        if (!_standing || Vector3.Distance(_feet[0].Now, left) > Leap * size)
        {
            for (var side = 0; side < _feet.Length; side++) _feet[side] = new Foot { From = homes[side], Now = homes[side], FromYaw = yaw, Yaw = yaw, Step = 1 };
            _standing = true;
            return;
        }

        var length = float.Lerp(SlowStep, QuickStep, Math.Clamp(speed / (QuickSpeed * size), 0, 1));
        var allowed = (_rested > RestsAfter ? AstrayAtRest : Astray) * size;
        var (farthest, how) = (-1, 1f);
        for (var side = 0; side < _feet.Length; side++)
        {
            ref var foot = ref _feet[side];
            if (foot.Step < 1)
            {
                foot.Step = MathF.Min(foot.Step + seconds / length, 1);
                var through = foot.Step * foot.Step * (3 - 2 * foot.Step);
                // It lands ahead, so that the body passes over it in the middle of its stand.
                var landing = homes[side] + velocity * (length * (1 - foot.Step + 0.5f));
                foot.Now = Vector3.Lerp(foot.From, landing, through) + Vector3.UnitY * (Lift * size * MathF.Sin(foot.Step * MathF.PI));
                foot.Yaw = foot.FromYaw + Shortest(yaw - foot.FromYaw) * through;
                continue;
            }
            foot.Now.Y = homes[side].Y;
            var astray = MathF.Max(Vector3.Distance(foot.Now, homes[side]) / allowed, MathF.Abs(Shortest(yaw - foot.Yaw)) / Twisted);
            if (astray > how) (farthest, how) = (side, astray);
        }
        if (farthest < 0 || _feet[1 - farthest].Step < NextStarts) return;
        ref var next = ref _feet[farthest];
        (next.From, next.FromYaw, next.Step) = (next.Now, next.Yaw, 0);
    }

    internal static float Shortest(float turn) => MathF.IEEERemainder(turn, MathF.Tau);
}
