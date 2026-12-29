// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Scripting;

/// <summary>
/// Has many scripts run in one call, where a call for each would cost more than what they do: those whose hooks run in a machine of its own, as the things of one
/// graph. Scripts that give the same <see cref="Script.ScriptCrowd"/> and stand one after another in their world are called through it, in their turn among the others; where only
/// a few stand together, each is called by itself as any script is.
/// <para>A member is a number of the crowd's own (<see cref="Script.CrowdMember"/>), never 0. A place that holds 0 is passed over, and each is to be read just before its
/// turn: who is switched off or taken away by one before it in the same frame is taken out in the middle of the call, and who is switched on is put in. Only what is done
/// straight in <see cref="World.GameWorld.Entities"/>, past the entity and its tree, is seen when the next walk begins.</para>
/// </summary>
public abstract class ScriptCrowd
{
    /// <summary>What each member's <see cref="Script.OnUpdate"/> would do, in this order. What goes wrong in one is reported here, and the others run on.</summary>
    protected internal abstract void Update(ReadOnlySpan<nint> members, float delta);

    /// <summary>The same of <see cref="Script.OnFixedUpdate"/>.</summary>
    protected internal abstract void FixedUpdate(ReadOnlySpan<nint> members, float delta);

    /// <summary>One of its scripts was switched on or off, or its entity was, or its <see cref="Script.Pause"/> is another now.</summary>
    protected internal virtual void Switched(Script script) { }
}
