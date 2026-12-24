// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;

namespace Fluxion.Core.Files;

/// <summary>The files of Data/Base that are built into the core.</summary>
internal static class EmbeddedFile
{
    internal static byte[] Read(string name)
    {
        using var stream = typeof(EmbeddedFile).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"no {name} in the core");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    internal static string ReadText(string name) => Encoding.UTF8.GetString(Read(name));
}
