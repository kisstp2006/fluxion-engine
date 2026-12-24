// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Immutable;
using System.Globalization;
using System.Reflection.Metadata;

namespace Fluxion.Plugins.Kernel;

/// <summary>An attribute as a DLL describes it: its class, and all it was given, as texts by the names of its parameters
/// and properties, begun small.</summary>
internal sealed class CodeAttribute
{
    public CodeAttribute(CodeClass type, DllDescription dll, CustomAttribute attribute)
    {
        Class = type;
        // Only those of plugins are of interest, and others may hold what is not understood here.
        if (type.IsA<RowAttribute>() || type.Name.StartsWith(typeof(RowAttribute).Namespace + ".", StringComparison.Ordinal)) Values = Read(dll, attribute);
    }

    public CodeClass Class { get; }
    public IReadOnlyDictionary<string, string> Values { get; } = new Dictionary<string, string>();

    public bool Is<T>() => Class.Is<T>();

    public bool IsA<T>() => Class.IsA<T>();

    internal static string Written(object? value) => value switch
    {
        bool yes => yes ? "true" : "false",
        // Several, as in a list of key words.
        ImmutableArray<CustomAttributeTypedArgument<CodeName>> items => string.Join(',', items.Select(item => Written(item.Value))),
        CodeName type => type.Class,
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
    };

    private Dictionary<string, string> Read(DllDescription dll, CustomAttribute attribute)
    {
        var values = new Dictionary<string, string>();
        var given = attribute.DecodeValue(new Types(dll));
        void Take(string name, CodeName type, object? value)
        {
            if (value is null or CodeName { Class: "" }) return;
            var described = value is not CodeName && type.Class.Length > 0 ? dll.All.Find(type, dll) : null;
            values[Names.StartSmall(name)] = described?.EnumName(value) ?? Written(value);
        }
        if (given.FixedArguments.Length > 0)
            foreach (var (name, argument) in Class.ParameterNames(given.FixedArguments.Length).Zip(given.FixedArguments)) Take(name, argument.Type, argument.Value);
        foreach (var argument in given.NamedArguments) Take(argument.Name!, argument.Type, argument.Value);
        return values;
    }

    /// <summary>Tells the reader of attributes which classes and enums it meets. Simple types have no name here.</summary>
    private sealed class Types(DllDescription dll) : ICustomAttributeTypeProvider<CodeName>
    {
        private static readonly CodeName Simple = new("", "");
        private static readonly CodeName SystemType = new(typeof(Type).FullName!, "System.Runtime");

        public CodeName GetPrimitiveType(PrimitiveTypeCode typeCode) => Simple;
        public CodeName GetSZArrayType(CodeName elementType) => Simple;
        public CodeName GetSystemType() => SystemType;
        public bool IsSystemType(CodeName type) => type.Class == SystemType.Class;
        public CodeName GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => dll.NameOf(handle)!.Value;
        public CodeName GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => dll.NameOf(handle)!.Value;

        /// <summary>"Acme.Place, Acme.Api, Version=1.0.0.0, …", without what follows the class for one of the DLL itself.
        /// A comma inside brackets belongs to the class.</summary>
        public CodeName GetTypeFromSerializedName(string? name)
        {
            if (name is null) return Simple;
            var comma = name.IndexOf(',', name.LastIndexOf(']') + 1);
            if (comma < 0) return new(Names.WithoutDlls(name), "");
            var dllName = name[(comma + 1)..].Split(',')[0].Trim();
            return new(Names.WithoutDlls(name[..comma]), dllName);
        }

        public PrimitiveTypeCode GetUnderlyingEnumType(CodeName type) => dll.All.Find(type, dll)?.EnumNumber
            ?? throw new PluginCardException(dll.File, $"an attribute of it uses {type.Class}, which is not among the DLLs given or found");
    }
}
