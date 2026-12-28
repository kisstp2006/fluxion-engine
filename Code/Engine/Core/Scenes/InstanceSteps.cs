// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

/// <summary>Where a part of an instance stands, from the instance inwards. Each step is what the part's UUID is made of
/// there: the bytes of the UUID a scene's file gives it, or its path in a model. An instance's root adds no step, so a
/// scene whose root is an instance itself counts as one.</summary>
internal sealed class InstanceSteps(byte[] step, InstanceSteps? next, bool isOfScene = false)
{
    private const int UuidBytes = 16;

    /// <summary>The step of an entity a scene's file gives <paramref name="uuid"/>, and the steps inside it.</summary>
    public static InstanceSteps Of(Uuid uuid, InstanceSteps? next)
    {
        var step = new byte[UuidBytes];
        uuid.WriteBytes(step);
        return new(step, next, isOfScene: true);
    }

    /// <summary>The UUID in the world of what a scene's file calls <paramref name="inFile"/>, for an instance of that file.</summary>
    public static Uuid OneStep(Uuid instance, Uuid inFile)
    {
        Span<byte> step = stackalloc byte[UuidBytes];
        inFile.WriteBytes(step);
        return Uuid.FromName(instance, step);
    }

    /// <summary>The part's UUID as it is seen where the instance has the UUID <paramref name="instance"/>.</summary>
    public Uuid From(Uuid instance)
    {
        for (var at = this; at is not null; at = at.Next) instance = Uuid.FromName(instance, at.Step);
        return instance;
    }

    /// <summary>These steps, and then <paramref name="inner"/>.</summary>
    public InstanceSteps Then(InstanceSteps? inner) => new(Step, Next?.Then(inner) ?? inner, IsOfScene);

    /// <summary>What is left of these steps behind those to an instance on the way; null where they do not lead through it, or end there.</summary>
    public InstanceSteps? Behind(InstanceSteps toInstance)
    {
        var rest = this;
        for (var above = toInstance; above is not null; above = above.Next)
        {
            if (rest is null || !rest.Step.AsSpan().SequenceEqual(above.Step)) return null;
            rest = rest.Next;
        }
        return rest;
    }

    /// <summary>What the file that made the part calls it when it is opened by itself, where these are the steps from the root of its instance;
    /// null for a part of a model, which has no UUIDs.</summary>
    public Uuid? InFile
    {
        get
        {
            if (!IsOfScene) return null;
            var uuid = new Uuid(Step);
            return Next?.From(uuid) ?? uuid;
        }
    }

    public bool IsLast => Next is null;
    /// <summary>The first of these steps alone, and what is behind it.</summary>
    public InstanceSteps First => IsLast ? this : new(Step, null, IsOfScene);
    public InstanceSteps? Rest => Next;

    private byte[] Step { get; } = step;
    /// <summary>The step is the UUID a scene's file has, and not a path in a model.</summary>
    private bool IsOfScene { get; } = isOfScene;
    private InstanceSteps? Next { get; } = next;
}

/// <summary>An entity an instance made, and its steps from the instance's root; null for the root.</summary>
internal readonly record struct InstancePart(EntityId Entity, InstanceSteps? Steps);
