using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace IToriBridge.Core;

/// <summary>Sign-in token protected with Windows DPAPI (current user only).</summary>
public static class TokenStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("iToriBridge.token.v1");
    private static string FilePath => Path.Combine(AppSettings.Folder, "session.bin");

    public sealed record Session(string Token, string Email);

    public static void Save(Session s)
    {
        Directory.CreateDirectory(AppSettings.Folder);
        var raw = JsonSerializer.SerializeToUtf8Bytes(s);
        File.WriteAllBytes(FilePath, ProtectedData.Protect(raw, Entropy, DataProtectionScope.CurrentUser));
    }

    public static Session? Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return null;
            var raw = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), Entropy, DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<Session>(raw);
        }
        catch { return null; }
    }

    public static void Clear()
    {
        try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { }
    }
}
