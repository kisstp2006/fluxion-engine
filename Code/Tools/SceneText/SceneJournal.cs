// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32.SafeHandles;

namespace Fluxion.SceneText;

/// <summary>Writes each finished step of a scene to the disk before the edit's commit returns (the first ones of a very long
/// scene, whose text is written beside it, a moment later), so that work not saved
/// yet outlives a crash. Nobody waits until the disk itself has it, for which a busy one takes seconds: that goes on beside the edit. The text the scene had when the journal began lies beside it: the work can be brought back
/// even when the scene was changed meanwhile.</summary>
/// <remarks>The journal's file is held open while it is written, and only its own program can: one that is held is
/// somebody's work in progress, and is not found as lost.</remarks>
public sealed class SceneJournal : IDisposable
{
    internal const string Extension = ".journal", OpenedExtension = ".opened";
    /// <summary>What stands before and after the entities goes by these in place of a number in the list.</summary>
    private const int HeadIndex = -1, EndIndex = -2;
    private const int ChecksumBytes = 8;

    private readonly SceneFile _file;
    private readonly string _path;
    private readonly SafeFileHandle _handle;
    private readonly FileStream _stream;
    /// <summary>The lines the disk did not take, which are tried again with the next.</summary>
    private readonly List<byte[]> _waiting = [];
    /// <summary>Where the last whole line on the disk ends.</summary>
    private long _end;
    private bool _hasSteps, _isClosed;
    /// <summary>The text the journal began with, and its first line, being written beside the edit where there is much of it.</summary>
    private Task _opening = Task.CompletedTask;
    /// <summary>What the edit and the opening beside it both write.</summary>
    private readonly Lock _gate = new();
    private bool _isOpen, _isOpenedOnDisk;
    /// <summary>Has the disk take what was written, one time behind the other.</summary>
    private Task _flushing = Task.CompletedTask;
    private bool _isFlushWanted;
    private IOException? _writeFault, _flushFault;

    private SceneJournal(SceneFile file, string path, SafeFileHandle handle)
    {
        (_file, _path, _handle) = (file, path, handle);
        // Nothing is kept back in a buffer.
        _stream = new(handle, FileAccess.Write, bufferSize: 0, isAsync: true);
    }

    /// <summary>Why the last step could not be written, such as a full disk; null when all are. The work goes on without,
    /// and the person should be told.</summary>
    public IOException? Fault
    {
        get { lock (_gate) return _writeFault ?? _flushFault; }
    }

    /// <summary>Whether all it needs to give the work back is on the disk: the text it began with, and every step since.</summary>
    public bool IsWhole
    {
        get { lock (_gate) return _isOpen && _waiting.Count == 0 && _flushing.IsCompleted && Fault is null; }
    }

    /// <summary>Waits until the disk has the steps so far, or did not take them. For a very long text that is still being written it does not wait.</summary>
    public void WaitForDisk()
    {
        Task flushing;
        lock (_gate) flushing = _flushing;
        flushing.GetAwaiter().GetResult();
    }

    /// <summary>The text it began with could not be written, so that nothing can be given back by it whatever comes: another one is to be begun.</summary>
    public bool IsOfNoUse
    {
        get { lock (_gate) return !_isOpen && Fault is not null; }
    }

    /// <summary>Begins to write down the steps of a scene. After a save the journal is closed and another begun.</summary>
    public static SceneJournal Begin(string folder, SceneFile file)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}{Extension}");
        // The journal's own file first, as holding it is what keeps others away. Asynchronous, as a step could not be written else while the disk is taking the one before.
        var journal = new SceneJournal(file, path, File.OpenHandle(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, FileOptions.Asynchronous));
        // The pieces of a text are never written to again, so they can be read on another thread.
        var pieces = file.Pieces;
        var header = new JournalHeader(Path.GetFullPath(file.Name), [], file.DiskHash);
        const long Much = 1 << 20;
        if (pieces.Sum(piece => (long)piece.Length) >= Much) journal._opening = Task.Run(() => journal.TryWriteOpened(pieces, header));
        else
            try { journal.WriteOpened(pieces, header); }
            catch
            {
                journal.Close(saved: true);
                throw;
            }
        file.Journaling += journal.Write;
        file.Moving += journal.Note;
        return journal;
    }

    /// <summary>Nobody waits for it: that it could not be is told with the next step.</summary>
    private void TryWriteOpened(IReadOnlyList<ReadOnlyMemory<byte>> pieces, JournalHeader header)
    {
        try { WriteOpened(pieces, header); }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            lock (_gate) _writeFault = AsFault(refused);
        }
    }

    private void WriteOpened(IReadOnlyList<ReadOnlyMemory<byte>> pieces, JournalHeader header)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using (var beside = File.Create(OpenedPath(_path)))
        {
            foreach (var piece in pieces)
            {
                hash.AppendData(piece.Span);
                beside.Write(piece.Span);
            }
        }
        // Steps done meanwhile come behind the first line.
        lock (_gate)
        {
            _waiting.Insert(0, LineOf(JsonSerializer.SerializeToUtf8Bytes(header with { Opened = hash.GetHashAndReset() }, JournalJson.Default.JournalHeader)));
            _isOpen = true;
            WriteWaiting();
        }
        if (Fault is { } fault) throw fault;
    }

    /// <summary>Waits until the text it began with is on the disk, and the steps done meanwhile behind it.</summary>
    /// <returns>Whether it is there; where it is not, <see cref="Fault"/> says why.</returns>
    private bool HasOpened()
    {
        _opening.GetAwaiter().GetResult();
        return _isOpen;
    }

    /// <summary>Ends the journal: what is saved needs it no more, and what is not can be found again, unless
    /// <see cref="Fault"/> says that the disk did not take it even now.</summary>
    public void Close(bool saved)
    {
        if (_isClosed) return;
        _isClosed = true;
        _file.Journaling -= Write;
        _file.Moving -= Note;
        // The disk may have room again by now.
        if (HasOpened() && !saved && _waiting.Count > 0)
            lock (_gate) WriteWaiting();
        _flushing.GetAwaiter().GetResult();
        _stream.Dispose();
        if (saved || !_hasSteps) Delete(_path);
    }

    public void Dispose() => Close(saved: false);

    /// <summary>The work in a folder of journals that was neither saved nor thrown away, the newest first.</summary>
    public static IReadOnlyList<LostWork> Find(string folder)
    {
        if (!Directory.Exists(folder)) return [];
        var found = new List<LostWork>();
        foreach (var path in Directory.GetFiles(folder, "*" + Extension))
        {
            if (Lines(path) is not var (lines, isDamaged)) continue;
            // One ended before its first step has nothing to give back. One that is damaged had more, and is not thrown away unasked.
            if (lines.Count <= 1 && !isDamaged) Delete(path);
            else
            {
                var moves = lines.Skip(1).Select(PlaceIn).OfType<string>().ToList();
                var scene = moves.LastOrDefault() ?? (lines.Count == 0 ? "" : HeaderOf(lines[0]).Scene);
                found.Add(new(path, scene, Math.Max(lines.Count - 1, 0) - moves.Count, File.GetLastWriteTime(path)) { IsDamaged = isDamaged });
            }
        }
        return [.. found.OrderByDescending(work => work.Last)];
    }

    /// <summary>Makes the scene again as it was after the journal's last step, with the steps to undo.</summary>
    internal static SceneFile Restore(string path, bool withoutLast)
    {
        var (lines, _) = Lines(path) ?? throw new IOException($"{path} is held by another program");
        if (lines.Count == 0) throw new InvalidDataException($"{path} is no journal, or its first line is damaged");
        var header = HeaderOf(lines[0]);
        var opened = File.ReadAllBytes(OpenedPath(path));
        if (!SHA256.HashData(opened).AsSpan().SequenceEqual(header.Opened)) throw new InvalidDataException($"{OpenedPath(path)} is not the text {path} began with");
        var file = SceneFile.Read(opened, header.Scene);
        file.DiskHash = header.OnDisk;
        if (lines.Skip(1).Select(PlaceIn).OfType<string>().LastOrDefault() is { } moved) file.MovedTo(moved);
        foreach (var line in lines.Skip(1).Where(line => PlaceIn(line) is null).SkipLast(withoutLast ? 1 : 0)) Replay(file, JsonSerializer.Deserialize(line, JournalJson.Default.JournalStep)!);
        return file;
    }

    /// <summary>Notes behind the last whole line of a journal that no program holds where the scene's file is by now.</summary>
    internal static void NoteMove(string path, string movedTo)
    {
        // Behind a damaged line nothing is read, and what is there may be of worth to somebody.
        if (Lines(path) is not var (lines, isDamaged) || isDamaged || lines.Count == 0) return;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None);
        var end = lines.Sum(line => (long)LineOf(line).Length);
        stream.SetLength(end);
        stream.Position = end;
        stream.Write(LineOf(JsonSerializer.SerializeToUtf8Bytes(new JournalMove(Path.GetFullPath(movedTo)), JournalJson.Default.JournalMove)));
        stream.Flush(flushToDisk: true);
    }

    internal static void Delete(string path)
    {
        File.Delete(path);
        File.Delete(OpenedPath(path));
    }

    private static string OpenedPath(string path) => Path.ChangeExtension(path, OpenedExtension);

    private void Write(SceneStep step)
    {
        _hasSteps = true;
        // An entity goes by its place in the list as the step left it, which holds for one without a UUID too.
        var places = new Dictionary<Guid, int>();
        foreach (var cut in step.Texts) places[cut.Entity] = EndIndex;
        for (var index = 0; index < _file.Entities.Count; index++)
            if (places.ContainsKey(_file.Entities[index].Key)) places[_file.Entities[index].Key] = index;
        if (places.ContainsKey(SceneFile.HeadKey)) places[SceneFile.HeadKey] = HeadIndex;
        var line = new JournalStep(step.Kind, step.Name,
            [.. step.Lists.Select(cut => new JournalList(cut.From, cut.To, cut.From < 0 ? cut.Entity.Text.ToArray() : null))],
            [.. step.Texts.Select(cut => new JournalText(places[cut.Entity], cut.Place, cut.Before.Length, cut.After.ToArray()))]);
        Write(JsonSerializer.SerializeToUtf8Bytes(line, JournalJson.Default.JournalStep));
    }

    private void Note(string path) => Write(JsonSerializer.SerializeToUtf8Bytes(new JournalMove(Path.GetFullPath(path)), JournalJson.Default.JournalMove));

    /// <summary>Where the scene's file went by this line; null for one that is a step.</summary>
    private static string? PlaceIn(byte[] line) => line.AsSpan().StartsWith("{\"MovedTo\""u8) ? JsonSerializer.Deserialize(line, JournalJson.Default.JournalMove)!.MovedTo : null;

    /// <summary>Writes a line behind its checksum.</summary>
    private void Write(byte[] json)
    {
        lock (_gate)
        {
            _waiting.Add(LineOf(json));
            // While the text it began with is still being written, whoever writes that writes this too, and nobody waits.
            if (_isOpen) WriteWaiting();
        }
    }

    private static byte[] LineOf(byte[] json) => [.. Encoding.ASCII.GetBytes(ChecksumOf(json)), (byte)' ', .. json, (byte)'\n'];

    /// <summary>Writes what is not in the file yet, and has the disk take it. After a failure the half that was written is written over.</summary>
    private void WriteWaiting()
    {
        try
        {
            if (_stream.Position != _end)
            {
                _stream.Position = _end;
                _stream.SetLength(_end);
            }
            foreach (var line in _waiting) _stream.Write(line);
            (_end, _writeFault) = (_stream.Position, null);
            _waiting.Clear();
            FlushLater();
        }
        catch (IOException fault)
        {
            _writeFault = fault;
        }
    }

    private void FlushLater()
    {
        // One that has not begun yet takes this along.
        if (_isFlushWanted) return;
        _isFlushWanted = true;
        _flushing = _flushing.ContinueWith(_ => Flush(), TaskScheduler.Default);
    }

    private void Flush()
    {
        lock (_gate) _isFlushWanted = false;
        IOException? fault = null;
        try
        {
            if (!_isOpenedOnDisk)
            {
                using var beside = File.OpenHandle(OpenedPath(_path), FileMode.Open, FileAccess.Write);
                RandomAccess.FlushToDisk(beside);
                _isOpenedOnDisk = true;
            }
            RandomAccess.FlushToDisk(_handle);
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException) { fault = AsFault(refused); }
        lock (_gate) _flushFault = fault;
    }

    private static IOException AsFault(Exception refused) => refused as IOException ?? new IOException(refused.Message, refused);

    /// <summary>The whole lines of a journal up to the first that is torn or damaged, without their checksums; null when a
    /// program holds it or it is gone. Only the last line can be torn, by the end of its program: it is damaged when
    /// another line end follows.</summary>
    private static (List<byte[]> Lines, bool IsDamaged)? Lines(string path)
    {
        byte[] bytes;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
        }
        catch (Exception held) when (held is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        const int BeforeJson = ChecksumBytes * 2 + 1;
        var lines = new List<byte[]>();
        var rest = bytes.AsSpan();
        for (; rest.IndexOf((byte)'\n') is > BeforeJson and var length; rest = rest[(length + 1)..])
        {
            var json = rest[BeforeJson..length].ToArray();
            if (!rest[..(BeforeJson - 1)].SequenceEqual(Encoding.ASCII.GetBytes(ChecksumOf(json)))) break;
            lines.Add(json);
        }
        return (lines, rest.Contains((byte)'\n'));
    }

    private static string ChecksumOf(byte[] json) => Convert.ToHexString(SHA256.HashData(json).AsSpan(..ChecksumBytes));

    private static JournalHeader HeaderOf(byte[] line) => JsonSerializer.Deserialize(line, JournalJson.Default.JournalHeader)!;

    private static void Replay(SceneFile file, JournalStep line)
    {
        // As when the step was done, the UUID of one that goes is free for one that comes.
        var taken = line.Lists.Length == 0 ? [] : file.Keys.Except(line.Lists.Where(cut => cut.From >= 0 && cut.To < 0).Select(cut => file.Entities[cut.From].Key)).ToHashSet();
        var lists = line.Lists.Select(cut => new SceneListCut(cut.From >= 0 ? file.Entities[cut.From] : Added(cut.Text!), cut.From, cut.To)).ToList();
        new SceneStep(line.Kind, line.Name, [], lists).ApplyLists(file);
        // Cuts of one text are done one after the other, so each finds what the ones before it left.
        var texts = new List<SceneTextCut>();
        for (var at = 0; at < line.Texts.Length;)
        {
            var number = line.Texts[at].Entity;
            var pieces = new List<TextPiece>();
            for (; at < line.Texts.Length && line.Texts[at].Entity == number; at++) pieces.Add(new(line.Texts[at].Place, line.Texts[at].Length, line.Texts[at].Text));
            var piece = number switch { HeadIndex => file.Head, EndIndex => file.End, _ => file.Entities[number] };
            texts.AddRange(TextPiece.CutsOf(piece.Key, piece.Text, pieces));
        }
        var step = new SceneStep(line.Kind, line.Name, texts, lists);
        step.ApplyTexts(file);
        file.History.Note(step);

        SceneEntity Added(byte[] text)
        {
            var uuid = new SceneEntity(Guid.Empty, text).Uuid;
            return new(uuid is { } own && taken.Add(own) ? own : Guid.NewGuid(), text);
        }
    }
}

/// <summary>Work that was not saved when its program ended.</summary>
public sealed record LostWork(string Journal, string ScenePath, int Steps, DateTime Last)
{
    /// <summary>Whether the journal is damaged behind its last readable step, and what came after cannot be brought back.
    /// Where even its first line cannot be read, the scene's path is empty and there is nothing to restore.</summary>
    public bool IsDamaged { get; init; }

    /// <summary>The scene as it was after the last step, or before it, should that step be what ends the program. The
    /// scene's file is left alone, and so is the journal.</summary>
    public SceneFile Restore(bool withoutLast = false) => SceneJournal.Restore(Journal, withoutLast);

    public void Discard() => SceneJournal.Delete(Journal);

    /// <summary>The scene's file is at another path by now, where this work is to be found with it.</summary>
    public void MovedTo(string path) => SceneJournal.NoteMove(Journal, path);
}

/// <summary>A journal's first line: the scene's path, the hash of the text beside the journal, and that of the scene's
/// file as it was last read or saved.</summary>
internal sealed record JournalHeader(string Scene, byte[] Opened, byte[] OnDisk);

internal sealed record JournalStep(SceneStepKind Kind, string Name, JournalList[] Lists, JournalText[] Texts);

/// <summary>The scene's file was moved while there was work in it that is not saved.</summary>
internal sealed record JournalMove(string MovedTo);

/// <summary>An entity that came, went or moved. Only one that came needs its text.</summary>
internal sealed record JournalList(int From, int To, byte[]? Text);

/// <summary>The bytes that stand in an entity's text now, in place of so many before.</summary>
internal sealed record JournalText(int Entity, int Place, int Length, byte[] Text);

/// <summary>The bytes of a cut may be half a letter, so they are written in base 64, as the serializer writes bytes.</summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(JournalHeader)), JsonSerializable(typeof(JournalStep)), JsonSerializable(typeof(JournalMove))]
internal sealed partial class JournalJson : JsonSerializerContext;
