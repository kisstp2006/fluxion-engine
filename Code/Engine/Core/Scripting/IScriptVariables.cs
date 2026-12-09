// SPDX-License-Identifier: BSD-3-Clause
using System.Text.Json;
using Fluxion.Core.Scenes;

namespace Fluxion.Core.Scripting;

/// <summary>A script that a scene holds more of than its type's fields: keys of its own, such as a graph's variables,
/// whose names only the script knows. They are read before it starts, after its fields, and written after them.</summary>
public interface IScriptVariables
{
    /// <summary>A key the scene gives it that no field of its type has, with its value, which outlives the scene's
    /// reading only as the script keeps it; whether it took it. <paramref name="scene"/> finds the entity a UUID
    /// names, as it does for a field.</summary>
    bool ReadVariable(SceneReader scene, string name, JsonElement value);

    /// <summary>Writes its own keys with their values into <paramref name="scene"/>: those that differ from what a new
    /// one holds, an entity by its UUID.</summary>
    void WriteVariables(SceneWriter scene);
}
