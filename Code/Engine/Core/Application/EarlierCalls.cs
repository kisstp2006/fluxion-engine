// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime;
using System.Security.Cryptography;
using System.Text;
using Fluxion.Core.Files;

namespace Fluxion.Core.Application;

/// <summary>Has the methods that an earlier run of this program called made ready on another thread, from the program's start on. A method is otherwise made ready in
/// the frame that calls it first, and all that the first door of a game calls takes longer than a frame has; compiling a program ahead leaves out what is generic over
/// another library's types. The runtime does both itself: it notes what a run calls, and writes it as the run ends. A program of
/// which any library is another begins anew, as the runtime passes over what it noted of the older one.</summary>
internal static class EarlierCalls
{
    private const string Folder = "EarlierCalls", Kept = ".kept", Noted = ".noted";
    private static readonly TimeSpan KeptUnused = TimeSpan.FromDays(30);
    private static int _hasBegun;

    /// <summary>Begins, once in a program. What cannot be read or written is only not known.</summary>
    public static void MakeReady()
    {
        if (Interlocked.Exchange(ref _hasBegun, 1) != 0) return;
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(DiskCache.Root, Folder)).FullName;
            var (program, version) = (Short(Environment.ProcessPath + AppContext.BaseDirectory), Short(Libraries()));
            var (kept, noted) = (Path.Combine(folder, program + version + Kept), Path.Combine(folder, program + version + Noted));
            Forget(folder, program, version);
            // The runtime writes what one run called over what it was given. The run that called the most is kept, so that a short one takes nothing away.
            if (File.Exists(noted) && (!File.Exists(kept) || new FileInfo(noted).Length >= new FileInfo(kept).Length)) File.Move(noted, kept, overwrite: true);
            if (File.Exists(kept))
            {
                File.SetLastWriteTimeUtc(kept, DateTime.UtcNow);
                File.Copy(kept, noted, overwrite: true);
            }
            ProfileOptimization.SetProfileRoot(folder);
            ProfileOptimization.StartProfile(Path.GetFileName(noted));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Another run of the program begins or ends at this moment.
        }
    }

    /// <summary>What the program is made of: another build of any of it is another.</summary>
    private static string Libraries()
    {
        var all = new StringBuilder();
        foreach (var file in new DirectoryInfo(AppContext.BaseDirectory).EnumerateFiles("*.dll")) all.Append(file.Name).Append(file.Length).Append(file.LastWriteTimeUtc.Ticks);
        return all.ToString();
    }

    private static string Short(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)), 0, 8);

    /// <summary>Deletes what was noted of older versions of this program, and of programs that nobody started for long.</summary>
    private static void Forget(string folder, string program, string version)
    {
        foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
        {
            var isOlder = file.Name.StartsWith(program, StringComparison.Ordinal) && !file.Name.StartsWith(program + version, StringComparison.Ordinal);
            if (isOlder || DateTime.UtcNow - file.LastWriteTimeUtc > KeptUnused) file.Delete();
        }
    }
}
