using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace IToriBridge.Core;

/// <summary>
/// Loads the embedded native HEVC software decoder (hevc_preview.dll) using NativeLibrary.Load + GetExport
/// so it never collides with TapEngineNative's DllImportResolver. Zero external Windows codec dependencies.
/// </summary>
public static unsafe class HevcPreviewNative
{
    public const uint ExpectedAbiVersion = 1;
    private const string ResourceName = "IToriBridge.native.hevc_preview.dll";
    private static readonly object LoadLock = new();
    private static IntPtr _handle;
    private static bool _attempted;

    private static delegate* unmanaged[Cdecl]<uint> _abiVersion;
    private static delegate* unmanaged[Cdecl]<int, IntPtr> _create;
    private static delegate* unmanaged[Cdecl]<IntPtr, void> _reset;
    private static delegate* unmanaged[Cdecl]<IntPtr, void> _destroy;
    private static delegate* unmanaged[Cdecl]<IntPtr, byte*, int, int, byte*, int, int*, int*, int*, int> _decode;

    public static bool Available => _handle != IntPtr.Zero;
    public static string? LoadError { get; private set; }
    public static string? LoadedPath { get; private set; }

    public static bool EnsureLoaded()
    {
        if (_handle != IntPtr.Zero) return true;
        lock (LoadLock)
        {
            if (_handle != IntPtr.Zero) return true;
            if (_attempted) return false;
            _attempted = true;
            try
            {
                var asm = typeof(HevcPreviewNative).Assembly;
                using var s = asm.GetManifestResourceStream(ResourceName);
                if (s == null) { LoadError = "embedded hevc_preview.dll not found"; return false; }
                byte[] bytes;
                using (var ms = new MemoryStream()) { s.CopyTo(ms); bytes = ms.ToArray(); }

                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "iToriBridge", "native");
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, "hevc_preview.dll");

                bool same = false;
                if (File.Exists(path))
                {
                    try { same = SHA256.HashData(File.ReadAllBytes(path)).AsSpan().SequenceEqual(SHA256.HashData(bytes)); }
                    catch { same = false; }
                }
                if (!same)
                {
                    var tmp = path + "." + Environment.ProcessId + ".tmp";
                    File.WriteAllBytes(tmp, bytes);
                    File.Move(tmp, path, true);
                }

                var h = NativeLibrary.Load(path);
                _abiVersion = (delegate* unmanaged[Cdecl]<uint>)NativeLibrary.GetExport(h, "hevc_preview_abi_version");
                _create = (delegate* unmanaged[Cdecl]<int, IntPtr>)NativeLibrary.GetExport(h, "hevc_preview_create");
                _reset = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(h, "hevc_preview_reset");
                _destroy = (delegate* unmanaged[Cdecl]<IntPtr, void>)NativeLibrary.GetExport(h, "hevc_preview_destroy");
                _decode = (delegate* unmanaged[Cdecl]<IntPtr, byte*, int, int, byte*, int, int*, int*, int*, int>)NativeLibrary.GetExport(h, "hevc_preview_decode");

                uint abi = _abiVersion();
                if (abi != ExpectedAbiVersion)
                {
                    NativeLibrary.Free(h);
                    LoadError = $"hevc_preview ABI {abi} (expected {ExpectedAbiVersion})";
                    return false;
                }

                _handle = h;
                LoadedPath = path;
                LoadError = null;
                return true;
            }
            catch (Exception ex)
            {
                LoadError = ex.Message;
                _handle = IntPtr.Zero;
                return false;
            }
        }
    }

    public static IntPtr Create(int threads = 2) => _create != null ? _create(threads) : IntPtr.Zero;
    public static void Reset(IntPtr ctx) { if (ctx != IntPtr.Zero && _reset != null) _reset(ctx); }
    public static void Destroy(IntPtr ctx) { if (ctx != IntPtr.Zero && _destroy != null) _destroy(ctx); }

    public static int Decode(IntPtr ctx, ReadOnlySpan<byte> annexB, int maxDim, byte[] outBgra, out int w, out int h, out int stride)
    {
        w = h = stride = 0;
        if (ctx == IntPtr.Zero || _decode == null || annexB.IsEmpty || outBgra == null || outBgra.Length == 0) return -1;
        fixed (byte* pIn = annexB)
        fixed (byte* pOut = outBgra)
        {
            int ow = 0, oh = 0, os = 0;
            int r = _decode(ctx, pIn, annexB.Length, maxDim, pOut, outBgra.Length, &ow, &oh, &os);
            w = ow; h = oh; stride = os;
            return r;
        }
    }
}

/// <summary>
/// Per-phone background HEVC preview decoder.
/// Runs on its own low-priority worker thread, never blocks the media callback thread,
/// idles at 0% CPU when preview is inactive, and uses double-buffered BGRA arrays for zero per-frame GC.
/// </summary>
internal sealed class HevcPreviewWorker : IDisposable
{
    public const int DefaultMaxDim = 1080;
    private const int MaxQueueFrames = 420;

    private readonly string _id;
    private readonly Action _onFrameReady;
    private readonly object _qLock = new();
    private readonly Queue<(byte[] Data, bool Sync)> _queue = new();
    private readonly object _outLock = new();
    private readonly Thread _thread;

    private bool _active;
    private bool _needsSync = true;
    private bool _resetRequested;
    private bool _disposed;
    private volatile int _maxDim = DefaultMaxDim;
    private volatile int _minFrameIntervalMs;
    private volatile int _maxQueueFrames = MaxQueueFrames;
    private long _lastUiNotifyAt;

    /// <summary>v2.1.2: Applies per-phone performance mode live (decode scale, queue cap, and UI frame pacing).</summary>
    public void SetProfile(PhonePerfProfile profile)
    {
        if (profile == null) return;
        _maxDim = Math.Clamp(profile.PreviewMaxDim, 320, DefaultMaxDim);
        _minFrameIntervalMs = Math.Max(0, profile.PreviewMinFrameIntervalMs);
        _maxQueueFrames = Math.Clamp(profile.PreviewMaxQueueFrames, 4, MaxQueueFrames);
    }

    // Double-buffered BGRA pixel buffers: worker writes to _backBuf, then swaps with _frontBuf under _outLock.
    private byte[] _backBuf = new byte[DefaultMaxDim * DefaultMaxDim * 4];
    private byte[] _frontBuf = new byte[DefaultMaxDim * DefaultMaxDim * 4];
    private int _frontW, _frontH, _frontStride;
    private bool _hasFrame;

    // Stats (guarded by _statsLock)
    private readonly object _statsLock = new();
    private long _decodedFrames;
    private double _decodeMsTotal;

    public HevcPreviewWorker(string id, Action onFrameReady)
    {
        _id = id;
        _onFrameReady = onFrameReady;
        _thread = new Thread(RunLoop) { IsBackground = true, Name = "hevc-preview-" + (id.Length > 8 ? id[..8] : id) };
        _thread.Start();
    }

    public bool IsActive { get { lock (_qLock) return _active; } }
    public bool NeedsSync { get { lock (_qLock) return _needsSync; } }

    /// <summary>Activates decoding. If gopFrames is non-empty, feeds it immediately so the live image appears at once. Returns true if a keyframe resync is needed.</summary>
    public bool Activate(IReadOnlyList<byte[]>? gopFrames)
    {
        lock (_qLock)
        {
            if (_disposed) return false;
            bool wasActive = _active;
            _active = true;
            if (!wasActive || _needsSync)
            {
                _queue.Clear();
                _resetRequested = true;
                if (gopFrames != null && gopFrames.Count > 0)
                {
                    for (int i = 0; i < gopFrames.Count; i++)
                        _queue.Enqueue((gopFrames[i], i == 0));
                    _needsSync = false;
                    Monitor.Pulse(_qLock);
                    return false;
                }
                _needsSync = true;
                Monitor.Pulse(_qLock);
                return true;
            }
            return false;
        }
    }

    /// <summary>Pauses decoding and clears pending frames so the worker sleeps at 0% CPU.</summary>
    public void Deactivate()
    {
        lock (_qLock)
        {
            if (!_active && _queue.Count == 0) return;
            _active = false;
            _needsSync = true;
            _resetRequested = true;
            _queue.Clear();
        }
    }

    /// <summary>Called on video discontinuity / reconnect.</summary>
    public void NotifyDiscontinuity()
    {
        lock (_qLock)
        {
            _queue.Clear();
            _needsSync = true;
            _resetRequested = true;
        }
    }

    /// <summary>Non-blocking enqueue called from PhoneLink.OnMedia. Never blocks the engine media thread.</summary>
    public void Enqueue(byte[] annexB, bool sync)
    {
        lock (_qLock)
        {
            if (_disposed || !_active) return;
            if (sync)
            {
                // Fresh IDR: if queue has accumulated backlog, drop stale pre-IDR frames for lowest latency.
                if (_queue.Count > 4) _queue.Clear();
                _needsSync = false;
            }
            else if (_needsSync)
            {
                return;
            }

            if (_queue.Count >= _maxQueueFrames)
            {
                // Decoder fell behind; drop backlog and wait for next IDR.
                _queue.Clear();
                _resetRequested = true;
                if (!sync) { _needsSync = true; return; }
            }

            _queue.Enqueue((annexB, sync));
            Monitor.Pulse(_qLock);
        }
    }

    /// <summary>Copies the latest decoded BGRA frame on the UI thread without allocating.</summary>
    public bool CopyLatest(Action<byte[], int, int, int> copy)
    {
        lock (_outLock)
        {
            if (!_hasFrame || _frontW <= 0 || _frontH <= 0) return false;
            copy(_frontBuf, _frontW, _frontH, _frontStride);
            return true;
        }
    }

    public (long Frames, double TotalMs) TakeStats()
    {
        lock (_statsLock)
        {
            var r = (_decodedFrames, _decodeMsTotal);
            _decodedFrames = 0;
            _decodeMsTotal = 0;
            return r;
        }
    }

    private void RunLoop()
    {
        IntPtr ctx = IntPtr.Zero;
        try
        {
            if (!HevcPreviewNative.EnsureLoaded()) return;
            ctx = HevcPreviewNative.Create(threads: 2);
            if (ctx == IntPtr.Zero) return;

            var sw = new Stopwatch();
            while (true)
            {
                (byte[] Data, bool Sync) item;
                bool doReset;
                lock (_qLock)
                {
                    while (!_disposed && (!_active || _queue.Count == 0))
                        Monitor.Wait(_qLock);
                    if (_disposed) break;
                    doReset = _resetRequested;
                    _resetRequested = false;
                    item = _queue.Dequeue();
                }

                if (doReset) HevcPreviewNative.Reset(ctx);

                sw.Restart();
                int r = HevcPreviewNative.Decode(ctx, item.Data, _maxDim, _backBuf, out int w, out int h, out int stride);
                sw.Stop();

                if (r == 1 && w > 0 && h > 0)
                {
                    lock (_outLock)
                    {
                        (_frontBuf, _backBuf) = (_backBuf, _frontBuf);
                        _frontW = w;
                        _frontH = h;
                        _frontStride = stride;
                        _hasFrame = true;
                    }
                    lock (_statsLock)
                    {
                        _decodedFrames++;
                        _decodeMsTotal += sw.Elapsed.TotalMilliseconds;
                    }
                    int minMs = _minFrameIntervalMs;
                    long nowMs = Environment.TickCount64;
                    if (minMs <= 0 || nowMs - _lastUiNotifyAt >= minMs)
                    {
                        _lastUiNotifyAt = nowMs;
                        try { _onFrameReady(); } catch { }
                    }
                }
            }
        }
        catch { }
        finally
        {
            if (ctx != IntPtr.Zero) HevcPreviewNative.Destroy(ctx);
        }
    }

    public void Dispose()
    {
        lock (_qLock)
        {
            if (_disposed) return;
            _disposed = true;
            _active = false;
            _queue.Clear();
            Monitor.PulseAll(_qLock);
        }
        try { _thread.Join(1500); } catch { }
    }
}
