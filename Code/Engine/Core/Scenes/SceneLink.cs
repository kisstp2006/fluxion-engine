// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

/// <summary>A field of a scene that points into a layer: kept as the scene has it, so that it is filled when the layer comes and
/// emptied when it goes.</summary>
/// <param name="Component">The component the field is of; null for a script's.</param>
/// <param name="Field">The field as the scene has it, with its key: <c>"target": "…"</c>.</param>
/// <param name="Targets">The UUIDs in it, as the file sees them.</param>
internal sealed record SceneLink(EntityId Owner, string? Component, Script? Script, string Key, string Field, Uuid[] Targets, SceneScope Scope)
{
    /// <summary>What the field held when it was last filled or emptied: one the game has changed since is the game's.</summary>
    public string Left { get; set; } = "";

    /// <summary>Whether something it points at is not there.</summary>
    public bool IsEmpty { get; set; }
}
