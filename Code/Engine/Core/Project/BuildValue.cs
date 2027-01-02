// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Project;

/// <summary>Values for the command line of MSBuild, which takes some signs in them for its own: <c>"-p:OutputPath=" + BuildValue.OfFolder(made)</c>.</summary>
public static class BuildValue
{
    /// <summary>The value with each such sign as its number.</summary>
    public static string Of(string value) =>
        value.Replace("%", "%25").Replace(";", "%3B").Replace(",", "%2C").Replace("$", "%24").Replace("@", "%40").Replace("\"", "%22");

    /// <summary>A folder's path as projects write one, with a slash at its end.</summary>
    public static string OfFolder(string path) => Of(path.Replace('\\', '/').TrimEnd('/') + "/");
}
