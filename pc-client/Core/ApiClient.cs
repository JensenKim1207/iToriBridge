using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace IToriBridge.Core;

public enum ApiError { None, InvalidCredentials, Blocked, EmailTaken, InvalidEmail, WeakPassword, RateLimited, Unauthorized, Network, Server, TrialSinglePc, TooManyBridges }

public sealed class ApiResult
{
    public ApiError Error { get; init; }
    public string? Token { get; init; }
    public string? Email { get; init; }
    public string? UserId { get; init; }
    public long DurationSec { get; init; }
    /// <summary>Account quota: how many sub-iPhones may be relayed at once (1..10). 0 = not reported.</summary>
    public int MaxDevices { get; init; }
    /// <summary>"trial" or "paid" (null = not reported).</summary>
    public string? Plan { get; init; }
    /// <summary>POST /api/bridges only: how many devices this PC may use after other online PCs of the account.</summary>
    public int? AllowedDevices { get; init; }
    public bool Ok => Error == ApiError.None;
}


public sealed class RemoteBridgeDevice
{
    [JsonPropertyName("deviceId")] public string DeviceId { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("mode")] public string Mode { get; set; } = "searching";
    [JsonPropertyName("address")] public string Address { get; set; } = "";
    [JsonPropertyName("reachable")] public bool Reachable { get; set; }
    [JsonPropertyName("streaming")] public bool Streaming { get; set; }
}

public sealed class RemoteBridgeInfo
{
    [JsonPropertyName("bridgeId")] public string BridgeId { get; set; } = "";
    [JsonPropertyName("pcName")] public string PcName { get; set; } = "";
    [JsonPropertyName("host")] public string Host { get; set; } = "";
    [JsonPropertyName("port")] public int Port { get; set; } = BridgeDefaults.Port;
    [JsonPropertyName("subPhoneMode")] public string SubPhoneMode { get; set; } = "searching";
    [JsonPropertyName("subPhoneReachable")] public bool SubPhoneReachable { get; set; }
    [JsonPropertyName("appVersion")] public string? AppVersion { get; set; }
    [JsonPropertyName("machineHash")] public string? MachineHash { get; set; }
    [JsonPropertyName("online")] public bool Online { get; set; }
    [JsonPropertyName("updatedAt")] public string? UpdatedAt { get; set; }
    [JsonPropertyName("devices")] public List<RemoteBridgeDevice> Devices { get; set; } = new();
}

public sealed class BridgesResult
{
    public ApiError Error { get; init; }
    public List<RemoteBridgeInfo> Bridges { get; init; } = new();
    public int MaxDevices { get; init; }
    public string? Plan { get; init; }
    public bool Ok => Error == ApiError.None;
}

public static class RemoteBridgeDiscovery
{
    /// <summary>
    /// Filters GET /api/bridges results to active OTHER PCs on the same account (never this PC itself).
    /// Prefers bridges that currently advertise at least one sub-iPhone, then most recently updated.
    /// </summary>
    public static List<RemoteBridgeInfo> FilterRemoteBridges(
        IEnumerable<RemoteBridgeInfo>? bridges,
        string selfBridgeId,
        string? selfMachineHash)
    {
        if (bridges == null) return new List<RemoteBridgeInfo>();
        return bridges
            .Where(b => b != null
                && b.Online
                && !string.IsNullOrWhiteSpace(b.Host)
                && b.Port is >= 1 and <= 65535
                && !string.Equals(b.BridgeId, selfBridgeId, StringComparison.OrdinalIgnoreCase)
                && (string.IsNullOrWhiteSpace(selfMachineHash)
                    || string.IsNullOrWhiteSpace(b.MachineHash)
                    || !string.Equals(b.MachineHash, selfMachineHash, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(b => b.Devices?.Count > 0 ? 1 : 0)
            .ThenByDescending(b => b.Devices?.Count ?? 0)
            .ThenByDescending(b => b.UpdatedAt ?? "", StringComparer.Ordinal)
            .ToList();
    }
}

/// <summary>Client for the iToriBridge server API (register, login, me, heartbeat, bridges).</summary>
public sealed class ApiClient
{
    private readonly HttpClient _http;
    public ApiClient(string baseUrl)
    {
        _http = new HttpClient { BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(15) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("iToriBridge-PC/" + BridgeDefaults.AppVersion);
    }

    private sealed class UserBody
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("email")] public string? Email { get; set; }
        [JsonPropertyName("maxDevices")] public int? MaxDevices { get; set; }
        [JsonPropertyName("max_devices")] public int? MaxDevicesSnake { get; set; }
        [JsonPropertyName("plan")] public string? Plan { get; set; }
    }
    private sealed class AuthBody { [JsonPropertyName("token")] public string? Token { get; set; } [JsonPropertyName("user")] public UserBody? User { get; set; } }
    private sealed class MeBody
    {
        [JsonPropertyName("user")] public UserBody? User { get; set; }
        [JsonPropertyName("maxDevices")] public int? MaxDevices { get; set; }
        [JsonPropertyName("plan")] public string? Plan { get; set; }
    }
    private sealed class BridgeBody
    {
        [JsonPropertyName("maxDevices")] public int? MaxDevices { get; set; }
        [JsonPropertyName("plan")] public string? Plan { get; set; }
        [JsonPropertyName("allowedDevices")] public int? AllowedDevices { get; set; }
    }
    private sealed class ErrorBody { [JsonPropertyName("error")] public string? Error { get; set; } }
    private sealed class BeatBody { [JsonPropertyName("duration_sec")] public long DurationSec { get; set; } }

    public Task<ApiResult> RegisterAsync(string email, string password) => AuthAsync("api/auth/register", email, password);
    public Task<ApiResult> LoginAsync(string email, string password) => AuthAsync("api/auth/login", email, password);

    private static int Max(UserBody? u, int? top) => Math.Clamp(top ?? u?.MaxDevices ?? u?.MaxDevicesSnake ?? 1, 1, 10);

    private async Task<ApiResult> AuthAsync(string path, string email, string password)
    {
        try
        {
            using var res = await _http.PostAsJsonAsync(path, new { email, password });
            if (res.IsSuccessStatusCode)
            {
                var b = await res.Content.ReadFromJsonAsync<AuthBody>();
                int max = Max(b?.User, null);
                return new ApiResult { Token = b?.Token, Email = b?.User?.Email ?? email, UserId = b?.User?.Id, MaxDevices = max, Plan = b?.User?.Plan ?? (max > 1 ? "paid" : "trial") };
            }
            return new ApiResult { Error = await MapAsync(res) };
        }
        catch { return new ApiResult { Error = ApiError.Network }; }
    }

    /// <summary>GET /api/auth/me: the signed-in user incl. maxDevices / plan. Also validates ITB3 client tokens.</summary>
    public async Task<ApiResult> MeAsync(string token, CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "api/auth/me");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var res = await _http.SendAsync(req, ct);
            if (res.IsSuccessStatusCode)
            {
                var b = await res.Content.ReadFromJsonAsync<MeBody>(cancellationToken: ct);
                int max = Max(b?.User, b?.MaxDevices);
                return new ApiResult { UserId = b?.User?.Id, Email = b?.User?.Email, MaxDevices = max, Plan = b?.Plan ?? b?.User?.Plan ?? (max > 1 ? "paid" : "trial") };
            }
            return new ApiResult { Error = await MapAsync(res) };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return new ApiResult { Error = ApiError.Network }; }
    }

    /// <summary>Supplies the optional telemetry (language, connected/streaming phone counts). Null = report language only with 0 phones.</summary>
    public Func<HeartbeatTelemetry>? TelemetrySource { get; set; }

    /// <summary>Builds the heartbeat body. Telemetry failures never prevent the heartbeat itself.</summary>
    public object BuildHeartbeatBody()
    {
        HeartbeatTelemetry t;
        try { t = TelemetrySource?.Invoke() ?? HeartbeatTelemetry.Safe(null); }
        catch { t = HeartbeatTelemetry.Safe(null); }
        return t.ToBody();
    }

    public async Task<ApiResult> HeartbeatAsync(string token)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "api/session/heartbeat")
            { Content = JsonContent.Create(BuildHeartbeatBody()) };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var res = await _http.SendAsync(req);
            if (res.IsSuccessStatusCode)
            {
                var b = await res.Content.ReadFromJsonAsync<BeatBody>();
                return new ApiResult { DurationSec = b?.DurationSec ?? 0 };
            }
            return new ApiResult { Error = await MapAsync(res) };
        }
        catch { return new ApiResult { Error = ApiError.Network }; }
    }


    private sealed class BridgesBody
    {
        [JsonPropertyName("bridges")] public List<RemoteBridgeInfo>? Bridges { get; set; }
        [JsonPropertyName("maxDevices")] public int? MaxDevices { get; set; }
        [JsonPropertyName("max_devices")] public int? MaxDevicesSnake { get; set; }
        [JsonPropertyName("plan")] public string? Plan { get; set; }
    }

    /// <summary>GET /api/bridges: lists all PC bridges on this account (read-only; never kicks or overwrites the main PC).</summary>
    public async Task<BridgesResult> GetBridgesAsync(string token, CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "api/bridges");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var res = await _http.SendAsync(req, ct);
            if (res.IsSuccessStatusCode)
            {
                var b = await res.Content.ReadFromJsonAsync<BridgesBody>(cancellationToken: ct);
                int max = Math.Clamp(b?.MaxDevices ?? b?.MaxDevicesSnake ?? 0, 0, 10);
                return new BridgesResult
                {
                    Bridges = b?.Bridges ?? new List<RemoteBridgeInfo>(),
                    MaxDevices = max,
                    Plan = b?.Plan ?? (max > 1 ? "paid" : max == 1 ? "trial" : null),
                };
            }
            return new BridgesResult { Error = await MapAsync(res) };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return new BridgesResult { Error = ApiError.Network }; }
    }

    /// <summary>POST /api/bridges: registers or refreshes this PC bridge (machineHash + devices[]). 409 TRIAL_SINGLE_PC = a trial account is already online on another PC.</summary>
    public async Task<ApiResult> SyncBridgeAsync(string token, BridgePayload payload, CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "api/bridges") { Content = JsonContent.Create(payload) };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var res = await _http.SendAsync(req, ct);
            if (res.IsSuccessStatusCode)
            {
                BridgeBody? b = null;
                try { b = await res.Content.ReadFromJsonAsync<BridgeBody>(cancellationToken: ct); } catch { }
                int max = Math.Clamp(b?.MaxDevices ?? 0, 0, 10);
                return new ApiResult { MaxDevices = max, Plan = b?.Plan, AllowedDevices = b?.AllowedDevices };
            }
            return new ApiResult { Error = await MapAsync(res) };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return new ApiResult { Error = ApiError.Network }; }
    }

    private static async Task<ApiError> MapAsync(HttpResponseMessage res)
    {
        string? code = null;
        try { code = (await res.Content.ReadFromJsonAsync<ErrorBody>())?.Error; } catch { }
        return code switch
        {
            "ACCOUNT_BLOCKED" => ApiError.Blocked,
            "INVALID_CREDENTIALS" => ApiError.InvalidCredentials,
            "EMAIL_TAKEN" => ApiError.EmailTaken,
            "INVALID_EMAIL" => ApiError.InvalidEmail,
            "WEAK_PASSWORD" => ApiError.WeakPassword,
            "RATE_LIMITED" => ApiError.RateLimited,
            "UNAUTHORIZED" => ApiError.Unauthorized,
            "TRIAL_SINGLE_PC" => ApiError.TrialSinglePc,
            "TOO_MANY_BRIDGES" => ApiError.TooManyBridges,
            _ => res.StatusCode switch
            {
                HttpStatusCode.Forbidden => ApiError.Blocked,
                HttpStatusCode.Unauthorized => ApiError.Unauthorized,
                _ => ApiError.Server,
            },
        };
    }

    public static string Message(ApiError e) => e switch
    {
        ApiError.Blocked => Loc.T("ErrBlocked"),
        ApiError.InvalidCredentials => Loc.T("ErrCredentials"),
        ApiError.EmailTaken => Loc.T("ErrEmailTaken"),
        ApiError.InvalidEmail => Loc.T("ErrEmail"),
        ApiError.WeakPassword => Loc.T("ErrWeak"),
        ApiError.RateLimited => Loc.T("ErrRate"),
        ApiError.TrialSinglePc => Loc.T("ErrTrialSinglePc"),
        ApiError.TooManyBridges => Loc.T("ErrTooManyBridges"),
        _ => Loc.T("ErrNetwork"),
    };
}
