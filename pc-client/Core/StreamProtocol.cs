using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace IToriBridge.Core;

/// <summary>ITB3 wire format (see itoribridge-design/ITB3_SPEC.md). Pure encode/decode, no I/O policy.</summary>
public static class Itb3
{
    public static readonly byte[] Magic = "ITB3"u8.ToArray();
    public static readonly byte[] Ok = "ITB3OK"u8.ToArray();
    public static readonly byte[] Err = "ITB3ER"u8.ToArray();
    public const int MaxHandshakeJson = 4096;
    public const int MaxServerPayload = 16 * 1024 * 1024;
    public const int MaxClientPayload = 64 * 1024;

    // PC -> client
    public const byte HevcAccessUnit = 0x01;
    public const byte StillFrame = 0x02;
    public const byte Status = 0x03;
    public const byte Pong = 0x04;
    // client -> PC
    public const byte Touch = 0x10;
    public const byte Button = 0x11;
    public const byte Keyboard = 0x12;
    public const byte RequestKeyframe = 0x13;
    public const byte Ping = 0x14;

    public static bool IsServerType(byte t) => t is >= 0x01 and <= 0x04;
    public static bool IsClientType(byte t) => t is >= 0x10 and <= 0x14;

    public static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public sealed class Hello
    {
        [JsonPropertyName("token")] public string? Token { get; set; }
        [JsonPropertyName("deviceId")] public string? DeviceId { get; set; }
        [JsonPropertyName("client")] public string? Client { get; set; }
        [JsonPropertyName("codecs")] public string[]? Codecs { get; set; }
    }

    public sealed class Accept
    {
        [JsonPropertyName("width")] public int Width { get; set; }
        [JsonPropertyName("height")] public int Height { get; set; }
        [JsonPropertyName("codec")] public string Codec { get; set; } = "png";
        [JsonPropertyName("deviceName")] public string DeviceName { get; set; } = "";
        [JsonPropertyName("deviceId")] public string? DeviceId { get; set; }
        [JsonPropertyName("orientation")] public string? Orientation { get; set; }
        [JsonPropertyName("state")] public string? State { get; set; }
        [JsonPropertyName("server")] public string? Server { get; set; }
    }

    public sealed class Reject
    {
        [JsonPropertyName("code")] public string Code { get; set; } = "";
        [JsonPropertyName("message")] public string Message { get; set; } = "";
    }

    public sealed class StatusMessage
    {
        [JsonPropertyName("deviceId")] public string DeviceId { get; set; } = "";
        [JsonPropertyName("state")] public string State { get; set; } = "connecting";
        [JsonPropertyName("width")] public int Width { get; set; }
        [JsonPropertyName("height")] public int Height { get; set; }
        [JsonPropertyName("orientation")] public string Orientation { get; set; } = "unknown";
        [JsonPropertyName("codec")] public string Codec { get; set; } = "png";
        [JsonPropertyName("message")] public string? Message { get; set; }
    }

    public sealed class TouchCommand
    {
        [JsonPropertyName("phase")] public int Phase { get; set; }
        [JsonPropertyName("x")] public int X { get; set; }
        [JsonPropertyName("y")] public int Y { get; set; }
        [JsonPropertyName("id")] public int Id { get; set; }
    }
    public sealed class ButtonCommand { [JsonPropertyName("button")] public string? Button { get; set; } }
    public sealed class KeyboardCommand
    {
        [JsonPropertyName("text")] public string? Text { get; set; }
        [JsonPropertyName("usage")] public ushort? Usage { get; set; }
        [JsonPropertyName("mods")] public byte? Mods { get; set; }
        [JsonPropertyName("phase")] public uint? Phase { get; set; }
    }

    // ---------- handshake ----------
    public static byte[] EncodeHello(Hello h) => Prefixed(Magic, JsonSerializer.SerializeToUtf8Bytes(h, Json));
    public static byte[] EncodeAccept(Accept a) => Prefixed(Ok, JsonSerializer.SerializeToUtf8Bytes(a, Json));
    public static byte[] EncodeReject(string code, string message) => Prefixed(Err, JsonSerializer.SerializeToUtf8Bytes(new Reject { Code = code, Message = message }, Json));

    private static byte[] Prefixed(byte[] magic, byte[] json)
    {
        var o = new byte[magic.Length + 4 + json.Length];
        magic.CopyTo(o, 0);
        BinaryPrimitives.WriteUInt32BigEndian(o.AsSpan(magic.Length), (uint)json.Length);
        json.CopyTo(o, magic.Length + 4);
        return o;
    }

    /// <summary>True when the 8 bytes are "ITB3" + a plausible JSON length.</summary>
    public static bool TryParseHelloHeader(ReadOnlySpan<byte> head8, out int jsonLength)
    {
        jsonLength = 0;
        if (head8.Length < 8 || !head8[..4].SequenceEqual(Magic)) return false;
        uint n = BinaryPrimitives.ReadUInt32BigEndian(head8[4..8]);
        if (n is 0 or > MaxHandshakeJson) return false;
        jsonLength = (int)n;
        return true;
    }

    public static Hello? ParseHello(ReadOnlySpan<byte> json)
    {
        try { return JsonSerializer.Deserialize<Hello>(json, Json); } catch { return null; }
    }

    /// <summary>Client side: reads "ITB3OK"/"ITB3ER" + JSON. Returns (accept, null) or (null, reject).</summary>
    public static async Task<(Accept? Accept, Reject? Reject)> ReadReplyAsync(Stream s, CancellationToken ct)
    {
        var head = new byte[10];
        await s.ReadExactlyAsync(head, ct);
        uint n = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(6));
        if (n > MaxHandshakeJson) throw new InvalidDataException("ITB3 reply too long");
        var body = new byte[n];
        await s.ReadExactlyAsync(body, ct);
        if (head.AsSpan(0, 6).SequenceEqual(Ok)) return (JsonSerializer.Deserialize<Accept>(body, Json), null);
        if (head.AsSpan(0, 6).SequenceEqual(Err)) return (null, JsonSerializer.Deserialize<Reject>(body, Json));
        throw new InvalidDataException("not an ITB3 reply");
    }

    // ---------- frames ----------
    public static byte[] EncodeFrame(byte type, ReadOnlySpan<byte> payload)
    {
        var o = new byte[5 + payload.Length];
        o[0] = type;
        BinaryPrimitives.WriteUInt32BigEndian(o.AsSpan(1), (uint)payload.Length);
        payload.CopyTo(o.AsSpan(5));
        return o;
    }

    public static byte[] EncodeJsonFrame<T>(byte type, T value) => EncodeFrame(type, JsonSerializer.SerializeToUtf8Bytes(value, Json));

    /// <summary>Reads one frame. Returns null at a clean end of stream. Throws InvalidDataException on a bad type or oversized length.</summary>
    public static async Task<(byte Type, byte[] Payload)?> ReadFrameAsync(Stream s, bool fromClient, CancellationToken ct)
    {
        var head = new byte[5];
        int got = 0;
        while (got < 5)
        {
            int n = await s.ReadAsync(head.AsMemory(got), ct).ConfigureAwait(false);
            if (n == 0) { if (got == 0) return null; throw new EndOfStreamException(); }
            got += n;
        }
        byte type = head[0];
        if (fromClient ? !IsClientType(type) : !IsServerType(type)) throw new InvalidDataException("unknown ITB3 frame type 0x" + type.ToString("X2"));
        uint len = BinaryPrimitives.ReadUInt32BigEndian(head.AsSpan(1));
        if (len > (fromClient ? MaxClientPayload : MaxServerPayload)) throw new InvalidDataException("ITB3 frame too long");
        var payload = new byte[len];
        if (len > 0) await s.ReadExactlyAsync(payload, ct).ConfigureAwait(false);
        return (type, payload);
    }

    /// <summary>Synchronous decoder over a buffer (tests and parsers). Returns frames and how many bytes were consumed.</summary>
    public static List<(byte Type, byte[] Payload)> DecodeFrames(ReadOnlySpan<byte> buf, bool fromClient, out int consumed)
    {
        var list = new List<(byte, byte[])>();
        int off = 0;
        while (buf.Length - off >= 5)
        {
            byte type = buf[off];
            if (fromClient ? !IsClientType(type) : !IsServerType(type)) throw new InvalidDataException("unknown ITB3 frame type");
            uint len = BinaryPrimitives.ReadUInt32BigEndian(buf.Slice(off + 1, 4));
            if (len > (fromClient ? MaxClientPayload : MaxServerPayload)) throw new InvalidDataException("ITB3 frame too long");
            if (buf.Length - off - 5 < len) break;
            list.Add((type, buf.Slice(off + 5, (int)len).ToArray()));
            off += 5 + (int)len;
        }
        consumed = off;
        return list;
    }

    // ---------- HEVC helpers ----------
    private static readonly byte[] StartCode = { 0, 0, 0, 1 };

    /// <summary>
    /// Converts one access unit of 4-byte big-endian length-prefixed NAL units (the engine's format) to Annex-B.
    /// When <paramref name="parameterSets"/> is given (IDR), VPS/SPS/PPS are written first.
    /// Returns null if the input is malformed.
    /// </summary>
    public static byte[]? LengthPrefixedToAnnexB(ReadOnlySpan<byte> au, IReadOnlyList<byte[]>? parameterSets = null)
    {
        int total = 0, off = 0, count = 0;
        while (off < au.Length)
        {
            if (au.Length - off < 4) return null;
            int n = (int)BinaryPrimitives.ReadUInt32BigEndian(au.Slice(off, 4));
            if (n <= 0 || n > au.Length - off - 4) return null;
            total += 4 + n; off += 4 + n; count++;
        }
        if (count == 0) return null;
        if (parameterSets != null) foreach (var p in parameterSets) total += 4 + p.Length;
        var o = new byte[total];
        int w = 0;
        if (parameterSets != null)
            foreach (var p in parameterSets) { StartCode.CopyTo(o, w); w += 4; p.CopyTo(o, w); w += p.Length; }
        off = 0;
        while (off < au.Length)
        {
            int n = (int)BinaryPrimitives.ReadUInt32BigEndian(au.Slice(off, 4));
            StartCode.CopyTo(o, w); w += 4;
            au.Slice(off + 4, n).CopyTo(o.AsSpan(w)); w += n;
            off += 4 + n;
        }
        return o;
    }

    /// <summary>Splits Annex-B into NAL units (tests / diagnostics).</summary>
    public static List<byte[]> SplitAnnexB(ReadOnlySpan<byte> data)
    {
        var list = new List<byte[]>();
        int i = 0, start = -1;
        while (i + 3 <= data.Length)
        {
            bool sc4 = i + 4 <= data.Length && data[i] == 0 && data[i + 1] == 0 && data[i + 2] == 0 && data[i + 3] == 1;
            bool sc3 = data[i] == 0 && data[i + 1] == 0 && data[i + 2] == 1;
            if (sc4 || sc3)
            {
                if (start >= 0) list.Add(data[start..i].ToArray());
                i += sc4 ? 4 : 3;
                start = i;
                continue;
            }
            i++;
        }
        if (start >= 0 && start < data.Length) list.Add(data[start..].ToArray());
        return list;
    }

    /// <summary>HEVC nal_unit_type of a NAL (header byte 0 bits 1..6).</summary>
    public static int HevcNalType(ReadOnlySpan<byte> nal) => nal.Length == 0 ? -1 : (nal[0] >> 1) & 0x3F;

    /// <summary>True when an Annex-B HEVC access unit contains an IRAP keyframe (IDR_W_RADL=19, IDR_N_LP=20, CRA_NUT=21).</summary>
    public static bool IsHevcSyncFrame(ReadOnlySpan<byte> annexB)
    {
        foreach (var nal in SplitAnnexB(annexB))
        {
            int t = HevcNalType(nal);
            if (t is 19 or 20 or 21) return true;
        }
        return false;
    }

    public static string OrientationName(uint o) => o switch
    {
        1 => "portrait", 2 => "portraitUpsideDown", 3 => "landscapeLeft", 4 => "landscapeRight", 5 => "faceUp", 6 => "faceDown", _ => "unknown",
    };

    /// <summary>"image/png" style sniffing for 0x02 payloads.</summary>
    public static string StillCodec(ReadOnlySpan<byte> b) =>
        b.Length >= 4 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 ? "png" : b.Length >= 2 && b[0] == 0xFF && b[1] == 0xD8 ? "jpeg" : "unknown";
}
