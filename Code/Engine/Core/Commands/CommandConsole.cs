// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Configuration;

namespace Fluxion.Core.Commands;

public enum ConsoleLineKind : byte
{
    /// <summary>What was typed.</summary>
    Input,
    Output,
    Warning,
    Error,
}

public readonly record struct ConsoleLine(string Text, ConsoleLineKind Kind);

/// <summary>What a command does with the words after its name.</summary>
public delegate void ConsoleCommandHandler(CommandConsole console, IReadOnlyList<string> arguments);

public sealed record ConsoleCommand(string Name, string Description, ConsoleCommandHandler Run);

/// <summary>The console a game is driven by while it runs: commands by name, and every <see cref="CVar"/> by its
/// own. A line is words split at spaces, with quotes around words that hold spaces, and lines joined by
/// <c>;</c> run one after another.
/// <code>
/// renderer.vsync            shows the setting and what it is for
/// renderer.vsync false      sets it
/// toggle renderer.vsync; cvars renderer
/// </code>
/// What it says is kept in <see cref="Lines"/>, the oldest let go past <see cref="LineCapacity"/>; what was run is in
/// <see cref="History"/>.</summary>
public sealed class CommandConsole
{
    public const int LineCapacity = 1000;
    public const int HistoryCapacity = 64;
    private const char Separator = ';';
    private const char Quote = '"';
    private const char Escape = '\\';

    private readonly Dictionary<string, ConsoleCommand> _commands = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<ConsoleLine> _lines = new();
    private readonly List<string> _history = [];

    public CommandConsole()
    {
        Add(new ConsoleCommand("help", "Lists the commands, or says what one does: help [command]", Help));
        Add(new ConsoleCommand("cvars", "Lists the settings whose names hold a text: cvars [text]", ListCVars));
        Add(new ConsoleCommand("set", "Sets a setting: set <name> <value>", Set));
        Add(new ConsoleCommand("reset", "Sets a setting back to what it was made with: reset <name>", ResetCVar));
        Add(new ConsoleCommand("toggle", "Turns a true or false setting over: toggle <name>", Toggle));
        Add(new ConsoleCommand("echo", "Says its words: echo <words>", (console, arguments) => console.Print(string.Join(' ', arguments))));
        Add(new ConsoleCommand("clear", "Forgets what the console said", (console, _) => console._lines.Clear()));
    }

    public IReadOnlyCollection<ConsoleLine> Lines => _lines;
    /// <summary>What was run, oldest first; a line run twice in a row is kept once.</summary>
    public IReadOnlyList<string> History => _history;
    public IReadOnlyCollection<ConsoleCommand> Commands => _commands.Values;

    /// <summary>After each line it says: what a console window shows, or a log takes.</summary>
    public event Action<ConsoleLine>? LinePrinted;

    /// <summary>A command; throws for a name a command has already. A command may have the name of a setting, and is
    /// then run in its place.</summary>
    public void Add(ConsoleCommand command)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command.Name);
        if (command.Name.Any(char.IsWhiteSpace)) throw new ArgumentException($"a command's name has no spaces: \"{command.Name}\"");
        if (!_commands.TryAdd(command.Name, command)) throw new ArgumentException($"a command is called \"{command.Name}\" already");
    }

    public bool Remove(string name) => _commands.Remove(name);

    /// <summary>The commands and listeners of the older code made the newer code's; a command whose method the newer
    /// code does not have is taken out.</summary>
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(Fluxion.Core.Scripting.CodeReload.Why)]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(Fluxion.Core.Scripting.CodeReload.Why)]
    internal void SwapCode(Fluxion.Core.Scripting.CodeReload reload)
    {
        foreach (var command in _commands.Values.ToList())
        {
            var run = reload.Remake(command.Run);
            if (run == command.Run) continue;
            if (run is null) _commands.Remove(command.Name);
            else _commands[command.Name] = command with { Run = run };
        }
        LinePrinted = reload.Remake(LinePrinted);
    }

    public void Print(string text) => Say(new ConsoleLine(text, ConsoleLineKind.Output));
    public void PrintError(string text) => Say(new ConsoleLine(text, ConsoleLineKind.Error));
    public void PrintWarning(string text) => Say(new ConsoleLine(text, ConsoleLineKind.Warning));

    /// <summary>Whether a developer console shows it now: the errors in the window hide meanwhile.</summary>
    public bool Shown { get; set; }

    /// <summary>Runs a line: each of its commands in turn. A command that throws says so and the rest still run. False
    /// when any of them failed.</summary>
    public bool Execute(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length == 0) return true;
        Remember(trimmed);
        Say(new ConsoleLine(trimmed, ConsoleLineKind.Input));
        var succeeded = true;
        foreach (var words in Split(trimmed))
            if (words.Count != 0) succeeded &= Run(words);
        return succeeded;
    }

    private bool Run(List<string> words)
    {
        var name = words[0];
        var arguments = words.GetRange(1, words.Count - 1);
        if (_commands.TryGetValue(name, out var command))
        {
            var errorsBefore = _errorCount;
            try
            {
                command.Run(this, arguments);
            }
            catch (Exception failure)
            {
                PrintError($"{command.Name}: {failure.Message}");
            }
            return _errorCount == errorsBefore;
        }
        var cvar = CVars.Find(name);
        if (cvar == null)
        {
            PrintError($"no command or setting is called \"{name}\"");
            return false;
        }
        if (arguments.Count == 0)
        {
            Describe(cvar);
            return true;
        }
        return SetCVar(cvar, string.Join(' ', arguments));
    }

    private int _errorCount;

    private void Say(ConsoleLine line)
    {
        if (line.Kind == ConsoleLineKind.Error) _errorCount++;
        if (_lines.Count == LineCapacity) _lines.Dequeue();
        _lines.Enqueue(line);
        LinePrinted?.Invoke(line);
    }

    private void Remember(string line)
    {
        if (_history.Count != 0 && _history[^1] == line) return;
        if (_history.Count == HistoryCapacity) _history.RemoveAt(0);
        _history.Add(line);
    }

    /// <summary>The commands of a line, each as its words: spaces split words outside quotes, <c>;</c> splits
    /// commands, and a backslash in quotes keeps the next character as it is.</summary>
    public static List<List<string>> Split(string line)
    {
        var commands = new List<List<string>> { new() };
        var word = new StringBuilder();
        var inWord = false;
        var quoted = false;
        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];
            if (quoted)
            {
                if (character == Escape && index + 1 < line.Length) word.Append(line[++index]);
                else if (character == Quote) quoted = false;
                else word.Append(character);
                continue;
            }
            if (character == Quote)
            {
                quoted = true;
                inWord = true;
            }
            else if (character == Separator || char.IsWhiteSpace(character))
            {
                if (inWord) commands[^1].Add(word.ToString());
                word.Clear();
                inWord = false;
                if (character == Separator) commands.Add([]);
            }
            else
            {
                word.Append(character);
                inWord = true;
            }
        }
        if (inWord) commands[^1].Add(word.ToString());
        return commands;
    }

    /// <summary>The line with its last word completed as far as every command and setting it may be agrees, and those
    /// it may be in <paramref name="candidates"/>, sorted. The line as it was when nothing starts so.</summary>
    public string Complete(string line, List<string> candidates)
    {
        candidates.Clear();
        var start = line.LastIndexOfAny([' ', Separator]) + 1;
        var partial = line[start..];
        var wordsBefore = Split(line[..start])[^1];
        var wordIndex = wordsBefore.Count;
        var commandWord = wordIndex == 0 ? null : wordsBefore[0];
        // The first word of a command is a command or a setting; after a command that takes a setting, a setting.
        var settingsOnly = commandWord is not null && (commandWord.Equals("set", StringComparison.OrdinalIgnoreCase) ||
                                                       commandWord.Equals("reset", StringComparison.OrdinalIgnoreCase) ||
                                                       commandWord.Equals("toggle", StringComparison.OrdinalIgnoreCase));
        if (wordIndex > 1 || (wordIndex == 1 && !settingsOnly)) return line;
        if (!settingsOnly)
            foreach (var name in _commands.Keys)
                if (name.StartsWith(partial, StringComparison.OrdinalIgnoreCase)) candidates.Add(name);
        foreach (var cvar in CVars.All)
            if (cvar.Name.StartsWith(partial, StringComparison.OrdinalIgnoreCase)) candidates.Add(cvar.Name);
        if (candidates.Count == 0) return line;
        candidates.Sort(StringComparer.OrdinalIgnoreCase);
        var shared = candidates[0];
        foreach (var candidate in candidates)
        {
            var length = 0;
            while (length < shared.Length && length < candidate.Length && char.ToLowerInvariant(shared[length]) == char.ToLowerInvariant(candidate[length]))
                length++;
            shared = shared[..length];
        }
        var completed = line[..start] + shared;
        return candidates.Count == 1 ? completed + " " : completed;
    }

    // --- The commands every console has -----------------------------------------------------------------------

    private static void Help(CommandConsole console, IReadOnlyList<string> arguments)
    {
        if (arguments.Count != 0)
        {
            if (console._commands.TryGetValue(arguments[0], out var command)) console.Print($"{command.Name}: {command.Description}");
            else if (CVars.Find(arguments[0]) is { } cvar) console.Describe(cvar);
            else console.PrintError($"no command or setting is called \"{arguments[0]}\"");
            return;
        }
        foreach (var command in console._commands.Values.OrderBy(command => command.Name, StringComparer.OrdinalIgnoreCase))
            console.Print($"{command.Name}: {command.Description}");
    }

    private static void ListCVars(CommandConsole console, IReadOnlyList<string> arguments)
    {
        var filter = arguments.Count == 0 ? "" : arguments[0];
        foreach (var cvar in CVars.All.Where(cvar => cvar.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                                      .OrderBy(cvar => cvar.Name, StringComparer.OrdinalIgnoreCase))
            console.Print($"{cvar.Name} = {cvar.ValueText}");
    }

    private static void Set(CommandConsole console, IReadOnlyList<string> arguments)
    {
        if (arguments.Count < 2)
        {
            console.PrintError("set <name> <value>");
            return;
        }
        if (console.FindCVar(arguments[0]) is { } cvar) console.SetCVar(cvar, string.Join(' ', arguments.Skip(1)));
    }

    private static void ResetCVar(CommandConsole console, IReadOnlyList<string> arguments)
    {
        if (arguments.Count != 1)
        {
            console.PrintError("reset <name>");
            return;
        }
        if (console.FindCVar(arguments[0]) is not { } cvar) return;
        cvar.Reset();
        console.Print($"{cvar.Name} = {cvar.ValueText}");
    }

    private static void Toggle(CommandConsole console, IReadOnlyList<string> arguments)
    {
        if (arguments.Count != 1)
        {
            console.PrintError("toggle <name>");
            return;
        }
        switch (console.FindCVar(arguments[0]))
        {
            case BoolCVar flag:
                flag.Toggle();
                console.Print($"{flag.Name} = {flag.ValueText}");
                break;
            case { } other:
                console.PrintError($"{other.Name} is a {other.TypeName}, not true or false");
                break;
        }
    }

    private CVar? FindCVar(string name)
    {
        var cvar = CVars.Find(name);
        if (cvar == null) PrintError($"no setting is called \"{name}\"");
        return cvar;
    }

    private bool SetCVar(CVar cvar, string text)
    {
        if (!cvar.TrySetText(text, out var problem))
        {
            PrintError(problem);
            return false;
        }
        var restart = (cvar.Flags & CVarFlags.RequiresRestart) != 0 ? " (from the next start)" : "";
        Print($"{cvar.Name} = {cvar.ValueText}{restart}");
        return true;
    }

    private void Describe(CVar cvar)
    {
        Print($"{cvar.Name} = {cvar.ValueText} ({cvar.TypeName}, default {cvar.DefaultText})");
        if (cvar.Description.Length != 0) Print(cvar.Description);
    }
}
