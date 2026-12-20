using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace IToriBridge.Core;

/// <summary>
/// P/Invoke surface of the live-control engine (tap_engine.dll = DeviceHubFFI, C ABI version 3).
/// Every struct mirrors include/device_hub_ffi.h with x64 C layout; sizes are asserted in <see cref="ExpectedSizes"/> and in tests.
/// The DLL is an embedded resource, extracted to %LOCALAPPDATA%\iToriBridge\native\v2.0.0\tap_engine.dll and loaded with NativeLibrary.Load.
/// </summary>
public static unsafe class TapEngineNative
{
    public const string Lib = "tap_engine";
    public const uint AbiVersion = 3;
    public const string ResourceName = "IToriBridge.native.tap_engine.dll";

    // ---- DhStatus ----
    public const int StatusOk = 0, StatusInvalidArgument = 1, StatusInvalidState = 2, StatusInternal = 3, StatusPanic = 4;

    // ---- DhCapabilities ----
    public const ulong CapSessionLifecycle = 1UL << 0, CapGenerationTagged = 1UL << 1, CapSensitiveCopy = 1UL << 2, CapPairableHost = 1UL << 3,
        CapAckPairRecords = 1UL << 4, CapAuthReconnect = 1UL << 5, CapRsdMetadata = 1UL << 6, CapPngScreenshot = 1UL << 7,
        CapDeveloperReadiness = 1UL << 8, CapControlStream = 1UL << 9, CapVideoNegotiation = 1UL << 10, CapRawVideoDatagrams = 1UL << 11,
        CapHevcAccessUnits = 1UL << 12, CapTouch = 1UL << 13, CapKeyboard = 1UL << 14, CapHardwareButton = 1UL << 15, CapRotation = 1UL << 16,
        CapSplitMedia = 1UL << 17, CapReleaseAll = 1UL << 18, CapMediaGeometry = 1UL << 19, CapPairVerifyDiscovery = 1UL << 20;
    public const ulong RequiredPairing = CapSessionLifecycle | CapGenerationTagged | CapSensitiveCopy | CapPairableHost | CapAckPairRecords;
    public const ulong RequiredScreenshot = CapSessionLifecycle | CapGenerationTagged | CapSensitiveCopy | CapAuthReconnect | CapRsdMetadata | CapPngScreenshot | CapDeveloperReadiness;
    public const ulong RequiredLiveControl = RequiredScreenshot | CapControlStream | CapVideoNegotiation | CapRawVideoDatagrams | CapHevcAccessUnits
        | CapTouch | CapKeyboard | CapHardwareButton | CapRotation | CapSplitMedia | CapReleaseAll | CapMediaGeometry;

    // ---- enums (uint32 in C) ----
    public const uint IpFamilyV4 = 4, IpFamilyV6 = 6;
    public const uint CompletionProvisional = 1, CompletionCommitted = 2;
    public const uint StateReady = 1, StateRunning = 2, StateWaitingForPersistence = 3, StateConnected = 4, StateCompleted = 5, StateCancelled = 6, StateFailed = 7;
    public const uint EvSessionStarted = 1, EvPhaseChanged = 2, EvPairingListenerReady = 3, EvPairingCode = 4, EvPairRecordProvisional = 5,
        EvPairRecordCommitted = 6, EvAuthenticated = 7, EvRsdReady = 8, EvScreenshotPng = 9, EvSessionCompleted = 10, EvSessionFailed = 11,
        EvSessionCancelled = 12, EvVideoNegotiationAnswer = 13, EvVideoDatagram = 14, EvVideoConfiguration = 15, EvVideoAccessUnit = 16,
        EvVideoDiscontinuity = 17, EvInputReady = 18, EvDisplayGeometry = 19;
    public const uint OpScreenshot = 1, OpControlStream = 2, OpPairVerify = 3;
    public const uint NegotiationSucceeded = 1, NegotiationFailed = 2;
    public const uint TouchDown = 1, TouchMove = 2, TouchUp = 3, TouchCancel = 4, TouchTap = 5;
    public const uint KeyDown = 1, KeyUp = 2, KeyCancelAll = 3, KeyTap = 4;
    public const uint ButtonHome = 1, ButtonLock = 2, ButtonVolumeUp = 3, ButtonVolumeDown = 4, ButtonMute = 5, ButtonSiri = 6;
    public const uint ButtonPhaseDown = 1, ButtonPhaseUp = 2, ButtonPhaseCancel = 3, ButtonPhaseTap = 4;
    public const uint RotateLeft = 1, RotateRight = 2;
    public const uint PersistenceSucceeded = 1, PersistenceFailed = 2;

    // ---- structs ----
    [StructLayout(LayoutKind.Sequential)] public struct DhBytes { public byte* Data; public nuint Count;
        public readonly byte[] ToArray() => Data == null || Count == 0 ? Array.Empty<byte>() : new ReadOnlySpan<byte>(Data, checked((int)Count)).ToArray();
        public readonly string ToUtf8() => Data == null || Count == 0 ? "" : Encoding.UTF8.GetString(Data, checked((int)Count)); }
    [StructLayout(LayoutKind.Sequential)] public struct DhGeneration { public ulong High; public ulong Low; }
    [StructLayout(LayoutKind.Sequential)] public struct DhControllerIdentity { public uint StructSize; public uint AbiVersion; public DhBytes Identifier; public DhBytes Udid; public DhBytes LongTermSecretKey; public DhBytes AlternateIrk; }
    [StructLayout(LayoutKind.Sequential)] public struct DhResolvedEndpoint { public uint StructSize; public uint Family; public fixed byte Address[16]; public uint ScopeId; public ushort Port; public ushort Reserved; }
    [StructLayout(LayoutKind.Sequential)] public struct DhTargetPairingRecord { public uint StructSize; public uint AbiVersion; public DhBytes DeviceId; public DhBytes AccountIdentifier; public DhBytes PeerIdentifier;
        public DhBytes PeerPublicKey; public DhBytes PeerAlternateIrk; public DhBytes DisplayName; public DhBytes ProductType; public uint Completion; public uint Reserved; }
    [StructLayout(LayoutKind.Sequential)] public struct DhValidatedRemoteService { public uint StructSize; public uint AbiVersion; public DhResolvedEndpoint Endpoint; public DhBytes Identifier; public DhBytes AuthTags;
        public byte WireProtocolVersion; public byte MinimumWireProtocolVersion; public byte Flags; public byte Reserved; }
    [StructLayout(LayoutKind.Sequential)] public struct DhVerifiedPeer { public DhBytes DeviceId; public DhBytes AccountIdentifier; public DhBytes PeerIdentifier; public DhBytes PeerPublicKey; public DhBytes PeerAlternateIrk; public DhBytes DisplayName; public DhBytes ProductType; }
    [StructLayout(LayoutKind.Sequential)] public struct DhRsdMetadata { public DhBytes Uuid; public DhBytes OperatingSystemVersion; public DhBytes BuildVersion; public DhBytes UniqueDeviceId; public DhBytes ProductType;
        public ulong ProtocolVersion; public ulong ServiceCount; public byte ScreenshotServiceAvailable; public fixed byte Reserved[7]; }
    [StructLayout(LayoutKind.Sequential)] public struct DhVideoConfiguration { public ulong Revision; public uint PixelWidth; public uint PixelHeight; public uint Orientation; public uint Reserved;
        public DhBytes VideoParameterSet; public DhBytes SequenceParameterSet; public DhBytes PictureParameterSet; }
    [StructLayout(LayoutKind.Sequential)] public struct DhVideoDatagram { public DhBytes Bytes; public ushort SourcePort; public fixed byte Reserved[6]; }
    [StructLayout(LayoutKind.Sequential)] public struct DhDisplayGeometry { public uint PixelWidth; public uint PixelHeight; public uint Orientation; public uint NonFlatOrientation; public byte OrientationLocked; public fixed byte Reserved[7]; }
    [StructLayout(LayoutKind.Sequential)] public struct DhVideoAccessUnit { public DhBytes Bytes; public ulong ParameterSetRevision; public uint Ssrc; public uint RtpTimestamp;
        public ushort FirstSequenceNumber; public ushort LastSequenceNumber; public byte IsSync; public fixed byte Reserved[3]; public DhDisplayGeometry Geometry; }
    [StructLayout(LayoutKind.Sequential)] public struct DhEvent { public uint StructSize; public uint AbiVersion; public DhGeneration Generation; public ulong Sequence; public uint Kind; public uint State; public uint Phase; public uint Reserved;
        public ulong RequestId; public ulong Value; public DhBytes Payload; public DhVerifiedPeer* Peer; public DhRsdMetadata* Rsd; public DhVideoConfiguration* VideoConfiguration;
        public DhVideoAccessUnit* VideoAccessUnit; public DhVideoDatagram* VideoDatagram; public DhDisplayGeometry* DisplayGeometry; public uint ImageWidth; public uint ImageHeight; }
    [StructLayout(LayoutKind.Sequential)] public struct DhPairingSessionConfig { public uint StructSize; public uint AbiVersion; public DhGeneration Generation; public DhControllerIdentity* ControllerIdentity;
        public DhBytes DisplayName; public DhBytes Model; public ushort RequestedPort; public fixed byte Reserved[6]; public IntPtr Callback; public IntPtr CallbackContext; }
    [StructLayout(LayoutKind.Sequential)] public struct DhRemoteSessionConfig { public uint StructSize; public uint AbiVersion; public DhGeneration Generation; public DhControllerIdentity* ControllerIdentity;
        public DhTargetPairingRecord* Target; public DhValidatedRemoteService* Service; public uint Operation; public uint Reserved; public DhBytes VideoNegotiatorOffer;
        public IntPtr Callback; public IntPtr CallbackContext; public IntPtr MediaCallback; public IntPtr MediaCallbackContext; }
    [StructLayout(LayoutKind.Sequential)] public struct DhTouchInput { public uint StructSize; public uint AbiVersion; public DhGeneration Generation; public uint Phase; public ushort X; public ushort Y; public uint Reserved; }
    [StructLayout(LayoutKind.Sequential)] public struct DhKeyboardInput { public uint StructSize; public uint AbiVersion; public DhGeneration Generation; public uint Phase; public ushort Usage; public byte Modifiers; public byte Reserved; }
    [StructLayout(LayoutKind.Sequential)] public struct DhHardwareButtonInput { public uint StructSize; public uint AbiVersion; public DhGeneration Generation; public uint Button; public uint Phase; public ulong Reserved; }
    [StructLayout(LayoutKind.Sequential)] public struct DhVideoControlDatagram { public uint StructSize; public uint AbiVersion; public DhGeneration Generation; public DhBytes Bytes; }
    [StructLayout(LayoutKind.Sequential)] public struct DhRotationInput { public uint StructSize; public uint AbiVersion; public DhGeneration Generation; public uint Direction; public uint Reserved; }
    [StructLayout(LayoutKind.Sequential)] public struct DhReleaseAllInput { public uint StructSize; public uint AbiVersion; public DhGeneration Generation; }

    /// <summary>x64 sizeof() of each C struct, from gcc on the shipped header (Linux x86_64 and Windows x64 agree: only fixed-width ints, size_t and pointers).</summary>
    public static readonly (string Name, Type Type, int Size)[] ExpectedSizes =
    {
        ("DhBytes", typeof(DhBytes), 16), ("DhGeneration", typeof(DhGeneration), 16), ("DhControllerIdentity", typeof(DhControllerIdentity), 72),
        ("DhResolvedEndpoint", typeof(DhResolvedEndpoint), 32), ("DhTargetPairingRecord", typeof(DhTargetPairingRecord), 128),
        ("DhValidatedRemoteService", typeof(DhValidatedRemoteService), 80), ("DhVerifiedPeer", typeof(DhVerifiedPeer), 112),
        ("DhRsdMetadata", typeof(DhRsdMetadata), 104), ("DhVideoConfiguration", typeof(DhVideoConfiguration), 72), ("DhVideoDatagram", typeof(DhVideoDatagram), 24),
        ("DhDisplayGeometry", typeof(DhDisplayGeometry), 24), ("DhVideoAccessUnit", typeof(DhVideoAccessUnit), 64), ("DhEvent", typeof(DhEvent), 136),
        ("DhPairingSessionConfig", typeof(DhPairingSessionConfig), 88), ("DhRemoteSessionConfig", typeof(DhRemoteSessionConfig), 104),
        ("DhTouchInput", typeof(DhTouchInput), 40), ("DhKeyboardInput", typeof(DhKeyboardInput), 32), ("DhHardwareButtonInput", typeof(DhHardwareButtonInput), 40),
        ("DhVideoControlDatagram", typeof(DhVideoControlDatagram), 40), ("DhRotationInput", typeof(DhRotationInput), 32), ("DhReleaseAllInput", typeof(DhReleaseAllInput), 24),
    };

    public static uint SizeOf<T>() where T : unmanaged => (uint)sizeof(T);

    // ---- functions ----
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern uint dh_ffi_abi_version();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern ulong dh_ffi_capabilities();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern byte* dh_ffi_version();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern byte* dh_ffi_idevice_revision();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int dh_pairing_session_create(DhPairingSessionConfig* config, IntPtr* outSession, IntPtr* outError);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int dh_remote_session_create(DhRemoteSessionConfig* config, IntPtr* outSession, IntPtr* outError);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int dh_session_start(IntPtr session, IntPtr* outError);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int dh_session_complete_persistence(IntPtr session, ulong requestId, uint outcome, IntPtr* outError);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int dh_session_complete_video_negotiation(IntPtr session, DhGeneration generation, uint outcome, IntPtr* outError);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int dh_session_send_touch(IntPtr session, DhTouchInput* input, IntPtr* outError);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int dh_session_send_keyboard(IntPtr session, DhKeyboardInput* input, IntPtr* outError);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int dh_session_send_hardware_button(IntPtr session, DhHardwareButtonInput* input, IntPtr* outError);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int dh_session_rotate(IntPtr session, DhRotationInput* input, IntPtr* outError);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int dh_session_release_all_input(IntPtr session, DhReleaseAllInput* input, IntPtr* outError);
    // fix13: removes the lazily attached virtual keyboard (DhReleaseAllInput envelope). Optional: older engines lack it.
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int dh_session_detach_keyboard(IntPtr session, DhReleaseAllInput* input, IntPtr* outError);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int dh_session_send_video_control_datagram(IntPtr session, DhVideoControlDatagram* datagram, IntPtr* outError);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int dh_session_cancel(IntPtr session, IntPtr* outError);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int dh_session_free(IntPtr* inoutSession);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern byte* dh_error_json(IntPtr error);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern void dh_error_free(IntPtr* inoutError);

    // ---- loading ----
    private static readonly object LoadLock = new();
    private static IntPtr _handle;
    private static bool _resolverSet;
    public static string? LoadError { get; private set; }
    public static string? LoadedPath { get; private set; }
    public static ulong Capabilities { get; private set; }
    public static string Version { get; private set; } = "";
    public static bool Loaded => _handle != IntPtr.Zero;

    public static string NativeFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "iToriBridge", "native", "v" + BridgeDefaults.AppVersion);

    /// <summary>Extracts the embedded engine (only when missing or different) and loads it. Safe to call repeatedly.</summary>
    public static bool EnsureLoaded()
    {
        lock (LoadLock)
        {
            if (_handle != IntPtr.Zero) return true;
            try
            {
                var asm = typeof(TapEngineNative).Assembly;
                using var res = asm.GetManifestResourceStream(ResourceName) ?? throw new FileNotFoundException("embedded tap_engine.dll missing");
                var bytes = new byte[res.Length];
                res.ReadExactly(bytes);
                Directory.CreateDirectory(NativeFolder);
                var path = Path.Combine(NativeFolder, "tap_engine.dll");
                bool same = File.Exists(path) && new FileInfo(path).Length == bytes.Length && SHA256.HashData(File.ReadAllBytes(path)).AsSpan().SequenceEqual(SHA256.HashData(bytes));
                if (!same)
                {
                    var tmp = path + "." + Environment.ProcessId + ".tmp";
                    File.WriteAllBytes(tmp, bytes);
                    File.Move(tmp, path, true);
                }
                var h = NativeLibrary.Load(path);
                if (!_resolverSet)
                {
                    NativeLibrary.SetDllImportResolver(asm, (name, _, _) => name == Lib ? _handle : IntPtr.Zero);
                    _resolverSet = true;
                }
                _handle = h;
                LoadedPath = path;
                uint abi = dh_ffi_abi_version();
                if (abi != AbiVersion) throw new InvalidOperationException("engine ABI " + abi + " (expected " + AbiVersion + ")");
                Capabilities = dh_ffi_capabilities();
                Version = Utf8(dh_ffi_version());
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

    public static bool Has(ulong caps) => (Capabilities & caps) == caps;

    public static string Utf8(byte* p) => p == null ? "" : Marshal.PtrToStringUTF8((IntPtr)p) ?? "";

    /// <summary>Reads and frees one DhError. Returns its sanitized JSON message (or a status text).</summary>
    public static string TakeError(ref IntPtr err, int status)
    {
        string text = "status " + status;
        if (err != IntPtr.Zero)
        {
            try { var j = Utf8(dh_error_json(err)); if (j.Length > 0) text = j; } catch { }
            fixed (IntPtr* p = &err) dh_error_free(p);
            err = IntPtr.Zero;
        }
        return text;
    }

    public static DhGeneration NewGeneration()
    {
        Span<byte> b = stackalloc byte[16];
        RandomNumberGenerator.Fill(b);
        return new DhGeneration { High = BitConverter.ToUInt64(b[..8]), Low = BitConverter.ToUInt64(b[8..]) | 1 };
    }
}

/// <summary>Unmanaged scratch memory for one constructor call: copies byte spans out of the GC heap, zeroes and frees them on Dispose.</summary>
public sealed unsafe class NativeArena : IDisposable
{
    private readonly List<(IntPtr P, int N)> _blocks = new();

    public TapEngineNative.DhBytes Bytes(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0) return default;
        var p = (byte*)NativeMemory.Alloc((nuint)data.Length);
        data.CopyTo(new Span<byte>(p, data.Length));
        _blocks.Add(((IntPtr)p, data.Length));
        return new TapEngineNative.DhBytes { Data = p, Count = (nuint)data.Length };
    }

    public TapEngineNative.DhBytes Utf8(string? s) => Bytes(Encoding.UTF8.GetBytes(s ?? ""));

    public T* Struct<T>(T value) where T : unmanaged
    {
        var p = (T*)NativeMemory.AllocZeroed((nuint)sizeof(T));
        *p = value;
        _blocks.Add(((IntPtr)p, sizeof(T)));
        return p;
    }

    public void Dispose()
    {
        foreach (var (p, n) in _blocks)
        {
            CryptographicOperations.ZeroMemory(new Span<byte>((void*)p, n));
            NativeMemory.Free((void*)p);
        }
        _blocks.Clear();
    }
}
