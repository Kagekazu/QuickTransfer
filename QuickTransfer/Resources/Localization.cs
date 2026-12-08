using System.Globalization;
namespace QuickTransfer.Resources;

internal static class Localization
{
    internal static readonly (string Code, string Name, string EnglishName)[] SupportedLanguages =
    [
        ("en", "English", "English"),
        ("de", "Deutsch", "German"),
        ("fr", "Français", "French"),
        ("ja", "日本語", "Japanese"),
        ("zh", "简体中文", "Chinese (Simplified)"),
        ("tw", "繁體中文", "Chinese (Traditional)"),
        ("ko", "한국어", "Korean"),
    ];

    private static Configuration? config;
    private static Action? changed;

    internal static CultureInfo CultureFor(string code) => CultureInfo.GetCultureInfo(code switch
    {
        "zh" => "zh-Hans",
        "tw" => "zh-Hant",
        _ => code,
    });

    internal static void Init(Configuration configuration, Action onChanged)
    {
        config = configuration;
        changed = onChanged;
        Svc.PluginInterface.LanguageChanged += OnDalamudLanguageChanged;
        Apply();
    }

    internal static void Dispose() => Svc.PluginInterface.LanguageChanged -= OnDalamudLanguageChanged;

    internal static void Apply()
    {
        var code = string.IsNullOrEmpty(config?.Language) ? Svc.PluginInterface.UiLanguage : config.Language;
        QuickTransferStrings.Culture = ResolveCulture(code);
        changed?.Invoke();
    }

    private static void OnDalamudLanguageChanged(string langCode)
    {
        if (string.IsNullOrEmpty(config?.Language))
        {
            Apply();
        }
    }

    private static CultureInfo ResolveCulture(string? code)
    {
        foreach (var (supported, _, _) in SupportedLanguages)
        {
            if (string.Equals(supported, code, StringComparison.OrdinalIgnoreCase))
            {
                return CultureFor(supported);
            }
        }

        return CultureInfo.GetCultureInfo("en");
    }
}
