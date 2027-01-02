// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel;

public sealed record PluginHostOptions
{
    /// <summary>Where plugins are looked for. A plugin found twice is taken from the earlier place.</summary>
    public IReadOnlyList<PluginFolder> Folders { get; init; } = [];
    public PluginChoices Choices { get; init; } = new();
    /// <summary>The language of the words, as "en" or "hu".</summary>
    public string Language { get; init; } = "en";
    /// <summary>A file of the user's own words, which win over all others.</summary>
    public string? UsersWords { get; init; }
    /// <summary>Asked before a plugin is loaded and started, by its id, and before something is made of one of its rows, by that id: what it
    /// gives is disposed when that is done. It tells who took a program's start.</summary>
    public Func<string, IDisposable?>? Timed { get; init; }
}

/// <summary>A place plugins are looked for in: a plugin's own folder, or one with plugins up to two folders deep, as the
/// installed ones lie by id and version.</summary>
/// <param name="FromSource">Its plugins are being written: they are loaded from memory, so that no build finds its DLL held
/// and Windows does not look each new one over first, and newer code can take the place of theirs.</param>
/// <param name="Ours">Its plugins come with the program.</param>
/// <param name="IsAsked">Its plugins are from somebody else, and nothing of one is loaded before <see cref="PluginChoices.MayRun"/> says that it may.</param>
public sealed record PluginFolder(string Path, bool FromSource, bool Ours, bool IsAsked = false);

/// <summary>Something that went wrong in a plugin.</summary>
/// <param name="Doing">What it was doing, as "starting".</param>
/// <param name="Fault">The first time it did.</param>
/// <param name="Times">How often it did.</param>
public sealed record PluginProblem(string PluginId, string Doing, Exception Fault, int Times);

/// <summary>A fault of a plugin as text. The exception itself would hold the plugin's code in memory after it is gone.</summary>
public sealed class PluginFaultException(Exception fault) : Exception(Said(fault, static fault => fault.Message))
{
    private readonly string _all = Said(fault, static fault => fault.ToString());

    public override string? StackTrace { get; } = Said(fault, static fault => fault.StackTrace ?? "");

    public override string ToString() => _all;

    /// <summary>What the plugin's exception says of itself: that is code of the plugin too, and may throw.</summary>
    private static string Said(Exception fault, Func<Exception, string> ask)
    {
        try { return ask(fault); }
        catch (Exception) { return $"{fault.GetType()}, which throws when it is asked what happened"; }
    }
}

/// <summary>No plugin that is on gives what was asked for.</summary>
/// <param name="service">The class or interface it was asked for by.</param>
internal sealed class ServiceMissingException(string service) : InvalidOperationException($"no plugin that is on gives {service}")
{
    public string Service { get; } = service;
}
