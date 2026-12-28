using System.ComponentModel;

namespace IToriBridge.Core;

public enum AppLanguage
{
    English = 0,
    Korean = 1,
    Japanese = 2,
    SimplifiedChinese = 3,
    TraditionalChinese = 4,
    // Added for the countries connecting to iToriBridge (VN, EE, MM, KE). Values are appended so saved settings keep their meaning.
    Vietnamese = 5,
    Estonian = 6,
    Burmese = 7,
    Swahili = 8,
    // Added for new sign-ups (ES, RU, TH).
    Spanish = 9,
    Russian = 10,
    Thai = 11,
}

/// <summary>Live-switching text source. XAML binds to the indexer, so changing Language updates every label at once.</summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc I { get; } = new();

    /// <summary>Display order is fixed: English → 한국어 → 日本語 → 简体中文 → 繁體中文 → Tiếng Việt → Eesti → မြန်မာ → Kiswahili → Español → Русский → ภาษาไทย.</summary>
    public static readonly (AppLanguage Lang, string Name)[] Choices =
    {
        (AppLanguage.English, "English"),
        (AppLanguage.Korean, "한국어"),
        (AppLanguage.Japanese, "日本語"),
        (AppLanguage.SimplifiedChinese, "简体中文"),
        (AppLanguage.TraditionalChinese, "繁體中文"),
        (AppLanguage.Vietnamese, "Tiếng Việt"),
        (AppLanguage.Estonian, "Eesti"),
        (AppLanguage.Burmese, "မြန်မာ"),
        (AppLanguage.Swahili, "Kiswahili"),
        (AppLanguage.Spanish, "Español"),
        (AppLanguage.Russian, "Русский"),
        (AppLanguage.Thai, "ภาษาไทย"),
    };

    private AppLanguage _language = AppLanguage.English;
    public AppLanguage Language
    {
        get => _language;
        set
        {
            if (_language == value) return;
            _language = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            LanguageChanged?.Invoke();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? LanguageChanged;

    public string this[string key] => Strings.Table.TryGetValue(key, out var v) && (int)_language < v.Length ? v[(int)_language] : key;
    public static string T(string key) => I[key];
    public static string F(string key, params object[] args) => string.Format(I[key], args);

    public static AppLanguage Detect()
    {
        var c = System.Globalization.CultureInfo.CurrentUICulture.Name.ToLowerInvariant();
        if (c.StartsWith("ko")) return AppLanguage.Korean;
        if (c.StartsWith("ja")) return AppLanguage.Japanese;
        if (c.StartsWith("zh"))
            return c.Contains("hant") || c.EndsWith("-tw") || c.EndsWith("-hk") || c.EndsWith("-mo")
                ? AppLanguage.TraditionalChinese
                : AppLanguage.SimplifiedChinese;
        if (c.StartsWith("vi")) return AppLanguage.Vietnamese;
        if (c.StartsWith("et")) return AppLanguage.Estonian;
        if (c == "my" || c.StartsWith("my-")) return AppLanguage.Burmese;
        if (c.StartsWith("sw")) return AppLanguage.Swahili;
        if (c.StartsWith("es")) return AppLanguage.Spanish;
        if (c.StartsWith("ru")) return AppLanguage.Russian;
        if (c.StartsWith("th")) return AppLanguage.Thai;
        return AppLanguage.English;
    }
}
