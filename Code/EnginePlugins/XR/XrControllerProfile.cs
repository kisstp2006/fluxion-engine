// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fluxion.Core.Project;
using Fluxion.Xr;

namespace Fluxion.Plugins.XR;

/// <summary>A kind of controller the headset's runtime may have, and which of its inputs each of the rig's is: the path of its OpenXR
/// interaction profile and, by the names of <see cref="Inputs"/>, a path for both hands or one for the left and one for the right,
/// empty for a hand that has none.
/// <code>
/// { "path": "/interaction_profiles/valve/index_controller",
///   "inputs": { "aim": "/input/aim/pose", "grip": "/input/grip/pose", "trigger": "/input/trigger/value", "squeeze": "/input/squeeze/value",
///               "stick": "/input/thumbstick", "stick_press": "/input/thumbstick/click", "primary": "/input/a/click",
///               "secondary": "/input/b/click", "buzz": "/output/haptic" } }
/// </code></summary>
/// <param name="Needs">The OpenXR extension that brings the profile, passed over on a runtime without it; empty for one every runtime knows of.</param>
public sealed record XrControllerProfile(string Path, string Needs, IReadOnlyDictionary<string, (string Left, string Right)> Bound) : ISettingValue<XrControllerProfile>
{
    private const string PathKey = "path", NeedsKey = "needs", InputsKey = "inputs";

    /// <summary>The rig's inputs, as a profile names them.</summary>
    public static IReadOnlyList<string> Inputs { get; } = ["aim", "grip", "trigger", "squeeze", "stick", "stick_press", "primary", "secondary", "menu", "buzz"];

    private static readonly Dictionary<string, (string Left, string Right)> TouchInputs = new()
    {
        ["aim"] = Both("/input/aim/pose"), ["grip"] = Both("/input/grip/pose"), ["trigger"] = Both("/input/trigger/value"), ["squeeze"] = Both("/input/squeeze/value"),
        ["stick"] = Both("/input/thumbstick"), ["stick_press"] = Both("/input/thumbstick/click"), ["primary"] = ("/input/x/click", "/input/a/click"),
        ["secondary"] = ("/input/y/click", "/input/b/click"), ["menu"] = ("/input/menu/click", ""), ["buzz"] = Both("/output/haptic"),
    };

    /// <summary>The Touch controllers of a Quest 2 and the Touch Plus of a Quest 3.</summary>
    internal static XrControllerProfile[] Own { get; } = [new(XrPaths.OculusTouch, "", TouchInputs), new(XrPaths.MetaTouchPlus, XrExtensions.TouchPlus, TouchInputs)];

    /// <summary>The engine's own with <paramref name="added"/> after them, one of the same path in the place of the engine's.</summary>
    internal static IEnumerable<XrControllerProfile> With(XrControllerProfile[] added) => Own.Where(own => added.All(one => one.Path != own.Path)).Concat(added);

    private static (string, string) Both(string path) => (path, path);

    static bool ISettingValue<XrControllerProfile>.TryReadSetting(JsonElement value, [NotNullWhen(true)] out XrControllerProfile? read)
    {
        read = null;
        if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(InputsKey, out var inputs) || inputs.ValueKind != JsonValueKind.Object) return false;
        var (path, needs) = (TextOf(value, PathKey), TextOf(value, NeedsKey));
        if (needs is null || !XrPaths.IsValid(path, out _)) return false;
        var bound = new Dictionary<string, (string, string)>();
        foreach (var input in inputs.EnumerateObject())
        {
            if (!Inputs.Contains(input.Name)) return false;
            if (input.Value.ValueKind == JsonValueKind.String) bound[input.Name] = Both(input.Value.GetString()!);
            else if (input.Value.ValueKind == JsonValueKind.Array && input.Value.GetArrayLength() == XrControllers.HandCount && input.Value.EnumerateArray().All(hand => hand.ValueKind == JsonValueKind.String))
                bound[input.Name] = (input.Value[0].GetString()!, input.Value[1].GetString()!);
            else return false;
            var (left, right) = bound[input.Name];
            if (left.Length > 0 && !XrPaths.IsValid(left, out _) || right.Length > 0 && !XrPaths.IsValid(right, out _)) return false;
        }
        read = new XrControllerProfile(path!, needs, bound);
        return true;
    }

    /// <summary>The text under a key; empty where there is none, and null where it is no text.</summary>
    private static string? TextOf(JsonElement value, string key) =>
        !value.TryGetProperty(key, out var text) ? "" : text.ValueKind == JsonValueKind.String ? text.GetString() : null;

    static void ISettingValue<XrControllerProfile>.WriteSetting(Utf8JsonWriter writer, XrControllerProfile value)
    {
        writer.WriteStartObject();
        writer.WriteString(PathKey, value.Path);
        if (value.Needs.Length > 0) writer.WriteString(NeedsKey, value.Needs);
        writer.WriteStartObject(InputsKey);
        foreach (var name in Inputs)
        {
            if (!value.Bound.TryGetValue(name, out var paths)) continue;
            if (paths.Left == paths.Right) writer.WriteString(name, paths.Left);
            else
            {
                writer.WriteStartArray(name);
                writer.WriteStringValue(paths.Left);
                writer.WriteStringValue(paths.Right);
                writer.WriteEndArray();
            }
        }
        writer.WriteEndObject();
        writer.WriteEndObject();
    }
}
