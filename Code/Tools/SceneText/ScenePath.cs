// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SceneText;

/// <summary>A path to a value within a thing of a scene: keys and places in lists, <c>scripts/0/Speed</c>. A slash in a key is <c>~1</c> and a tilde <c>~0</c>,
/// so that a script may call a value "On/off".</summary>
public static class ScenePath
{
    private const char Within = '/', Tilde = '~';

    /// <summary>A key as it stands in a path.</summary>
    public static string Of(string key) => key.Contains(Tilde) || key.Contains(Within) ? key.Replace("~", "~0").Replace("/", "~1") : key;

    /// <summary>The keys and places that a path leads through.</summary>
    public static string[] Steps(string path)
    {
        var steps = path.Split(Within);
        if (path.Contains(Tilde))
            for (var at = 0; at < steps.Length; at++) steps[at] = steps[at].Replace("~1", "/").Replace("~0", "~");
        return steps;
    }
}
