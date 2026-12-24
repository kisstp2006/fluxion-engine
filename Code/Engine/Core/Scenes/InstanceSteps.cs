// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

/// <summary>Where a part of an instance stands, from the instance inwards. Each step is what the part's UUID is made of
/// there: the bytes of the UUID a scene's file gives it, or its path in a model. An instance's root adds no step, so a
/// scene whose root is an instance itself counts as one.</summary>
internal sealed class InstanceSteps(byte[] step, InstanceSteps? next)
{
    private const int UuidBytes = 16;

    /// <summary>The step of an entity a scene's file gives <paramref name="uuid"/>, and the steps inside it.</summary>
    public static InstanceSteps Of(Uuid uuid, InstanceSteps? next)
    {
        var step = new byte[UuidBytes];
        uuid.WriteBytes(step);
        return new(step, next);
    }

    /// <summary>The part's UUID as it is seen where the instance has the UUID <paramref name="instance"/>.</summary>
    public Uuid From(Uuid instance)
    {
        for (var at = this; at is not null; at = at.Next) instance = Uuid.FromName(instance, at.Step);
        return instance;
    }

    /// <summary>These steps, and then <paramref name="inner"/>.</summary>
    public InstanceSteps Then(InstanceSteps? inner) => new(Step, Next?.Then(inner) ?? inner);

    private byte[] Step { get; } = step;
    private InstanceSteps? Next { get; } = next;
}

/// <summary>An entity an instance made, and its steps from the instance's root; null for the root.</summary>
internal readonly record struct InstancePart(EntityId Entity, InstanceSteps? Steps);
