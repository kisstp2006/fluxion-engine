// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Commands;

namespace Fluxion.Core.Diagnostics;

/// <summary>The log in the developer console's lines, beside what its commands say.</summary>
public sealed class ConsoleLogForwarder(CommandConsole console) : LogWriter
{
    private const int Indent = 2;

    public override void Write(in LogEntry entry)
    {
        var text = entry.Depth == 0 ? entry.Text : new string(' ', entry.Depth * Indent) + entry.Text;
        switch (entry.Level)
        {
            case LogLevel.Error:
                console.PrintError(text);
                break;
            case LogLevel.SeriousWarning or LogLevel.Warning:
                console.PrintWarning(text);
                break;
            default:
                console.Print(text);
                break;
        }
    }
}
