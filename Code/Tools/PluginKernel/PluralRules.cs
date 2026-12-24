// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel;

/// <summary>Which form of a word a language uses with a number.</summary>
internal static class PluralRules
{
    public const string One = "one", Other = "other";

    private static readonly Dictionary<string, Func<double, string>> ByLanguage = new() { ["en"] = OneOrOther, ["hu"] = OneOrOther };

    /// <summary>The form's name in the files of words. A language without a rule here counts as English does.</summary>
    public static string Form(string language, double count) => ByLanguage.GetValueOrDefault(language, OneOrOther)(count);

    private static string OneOrOther(double count) => count == 1 ? One : Other;
}
