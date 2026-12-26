// SPDX-License-Identifier: MIT OR Apache-2.0
// What a tool knows of code it was not built with: the engine's components by
// their names, and components and scripts described.
using System.Reflection;
using System.Runtime.CompilerServices;

internal static class Program
{
    private static int _checks;

    public static void Check(bool condition, string what)
    {
        if (!condition) throw new Exception("check failed: " + what);
        _checks++;
    }

    private static void Main()
    {
        // The modules register their components as they load, and nothing here names a type of theirs.
        foreach (var file in Directory.GetFiles(AppContext.BaseDirectory, "Fluxion.*.dll"))
            RuntimeHelpers.RunModuleConstructor(Assembly.LoadFrom(file).ManifestModule.ModuleHandle);
        EngineComponents.Run();
        DescribedCode.Run();
        DescribedShaders.Run();
        Console.WriteLine($"Fluxion.CodeDescription: {_checks} checks passed");
    }
}
