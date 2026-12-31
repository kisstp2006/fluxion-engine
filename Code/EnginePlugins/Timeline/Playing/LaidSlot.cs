// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline.Tracks;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>A value laid over a field, a bone, a morph or an expression, and what is under it: what a track of one's own lays with
/// (<see cref="Of"/>). Lifted, it leaves what others wrote there since; what they wrote is what it lies over next.</summary>
public sealed class LaidSlot
{
    private const string PlaceComponent = "Transform3D.", MorphField = "MorphWeights3D.weights", ExpressionComponent = "Expressions3D.";

    private readonly AnimationRig _rig;
    private readonly int _slot;
    private readonly LaidPlace? _place;
    /// <summary>The field that it lies over, by the names of a scene, <c>Transform2D.x,y</c>; empty for a bone, which is no part of a component.</summary>
    private readonly string _name;
    /// <summary>For a component's field, whose bytes may say more than a track's value does; null for the rest.</summary>
    private readonly LaidBytes? _bytes;
    /// <summary>Whether what is added to a person's bone turns it in the person's space.</summary>
    private readonly bool _turnsFirst;
    /// <summary>What was there and what was laid, for all but a component's field.</summary>
    private TrackValue _under, _laid;
    private bool _isLaid;

    internal LaidSlot(GameWorld world, AnimationRig rig, AnimationTrack track, in BoundTrack bound)
    {
        (_rig, _slot, _place, _turnsFirst) = (rig, bound.Slot, LaidPlace.Of(world, rig, bound.Slot), bound.Fitted);
        ref readonly var target = ref rig.SlotAt(bound.Slot);
        if (target is { Kind: SlotKind.Property, Field: { } field }) _bytes = new LaidBytes(world, target.Entity, field);
        _name = target.Kind switch
        {
            // A person's bone that is an entity of its own is moved by its transform.
            SlotKind.Property => bound.Fitted ? PlaceComponent + track.Property : track.Property,
            SlotKind.Morph => MorphField,
            SlotKind.Expression => ExpressionComponent + NameOf(target),
            _ => "",
        };
    }

    /// <summary>The field that an expression's weight is kept in.</summary>
    private static string NameOf(in SlotTarget expression) =>
        expression.Expressions!.Expressions[expression.Index].Preset is { } preset ? JsonNamingPolicy.SnakeCaseLower.ConvertName(preset.ToString()) : "custom";

    /// <summary>What lays over a field of the role, <c>Camera3D.field_of_view</c>; null where it has none, which the binder is told.</summary>
    public static LaidSlot? Of(TrackBinder binder, string field)
    {
        var track = new AnimationTrack("", field);
        var bound = binder.Rig.Bind(track, binder.Entity, out var problem);
        if (problem != TrackProblem.None) binder.Refuse($"{field}: {problem.Reason()}");
        return bound is { } found ? new LaidSlot(binder.World, binder.Rig, track, found) : null;
    }

    /// <summary>Whether it lies over the place of one of some things: see <see cref="TrackPlaying.CanMove"/>.</summary>
    public bool IsPlaceOf(IReadOnlySet<EntityId> things, bool hasBones)
    {
        ref readonly var target = ref _rig.SlotAt(_slot);
        return things.Contains(target.Entity) && (_place is not null || hasBones && target.Kind == SlotKind.Bone);
    }

    /// <summary>The value that is there; none where nothing can hold it now.</summary>
    public TrackValue Now => _rig.TryRead(_slot, out var value) ? value : default;

    /// <summary>Whether it lies now over a field of a component, or over a part of it.</summary>
    public bool Moves(EntityId entity, string component, string field)
    {
        if (!_isLaid || _rig.SlotAt(_slot).Entity != entity) return false;
        return IsPartOf(_name, component, field);
    }

    /// <summary>Whether what a track calls <c>Transform2D.x,y</c> is a field of a component, a part of it, or what it is a part of.</summary>
    internal static bool IsPartOf(string name, string component, string field)
    {
        if (!name.StartsWith(component, StringComparison.Ordinal) || name.Length <= component.Length || name[component.Length] != '.') return false;
        foreach (var range in name.AsSpan(component.Length + 1).Split(','))
        {
            var part = name.AsSpan(component.Length + 1)[range].Trim();
            if (IsUnder(part, field) || IsUnder(field, part)) return true;
        }
        return false;
    }

    private static bool IsUnder(ReadOnlySpan<char> name, ReadOnlySpan<char> over) =>
        name.StartsWith(over, StringComparison.Ordinal) && (name.Length == over.Length || name[over.Length] is '.' or '[');

    /// <summary>Lays <paramref name="value"/> over what is there, part of the way to it with a <paramref name="weight"/> under one. Once between two
    /// lifts.</summary>
    /// <param name="over">Whether it stands in the place of what is there, or is added to it or multiplies it.</param>
    public void Lay(in TrackValue value, float weight = 1, TrackOver over = TrackOver.Set)
    {
        if (value.IsNone) return;
        if (_bytes is null)
        {
            if (!_rig.TryRead(_slot, out _under)) return;
            _rig.Put(_slot, Between(_under, value, weight, over));
            _isLaid = _rig.TryRead(_slot, out _laid);
        }
        else
        {
            // Its bytes say what was there: as a value it is asked for only where the new one is made of it.
            var under = value;
            var isAsked = weight < 1 || over != TrackOver.Set;
            if ((isAsked && !_rig.TryRead(_slot, out under)) || !_bytes.Keep()) return;
            _rig.Put(_slot, isAsked ? Between(under, value, weight, over) : value);
            _isLaid = _bytes.Settle();
        }
        _place?.IsMoved();
    }

    private TrackValue Between(in TrackValue under, in TrackValue value, float weight, TrackOver over)
    {
        var whole = ValueOver.Of(under, value, over, _turnsFirst);
        return weight >= 1 ? whole : TrackValue.Lerp(under, whole, weight);
    }

    /// <summary>Takes it off again, unless another has written there since.</summary>
    public void Lift()
    {
        if (!_isLaid) return;
        _isLaid = false;
        if (_bytes is not null)
        {
            if (!_bytes.Lift()) return;
        }
        else if (_rig.TryRead(_slot, out var now) && now == _laid) _rig.Put(_slot, _under);
        else return;
        _place?.IsMoved();
    }

    /// <summary>Leaves the value there, no longer its own.</summary>
    public void Leave()
    {
        _isLaid = false;
        _bytes?.Leave();
    }
}
