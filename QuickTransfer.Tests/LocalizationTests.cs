using QuickTransfer.Resources;
using System.Collections;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace QuickTransfer.Tests;

internal static class EnglishStrings
{
    // The other tests compare English text; without this they follow the machine's UI language.
    [ModuleInitializer]
    internal static void Init() => QuickTransferStrings.Culture = CultureInfo.GetCultureInfo("en");
}

public partial class LocalizationTests
{
    public static TheoryData<string> Languages => [with(Localization.SupportedLanguages.Select(l => l.Code).Where(c => c != "en"))];

    [Theory]
    [MemberData(nameof(Languages))]
    public void EveryLanguageHasEveryKeyWithTheSamePlaceholders(string code)
    {
        var english = Table(CultureInfo.InvariantCulture, true);
        var translated = Table(Localization.CultureFor(code), false);

        Assert.Empty(english.Keys.Except(translated.Keys));
        Assert.Empty(translated.Keys.Except(english.Keys));
        foreach (var (key, text) in translated)
        {
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            Assert.True(Placeholders(english[key]).SetEquals(Placeholders(text)), $"{code} {key}: {text}");
        }
    }

    private static Dictionary<string, string> Table(CultureInfo culture, bool parents)
    {
        var set = QuickTransferStrings.ResourceManager.GetResourceSet(culture, true, parents);
        Assert.NotNull(set);
        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
    }

    private static HashSet<string> Placeholders(string text) => [.. Placeholder().Matches(text).Select(m => m.Value)];

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();
}
