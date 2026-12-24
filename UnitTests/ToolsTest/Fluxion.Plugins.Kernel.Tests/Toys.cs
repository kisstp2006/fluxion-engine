// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace Fluxion.Plugins.Kernel.Tests
{
    /// <summary>Plugins compiled for a test, each in a folder of its own.</summary>
    static class Toys
    {
        private const string Usings = """
            global using System;
            global using System.Collections.Generic;
            global using System.Threading;
            global using System.Threading.Tasks;
            global using Fluxion.Plugins.Kernel;
            global using Fluxion.Plugins.Kernel.Tests.Shared;

            """;
        private static readonly MetadataReference[] References =
            [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(file => Path.GetFileName(file).StartsWith("System.", StringComparison.Ordinal) || Path.GetFileName(file).StartsWith("Fluxion.Plugins.Kernel", StringComparison.Ordinal))
                .Select(file => MetadataReference.CreateFromFile(file))];
        private static string? _folder;

        /// <summary>A folder of this group of tests, gone after it.</summary>
        public static string Folder => _folder ??= Directory.CreateTempSubdirectory("Fluxion plugins ő ").FullName;

        /// <summary>Compiles a DLL into <c>folder/name/name.dll</c>.</summary>
        /// <param name="uses">Other DLLs that its code uses.</param>
        public static string Compile(string name, string source, string? folder = null, params string[] uses)
        {
            var into = Directory.CreateDirectory(Path.Combine(folder ?? Folder, name)).FullName;
            var dll = Path.Combine(into, name + ".dll");
            var compilation = CSharpCompilation.Create(name, [Parse(Usings), Parse(source, name + ".cs")],
                [.. References, .. uses.Select(file => MetadataReference.CreateFromImage(File.ReadAllBytes(file)))],
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release, allowUnsafe: true));
            using var image = File.Create(dll);
            using var symbols = File.Create(Path.ChangeExtension(dll, ".pdb"));
            var result = compilation.Emit(image, symbols, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb));
            return result.Success ? dll : throw new InvalidOperationException(string.Join(Environment.NewLine, result.Diagnostics));

            static SyntaxTree Parse(string text, string path = "") => CSharpSyntaxTree.ParseText(text, path: path, encoding: System.Text.Encoding.UTF8);
        }

        /// <summary>Compiles a plugin and writes its card beside it, as a build does.</summary>
        public static string Plugin(string name, string source, string? folder = null, params string[] uses)
        {
            var dll = Compile(name, source, folder, uses);
            CardMaker.Make(dll).Write(Path.Combine(Path.GetDirectoryName(dll)!, PluginCard.FileName));
            return dll;
        }

        public static void Clear()
        {
            if (_folder is not null) Directory.Delete(_folder, recursive: true);
            _folder = null;
        }

        public static string EngineRoot => Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().Single(item => item.Key == "EngineRoot").Value!;
    }
}

// What the plugins of the tests are written against, as an editor's public library.
namespace Fluxion.Plugins.Kernel.Tests.Shared
{
    public enum Place : byte { Left, Bottom = 7 }

    public sealed class PanelAttribute(string id) : RowAttribute(id)
    {
        public Place Place { get; set; }
        public bool Several { get; set; }
        public string[]? Search { get; set; }
    }

    public sealed class CommandAttribute(string id, string keys) : RowAttribute(id)
    {
        public string Keys { get; } = keys;
    }

    public abstract class Panel
    {
        public abstract string Draw();
    }

    public interface ISelection
    {
        string Name { get; }
    }

    /// <summary>Something of the program that plugins hear, and write down in what they did.</summary>
    public static class Editor
    {
        public static event Action? Ticked;
        private static readonly List<string> Done = [];
        public static int Listeners => Ticked?.GetInvocationList().Length ?? 0;

        public static void Tick() => Ticked?.Invoke();

        /// <summary>What was done since it was last asked for.</summary>
        public static string Take()
        {
            lock (Done)
            {
                var all = string.Join(' ', Done);
                Done.Clear();
                return all;
            }
        }

        public static void Do(string what)
        {
            lock (Done) Done.Add(what);
        }
    }
}
