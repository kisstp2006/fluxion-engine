// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Physics3D;

namespace Fluxion.Plugins.Physics3D;

// What touched in a step, told to what touched.
public sealed partial class PhysicsWorld3D
{
    private void Hear()
    {
        _begunStep.Clear();
        _endedStep.Clear();
        Collect(Physics.BeginEvents, _begunStep);
        Collect(Physics.EndEvents, _endedStep);
        _begunFrame.AddRange(_begunStep);
        _endedFrame.AddRange(_endedStep);
        _departed.Clear();
        foreach (var contact in _begunStep) Tell(contact, began: true);
        foreach (var contact in _endedStep) Tell(contact, began: false);
    }

    private void Collect(ReadOnlySpan<ContactEvent> events, List<Contact3D> into)
    {
        foreach (ref readonly var happened in events)
        {
            var first = EntityOf(happened.ShapeA);
            var second = EntityOf(happened.ShapeB);
            if (!first.IsNone && !second.IsNone) into.Add(new Contact3D(first, second, happened.Sensor));
        }
    }

    /// <summary>A contact sent to the objects on both sides of it that are still alive.</summary>
    private void Tell(Contact3D contact, bool began)
    {
        var first = ObjectOf(contact.A) is { IsNone: false } owner ? owner : contact.A;
        var second = ObjectOf(contact.B) is { IsNone: false } other ? other : contact.B;
        var messages = World.Messages;
        if (_entities.IsAlive(first))
        {
            if (began) messages.Send(first, new Collider3D.ContactBegan(second, contact.A, contact.B, contact.Sensor));
            else messages.Send(first, new Collider3D.ContactEnded(second, contact.A, contact.B, contact.Sensor));
        }
        if (_entities.IsAlive(second))
        {
            if (began) messages.Send(second, new Collider3D.ContactBegan(first, contact.B, contact.A, contact.Sensor));
            else messages.Send(second, new Collider3D.ContactEnded(first, contact.B, contact.A, contact.Sensor));
        }
    }
}
