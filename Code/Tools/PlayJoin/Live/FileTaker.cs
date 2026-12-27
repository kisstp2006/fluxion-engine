// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Text.Json;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Play;

namespace Fluxion.PlayJoin.Live;

/// <summary>Has the game read files again that the editor says are others by now, and tells what became of them once the frame was drawn that shows it.</summary>
internal sealed class FileTaker(LiveTalk talk, GameApplication application)
{
    private readonly List<(int Number, long Began, FilesReadAgain Files)> _atWork = [];

    /// <summary>Files are being read: the game goes on drawing, also where it stands still.</summary>
    public bool IsAtWork => _atWork.Count > 0;

    public void Take(JsonElement message)
    {
        var (began, paths, known) = (Stopwatch.GetTimestamp(), new List<string>(), new List<(AssetId, string)>());
        foreach (var file in message.ListOf("files"))
        {
            if (file.ValueKind != JsonValueKind.Object || file.TextOf("path") is not { } path || !path.StartsWith(AssetDatabase.ProjectScheme, StringComparison.Ordinal)) continue;
            paths.Add(path);
            if (AssetId.TryParse(file.TextOf("id"), out var id)) known.Add((id, path[AssetDatabase.ProjectScheme.Length..]));
        }
        application.Files.Assets.Follow(known);
        _atWork.Add((message.WholeOf("n"), began, new(application, paths)));
    }

    /// <summary>Between two frames: what is done by now was drawn in the last one.</summary>
    public void Tell()
    {
        for (var index = 0; index < _atWork.Count; index++)
        {
            var (number, began, files) = _atWork[index];
            if (!files.Outcome.IsDone) continue;
            _atWork.RemoveAt(index--);
            talk.Send(LiveWire.Reread, json =>
            {
                json.WriteNumber("n", number);
                json.WriteNumber("seconds", Math.Round(Stopwatch.GetElapsedTime(began).TotalSeconds, 3));
                foreach (var (name, paths) in (ReadOnlySpan<(string, IReadOnlyList<string>)>)[("read", files.Outcome.Read), ("kept", files.Outcome.Kept), ("wrong", files.Outcome.Wrong), ("loaded", files.Loaded), ("placed", files.Placed)])
                {
                    json.WriteStartArray(name);
                    foreach (var path in paths) json.WriteStringValue(path);
                    json.WriteEndArray();
                }
            });
        }
    }
}
