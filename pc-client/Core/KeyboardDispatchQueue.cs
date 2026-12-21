using System.Collections.Concurrent;

namespace IToriBridge.Core;

/// <summary>
/// Non-blocking keyboard dispatch. The WPF UI thread only enqueues; native/engine calls run on a per-phone
/// background lane so a slow, reconnecting, or disposing phone cannot freeze the UI.
/// Auto-repeat presses of the same key are coalesced while an identical repeat is still waiting.
/// </summary>
public sealed class KeyboardDispatchQueue
{
    private readonly ConcurrentDictionary<string, Lane> _lanes = new(StringComparer.Ordinal);
    public const int MaxQueued = 32;
    /// <summary>Held WASD/Space auto-repeat is slower than this on the wire, so taps cannot pile up inside the native control loop and starve video.</summary>
    public const int RepeatMinIntervalMs = 120;

    public int Queued(string id) => _lanes.TryGetValue(id, out var lane) ? lane.Count : 0;

    /// <summary>Queues a KeyDown/KeyUp/CancelAll action. Never coalesced or dropped, and kept in order with other input for this phone.</summary>
    public bool PostOrdered(string id, Action send)
    {
        if (string.IsNullOrWhiteSpace(id) || send == null) return false;
        var lane = _lanes.GetOrAdd(id, _ => new Lane());
        return lane.PostOrdered(id, send);
    }

    /// <summary>Returns immediately. False when this repeat was coalesced/dropped.</summary>
    public bool Post(string id, ushort usage, byte mods, bool isRepeat, Action<string, ushort, byte> send)
    {
        if (string.IsNullOrWhiteSpace(id) || send == null) return false;
        var lane = _lanes.GetOrAdd(id, _ => new Lane());
        return lane.Post(id, usage, mods, isRepeat, send);
    }

    private sealed class Lane
    {
        private readonly object _lock = new();
        private readonly Queue<(string Id, ushort Usage, byte Mods, bool Repeat, bool Ordered, Action<string, ushort, byte>? Send, Action? OrderedSend)> _q = new();
        private bool _running;
        private ushort _lastRepeatUsage;
        private byte _lastRepeatMods;
        private long _lastRepeatAt;
        public int Count { get { lock (_lock) return _q.Count; } }

        public bool Post(string id, ushort usage, byte mods, bool isRepeat, Action<string, ushort, byte> send)
        {
            lock (_lock)
            {
                if (isRepeat)
                {
                    long now = Environment.TickCount64;
                    if (_lastRepeatUsage == usage && _lastRepeatMods == mods && now - _lastRepeatAt < RepeatMinIntervalMs)
                        return false;
                    foreach (var item in _q)
                        if (item.Repeat && item.Usage == usage && item.Mods == mods)
                            return false;
                    _lastRepeatUsage = usage;
                    _lastRepeatMods = mods;
                    _lastRepeatAt = now;
                }
                if (_q.Count >= MaxQueued)
                {
                    // Drop the oldest queued repeat first; if none, drop the oldest item so the UI never blocks.
                    var kept = new Queue<(string Id, ushort Usage, byte Mods, bool Repeat, bool Ordered, Action<string, ushort, byte>? Send, Action? OrderedSend)>();
                    bool dropped = false;
                    foreach (var item in _q)
                    {
                        if (!dropped && item.Repeat && !item.Ordered) { dropped = true; continue; }
                        kept.Enqueue(item);
                    }
                    _q.Clear();
                    if (!dropped && kept.Count > 0)
                    {
                        // Never drop an ordered KeyDown/KeyUp. Drop the oldest non-ordered item if there is one.
                        var arr = kept.ToArray();
                        kept.Clear();
                        bool removed = false;
                        foreach (var old in arr)
                        {
                            if (!removed && !old.Ordered) { removed = true; continue; }
                            kept.Enqueue(old);
                        }
                    }
                    foreach (var item in kept) _q.Enqueue(item);
                    if (isRepeat && _q.Count >= MaxQueued) return false;
                }
                _q.Enqueue((id, usage, mods, isRepeat, false, send, null));
                if (_running) return true;
                _running = true;
            }
            ThreadPool.QueueUserWorkItem(_ => Run());
            return true;
        }

        public bool PostOrdered(string id, Action send)
        {
            lock (_lock)
            {
                _q.Enqueue((id, 0, 0, false, true, null, send));
                if (_running) return true;
                _running = true;
            }
            ThreadPool.QueueUserWorkItem(_ => Run());
            return true;
        }

        private void Run()
        {
            while (true)
            {
                (string Id, ushort Usage, byte Mods, bool Repeat, bool Ordered, Action<string, ushort, byte>? Send, Action? OrderedSend) item;
                lock (_lock)
                {
                    if (_q.Count == 0) { _running = false; return; }
                    item = _q.Dequeue();
                }
                try { if (item.Ordered) item.OrderedSend?.Invoke(); else item.Send?.Invoke(item.Id, item.Usage, item.Mods); } catch { }
            }
        }
    }
}
