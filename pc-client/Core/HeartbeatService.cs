namespace IToriBridge.Core;

/// <summary>Reports usage every 60 seconds while the bridge runs. Raises Blocked on 403 ACCOUNT_BLOCKED.</summary>
public sealed class HeartbeatService : IDisposable
{
    private readonly ApiClient _api;
    private readonly Func<string?> _token;
    private CancellationTokenSource? _cts;
    public event Action? Blocked;
    public event Action? SignedOut;

    public HeartbeatService(ApiClient api, Func<string?> token) { _api = api; _token = token; }

    public void Start()
    {
        if (_cts != null) return;
        _cts = new CancellationTokenSource();
        _ = LoopAsync(_cts.Token);
    }

    public void Stop() { _cts?.Cancel(); _cts = null; }

    private async Task LoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(60));
        do
        {
            var token = _token();
            if (token == null) return;
            var r = await _api.HeartbeatAsync(token);
            if (r.Error == ApiError.Blocked) { Blocked?.Invoke(); return; }
            if (r.Error == ApiError.Unauthorized) { SignedOut?.Invoke(); return; }
            // Network errors are ignored; the next beat retries.
        }
        while (await WaitAsync(timer, ct));
    }

    private static async Task<bool> WaitAsync(PeriodicTimer t, CancellationToken ct)
    {
        try { return await t.WaitForNextTickAsync(ct); } catch (OperationCanceledException) { return false; }
    }

    public void Dispose() => Stop();
}
