using System.ComponentModel;

namespace IToriBridge.Core;

public enum AppLanguage
{
    English = 0,
    Korean = 1,
    Japanese = 2,
    SimplifiedChinese = 3,
    TraditionalChinese = 4,
}

/// <summary>Live-switching text source. XAML binds to the indexer, so changing Language updates every label at once.</summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc I { get; } = new();

    /// <summary>Display order is fixed: English → 한국어 → 日本語 → 简体中文 → 繁體中文.</summary>
    public static readonly (AppLanguage Lang, string Name)[] Choices =
    {
        (AppLanguage.English, "English"),
        (AppLanguage.Korean, "한국어"),
        (AppLanguage.Japanese, "日本語"),
        (AppLanguage.SimplifiedChinese, "简体中文"),
        (AppLanguage.TraditionalChinese, "繁體中文"),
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
        return AppLanguage.English;
    }
}
