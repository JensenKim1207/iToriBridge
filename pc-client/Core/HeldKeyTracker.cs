namespace IToriBridge.Core;

/// <summary>
/// Tracks physical keys that are held down on one or more phones.
/// A second press of the same usage is ignored (OS auto-repeat must not send another KeyDown:
/// the native engine treats a duplicate Down as an invalid transition and ends the session).
/// Release uses the targets and modifiers recorded at press time, so a selection change cannot leave a key stuck.
/// </summary>
public sealed class HeldKeyTracker
{
    private readonly Dictionary<ushort, (byte Mods, string[] Targets)> _held = new();
    private readonly object _lock = new();

    public int Count { get { lock (_lock) return _held.Count; } }
    public bool IsHeld(ushort usage) { lock (_lock) return _held.ContainsKey(usage); }

    /// <summary>Records a new hold. Returns the targets, or null if this usage is already held.</summary>
    public string[]? Press(ushort usage, byte mods, IReadOnlyList<string> targets)
    {
        if (usage == 0 || targets == null || targets.Count == 0) return null;
        lock (_lock)
        {
            if (_held.ContainsKey(usage)) return null;
            var copy = targets.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.Ordinal).ToArray();
            if (copy.Length == 0) return null;
            _held[usage] = (mods, copy);
            return copy;
        }
    }

    /// <summary>Removes a hold and returns the modifiers and targets from the matching press.</summary>
    public (byte Mods, string[] Targets)? Release(ushort usage)
    {
        lock (_lock)
        {
            if (!_held.Remove(usage, out var h)) return null;
            return h;
        }
    }

    public List<(ushort Usage, byte Mods, string[] Targets)> ReleaseAll()
    {
        lock (_lock)
        {
            var list = _held.Select(kv => (kv.Key, kv.Value.Mods, kv.Value.Targets)).ToList();
            _held.Clear();
            return list;
        }
    }
}
