// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;

namespace Fluxion.SceneText;

/// <summary>Goes once through what the edits of a person do, on a small scene of its own: .NET compiles much of that when it is first used, for which the
/// first thing a person moves or adds would wait. Meant to be done beside the window as soon as a scene is there.</summary>
public static class SceneRehearsal
{
    private const string Text = """
        {
          "fluxion_scene": 3,
          "entities": [
            { "uuid": "00000000-0000-4000-8000-000000000001", "name": "One", "Transform3D": { "position": { "x": 1, "y": 0, "z": 0 } } },
            { "uuid": "00000000-0000-4000-8000-000000000002", "parent": "00000000-0000-4000-8000-000000000001", "name": "Two" }
          ]
        }
        """;
    private const string Added = """[ { "name": "Three", "Transform3D": {} }, { "name": "Four" } ]""";
    private const string Position = "Transform3D/position";

    /// <summary>On any thread. Nothing is left of it; where the disk takes no journal, it is done without.</summary>
    public static void Do()
    {
        try
        {
            var folder = Directory.CreateTempSubdirectory("fluxion-rehearsal-");
            try
            {
                var file = SceneFile.Read(Encoding.UTF8.GetBytes(Text), "rehearsal");
                using var journal = SceneJournal.Begin(folder.FullName, file);
                Edit(file);
                journal.Close(saved: true);
            }
            finally { folder.Delete(recursive: true); }
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException) { }
    }

    private static void Edit(SceneFile file)
    {
        var (one, two) = (file.Entities[0].Key, file.Entities[1].Key);
        using (var edit = file.Edit("rehearsal"))
        {
            edit.Set(one, Position, """{ "x": 2, "y": 0, "z": 0 }""");
            edit.Set(two, "name", "\"Other\"");
            edit.Set(two, Position, """{ "x": 0, "y": 3, "z": 0 }""");
            foreach (var added in edit.Add(Added, one, two)) edit.Set(added, Position, """{ "x": 0, "y": 0, "z": 4 }""");
            edit.Move(two, null, one);
            edit.Commit();
        }
        using (var edit = file.Edit("rehearsal"))
        {
            edit.Remove(two, "Transform3D");
            edit.Delete(one);
            edit.Commit();
        }
        while (file.History.CanUndo) file.History.Undo();
        while (file.History.CanRedo) file.History.Redo();
        file.ToBytes();
    }
}
