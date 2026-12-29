using System.ComponentModel;
using System.Windows;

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
    // v2.1.5: Added 21 major global languages (33 total, including RTL: Arabic, Persian, Hebrew).
    French = 12,
    German = 13,
    Portuguese = 14,
    Italian = 15,
    Arabic = 16,
    Hindi = 17,
    Indonesian = 18,
    Turkish = 19,
    Polish = 20,
    Dutch = 21,
    Malay = 22,
    Filipino = 23,
    Ukrainian = 24,
    Persian = 25,
    Bengali = 26,
    Swedish = 27,
    Czech = 28,
    Romanian = 29,
    Greek = 30,
    Hungarian = 31,
    Hebrew = 32,
}

/// <summary>Live-switching text source. XAML binds to the indexer, so changing Language updates every label at once.</summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc I { get; } = new();

    /// <summary>Display order for all 33 supported languages.</summary>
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
        (AppLanguage.French, "Français"),
        (AppLanguage.German, "Deutsch"),
        (AppLanguage.Portuguese, "Português"),
        (AppLanguage.Italian, "Italiano"),
        (AppLanguage.Arabic, "العربية"),
        (AppLanguage.Hindi, "हिन्दी"),
        (AppLanguage.Indonesian, "Bahasa Indonesia"),
        (AppLanguage.Turkish, "Türkçe"),
        (AppLanguage.Polish, "Polski"),
        (AppLanguage.Dutch, "Nederlands"),
        (AppLanguage.Malay, "Bahasa Melayu"),
        (AppLanguage.Filipino, "Filipino"),
        (AppLanguage.Ukrainian, "Українська"),
        (AppLanguage.Persian, "فارسی"),
        (AppLanguage.Bengali, "বাংলা"),
        (AppLanguage.Swedish, "Svenska"),
        (AppLanguage.Czech, "Čeština"),
        (AppLanguage.Romanian, "Română"),
        (AppLanguage.Greek, "Ελληνικά"),
        (AppLanguage.Hungarian, "Magyar"),
        (AppLanguage.Hebrew, "עברית"),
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
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsRtl)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FlowDirection)));
            LanguageChanged?.Invoke();
        }
    }

    public bool IsRtl => _language is AppLanguage.Arabic or AppLanguage.Persian or AppLanguage.Hebrew;
    public FlowDirection FlowDirection => IsRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    public static string CurrentLang => HeartbeatTelemetry.LangCode(I.Language);

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? LanguageChanged;

    public string this[string key] => Strings.Table.TryGetValue(key, out var v) && (int)_language < v.Length ? v[(int)_language] : key;
    public static string T(string key) => I[key];
    public static string F(string key, params object[] args) => string.Format(I[key], args);

    public static AppLanguage Detect()
    {
        return DetectFromCultureName(System.Globalization.CultureInfo.CurrentUICulture.Name);
    }

    public static AppLanguage DetectFromCultureName(string? cultureName)
    {
        var c = (cultureName ?? "").Trim().ToLowerInvariant();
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
        if (c.StartsWith("fr")) return AppLanguage.French;
        if (c.StartsWith("de")) return AppLanguage.German;
        if (c.StartsWith("pt")) return AppLanguage.Portuguese;
        if (c.StartsWith("it")) return AppLanguage.Italian;
        if (c.StartsWith("ar")) return AppLanguage.Arabic;
        if (c.StartsWith("hi")) return AppLanguage.Hindi;
        if (c == "id" || c.StartsWith("id-") || c == "in" || c.StartsWith("in-")) return AppLanguage.Indonesian;
        if (c.StartsWith("tr")) return AppLanguage.Turkish;
        if (c.StartsWith("pl")) return AppLanguage.Polish;
        if (c.StartsWith("nl")) return AppLanguage.Dutch;
        if (c == "ms" || c.StartsWith("ms-")) return AppLanguage.Malay;
        if (c.StartsWith("fil") || c == "tl" || c.StartsWith("tl-")) return AppLanguage.Filipino;
        if (c.StartsWith("uk")) return AppLanguage.Ukrainian;
        if (c.StartsWith("fa")) return AppLanguage.Persian;
        if (c.StartsWith("bn")) return AppLanguage.Bengali;
        if (c.StartsWith("sv")) return AppLanguage.Swedish;
        if (c.StartsWith("cs")) return AppLanguage.Czech;
        if (c.StartsWith("ro")) return AppLanguage.Romanian;
        if (c.StartsWith("el")) return AppLanguage.Greek;
        if (c.StartsWith("hu")) return AppLanguage.Hungarian;
        if (c == "he" || c.StartsWith("he-") || c == "iw" || c.StartsWith("iw-")) return AppLanguage.Hebrew;
        return AppLanguage.English;
    }
}
