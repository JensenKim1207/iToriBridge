namespace IToriBridge.Core;

/// <summary>
/// v2.1.2: Tracks which sub-iPhones are currently displayed in standalone PopoutWindows.
/// Guarantees a single render target per phone (board tile shows placeholder while popped out, never double-rendering)
/// and prevents duplicate pop-out windows for the same phone.
/// </summary>
public sealed class PopoutTracker
{
    private readonly object _lock = new();
    private readonly HashSet<string> _open = new(StringComparer.Ordinal);

    public bool IsPoppedOut(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        lock (_lock) return _open.Contains(id);
    }

    /// <summary>True when the main board tile should render live frames (false while popped out).</summary>
    public bool ShouldRenderOnBoard(string id) => !IsPoppedOut(id);

    /// <summary>Registers a pop-out window for id. Returns false if already popped out (caller should focus existing window).</summary>
    public bool TryOpen(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        lock (_lock) return _open.Add(id);
    }

    /// <summary>Removes id when its PopoutWindow closes, immediately restoring main board rendering.</summary>
    public bool Close(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        lock (_lock) return _open.Remove(id);
    }

    public IReadOnlyList<string> OpenIds
    {
        get { lock (_lock) return _open.ToList(); }
    }

    public int Count { get { lock (_lock) return _open.Count; } }

    /// <summary>Computes the union of main-board preview targets and popped-out phones so popped-out windows always stay live.</summary>
    public HashSet<string> ComputePreviewTargets(IEnumerable<string> boardTargets)
    {
        var set = new HashSet<string>(boardTargets.Where(x => !string.IsNullOrWhiteSpace(x)), StringComparer.Ordinal);
        lock (_lock)
        {
            foreach (var id in _open) set.Add(id);
        }
        return set;
    }

    public void Clear()
    {
        lock (_lock) _open.Clear();
    }
}
