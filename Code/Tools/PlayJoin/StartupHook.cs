// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.PlayJoin;

/// <summary>What .NET runs before a program's <c>Main</c> where <c>DOTNET_STARTUP_HOOKS</c> names this assembly, as the launch
/// profiles of a project do. It returns at once, and the game runs from the disk as it always does, so breakpoints are ordinary
/// ones. .NET looks for this name, outside of any namespace.</summary>
internal static class StartupHook
{
    private const string Hooks = "DOTNET_STARTUP_HOOKS", Us = "Fluxion.PlayJoin";

    public static void Initialize()
    {
        // The programs a game starts have not this assembly, and would end where the variable names it. Another tool's hook stays.
        var others = (Environment.GetEnvironmentVariable(Hooks) ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(hook => !hook.Equals(Us, StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(hook).Equals(Us + ".dll", StringComparison.OrdinalIgnoreCase));
        var left = string.Join(Path.PathSeparator, others);
        Environment.SetEnvironmentVariable(Hooks, left.Length > 0 ? left : null);
        EditorLink.WaitForGame();
    }
}
