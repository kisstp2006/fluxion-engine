// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

/// <summary>What sort of fault a <see cref="SceneProblem"/> is.</summary>
public enum SceneProblemKind
{
    /// <summary>A value that is not what its field takes, or an entity that cannot hang from its parent.</summary>
    WrongValue,
    /// <summary>An asset or an instance's scene that is not there, or cannot be read.</summary>
    MissingFile,
    /// <summary>A component that no code here has, or whose plugin is off: its text is kept.</summary>
    UnknownComponent,
    UnknownScript,
    UnknownField,
    /// <summary>A UUID no entity of the scene or of the world has.</summary>
    MissingEntity,
    /// <summary>A script whose constructor threw: its text is kept.</summary>
    FailedScript,
    /// <summary>A message or a method that a connection names and no code here has, or something the method does not take.</summary>
    UnknownCall,
}

/// <summary>A fault of a scene that opened all the same: <see cref="SceneLoadOptions.Problems"/> lists them.</summary>
/// <param name="Entity">The entity it is on, by its UUID in the world; nil for none.</param>
/// <param name="Place">Where in the scene, such as <c>/entities/3/Sprite/width</c>, with the scene's path before it for
/// a scene inside the opened one.</param>
public sealed record SceneProblem(Uuid Entity, string Place, string Message, SceneProblemKind Kind);
