// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Fluxion.Renderer3D;
using Fluxion.ShaderCompiler;

/// <summary>The numbers C# writes by a name and the shaders read by the same one: a texel moved or a flag renumbered on
/// one side alone is found here, and so is a shader that no longer compiles.</summary>
static partial class SharedNames
{
    public static void Run(Action<bool, string> check)
    {
        Same(check, "look.fxs", "material_texel_", NumbersOf(typeof(MaterialTexel)));
        Same(check, "lights.fxs", "light_texel_", NumbersOf(typeof(LightTexel)));
        Same(check, "decals.fxs", "decal_texel_", NumbersOf(typeof(DecalTexel)));
        Same(check, "look.fxs", "view_", NumbersOf(typeof(DebugView3D)));
        // Of the material's flags, the shaders name those they ask for.
        var flags = NumbersOf(typeof(MaterialFeatures));
        foreach (var (name, number) in ShaderNumbers("look.fxs", "material_").Where(named => !named.Key.StartsWith("texel", StringComparison.Ordinal)))
            check(flags.TryGetValue(name, out var flag) && flag == number, $"look.fxs's material flag {name} is {number}, the renderer's {flag}");
        check(ShaderNumbers("look.fxs", "materials_per_")["row"] == MaterialTable.MaterialsPerRow, "the shaders find a material's row as the renderer writes it");
        check(ShaderNumbers("picture-code.fxs", "samplers_per_")["picture"] == MaterialTable.SamplerKinds, "the shaders read a picture's sampler as the renderer writes it");
    }

    /// <summary>Every shader the renderer embeds that a pass is made of, compiled.</summary>
    public static void Compile(Action<bool, string> check)
    {
        var assembly = typeof(ShaderLibrary3D).Assembly;
        var files = assembly.GetManifestResourceNames().Where(name => name.StartsWith(ShaderLibrary3D.Prefix, StringComparison.Ordinal))
                            .Select(name => name[ShaderLibrary3D.Prefix.Length..]).ToArray();
        // What another shader includes is a part of its pass, not one of its own.
        var parts = files.SelectMany(file =>
        {
            using var text = new StreamReader(assembly.GetManifestResourceStream(ShaderLibrary3D.Prefix + file)!);
            return Included().Matches(text.ReadToEnd()).Select(found => found.Groups["file"].Value);
        }).ToHashSet();
        var passes = 0;
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(files.Where(file => !parts.Contains(file)), file =>
        {
            var source = ShaderLibrary3D.Source(file);
            if (!Entry().IsMatch(source)) return;
            Interlocked.Increment(ref passes);
            var compiled = ShaderCompiler.Compile(source, new ShaderOptions { Targets = ShaderTargets.SpirvVulkan, DepthOnly = !Colour().IsMatch(source) });
            if (!compiled.Ok) failures.Add($"{file}: {compiled.Log}");
        });
        check(passes > 0 && failures.IsEmpty, $"the renderer's {passes} passes compile: {string.Join("\n", failures)}");
    }

    private static void Same(Action<bool, string> check, string file, string prefix, Dictionary<string, long> renderer)
    {
        var shader = ShaderNumbers(file, prefix);
        var apart = renderer.Except(shader).Concat(shader.Except(renderer)).Select(named => $"{named.Key} {named.Value}").Distinct();
        check(renderer.Count > 0 && !apart.Any(), $"{file}'s {prefix} numbers are the renderer's: {string.Join(", ", apart)}");
    }

    private static Dictionary<string, long> NumbersOf([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicFields)] Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.IsLiteral)
            .ToDictionary(field => Plain(field.Name), field => Convert.ToInt64(field.GetRawConstantValue(), CultureInfo.InvariantCulture));

    private static Dictionary<string, long> ShaderNumbers(string file, string prefix) =>
        Constant().Matches(ShaderLibrary3D.Source(file)).Where(found => found.Groups["name"].Value.StartsWith(prefix, StringComparison.Ordinal))
                  .ToDictionary(found => Plain(found.Groups["name"].Value[prefix.Length..]), found => long.Parse(found.Groups["number"].Value, CultureInfo.InvariantCulture));

    /// <summary>A name as both sides have it, whatever their way of writing names.</summary>
    private static string Plain(string name) => name.Replace("_", "", StringComparison.Ordinal).ToLowerInvariant().Replace("color", "colour", StringComparison.Ordinal);

    [GeneratedRegex(@"^const (?:uint|float) (?<name>\w+) = (?<number>\d+)(?:u|\.0);", RegexOptions.Multiline)]
    private static partial Regex Constant();

    [GeneratedRegex(@"^#include ""(?<file>[^""]+)""", RegexOptions.Multiline)]
    private static partial Regex Included();

    /// <summary>Where a pass writes a colour; one that never does draws depth alone.</summary>
    [GeneratedRegex(@"^\s+target\w*(?:\.\w+)? = ", RegexOptions.Multiline)]
    private static partial Regex Colour();

    [GeneratedRegex(@"^(?:fragment|compute|mesh|vertex)\b", RegexOptions.Multiline)]
    private static partial Regex Entry();
}
