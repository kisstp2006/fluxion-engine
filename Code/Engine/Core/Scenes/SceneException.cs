// SPDX-License-Identifier: MIT OR Apache-2.0

namespace Fluxion.Core.Scenes;

/// <summary>A scene that is wrong: what is wrong, and where, such as <c>/entities/3/Sprite/width</c>.</summary>
public sealed class SceneException(string message) : FormatException(message)
{
    /// <summary>Where in its file, and what is wrong there, apart: what a <see cref="SceneProblem"/> says.</summary>
    internal string? Place { get; init; }
    internal string Reason { get; init; } = message;
    internal SceneProblemKind Kind { get; init; }
    /// <summary>Nothing is wrong but that a plugin is off: see <see cref="SceneReader.FailWithoutService"/>.</summary>
    internal bool IsWithoutService { get; init; }
}
