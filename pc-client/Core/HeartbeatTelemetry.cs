namespace IToriBridge.Core;

/// <summary>
/// Optional per-heartbeat usage info sent to /api/session/heartbeat (app_lang, connected_phones, streaming_phones).
/// Privacy: language code and phone counts only; never phone names, IDs or any content.
/// </summary>
public sealed record HeartbeatTelemetry(string AppLang, int ConnectedPhones, int StreamingPhones)
{
    /// <summary>Server accepts integers 0..99.</summary>
    public const int MaxCount = 99;

    public static string LangCode(AppLanguage lang) => lang switch
    {
        AppLanguage.Korean => "ko",
        AppLanguage.Japanese => "ja",
        AppLanguage.SimplifiedChinese => "zh-CN",
        AppLanguage.TraditionalChinese => "zh-TW",
        AppLanguage.Vietnamese => "vi",
        AppLanguage.Estonian => "et",
        AppLanguage.Burmese => "my",
        AppLanguage.Swahili => "sw",
        AppLanguage.Spanish => "es",
        AppLanguage.Russian => "ru",
        AppLanguage.Thai => "th",
        AppLanguage.French => "fr",
        AppLanguage.German => "de",
        AppLanguage.Portuguese => "pt",
        AppLanguage.Italian => "it",
        AppLanguage.Arabic => "ar",
        AppLanguage.Hindi => "hi",
        AppLanguage.Indonesian => "id",
        AppLanguage.Turkish => "tr",
        AppLanguage.Polish => "pl",
        AppLanguage.Dutch => "nl",
        AppLanguage.Malay => "ms",
        AppLanguage.Filipino => "tl",
        AppLanguage.Ukrainian => "uk",
        AppLanguage.Persian => "fa",
        AppLanguage.Bengali => "bn",
        AppLanguage.Swedish => "sv",
        AppLanguage.Czech => "cs",
        AppLanguage.Romanian => "ro",
        AppLanguage.Greek => "el",
        AppLanguage.Hungarian => "hu",
        AppLanguage.Hebrew => "he",
        _ => "en",
    };

    /// <summary>Current UI language (falls back to "en").</summary>
    public static string CurrentLang()
    {
        try { return LangCode(Loc.I.Language); } catch { return "en"; }
    }

    private static int Clamp(int v) => Math.Clamp(v, 0, MaxCount);

    /// <summary>
    /// connected = phones whose link is up (Streaming or Preview, same as the UI "connected" footer).
    /// streaming = connected phones that have delivered at least one video/still frame (screen shown).
    /// Never throws; on any error reports the current language and 0 / 0.
    /// </summary>
    /// <summary>phones: (link up, has delivered a frame) per phone.</summary>
    public static HeartbeatTelemetry From(IEnumerable<(bool Connected, bool HasFrame)>? phones, string? lang = null)
    {
        lang ??= CurrentLang();
        int connected = 0, streaming = 0;
        try
        {
            if (phones != null)
            {
                foreach (var (up, hasFrame) in phones)
                {
                    if (!up) continue;
                    connected++;
                    if (hasFrame) streaming++;
                }
            }
        }
        catch { connected = 0; streaming = 0; }
        connected = Clamp(connected);
        streaming = Math.Min(Clamp(streaming), connected);
        return new HeartbeatTelemetry(lang, connected, streaming);
    }

    /// <summary>Reads a snapshot through <paramref name="snapshot"/>; any failure falls back to language + 0 / 0.</summary>
    public static HeartbeatTelemetry Safe(Func<IEnumerable<(bool Connected, bool HasFrame)>?>? snapshot)
    {
        string lang = CurrentLang();
        try { return From(snapshot?.Invoke(), lang); }
        catch { return new HeartbeatTelemetry(lang, 0, 0); }
    }

    /// <summary>Exact JSON body for POST /api/session/heartbeat.</summary>
    public object ToBody() => new
    {
        platform = "pc",
        app_version = BridgeDefaults.AppVersion,
        app_lang = AppLang,
        connected_phones = Clamp(ConnectedPhones),
        streaming_phones = Math.Min(Clamp(StreamingPhones), Clamp(ConnectedPhones)),
    };
}
