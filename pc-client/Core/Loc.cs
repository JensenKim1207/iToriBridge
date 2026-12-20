using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Markup;

namespace IToriBridge.Core;

public enum AppLanguage { English = 0, Korean = 1, SimplifiedChinese = 2, TraditionalChinese = 3 }

/// <summary>Live-switching text source. XAML binds to the indexer, so changing Language updates every label at once.</summary>
public sealed class Loc : INotifyPropertyChanged
{
    public static Loc I { get; } = new();
    /// <summary>Display order is fixed: English → 한국어 → 简体中文 → 繁體中文.</summary>
    public static readonly (AppLanguage Lang, string Name)[] Choices =
    {
        (AppLanguage.English, "English"),
        (AppLanguage.Korean, "한국어"),
        (AppLanguage.SimplifiedChinese, "简体中文"),
        (AppLanguage.TraditionalChinese, "繁體中文"),
    };

    private AppLanguage _language = AppLanguage.English;
    public AppLanguage Language
    {
        get => _language;
        set { if (_language == value) return; _language = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]")); LanguageChanged?.Invoke(); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? LanguageChanged;

    public string this[string key] => Strings.Table.TryGetValue(key, out var v) ? v[(int)_language] : key;
    public static string T(string key) => I[key];
    public static string F(string key, params object[] args) => string.Format(I[key], args);

    public static AppLanguage Detect()
    {
        var c = System.Globalization.CultureInfo.CurrentUICulture.Name.ToLowerInvariant();
        if (c.StartsWith("ko")) return AppLanguage.Korean;
        if (c.StartsWith("zh")) return c.Contains("hant") || c.EndsWith("-tw") || c.EndsWith("-hk") || c.EndsWith("-mo") ? AppLanguage.TraditionalChinese : AppLanguage.SimplifiedChinese;
        return AppLanguage.English;
    }
}

/// <summary>{core:T Key} in XAML.</summary>
public sealed class TExtension : MarkupExtension
{
    public TExtension(string key) { Key = key; }
    [ConstructorArgument("key")] public string Key { get; set; }
    public override object ProvideValue(IServiceProvider sp) =>
        new Binding("[" + Key + "]") { Source = Loc.I, Mode = BindingMode.OneWay }.ProvideValue(sp);
}
