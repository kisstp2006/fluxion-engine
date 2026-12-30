// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Animation.Evaluation;

/// <summary>Why a track moves nothing of an entity.</summary>
public enum TrackProblem : byte
{
    None,
    /// <summary>The entity is not there, or none is where the track's path leads.</summary>
    NoEntity,
    /// <summary>No component has the name the property starts with: a plugin or the game's code may bring it.</summary>
    UnknownComponent,
    /// <summary>The entity has none of the component. The track is bound all the same, and moves it once it is there.</summary>
    NoComponent,
    NoField,
    /// <summary>The field is there, but is nothing that values between two others mean something of: a resource, an entity, a text.</summary>
    CannotMove,
    NoSkeleton,
    NoBone,
    NoMorphs,
    NoMorph,
    NoExpressions,
    NoExpression,
    NoAvatar,
}

public static class TrackProblems
{
    /// <summary>The problem in words, to be put after the track's name; empty for none.</summary>
    public static string Reason(this TrackProblem problem) => problem switch
    {
        TrackProblem.None => "",
        TrackProblem.NoEntity => "the entity does not exist",
        TrackProblem.UnknownComponent => "the component does not exist",
        TrackProblem.NoComponent => "the entity has no such component",
        TrackProblem.NoField => "the field does not exist",
        TrackProblem.CannotMove => "a field of this type cannot be animated",
        TrackProblem.NoSkeleton => "the entity has no loaded skeleton",
        TrackProblem.NoBone => "the bone does not exist",
        TrackProblem.NoMorphs => "the entity's mesh has no loaded morph targets",
        TrackProblem.NoMorph => "the morph target does not exist",
        TrackProblem.NoExpressions => "the entity has no loaded expressions",
        TrackProblem.NoExpression => "the expression does not exist",
        _ => "the entity has no loaded avatar",
    };
}
