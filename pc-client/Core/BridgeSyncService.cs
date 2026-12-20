using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace IToriBridge.Core;

/// <summary>Body of POST /api/bridges.</summary>
public sealed record BridgePayload(
    [property: JsonPropertyName("bridgeId")] string BridgeId,
    [property: JsonPropertyName("pcName")] string PcName,
    [property: JsonPropertyName("host")] string Host,
    [property: JsonPropertyName("port")] int Port,
    [property: JsonPropertyName("subPhoneMode")] string SubPhoneMode,
    [property: JsonPropertyName("subPhonePath")] string SubPhonePath,
    [property: JsonPropertyName("subPhoneIdentifier")] string? SubPhoneIdentifier,
    [property: JsonPropertyName("subPhoneAuthTags")] IReadOnlyList<string> SubPhoneAuthTags,
    [property: JsonPropertyName("subPhonePort")] int? SubPhonePort,
    [property: JsonPropertyName("subPhoneReachable")] bool SubPhoneReachable,
    [property: JsonPropertyName("appVersion")] string AppVersion,
    [property: JsonPropertyName("machineHash")] string? MachineHash = null,
    [property: JsonPropertyName("devices")] IReadOnlyList<BridgeDevice>? Devices = null)
{
    /// <summary>Same content (compared as JSON so the lists compare by value).</summary>
    public bool SameAs(BridgePayload? o) => o != null && System.Text.Json.JsonSerializer.Serialize(this) == System.Text.Json.JsonSerializer.Serialize(o);

    /// <summary>v2.0: SHA-256 (lower-case hex) of the Windows MachineGuid. The server uses it to tell PCs apart (trial = one PC online).</summary>
    public static string MachineHashValue()
    {
        string seed;
        try
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            seed = k?.GetValue("MachineGuid") as string ?? "";
        }
        catch { seed = ""; }
        if (seed.Length == 0) seed = Environment.MachineName + "|" + Environment.UserName;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(seed))).ToLowerInvariant();
    }

    /// <summary>Stable per-PC id: machine name + short hash of the Windows MachineGuid (falls back to machine and user name).</summary>
    public static string StableBridgeId()
    {
        string seed;
        try
        {
            using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            seed = k?.GetValue("MachineGuid") as string ?? "";
        }
        catch { seed = ""; }
        if (seed.Length == 0) seed = Environment.MachineName + "|" + Environment.UserName;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("itoribridge|" + seed)))[..12].ToLowerInvariant();
        var name = new string(Environment.MachineName.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '-').ToArray());
        if (name.Length > 40) name = name[..40];
        return (name.Length > 0 ? name : "pc") + "-" + hash;
    }
}

/// <summary>One paired sub-iPhone in POST /api/bridges devices[].</summary>
public sealed record BridgeDevice(
    [property: JsonPropertyName("deviceId")] string DeviceId,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("iosVersion")] string IosVersion,
    [property: JsonPropertyName("online")] bool Online,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("address")] string Address);

/// <summary>
/// Keeps this PC's bridge address and the sub-phone's latest path, identifier, port and auth tags on the signed-in account
/// (POST /api/bridges), so the main phone app connects after login with no address typing or QR.
/// Posts at start, every 60 s while the bridge runs, and shortly after every change (debounced 1.5 s).
/// </summary>
public sealed class BridgeSyncService : IDisposable
{
    private readonly ApiClient _api;
    private readonly Func<string?> _token;
    private readonly Func<BridgePayload?> _snapshot;
    private readonly SemaphoreSlim _kick = new(0, 1);
    private CancellationTokenSource? _cts;
    private BridgePayload? _lastSent;
    private DateTime _lastAt = DateTime.MinValue;

    public event Action? Blocked;
    public event Action? SignedOut;
    /// <summary>409 TRIAL_SINGLE_PC: a trial account is already online on another PC. The service stops.</summary>
    public event Action? TrialRejected;
    /// <summary>(maxDevices, plan, allowedDevices on this PC) from each successful POST.</summary>
    public event Action<int, string?, int?>? AccountInfo;
    /// <summary>Last result, for the status line: null = not yet, true = synced, false = failed (network).</summary>
    public bool? LastOk { get; private set; }

    public BridgeSyncService(ApiClient api, Func<string?> token, Func<BridgePayload?> snapshot) { _api = api; _token = token; _snapshot = snapshot; }

    public void Start()
    {
        if (_cts != null) return;
        _cts = new CancellationTokenSource();
        _lastSent = null;
        var ct = _cts.Token;
        _ = Task.Run(() => LoopAsync(ct));
    }

    public void Stop() { _cts?.Cancel(); _cts = null; }

    /// <summary>State changed (sub-phone path, address, tags): post soon.</summary>
    public void Kick() { try { _kick.Release(); } catch (SemaphoreFullException) { } }

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await SyncOnceAsync(ct); } catch (OperationCanceledException) { return; } catch { }
            try
            {
                if (await _kick.WaitAsync(TimeSpan.FromSeconds(60), ct))
                    await Task.Delay(1500, ct); // debounce bursts of changes
            }
            catch (OperationCanceledException) { return; }
        }
    }

    private async Task SyncOnceAsync(CancellationToken ct)
    {
        var token = _token();
        if (token == null) return;
        BridgePayload? p;
        try { p = _snapshot(); } catch { p = null; }
        if (p == null) return;
        // Unchanged content: refresh every ~55 s so the server keeps the PC "online" (2-minute window).
        if (p.SameAs(_lastSent) && DateTime.UtcNow - _lastAt < TimeSpan.FromSeconds(55)) return;
        var r = await _api.SyncBridgeAsync(token, p, ct);
        if (r.Error == ApiError.Blocked) { LastOk = false; Blocked?.Invoke(); Stop(); return; }
        if (r.Error == ApiError.Unauthorized) { LastOk = false; SignedOut?.Invoke(); Stop(); return; }
        if (r.Error == ApiError.TrialSinglePc) { LastOk = false; TrialRejected?.Invoke(); Stop(); return; }
        if (r.Ok && r.MaxDevices > 0) AccountInfo?.Invoke(r.MaxDevices, r.Plan, r.AllowedDevices);
        LastOk = r.Ok;
        if (r.Ok) { _lastSent = p; _lastAt = DateTime.UtcNow; }
    }

    public void Dispose() => Stop();
}
