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
        TrackProblem.NoEntity => "there is no such entity",
        TrackProblem.UnknownComponent => "no component has this name",
        TrackProblem.NoComponent => "the entity does not have this component",
        TrackProblem.NoField => "there is no field with this name",
        TrackProblem.CannotMove => "a field of this kind cannot be animated",
        TrackProblem.NoSkeleton => "the entity has no skeleton, or its skeleton is not loaded",
        TrackProblem.NoBone => "there is no bone with this name",
        TrackProblem.NoMorphs => "the entity's mesh has no morphs, or they are not loaded",
        TrackProblem.NoMorph => "the mesh has no morph with this name",
        TrackProblem.NoExpressions => "the entity has no expressions, or they are not loaded",
        TrackProblem.NoExpression => "there is no expression with this name",
        _ => "the entity is no avatar, or its avatar is not loaded",
    };
}
