using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IToriBridge.Core;

/// <summary>This PC's stable Remote Pairing controller identity (one per Windows user).</summary>
public sealed class ControllerIdentityRecord
{
    /// <summary>Canonical upper-case hyphenated UUID; also the Pairable Host mDNS instance name.</summary>
    public string Identifier { get; set; } = "";
    public string Udid { get; set; } = "";
    /// <summary>32-byte Ed25519 secret (seed), base64. This is the "local private key" shared by every pairing of this PC.</summary>
    public string SecretKey { get; set; } = "";
    /// <summary>16-byte alternate IRK, base64. Drives this PC's Pairable Host authTag.</summary>
    public string AlternateIrk { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [JsonIgnore] public byte[] SecretKeyBytes => Convert.FromBase64String(SecretKey);
    [JsonIgnore] public byte[] AlternateIrkBytes => Convert.FromBase64String(AlternateIrk);

    public static ControllerIdentityRecord Create()
    {
        static byte[] NonZero(int n) { var b = new byte[n]; do RandomNumberGenerator.Fill(b); while (b.All(x => x == 0)); return b; }
        return new ControllerIdentityRecord
        {
            Identifier = Guid.NewGuid().ToString("D").ToUpperInvariant(),
            Udid = Guid.NewGuid().ToString("D").ToUpperInvariant(),
            SecretKey = Convert.ToBase64String(NonZero(32)),
            AlternateIrk = Convert.ToBase64String(NonZero(16)),
        };
    }
}

/// <summary>One sub-iPhone paired with this PC (authenticated peer material from Pair Setup).</summary>
public sealed class PairedPhone
{
    public string DeviceId { get; set; } = "";
    public string AccountIdentifier { get; set; } = "";
    public string PeerIdentifier { get; set; } = "";
    /// <summary>32-byte Ed25519 public key of the sub-iPhone, base64.</summary>
    public string PeerPublicKey { get; set; } = "";
    /// <summary>16-byte alternate IRK of the sub-iPhone, base64 (matches its rotating _remotepairing._tcp authTag).</summary>
    public string Irk { get; set; } = "";
    public string Name { get; set; } = "";
    public string Model { get; set; } = "";
    /// <summary>"provisional" (after M5) or "committed" (after M6). Only committed phones are used for live control.</summary>
    public string Completion { get; set; } = "provisional";
    public DateTime PairedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Last _remotepairing._tcp service identifier and its authTag (base64) seen on the network.</summary>
    public string? LastServiceIdentifier { get; set; }
    public string? AuthTag { get; set; }
    public string? LastAddress { get; set; }
    public string? OsVersion { get; set; }

    [JsonIgnore] public bool Committed => Completion == "committed";
    [JsonIgnore] public byte[] IrkBytes => string.IsNullOrEmpty(Irk) ? Array.Empty<byte>() : Convert.FromBase64String(Irk);
    [JsonIgnore] public byte[] PeerPublicKeyBytes => string.IsNullOrEmpty(PeerPublicKey) ? Array.Empty<byte>() : Convert.FromBase64String(PeerPublicKey);

    /// <summary>Id used on the wire (ITB3 deviceId, POST /api/bridges devices[].deviceId): ^[A-Za-z0-9._:-]{1,128}$.</summary>
    [JsonIgnore] public string WireId => SanitizeId(DeviceId.Length > 0 ? DeviceId : PeerIdentifier);

    public static string SanitizeId(string s)
    {
        var o = new string(s.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or ':' or '-' ? c : '-').ToArray());
        if (o.Length > 128) o = o[..128];
        return o.Length > 0 ? o : "phone";
    }
}

public sealed class PairingStoreData
{
    public int Version { get; set; } = 2;
    public ControllerIdentityRecord? Controller { get; set; }
    public List<PairedPhone> Phones { get; set; } = new();
}

/// <summary>
/// Paired sub-iPhones + controller identity, encrypted with Windows DPAPI (CurrentUser) in %LOCALAPPDATA%\iToriBridge\pairings.bin.
/// Writes are atomic (temp file + move) because Pair Setup must not continue until a record is durable.
/// </summary>
public static class PairingStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("iToriBridge.pairings.v2");
    private static readonly object Lock = new();
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    public static string FilePath => Path.Combine(AppSettings.Folder, "pairings.bin");

    public static PairingStoreData Load()
    {
        lock (Lock)
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var raw = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Entropy, DataProtectionScope.CurrentUser);
                    var d = JsonSerializer.Deserialize<PairingStoreData>(raw, Json);
                    if (d != null) return d;
                }
            }
            catch { /* unreadable (other user / corrupted): start fresh but keep the old file as .bad */ TryBackupBad(); }
            return new PairingStoreData();
        }
    }

    /// <summary>Saves durably. Returns false if the write failed (the caller then reports DH_PERSISTENCE_FAILED).</summary>
    public static bool Save(PairingStoreData data)
    {
        lock (Lock)
        {
            try
            {
                Directory.CreateDirectory(AppSettings.Folder);
                var raw = JsonSerializer.SerializeToUtf8Bytes(data, Json);
                var enc = ProtectedData.Protect(raw, Entropy, DataProtectionScope.CurrentUser);
                CryptographicOperations.ZeroMemory(raw);
                var tmp = FilePath + ".tmp";
                using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    f.Write(enc);
                    f.Flush(true);
                }
                File.Move(tmp, FilePath, true);
                return true;
            }
            catch { return false; }
        }
    }

    /// <summary>Returns the controller identity, creating and saving one on first use.</summary>
    public static ControllerIdentityRecord EnsureController(PairingStoreData data)
    {
        if (data.Controller == null || string.IsNullOrEmpty(data.Controller.Identifier))
        {
            data.Controller = ControllerIdentityRecord.Create();
            Save(data);
        }
        return data.Controller;
    }

    private static void TryBackupBad()
    {
        try { if (File.Exists(FilePath)) File.Copy(FilePath, FilePath + ".bad", true); } catch { }
    }
}
