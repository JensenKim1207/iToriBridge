using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static IToriBridge.Core.TapEngineNative;

namespace IToriBridge.Core;

/// <summary>
/// One native engine session (pairing, screenshot or live control) with its callback context.
/// Callbacks never take <see cref="CallLock"/>, and free/cancel are only called from ordinary threads, as the C ABI requires.
/// </summary>
internal sealed unsafe class EngineSession : IDisposable
{
    public delegate void EventHandlerPtr(DhEvent* ev);

    private IntPtr _handle;
    private GCHandle _self;
    private int _disposed;
    public DhGeneration Generation { get; private set; }
    public EventHandlerPtr? OnControl { get; init; }
    public EventHandlerPtr? OnMedia { get; init; }
    /// <summary>Completes on the terminal event: null = completed, otherwise the sanitized error JSON or "cancelled".</summary>
    public TaskCompletionSource<string?> Ended { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    /// <summary>Serializes input calls against free (session calls must not race dh_session_free).</summary>
    public object CallLock { get; } = new();
    public bool Alive => _handle != IntPtr.Zero && Volatile.Read(ref _disposed) == 0;
    private static bool KeyboardDetachSupported = true;

    private static IntPtr ControlFn => (IntPtr)(delegate* unmanaged[Cdecl]<DhEvent*, void*, void>)&ControlTrampoline;
    private static IntPtr MediaFn => (IntPtr)(delegate* unmanaged[Cdecl]<DhEvent*, void*, void>)&MediaTrampoline;

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void ControlTrampoline(DhEvent* ev, void* ctx)
    {
        try
        {
            if (ev == null || ctx == null) return;
            if (GCHandle.FromIntPtr((IntPtr)ctx).Target is not EngineSession s) return;
            try { s.OnControl?.Invoke(ev); } catch { }
            switch (ev->Kind)
            {
                case EvSessionCompleted: s.Ended.TrySetResult(null); break;
                case EvSessionFailed: s.Ended.TrySetResult(ev->Payload.Count > 0 ? ev->Payload.ToUtf8() : "{\"message\":\"failed\"}"); break;
                case EvSessionCancelled: s.Ended.TrySetResult("cancelled"); break;
            }
        }
        catch { /* never unwind into native code */ }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void MediaTrampoline(DhEvent* ev, void* ctx)
    {
        try
        {
            if (ev == null || ctx == null) return;
            if (GCHandle.FromIntPtr((IntPtr)ctx).Target is EngineSession s) s.OnMedia?.Invoke(ev);
        }
        catch { }
    }

    private static DhControllerIdentity Identity(NativeArena a, ControllerIdentityRecord c) => new()
    {
        StructSize = SizeOf<DhControllerIdentity>(), AbiVersion = TapEngineNative.AbiVersion,
        Identifier = a.Utf8(c.Identifier), Udid = a.Utf8(c.Udid),
        LongTermSecretKey = a.Bytes(c.SecretKeyBytes), AlternateIrk = a.Bytes(c.AlternateIrkBytes),
    };

    public static EngineSession CreatePairing(ControllerIdentityRecord c, string displayName, string model, EventHandlerPtr onControl)
    {
        var s = new EngineSession { OnControl = onControl };
        s._self = GCHandle.Alloc(s);
        s.Generation = NewGeneration();
        using var a = new NativeArena();
        var cfg = new DhPairingSessionConfig
        {
            StructSize = SizeOf<DhPairingSessionConfig>(), AbiVersion = TapEngineNative.AbiVersion, Generation = s.Generation,
            ControllerIdentity = a.Struct(Identity(a, c)), DisplayName = a.Utf8(displayName), Model = a.Utf8(model), RequestedPort = 0,
            Callback = ControlFn, CallbackContext = GCHandle.ToIntPtr(s._self),
        };
        IntPtr h = IntPtr.Zero, err = IntPtr.Zero;
        int st = dh_pairing_session_create(&cfg, &h, &err);
        if (st != StatusOk || h == IntPtr.Zero) { s._self.Free(); throw new EngineException(TakeError(ref err, st)); }
        s._handle = h;
        return s;
    }

    public static EngineSession CreateRemote(ControllerIdentityRecord c, PairedPhone p, RemoteTarget t, uint operation, EventHandlerPtr onControl, EventHandlerPtr? onMedia)
    {
        var s = new EngineSession { OnControl = onControl, OnMedia = onMedia };
        s._self = GCHandle.Alloc(s);
        s.Generation = NewGeneration();
        using var a = new NativeArena();
        var ep = new DhResolvedEndpoint { StructSize = SizeOf<DhResolvedEndpoint>(), Port = (ushort)t.Port };
        var ab = t.Address.GetAddressBytes();
        if (t.Address.AddressFamily == AddressFamily.InterNetwork) { ep.Family = IpFamilyV4; for (int i = 0; i < 4; i++) ep.Address[i] = ab[i]; }
        else { ep.Family = IpFamilyV6; for (int i = 0; i < 16; i++) ep.Address[i] = ab[i]; ep.ScopeId = t.Address.IsIPv6LinkLocal ? (uint)t.Address.ScopeId : 0; }
        var tags = new List<byte>();
        foreach (var tag in t.AuthTags) tags.AddRange(tag);
        var svc = new DhValidatedRemoteService
        {
            StructSize = SizeOf<DhValidatedRemoteService>(), AbiVersion = TapEngineNative.AbiVersion, Endpoint = ep,
            Identifier = a.Utf8(t.Identifier), AuthTags = a.Bytes(tags.ToArray()),
            WireProtocolVersion = t.Version, MinimumWireProtocolVersion = t.MinVersion, Flags = t.Flags,
        };
        var target = new DhTargetPairingRecord
        {
            StructSize = SizeOf<DhTargetPairingRecord>(), AbiVersion = TapEngineNative.AbiVersion,
            DeviceId = a.Utf8(p.DeviceId), AccountIdentifier = a.Utf8(p.AccountIdentifier), PeerIdentifier = a.Utf8(p.PeerIdentifier),
            PeerPublicKey = a.Bytes(p.PeerPublicKeyBytes), PeerAlternateIrk = a.Bytes(p.IrkBytes),
            DisplayName = a.Utf8(p.Name), ProductType = a.Utf8(p.Model), Completion = p.Committed ? CompletionCommitted : CompletionProvisional,
        };
        var cfg = new DhRemoteSessionConfig
        {
            StructSize = SizeOf<DhRemoteSessionConfig>(), AbiVersion = TapEngineNative.AbiVersion, Generation = s.Generation,
            ControllerIdentity = a.Struct(Identity(a, c)), Target = a.Struct(target), Service = a.Struct(svc), Operation = operation,
            VideoNegotiatorOffer = default, // this engine build negotiates video itself (offer must be empty)
            Callback = ControlFn, CallbackContext = GCHandle.ToIntPtr(s._self),
            MediaCallback = onMedia != null ? MediaFn : IntPtr.Zero, MediaCallbackContext = onMedia != null ? GCHandle.ToIntPtr(s._self) : IntPtr.Zero,
        };
        IntPtr h = IntPtr.Zero, err = IntPtr.Zero;
        int st = dh_remote_session_create(&cfg, &h, &err);
        if (st != StatusOk || h == IntPtr.Zero) { s._self.Free(); throw new EngineException(TakeError(ref err, st)); }
        s._handle = h;
        return s;
    }

    public void Start()
    {
        IntPtr err = IntPtr.Zero;
        int st;
        lock (CallLock) st = _handle == IntPtr.Zero ? StatusInvalidState : dh_session_start(_handle, &err);
        if (st != StatusOk) throw new EngineException(TakeError(ref err, st));
    }

    public bool CompletePersistence(ulong requestId, bool ok)
    {
        // Allowed from the control callback; does not take CallLock (free never runs while a callback is active).
        IntPtr err = IntPtr.Zero;
        var h = _handle;
        if (h == IntPtr.Zero) return false;
        int st = dh_session_complete_persistence(h, requestId, ok ? PersistenceSucceeded : PersistenceFailed, &err);
        if (st != StatusOk) { TakeError(ref err, st); return false; }
        return true;
    }

    private bool Ready => _handle != IntPtr.Zero && _disposed == 0;

    private static bool Check(int st, ref IntPtr err)
    {
        if (st == StatusOk) return true;
        TakeError(ref err, st);
        return false;
    }

    public bool Touch(uint phase, ushort x, ushort y)
    {
        var t = new DhTouchInput { StructSize = SizeOf<DhTouchInput>(), AbiVersion = TapEngineNative.AbiVersion, Generation = Generation, Phase = phase, X = x, Y = y };
        lock (CallLock) { if (!Ready) return false; IntPtr err = IntPtr.Zero; return Check(dh_session_send_touch(_handle, &t, &err), ref err); }
    }

    public bool Button(uint button, uint phase)
    {
        var b = new DhHardwareButtonInput { StructSize = SizeOf<DhHardwareButtonInput>(), AbiVersion = TapEngineNative.AbiVersion, Generation = Generation, Button = button, Phase = phase };
        lock (CallLock) { if (!Ready) return false; IntPtr err = IntPtr.Zero; return Check(dh_session_send_hardware_button(_handle, &b, &err), ref err); }
    }

    public bool Key(uint phase, ushort usage, byte modifiers)
    {
        var k = new DhKeyboardInput { StructSize = SizeOf<DhKeyboardInput>(), AbiVersion = TapEngineNative.AbiVersion, Generation = Generation, Phase = phase, Usage = usage, Modifiers = modifiers };
        lock (CallLock) { if (!Ready) return false; IntPtr err = IntPtr.Zero; return Check(dh_session_send_keyboard(_handle, &k, &err), ref err); }
    }

    public bool Rotate(uint direction)
    {
        var r = new DhRotationInput { StructSize = SizeOf<DhRotationInput>(), AbiVersion = TapEngineNative.AbiVersion, Generation = Generation, Direction = direction };
        lock (CallLock) { if (!Ready) return false; IntPtr err = IntPtr.Zero; return Check(dh_session_rotate(_handle, &r, &err), ref err); }
    }

    public bool ReleaseAll()
    {
        var r = new DhReleaseAllInput { StructSize = SizeOf<DhReleaseAllInput>(), AbiVersion = TapEngineNative.AbiVersion, Generation = Generation };
        lock (CallLock) { if (!Ready) return false; IntPtr err = IntPtr.Zero; return Check(dh_session_release_all_input(_handle, &r, &err), ref err); }
    }

    /// <summary>
    /// fix13: unregisters the virtual HID keyboard if the engine attached one (first PC key press attaches it lazily),
    /// so the sub-iPhone shows its stock on-screen keyboard for touch typing. Video and touch stay live. Idempotent.
    /// </summary>
    public bool DetachKeyboard()
    {
        var r = new DhReleaseAllInput { StructSize = SizeOf<DhReleaseAllInput>(), AbiVersion = TapEngineNative.AbiVersion, Generation = Generation };
        lock (CallLock)
        {
            if (!Ready || !KeyboardDetachSupported) return false;
            IntPtr err = IntPtr.Zero;
            try { return Check(dh_session_detach_keyboard(_handle, &r, &err), ref err); }
            catch (EntryPointNotFoundException) { KeyboardDetachSupported = false; return false; }
        }
    }

    /// <summary>Requests cancellation (not from a callback). The terminal event still arrives.</summary>
    public void Cancel()
    {
        lock (CallLock)
        {
            if (_handle == IntPtr.Zero) return;
            IntPtr err = IntPtr.Zero;
            int st = dh_session_cancel(_handle, &err);
            if (st != StatusOk) TakeError(ref err, st);
        }
    }

    /// <summary>Cancels, joins and frees the native session, then releases the callback context. Must not run on a callback thread.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        lock (CallLock)
        {
            var h = _handle;
            if (h != IntPtr.Zero)
            {
                int st = dh_session_free(&h);
                if (st == StatusOk) _handle = IntPtr.Zero;
                else { Interlocked.Exchange(ref _disposed, 0); return; } // invalid state (called from callback): leave it for a later Dispose
            }
        }
        if (_self.IsAllocated) _self.Free();
        Ended.TrySetResult("disposed");
    }
}

public sealed class EngineException : Exception
{
    public EngineException(string json) : base(Friendly(json)) { Json = json; }
    public string Json { get; }

    /// <summary>Pulls "message" out of the engine's sanitized error JSON.</summary>
    public static string Friendly(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return "알 수 없는 오류";
        try
        {
            using var d = System.Text.Json.JsonDocument.Parse(json);
            if (d.RootElement.TryGetProperty("code", out var c) && c.GetString() is { Length: > 0 } cs)
            {
                var localized = cs switch
                {
                    "developer_mode_disabled" => "아이폰에서 개발자 모드를 켜 주세요.",
                    "developer_image_download_failed" => "개발자 이미지 다운로드 실패 (인터넷 확인 필요)",
                    "developer_image_cache_failed" => "개발자 이미지 캐시 저장 실패",
                    "developer_image_mount_failed" => "개발자 이미지 자동 올리기 실패 (폰 잠금 해제 후 재시도)",
                    "developer_image_unavailable" => "개발자 이미지 준비가 필요합니다.",
                    "developer_image_incompatible" => "개발자 이미지 서비스가 열리지 않았습니다. 폰 잠금 해제 후 재시도해 주세요.",
                    "developer_image_connection_failed" => "개발자 이미지 확인 연결 실패 (재시도 중)",
                    _ => null,
                };
                if (localized != null) return localized;
            }
            if (d.RootElement.TryGetProperty("message", out var m) && m.GetString() is { Length: > 0 } s) return s;
            if (d.RootElement.TryGetProperty("code", out var c2) && c2.GetString() is { Length: > 0 } cs2) return cs2;
        }
        catch { }
        return json.Length > 160 ? json[..160] : json;
    }
}

/// <summary>A discovered, auth-tag-matched _remotepairing._tcp endpoint of one paired sub-iPhone.</summary>
public sealed record RemoteTarget(string Identifier, IPAddress Address, int Port, IReadOnlyList<byte[]> AuthTags, byte Version, byte MinVersion, byte Flags, bool Usb, string Interface)
{
    public string Display => (Usb ? "USB · " : "") + (Address.AddressFamily == AddressFamily.InterNetwork ? Address.ToString() : "[" + Address + "]");
}
