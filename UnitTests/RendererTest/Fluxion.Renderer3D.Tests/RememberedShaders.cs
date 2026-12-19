// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Fluxion.Core.Graphics;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The shaders each group asked the 3D renderer for on each backend, kept with the references between runs,
/// so that a run compiles those of its groups ahead, on every core, before any device opens. After a shader changes,
/// every one of them is new to the shader cache, and Direct3D 11 would otherwise compile them one mix at a time as the
/// groups reach them. One that no group has asked for in <see cref="KeptDays"/> days is forgotten.</summary>
sealed class RememberedShaders
{
    private const int KeptDays = 14;
    private const string FileName = "shaders.txt";
    private const string NoSurfaces = "-";

    private readonly TestRun _run;
    private readonly string _file = Path.Combine(References.Folder, FileName);
    private readonly Dictionary<(string Group, Backend Backend, ShaderLibrary3D.Variant Variant), DateOnly> _asked = [];

    public RememberedShaders(TestRun run)
    {
        _run = run;
        Read();
        ShaderLibrary3D.Asked += Heard;
    }

    /// <summary>What the groups the run wants asked for on <paramref name="backends"/>, compiled ahead; said with how
    /// long it took. A shader this tree does not have (another tree's, run with the same references) is left out: this
    /// is only a warm-up.</summary>
    public void CompileAhead(IReadOnlySet<Backend> backends)
    {
        List<(Backend, ShaderLibrary3D.Variant)> wanted;
        lock (_asked)
            wanted = [.. _asked.Keys.Where(asked => _run.Wants(asked.Group) && backends.Contains(asked.Backend)
                                                    && ShaderLibrary3D.Embeds(asked.Variant.Name))
                                    .Select(asked => (asked.Backend, asked.Variant)).Distinct()];
        if (wanted.Count == 0) return;
        var started = Stopwatch.GetTimestamp();
        ShaderLibrary3D.CompileAhead(ShaderCache.Hooks, wanted);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{wanted.Count} shaders the groups asked for before, compiled ahead in {Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s"));
    }

    /// <summary>What this run's groups asked for, written with what other runs asked for in the last
    /// <see cref="KeptDays"/> days, those that ended meanwhile included; whole or not at all, so that runs side by side
    /// never read half of it.</summary>
    public void Write()
    {
        ShaderLibrary3D.Asked -= Heard;
        var oldest = DateOnly.FromDateTime(DateTime.Today).AddDays(-KeptDays);
        var text = new StringBuilder();
        lock (_asked)
        {
            Read();
            foreach (var ((group, backend, variant), day) in _asked)
            {
                if (day < oldest) continue;
                var surfaces = variant.Surfaces is null ? NoSurfaces : Convert.ToBase64String(Encoding.UTF8.GetBytes(variant.Surfaces));
                text.Append(CultureInfo.InvariantCulture,
                    $"{day:yyyy-MM-dd}\t{group}\t{backend}\t{variant.Name}\t{variant.Features}\t{(variant.DepthOnly ? 1 : 0)}\t{surfaces}\n");
            }
        }
        try
        {
            Directory.CreateDirectory(References.Folder);
            var partial = $"{_file}.{Environment.ProcessId}.part";
            File.WriteAllText(partial, text.ToString());
            File.Move(partial, _file, overwrite: true);
        }
        catch (IOException)
        {
            // Another run holds the list; what this one heard is asked for again next time.
        }
    }

    /// <summary>The list as the last run to write it left it, each entry kept with the later of its two days.</summary>
    private void Read()
    {
        string[] lines;
        try
        {
            lines = File.ReadAllLines(_file);
        }
        catch (IOException)
        {
            return;
        }
        foreach (var line in lines)
        {
            var fields = line.Split('\t');
            if (fields.Length != 7 || !DateOnly.TryParseExact(fields[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                || !Enum.TryParse<Backend>(fields[2], out var backend) || !uint.TryParse(fields[4], CultureInfo.InvariantCulture, out var features))
                continue;
            var surfaces = fields[6] == NoSurfaces ? null : Encoding.UTF8.GetString(Convert.FromBase64String(fields[6]));
            var asked = (fields[1], backend, new ShaderLibrary3D.Variant(fields[3], features, surfaces, fields[5] == "1"));
            if (!_asked.TryGetValue(asked, out var known) || known < day) _asked[asked] = day;
        }
    }

    private void Heard(Backend backend, ShaderLibrary3D.Variant variant)
    {
        if (_run.Group is not { } group) return;
        lock (_asked) _asked[(group, backend, variant)] = DateOnly.FromDateTime(DateTime.Today);
    }
}
