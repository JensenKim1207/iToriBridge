using System.Buffers.Binary;
using System.Text;

namespace IToriBridge.Core;

/// <summary>
/// Remote Pairing TXT authTag: SipHash-2-4(key = 16-byte alternate IRK as two little-endian u64, msg = UTF-8 identifier)
/// → 8-byte little-endian output → first 6 bytes reversed. Same as idevice compute_auth_tag and Device Hub's RemotePairingAuthTag (Swift).
/// </summary>
public static class AuthTag
{
    public static byte[] Compute(ReadOnlySpan<byte> irk16, string identifier)
    {
        if (irk16.Length != 16) throw new ArgumentException("IRK must be 16 bytes", nameof(irk16));
        ulong k0 = BinaryPrimitives.ReadUInt64LittleEndian(irk16[..8]);
        ulong k1 = BinaryPrimitives.ReadUInt64LittleEndian(irk16[8..]);
        ulong h = SipHash24(k0, k1, Encoding.UTF8.GetBytes(identifier));
        Span<byte> le = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64LittleEndian(le, h);
        var tag = new byte[6];
        for (int i = 0; i < 6; i++) tag[i] = le[5 - i];
        return tag;
    }

    public static string ComputeBase64(ReadOnlySpan<byte> irk16, string identifier) => Convert.ToBase64String(Compute(irk16, identifier));

    /// <summary>Decodes TXT authTag values (base64 / base64url, one or several 6-byte tags each) into 6-byte tags.</summary>
    public static List<byte[]> Decode(IEnumerable<string>? values)
    {
        var list = new List<byte[]>();
        if (values == null) return list;
        foreach (var v in values)
        {
            var s = v.Trim().Replace('-', '+').Replace('_', '/');
            while (s.Length % 4 != 0) s += "=";
            byte[] raw;
            try { raw = Convert.FromBase64String(s); } catch { continue; }
            for (int i = 0; i + 6 <= raw.Length; i += 6) list.Add(raw.AsSpan(i, 6).ToArray());
        }
        return list;
    }

    public static bool Matches(ReadOnlySpan<byte> irk16, string identifier, IEnumerable<string>? txtTags)
    {
        var want = Compute(irk16, identifier);
        foreach (var t in Decode(txtTags)) if (t.AsSpan().SequenceEqual(want)) return true;
        return false;
    }

    public static ulong SipHash24(ulong k0, ulong k1, ReadOnlySpan<byte> m)
    {
        ulong v0 = 0x736f6d6570736575UL ^ k0, v1 = 0x646f72616e646f6dUL ^ k1, v2 = 0x6c7967656e657261UL ^ k0, v3 = 0x7465646279746573UL ^ k1;
        int end = m.Length - m.Length % 8;
        for (int i = 0; i < end; i += 8)
        {
            ulong w = BinaryPrimitives.ReadUInt64LittleEndian(m.Slice(i, 8));
            v3 ^= w; Round(ref v0, ref v1, ref v2, ref v3); Round(ref v0, ref v1, ref v2, ref v3); v0 ^= w;
        }
        ulong b = (ulong)m.Length << 56;
        for (int i = 0; i < m.Length % 8; i++) b |= (ulong)m[end + i] << (8 * i);
        v3 ^= b; Round(ref v0, ref v1, ref v2, ref v3); Round(ref v0, ref v1, ref v2, ref v3); v0 ^= b;
        v2 ^= 0xff;
        for (int i = 0; i < 4; i++) Round(ref v0, ref v1, ref v2, ref v3);
        return v0 ^ v1 ^ v2 ^ v3;
    }

    private static void Round(ref ulong v0, ref ulong v1, ref ulong v2, ref ulong v3)
    {
        v0 += v1; v1 = ulong.RotateLeft(v1, 13); v1 ^= v0; v0 = ulong.RotateLeft(v0, 32);
        v2 += v3; v3 = ulong.RotateLeft(v3, 16); v3 ^= v2;
        v0 += v3; v3 = ulong.RotateLeft(v3, 21); v3 ^= v0;
        v2 += v1; v1 = ulong.RotateLeft(v1, 17); v1 ^= v2; v2 = ulong.RotateLeft(v2, 32);
    }
}
