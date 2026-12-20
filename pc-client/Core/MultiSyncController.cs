using System.Collections.Concurrent;

namespace IToriBridge.Core;

/// <summary>
/// Manages Multi-Sync Control (동시 제어) state and target resolution.
/// When Enabled is true, actions originating on a checked phone broadcast to all checked available phones
/// using normalized 0.0..1.0 coordinates (mapped to 0..65535).
/// </summary>
public sealed class MultiSyncController
{
    private readonly object _lock = new();
    private readonly HashSet<string> _checked = new(StringComparer.Ordinal);
    private bool _enabled;

    public bool Enabled { get { lock (_lock) return _enabled; } }

    public void SetEnabled(bool enabled)
    {
        lock (_lock) _enabled = enabled;
    }

    /// <summary>
    /// Toggles sync ON/OFF. When turning ON while no phones are checked yet, automatically checks all available phones
    /// so the user can immediately start multi-sync control.
    /// </summary>
    public bool ToggleEnabled(IEnumerable<string> availableIds)
    {
        lock (_lock)
        {
            _enabled = !_enabled;
            if (_enabled)
            {
                var avail = availableIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
                if (!avail.Any(id => _checked.Contains(id)))
                {
                    foreach (var id in avail) _checked.Add(id);
                }
            }
            return _enabled;
        }
    }

    public bool IsChecked(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        lock (_lock) return _checked.Contains(id);
    }

    public void SetChecked(string id, bool on)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        lock (_lock)
        {
            if (on) _checked.Add(id);
            else _checked.Remove(id);
        }
    }

    public bool ToggleChecked(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        lock (_lock)
        {
            if (_checked.Add(id)) return true;
            _checked.Remove(id);
            return false;
        }
    }

    public void SelectAll(IEnumerable<string> availableIds)
    {
        lock (_lock)
        {
            foreach (var id in availableIds)
                if (!string.IsNullOrWhiteSpace(id)) _checked.Add(id);
        }
    }

    public void ClearAll()
    {
        lock (_lock) _checked.Clear();
    }

    public bool AreAllChecked(IEnumerable<string> availableIds)
    {
        var list = availableIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
        if (list.Count == 0) return false;
        lock (_lock) return list.All(id => _checked.Contains(id));
    }

    public void Prune(IEnumerable<string> availableIds)
    {
        var keep = new HashSet<string>(availableIds.Where(id => !string.IsNullOrWhiteSpace(id)), StringComparer.Ordinal);
        lock (_lock) _checked.IntersectWith(keep);
    }

    public int CheckedCount(IEnumerable<string> availableIds)
    {
        lock (_lock) return availableIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).Count(id => _checked.Contains(id));
    }

    /// <summary>
    /// Resolves which device IDs should receive an input action originating from <paramref name="sourceId"/>.
    /// - When sync is OFF: only [sourceId].
    /// - When sync is ON and sourceId is checked: all checked devices present in <paramref name="availableIds"/>.
    /// - When sync is ON and sourceId is NOT checked: only [sourceId] (allows fixing one unchecked phone without turning off sync).
    /// </summary>

    /// <summary>
    /// v2.1.2: Resolves batch-apply targets when changing a per-phone dropdown (Performance Mode or Transport Mode).
    /// - If 2+ available phones are checked (☑ Sync / Select All) AND sourceId is one of them: returns all checked available phones.
    /// - Otherwise (0 or 1 checked, or sourceId is unchecked): returns [sourceId] only.
    /// </summary>
    public IReadOnlyList<string> ResolveBatchTargets(string sourceId, IEnumerable<string> availableIds)
    {
        if (string.IsNullOrWhiteSpace(sourceId)) return Array.Empty<string>();
        var avail = availableIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
        lock (_lock)
        {
            var checkedAvail = avail.Where(id => _checked.Contains(id)).ToList();
            if (checkedAvail.Count >= 2 && _checked.Contains(sourceId))
                return checkedAvail;
            return new[] { sourceId };
        }
    }

    /// <summary>
    /// v2.1.2: Resolves batch screen-rotation targets when clicking the bottom rotation button.
    /// - If 2+ available phones are checked (☑ Sync / Select All): returns all checked available phones (regardless of SyncControl toggle).
    /// - Otherwise (0 or 1 checked): returns [selectedId] (if non-empty).
    /// </summary>
    public IReadOnlyList<string> ResolveBatchRotationTargets(string? selectedId, IEnumerable<string> availableIds)
    {
        var avail = availableIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToList();
        lock (_lock)
        {
            var checkedAvail = avail.Where(id => _checked.Contains(id)).ToList();
            if (checkedAvail.Count >= 2)
                return checkedAvail;
            return string.IsNullOrWhiteSpace(selectedId) ? Array.Empty<string>() : new[] { selectedId! };
        }
    }

    public IReadOnlyList<string> ResolveTargets(string sourceId, IEnumerable<string> availableIds)
    {
        if (string.IsNullOrWhiteSpace(sourceId)) return Array.Empty<string>();
        lock (_lock)
        {
            if (!_enabled) return new[] { sourceId };
            if (!_checked.Contains(sourceId)) return new[] { sourceId };
            var list = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in availableIds)
            {
                if (!string.IsNullOrWhiteSpace(id) && _checked.Contains(id) && seen.Add(id))
                    list.Add(id);
            }
            if (list.Count == 0) return new[] { sourceId };
            return list;
        }
    }

    /// <summary>Normalizes a pixel point on a tile image to clamped [0.0, 1.0].</summary>
    public static (double NormX, double NormY) NormalizeDisplayedPoint(double xPx, double yPx, double widthPx, double heightPx)
    {
        double w = Math.Max(1.0, widthPx);
        double h = Math.Max(1.0, heightPx);
        return (Math.Clamp(xPx / w, 0.0, 1.0), Math.Clamp(yPx / h, 0.0, 1.0));
    }

    /// <summary>Converts normalized [0.0, 1.0] coordinates to ITB3 / engine 0..65535 integer coordinates.</summary>
    public static (int X, int Y) ToProtocolCoords(double normX, double normY) =>
        ((int)Math.Round(Math.Clamp(normX, 0.0, 1.0) * 65535.0), (int)Math.Round(Math.Clamp(normY, 0.0, 1.0) * 65535.0));
}

/// <summary>
/// Parallel, non-blocking fan-out dispatcher for multi-sync actions.
/// Actions for different phones execute concurrently (one slow phone never stalls others),
/// while actions for the SAME phone remain strictly FIFO ordered (touch down -> move -> up).
/// </summary>
public sealed class MultiSyncDispatcher
{
    private sealed class DeviceLane
    {
        private readonly object _lock = new();
        private readonly Queue<Action> _queue = new();
        private bool _running;

        public void Post(Action work)
        {
            lock (_lock)
            {
                if (_queue.Count > 256) _queue.Dequeue(); // drop oldest if a target is completely wedged
                _queue.Enqueue(work);
                if (_running) return;
                _running = true;
            }
            ThreadPool.UnsafeQueueUserWorkItem(static state => ((DeviceLane)state!).Drain(), this);
        }

        private void Drain()
        {
            while (true)
            {
                Action next;
                lock (_lock)
                {
                    if (_queue.Count == 0) { _running = false; return; }
                    next = _queue.Dequeue();
                }
                try { next(); } catch { /* isolate per-device errors */ }
            }
        }
    }

    private readonly ConcurrentDictionary<string, DeviceLane> _lanes = new(StringComparer.Ordinal);

    /// <summary>Dispatches <paramref name="action"/> to every target ID concurrently across targets, FIFO per target.</summary>
    public void Broadcast(IReadOnlyList<string> targets, Action<string> action)
    {
        if (targets == null || targets.Count == 0) return;
        for (int i = 0; i < targets.Count; i++)
        {
            var id = targets[i];
            if (string.IsNullOrWhiteSpace(id)) continue;
            var lane = _lanes.GetOrAdd(id, _ => new DeviceLane());
            lane.Post(() => action(id));
        }
    }
}
