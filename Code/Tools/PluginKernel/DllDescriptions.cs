// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Fluxion.Plugins.Kernel;

/// <summary>What some DLLs say of themselves, each opened when a class of it is first asked about.</summary>
internal sealed class DllDescriptions : IDisposable
{
    private readonly Dictionary<string, string> _fileByName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DllDescription> _open = new(StringComparer.OrdinalIgnoreCase);

    public DllDescriptions(IEnumerable<string> files)
    {
        foreach (var file in files) _fileByName.TryAdd(Path.GetFileNameWithoutExtension(file), file);
    }

    public DllDescription Open(string file)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        if (_open.TryGetValue(name, out var open)) return open;
        // Read at once, so that no build finds the file held.
        var image = new PEReader(ImmutableArray.Create(File.ReadAllBytes(file)));
        try
        {
            return _open[name] = image.HasMetadata ? new(this, file, image) : throw new BadImageFormatException();
        }
        catch (BadImageFormatException)
        {
            image.Dispose();
            throw new PluginCardException(file, "this is not a .NET DLL");
        }
    }

    /// <summary>A class of one of the DLLs. Null for those of .NET, which define no plugin's kinds.</summary>
    public CodeClass? Find(CodeName name, DllDescription asking)
    {
        if (name.Dll.Length == 0) return asking.Find(name.Class);
        if (name.Dll is "System" or "mscorlib" or "netstandard" || name.Dll.StartsWith("System.", StringComparison.Ordinal) || name.Dll.StartsWith("Microsoft.", StringComparison.Ordinal)) return null;
        return _fileByName.TryGetValue(name.Dll, out var file) ? Open(file).Find(name.Class)
            : throw new PluginCardException(asking.File, $"it uses {name.Class} of {name.Dll}.dll, which is not among the DLLs given or found");
    }

    public void Dispose()
    {
        foreach (var open in _open.Values) open.Dispose();
    }
}

/// <summary>A class by its full name, and the DLL it is in: empty for the one that names it.</summary>
internal readonly record struct CodeName(string Class, string Dll);

/// <summary>What one DLL says of itself.</summary>
internal sealed class DllDescription(DllDescriptions all, string file, PEReader image) : IDisposable
{
    private Dictionary<string, CodeClass>? _classByName;

    public DllDescriptions All { get; } = all;
    public string File { get; } = file;
    public MetadataReader Reader { get; } = image.GetMetadataReader();

    public IReadOnlyCollection<CodeClass> Classes => ByName.Values;

    /// <summary>The libraries of machine code it calls, as files.</summary>
    public IEnumerable<string> NativeLibraries
    {
        get
        {
            for (var row = 1; row <= Reader.GetTableRowCount(TableIndex.ModuleRef); row++)
            {
                var name = Reader.GetString(Reader.GetModuleReference(MetadataTokens.ModuleReferenceHandle(row)).Name);
                yield return name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name : name + ".dll";
            }
        }
    }

    public CodeClass? Find(string name) => ByName.GetValueOrDefault(name);

    /// <summary>The attributes whose classes are known: .NET's own are left out.</summary>
    public IEnumerable<CodeAttribute> Attributes(CustomAttributeHandleCollection handles)
    {
        foreach (var handle in handles)
        {
            var attribute = Reader.GetCustomAttribute(handle);
            var constructor = attribute.Constructor;
            var parent = constructor.Kind == HandleKind.MemberReference ? Reader.GetMemberReference((MemberReferenceHandle)constructor).Parent
                : Reader.GetMethodDefinition((MethodDefinitionHandle)constructor).GetDeclaringType();
            if (NameOf(parent) is { } name && All.Find(name, this) is { } type) yield return new(type, this, attribute);
        }
    }

    /// <summary>The full name of the class a handle leads to; null for one made of others, as an array.</summary>
    public CodeName? NameOf(EntityHandle handle)
    {
        switch (handle.Kind)
        {
            case HandleKind.TypeDefinition:
                var definition = Reader.GetTypeDefinition((TypeDefinitionHandle)handle);
                return new(definition.IsNested ? NameOf(definition.GetDeclaringType())!.Value.Class + "+" + Reader.GetString(definition.Name)
                    : WithNamespace(definition.Namespace, definition.Name), "");
            case HandleKind.TypeReference:
                var reference = Reader.GetTypeReference((TypeReferenceHandle)handle);
                return reference.ResolutionScope.Kind switch
                {
                    HandleKind.AssemblyReference => new(WithNamespace(reference.Namespace, reference.Name),
                        Reader.GetString(Reader.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope).Name)),
                    HandleKind.TypeReference when NameOf(reference.ResolutionScope) is { } outer => outer with { Class = outer.Class + "+" + Reader.GetString(reference.Name) },
                    _ => null,
                };
            default:
                return null;
        }
    }

    public void Dispose() => image.Dispose();

    private Dictionary<string, CodeClass> ByName
    {
        get
        {
            if (_classByName is not null) return _classByName;
            _classByName = [];
            foreach (var handle in Reader.TypeDefinitions)
            {
                var name = NameOf(handle)!.Value.Class;
                _classByName[name] = new(this, name, Reader.GetTypeDefinition(handle));
            }
            return _classByName;
        }
    }

    private string WithNamespace(StringHandle space, StringHandle name) => space.IsNil ? Reader.GetString(name) : Reader.GetString(space) + "." + Reader.GetString(name);
}

/// <summary>A class as its DLL describes it.</summary>
internal sealed class CodeClass(DllDescription dll, string name, TypeDefinition definition)
{
    /// <summary>With its namespace, and with the class it is in.</summary>
    public string Name { get; } = name;
    public TypeDefinition Definition { get; } = definition;
    public DllDescription Dll { get; } = dll;
    public string ShortName => Dll.Reader.GetString(Definition.Name);

    public bool Is<T>() => Name == typeof(T).FullName;

    public bool IsA<T>() => Is<T>() || Base?.IsA<T>() == true;

    /// <summary>Whether it, or a class between it and <typeparamref name="T"/>, has a method of its own in the place of
    /// that one's.</summary>
    public bool Overrides<T>(string method) => !Is<T>()
        && (Definition.GetMethods().Select(Dll.Reader.GetMethodDefinition).Any(own => Dll.Reader.StringComparer.Equals(own.Name, method)
                && (own.Attributes & (MethodAttributes.Virtual | MethodAttributes.NewSlot)) == MethodAttributes.Virtual)
            || Base?.Overrides<T>(method) == true);

    private CodeClass? Base => Dll.NameOf(Definition.BaseType) is { } name ? Dll.All.Find(name, Dll) : null;

    /// <summary>What a constructor calls its parameters. It is known by how many it has.</summary>
    public string[] ParameterNames(int count)
    {
        var reader = Dll.Reader;
        foreach (var method in Definition.GetMethods().Select(reader.GetMethodDefinition))
        {
            if (!reader.StringComparer.Equals(method.Name, ".ctor")) continue;
            string[] names = [.. method.GetParameters().Select(reader.GetParameter).Where(parameter => parameter.SequenceNumber > 0).Select(parameter => reader.GetString(parameter.Name))];
            if (names.Length == count) return names;
        }
        throw new PluginCardException(Dll.File, $"{Name} has no constructor of {count} parameters");
    }

    /// <summary>The number type an enum is kept as.</summary>
    public PrimitiveTypeCode EnumNumber
    {
        get
        {
            foreach (var member in Definition.GetFields().Select(Dll.Reader.GetFieldDefinition))
                if ((member.Attributes & FieldAttributes.Static) == 0)
                    return (PrimitiveTypeCode)Dll.Reader.GetBlobBytes(member.Signature)[^1];
            throw new PluginCardException(Dll.File, $"{Name} is not an enum");
        }
    }

    /// <summary>What an enum calls one of its values, or the number where it has no name.</summary>
    public string EnumName(object? number)
    {
        foreach (var member in Definition.GetFields().Select(Dll.Reader.GetFieldDefinition))
        {
            if (member.GetDefaultValue().IsNil) continue;
            var constant = Dll.Reader.GetConstant(member.GetDefaultValue());
            if (Equals(Dll.Reader.GetBlobReader(constant.Value).ReadConstant(constant.TypeCode), number)) return Names.StartSmall(Dll.Reader.GetString(member.Name));
        }
        return CodeAttribute.Written(number);
    }
}
