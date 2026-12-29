// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Scenes;

namespace Fluxion.Core.Scripting;

/// <summary>A script that a scene holds more of than its type's fields: keys of its own, such as a graph's variables,
/// whose names only the script knows. They are read before it starts, in the order the scene has them among its fields, and written after them. A person
/// who changes one in a running game gives it to a script that has started, which has it from then on.</summary>
public interface IScriptVariables
{
    /// <summary>A key the scene gives it that no field of its type has, with its value at <paramref name="value"/>,
    /// which outlives the scene's reading only as the script keeps it: whether it took it, reading the value to its
    /// end, or left it where it was. <paramref name="scene"/> finds the entity a UUID names, as it does for a field.</summary>
    bool ReadVariable(SceneReader scene, string name, ref Utf8JsonReader value);

    /// <summary>Writes its own keys with their values into <paramref name="scene"/>: those that differ from what a new
    /// one holds, or all where <see cref="SceneWriter.WritesAll"/> says so, an entity by its UUID.</summary>
    void WriteVariables(SceneWriter scene);

    /// <summary>Writes all of its own keys with what a new one like it holds; none where nobody knows that yet.</summary>
    void WriteStandards(SceneWriter scene) { }

    /// <summary>A person takes back what the key was given, after which it has been given what a new one holds: it goes on with
    /// what a new one holds when the code of that is another.</summary>
    void TakeBack(string name) { }
}
