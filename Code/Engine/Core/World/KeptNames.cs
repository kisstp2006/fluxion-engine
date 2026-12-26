// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.World;

/// <summary>Names, each kept once by a number: what lets a component hold one as plain data. Numbers are never reused; nought is no name. Any thread may
/// ask.</summary>
public sealed class KeptNames
{
    private const int FirstRoom = 64;

    private readonly Lock _guard = new();
    private readonly Dictionary<string, int> _numbers = new(StringComparer.Ordinal) { [""] = 0 };
    private string[] _texts = new string[FirstRoom];
    private int _count = 1;

    public KeptNames() => _texts[0] = "";

    /// <summary>The number <paramref name="name"/> is kept by, kept now if it was not.</summary>
    public int NumberOf(string name)
    {
        lock (_guard)
        {
            if (_numbers.TryGetValue(name, out var known)) return known;
            if (_count == _texts.Length) Array.Resize(ref _texts, _count * 2);
            _texts[_count] = name;
            _numbers[name] = _count;
            return _count++;
        }
    }

    /// <summary>The name kept by <paramref name="number"/>; empty for none, or one never given.</summary>
    public string TextOf(int number)
    {
        var texts = Volatile.Read(ref _texts);
        return (uint)number < (uint)texts.Length ? texts[number] ?? "" : "";
    }
}
