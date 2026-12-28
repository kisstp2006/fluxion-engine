// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text;
using Fluxion.Core.Configuration;

namespace Fluxion.Core.Diagnostics;

/// <summary>The operating system's console of the game: a terminal window with the log. The engine decides at the
/// start whether the game has one, and the game can open and close it while it runs: <c>--console on|off</c> on the
/// command line, the saved <c>app.show_console</c> setting, or <see cref="Open"/> and <see cref="Close"/>. Without
/// either, a game built as a console program (<c>OutputType Exe</c>) starts with one and a windowed program
/// (<c>WinExe</c>) without, writing into the terminal it was started from if any.</summary>
public static partial class ConsoleWindow
{
    private const int AttachParentProcess = -1;
    private const uint Utf8CodePage = 65001;
    private const int PeHeaderPointer = 0x3C, SubsystemOffset = 0x5C, ConsoleSubsystem = 3, HeaderBytes = 1024;

    private static bool _allocated;
    /// <summary>Who is told what the game itself writes to the console, line by line.</summary>
    private static Action<LogLevel, string>? _hears;
    private static bool _isEchoed;
    /// <summary>What writes to a console window; null until the log or the game begins.</summary>
    private static ConsoleQueue? _queue;
    /// <summary>How long the end of the game waits for its last lines, should its console be held just then.</summary>
    private static readonly TimeSpan LastLines = TimeSpan.FromSeconds(1);

    /// <summary>Whether the game was built as a console program.</summary>
    public static bool BuiltWithConsole { get; } = ReadBuiltWithConsole();

    /// <summary>Whether the game has a console: its own setting, which <see cref="Open"/> and <see cref="Close"/>
    /// follow when changed.</summary>
    public static readonly BoolCVar ShowConsole = MakeSetting();

    /// <summary>Whether the platform can open and close a console window.</summary>
    public static bool IsSupported => OperatingSystem.IsWindows();

    /// <summary>Whether the log is seen: a console window, or a terminal, file or pipe the output goes to.</summary>
    public static bool IsOpen => !IsSupported || HasWindow || OutputRedirected;

    /// <summary>Whether what the console shows is still there once the game is gone: a terminal of its own, a file or
    /// a pipe. A console window that is the game's alone closes with it.</summary>
    public static bool OutlivesGame
    {
        get
        {
            if (!IsSupported || OutputRedirected) return true;
            if (!HasWindow || _allocated) return false;
            Span<uint> attached = stackalloc uint[2];
            return GetConsoleProcessList(ref MemoryMarshal.GetReference(attached), (uint)attached.Length) > 1;
        }
    }

    /// <summary>Whether a console window shows the output.</summary>
    public static bool HasWindow => IsSupported && GetConsoleWindow() != 0;

    private static BoolCVar MakeSetting()
    {
        var setting = new BoolCVar("app.show_console", BuiltWithConsole, "Whether the game has a console window with its log.", CVarFlags.Save);
        setting.Changed += changed =>
        {
            if (((BoolCVar)changed).Value) Open();
            else Close();
        };
        return setting;
    }

    /// <summary>Opens a console window unless the game has one, or its output goes to a file or a pipe already;
    /// false when that failed or is not supported.</summary>
    public static bool Open()
    {
        if (!IsSupported) return false;
        if (HasWindow || OutputRedirected) return true;
        if (!AllocConsole()) return false;
        _allocated = true;
        Rebind();
        return true;
    }

    /// <summary>Closes the console window: one the game opened, or the one it was started with when it is the
    /// game's alone. A terminal it was started from stays.</summary>
    public static bool Close()
    {
        if (!HasWindow) return true;
        Span<uint> attached = stackalloc uint[2];
        if (!_allocated && GetConsoleProcessList(ref MemoryMarshal.GetReference(attached), (uint)attached.Length) > 1) return false;
        _queue?.Finish(LastLines);
        Bind(TextWriter.Null, TextWriter.Null);
        _allocated = false;
        return FreeConsole();
    }

    /// <summary>Decides at the start: <paramref name="show"/> from the command line, else the saved setting when it
    /// was changed, else how the game was built.</summary>
    internal static void Start(bool? show)
    {
        if (!IsSupported) return;
        NeverHold();
        var wanted = show ?? ShowConsole.Value;
        if (wanted) Open();
        else if (HasWindow) Close();
        // A windowed game started from a terminal writes into it.
        else if (!OutputRedirected && AttachConsole(AttachParentProcess)) Rebind();
    }

    /// <summary>From here on nobody who writes to the console window is held by it: see <see cref="ConsoleQueue"/>.</summary>
    internal static void NeverHold()
    {
        if (_queue is not null) return;
        var queue = _queue = new ConsoleQueue(Paint);
        Bind(Console.Out, Console.Error);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => queue.Finish(LastLines);
        AppDomain.CurrentDomain.UnhandledException += (_, _) => queue.Finish(LastLines);
    }

    /// <summary>The console's streams, after the game was given a console (those .NET made at the start went nowhere), or for a program that
    /// reads them as UTF-8.</summary>
    internal static void Rebind()
    {
        SetConsoleOutputCP(Utf8CodePage);
        var encoding = new UTF8Encoding(false);
        Bind(new StreamWriter(Console.OpenStandardOutput(), encoding) { AutoFlush = true }, new StreamWriter(Console.OpenStandardError(), encoding) { AutoFlush = true });
    }

    /// <summary>Tells what the game's own code writes to the console to <paramref name="hears"/> as well, from the thread it is
    /// written on, whether there is a console or not; the log's lines are left out. Null ends it.</summary>
    internal static void Echo(Action<LogLevel, string>? hears)
    {
        _hears = hears;
        if (hears is null || _isEchoed) return;
        _isEchoed = true;
        Console.SetOut(Heard(Console.Out, LogLevel.Info));
        Console.SetError(Heard(Console.Error, LogLevel.Error));
    }

    private static void Bind(TextWriter output, TextWriter error)
    {
        Console.SetOut(Heard(NeverHeld(output, isError: false), LogLevel.Info));
        Console.SetError(Heard(NeverHeld(error, isError: true), LogLevel.Error));
    }

    /// <summary>A stream into a console window, which text picked in it holds, by way of the queue; any other as it is.</summary>
    private static TextWriter NeverHeld(TextWriter own, bool isError) => _queue is { } queue && own != TextWriter.Null && IsTerminal(isError) ? new QueuedConsole(queue, own) : own;

    private static void Paint(ConsoleColor? colour)
    {
        if (colour is { } wanted) Console.ForegroundColor = wanted;
        else Console.ResetColor();
    }

    private static TextWriter Heard(TextWriter own, LogLevel level) => _isEchoed ? new ConsoleEcho(own, line => _hears?.Invoke(level, line)) : own;

    /// <summary>The subsystem in the program's header: a console program's or a windowed one's.</summary>
    private static bool ReadBuiltWithConsole()
    {
        if (!IsSupported) return true;
        try
        {
            if (Environment.ProcessPath is not { } program) return true;
            Span<byte> header = stackalloc byte[HeaderBytes];
            using var file = File.OpenRead(program);
            var read = file.ReadAtLeast(header, HeaderBytes, throwOnEndOfStream: false);
            var pe = BitConverter.ToInt32(header[PeHeaderPointer..]);
            return pe <= 0 || pe + SubsystemOffset + sizeof(ushort) > read || BitConverter.ToUInt16(header[(pe + SubsystemOffset)..]) == ConsoleSubsystem;
        }
        catch (IOException)
        {
            return true;
        }
    }

    /// <summary>Whether the output goes to a file or a pipe: a windowed program with none has nowhere to write.</summary>
    public static bool OutputRedirected => IsSupported && KindOf(StandardOutput) is FileTypeDisk or FileTypePipe;

    /// <summary>Whether a stream writes into a console, where it can be coloured.</summary>
    public static bool IsTerminal(bool error) => !IsSupported || KindOf(error ? StandardError : StandardOutput) == FileTypeCharacter;

    private const int StandardOutput = -11, StandardError = -12;
    private const uint FileTypeDisk = 1, FileTypeCharacter = 2, FileTypePipe = 3;

    private static uint KindOf(int stream)
    {
        var handle = GetStdHandle(stream);
        return handle is 0 or -1 ? 0 : GetFileType(handle);
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint GetStdHandle(int stream);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetFileType(nint handle);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetConsoleWindow();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllocConsole();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FreeConsole();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(int processId);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetConsoleProcessList(ref uint processes, uint count);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetConsoleOutputCP(uint codePage);
}
