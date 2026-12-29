using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace IToriBridge.Core;

public sealed record ReleaseInfo(
    string TagName,
    string Version,
    string ReleaseNotes,
    string ExeAssetName,
    string ExeDownloadUrl,
    long ExeSize,
    string? Sha256DownloadUrl,
    string HtmlUrl);

public sealed record PatchScriptPlan(
    string ScriptPath,
    string ScriptContent,
    string TargetExePath);

/// <summary>
/// Checks GitHub Releases for newer Windows builds of iToriBridge, downloads with progress + SHA-256 verification,
/// and applies the update via a hidden Windows helper script after the current process exits.
/// </summary>
public static class AutoUpdater
{
    public const string LatestReleaseApiUrl = "https://api.github.com/repos/JensenKim1207/iToriBridge/releases/latest";
    public const string ReleasesPageUrl = "https://github.com/JensenKim1207/iToriBridge/releases";
    public const long MinValidExeBytes = 10L * 1024 * 1024; // 10 MB

    /// <summary>
    /// The GitHub Releases self-updater is only for the standalone GitHub .exe.
    /// In the Microsoft Store (MSIX) build the install folder is read-only and the Store delivers updates, so it is off.
    /// </summary>
    public static bool SelfUpdateEnabled => IsSelfUpdateEnabledFor(StoreBuild.IsStore);

    public static bool IsSelfUpdateEnabledFor(bool isStoreBuild) => !isStoreBuild;

    public static string NormalizeVersionTag(string? tagOrVersion)
    {
        var s = (tagOrVersion ?? "").Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s[1..];
        int cut = s.IndexOfAny(new[] { '-', '+' });
        if (cut >= 0) s = s[..cut];
        return s.Trim();
    }

    public static bool TryParseSemVer(string? tagOrVersion, out Version version)
    {
        var norm = NormalizeVersionTag(tagOrVersion);
        if (string.IsNullOrEmpty(norm)) { version = new Version(0, 0, 0); return false; }
        var parts = norm.Split('.');
        if (parts.Length < 2 || parts.Length > 4) { version = new Version(0, 0, 0); return false; }
        var nums = new int[4];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], out var n) || n < 0) { version = new Version(0, 0, 0); return false; }
            nums[i] = n;
        }
        version = new Version(nums[0], nums[1], nums[2], nums[3]);
        return true;
    }

    public static bool IsNewerVersion(string currentVersion, string latestTagOrVersion)
    {
        if (!TryParseSemVer(currentVersion, out var cur)) return false;
        if (!TryParseSemVer(latestTagOrVersion, out var lat)) return false;
        return lat > cur;
    }

    public static bool ShouldNotify(ReleaseInfo? release, string currentVersion, string? skippedVersion, bool ignoreSkipped)
    {
        if (release == null) return false;
        if (!IsNewerVersion(currentVersion, release.TagName)) return false;
        if (!ignoreSkipped && !string.IsNullOrWhiteSpace(skippedVersion))
        {
            if (string.Equals(NormalizeVersionTag(skippedVersion), NormalizeVersionTag(release.TagName), StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    public static ReleaseInfo? ParseLatestReleaseJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (root.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True) return null;
            if (root.TryGetProperty("prerelease", out var p) && p.ValueKind == JsonValueKind.True) return null;

            var tag = root.TryGetProperty("tag_name", out var t) ? (t.GetString() ?? "").Trim() : "";
            var norm = NormalizeVersionTag(tag);
            if (!TryParseSemVer(norm, out _)) return null;

            var notes = root.TryGetProperty("body", out var b) ? (b.GetString() ?? "").Trim() : "";
            var htmlUrl = root.TryGetProperty("html_url", out var h) && !string.IsNullOrWhiteSpace(h.GetString())
                ? h.GetString()!.Trim()
                : ReleasesPageUrl;

            if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;

            string? bestExeName = null;
            string? bestExeUrl = null;
            long bestExeSize = 0;
            bool bestIsPreferred = false;
            var shaAssets = new List<(string Name, string Url)>();

            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var n) ? (n.GetString() ?? "").Trim() : "";
                var url = asset.TryGetProperty("browser_download_url", out var u) ? (u.GetString() ?? "").Trim() : "";
                long size = asset.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var s64) ? s64 : 0;
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(url)) continue;

                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    bool preferred = name.StartsWith("iToriBridge-v", StringComparison.OrdinalIgnoreCase);
                    if (bestExeName == null || (preferred && !bestIsPreferred))
                    {
                        bestExeName = name;
                        bestExeUrl = url;
                        bestExeSize = size;
                        bestIsPreferred = preferred;
                    }
                }
                else if (name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase))
                {
                    shaAssets.Add((name, url));
                }
            }

            if (bestExeName == null || bestExeUrl == null) return null;

            string? shaUrl = shaAssets.FirstOrDefault(x => string.Equals(x.Name, bestExeName + ".sha256", StringComparison.OrdinalIgnoreCase)).Url;
            if (shaUrl == null)
                shaUrl = shaAssets.FirstOrDefault(x => x.Name.EndsWith(".exe.sha256", StringComparison.OrdinalIgnoreCase)).Url;

            return new ReleaseInfo(tag, norm, notes, bestExeName, bestExeUrl, bestExeSize, shaUrl, htmlUrl);
        }
        catch
        {
            return null;
        }
    }

    public static string? ParseExpectedSha256(string? sha256Text)
    {
        if (string.IsNullOrWhiteSpace(sha256Text)) return null;
        foreach (var raw in sha256Text.Split(new[] { ' ', '\t', '\r', '\n', '*' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var token = raw.Trim();
            if (token.Length == 64 && token.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F')))
                return token.ToLowerInvariant();
        }
        return null;
    }

    public static string ComputeFileSha256(string filePath)
    {
        using var sha = SHA256.Create();
        using var fs = File.OpenRead(filePath);
        var hash = sha.ComputeHash(fs);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool VerifyFileSha256(string filePath, string expectedHex)
    {
        var expected = ParseExpectedSha256(expectedHex);
        if (expected == null || !File.Exists(filePath)) return false;
        var actual = ComputeFileSha256(filePath);
        return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
    }

    public static string SummarizeReleaseNotes(string? body, int maxLines = 12, int maxChars = 1200)
        => SummarizeReleaseNotes(body, HeartbeatTelemetry.CurrentLang(), maxLines, maxChars);

    public static string SummarizeReleaseNotes(string? body, string? lang, int maxLines = 12, int maxChars = 1200)
    {
        if (string.IsNullOrWhiteSpace(body)) return "";
        var normalized = body.Replace("\r\n", "\n").Replace('\r', '\n');

        // 1. Prefer localized <!-- lang:xx --> ... <!-- /lang:xx --> block when present
        var localized = ExtractLocalizedReleaseBlock(normalized, lang);
        var source = localized ?? StripHtmlAndMarkdown(normalized);

        var lines = source.Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .Take(maxLines)
            .ToList();
        var joined = string.Join("\n", lines);
        if (joined.Length > maxChars) joined = joined[..maxChars].TrimEnd() + "…";
        return joined;
    }

    private static string? ExtractLocalizedReleaseBlock(string body, string? lang)
    {
        var matches = System.Text.RegularExpressions.Regex.Matches(
            body,
            @"<!--\s*lang:([a-zA-Z0-9-]+)(?:\s*-->([\s\S]*?)<!--\s*/lang:\1\s*-->|\s+([\s\S]*?)/lang:\1\s*-->)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (matches.Count == 0) return null;

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Text.RegularExpressions.Match m in matches)
        {
            var code = m.Groups[1].Value.Trim();
            var content = (m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value).Trim();
            if (code.Length > 0 && content.Length > 0 && !map.ContainsKey(code))
                map[code] = content;
        }
        if (map.Count == 0) return null;

        var target = (lang ?? "").Trim();
        if (target.Length > 0 && map.TryGetValue(target, out var exact))
            return StripHtmlAndMarkdown(exact);

        var dash = target.IndexOf('-');
        if (dash > 0 && map.TryGetValue(target[..dash], out var prefix))
            return StripHtmlAndMarkdown(prefix);

        if (map.TryGetValue("en", out var en))
            return StripHtmlAndMarkdown(en);

        return StripHtmlAndMarkdown(map.Values.First());
    }

    private static string StripHtmlAndMarkdown(string input)
    {
        var s = input;
        // Remove HTML comments
        s = System.Text.RegularExpressions.Regex.Replace(s, @"<!--[\s\S]*?-->", "");
        // Remove download badge/button HTML blocks (<p> or <div> containing shields.io or releases/download)
        s = System.Text.RegularExpressions.Regex.Replace(
            s,
            @"<(p|div)\b[^>]*>[\s\S]*?(?:img\.shields\.io|releases/download)[\s\S]*?</\1>",
            "",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // Remove linked badge images <a ...><img ...></a>
        s = System.Text.RegularExpressions.Regex.Replace(
            s,
            @"<a\b[^>]*>\s*<img\b[^>]*>\s*</a>",
            "",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // Remove standalone <img> tags
        s = System.Text.RegularExpressions.Regex.Replace(s, @"<img\b[^>]*>", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // Convert block/break HTML tags to newlines or bullets
        s = System.Text.RegularExpressions.Regex.Replace(s, @"<br\s*/?>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"<li\b[^>]*>", "\n• ", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"</(?:p|div|li|h[1-6]|tr)>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        // Strip all remaining HTML tags
        s = System.Text.RegularExpressions.Regex.Replace(s, @"<[^>]+>", "");
        // Decode HTML entities (&amp;, &lt;, &gt;, &nbsp;, etc.)
        s = System.Net.WebUtility.HtmlDecode(s).Replace('\u00A0', ' ');

        // Remove Markdown badge/image links [![alt](img)](url) and ![alt](img)
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\[!\[[^\]]*\]\([^\)]*\)\]\([^\)]*\)", "");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"!\[[^\]]*\]\([^\)]*\)", "");
        // Convert Markdown links [text](url) -> text
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\[([^\]]+)\]\([^\)]+\)", "$1");
        // Strip Markdown headings, horizontal rules, blockquotes, emphasis, inline code
        s = System.Text.RegularExpressions.Regex.Replace(s, @"(?m)^\s*#{1,6}\s+", "");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"(?m)^\s*[-*_]{3,}\s*$", "");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"(?m)^\s*>\s?", "");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"(?m)^\s*[-*]\s+", "• ");
        s = s.Replace("**", "").Replace("__", "").Replace("`", "");
        // Collapse extra spaces on each line
        s = System.Text.RegularExpressions.Regex.Replace(s, @"[ \t]{2,}", " ");
        return s.Trim();
    }

    public static async Task<ReleaseInfo?> CheckLatestReleaseAsync(string currentVersion, CancellationToken ct = default)
    {
        if (!SelfUpdateEnabled) return null; // Store build: never contact GitHub Releases
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            using var req = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
            req.Headers.UserAgent.ParseAdd("iToriBridge/" + NormalizeVersionTag(currentVersion));
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var resp = await http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return null;
            var json = await resp.Content.ReadAsStringAsync(ct);
            return ParseLatestReleaseJson(json);
        }
        catch
        {
            return null;
        }
    }

    public static async Task<string> DownloadAndVerifyAsync(
        ReleaseInfo release,
        string currentVersion,
        IProgress<(long Received, long Total, int Percent, bool Verifying)>? progress = null,
        CancellationToken ct = default)
    {
        if (!SelfUpdateEnabled) throw new InvalidOperationException("Updates are delivered by the Microsoft Store.");
        var updateDir = Path.Combine(Path.GetTempPath(), "iToriBridge-update");
        Directory.CreateDirectory(updateDir);
        var safeName = Path.GetFileName(release.ExeAssetName);
        if (string.IsNullOrWhiteSpace(safeName) || !safeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            safeName = "iToriBridge-v" + release.Version + ".exe";

        var partPath = Path.Combine(updateDir, safeName + ".download");
        var finalPath = Path.Combine(updateDir, safeName);

        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("iToriBridge/" + NormalizeVersionTag(currentVersion));

        using (var resp = await http.GetAsync(release.ExeDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? release.ExeSize;
            long received = 0;
            int lastPct = -1;
            await using (var src = await resp.Content.ReadAsStreamAsync(ct))
            await using (var dst = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buf = new byte[81920];
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    received += n;
                    int pct = total > 0 ? (int)Math.Clamp(received * 100L / total, 0, 100) : -1;
                    if (pct != lastPct || received == total)
                    {
                        lastPct = pct;
                        progress?.Report((received, total, pct, false));
                    }
                }
            }
            if (received < MinValidExeBytes)
            {
                try { File.Delete(partPath); } catch { }
                throw new InvalidDataException(Loc.T("UpdateErrTooSmall"));
            }
        }

        if (!string.IsNullOrWhiteSpace(release.Sha256DownloadUrl))
        {
            progress?.Report((release.ExeSize, release.ExeSize, 100, true));
            var shaText = await http.GetStringAsync(release.Sha256DownloadUrl, ct);
            var expected = ParseExpectedSha256(shaText);
            if (expected != null && !VerifyFileSha256(partPath, expected))
            {
                try { File.Delete(partPath); } catch { }
                throw new InvalidDataException(Loc.T("UpdateErrShaMismatch"));
            }
        }

        if (File.Exists(finalPath)) File.Delete(finalPath);
        File.Move(partPath, finalPath, true);
        return finalPath;
    }

    public static PatchScriptPlan BuildPatchScript(int currentPid, string currentExePath, string downloadedExePath, string newAssetFileName)
    {
        int lastSep = currentExePath.LastIndexOfAny(new[] { '\\', '/' });
        string dir = lastSep >= 0 ? currentExePath[..lastSep] : Environment.CurrentDirectory;
        string sep = currentExePath.Contains('\\') ? "\\" : Path.DirectorySeparatorChar.ToString();
        string currentFile = lastSep >= 0 ? currentExePath[(lastSep + 1)..] : currentExePath;
        int newSep = newAssetFileName.LastIndexOfAny(new[] { '\\', '/' });
        var safeNewName = newSep >= 0 ? newAssetFileName[(newSep + 1)..] : newAssetFileName;
        if (string.IsNullOrWhiteSpace(safeNewName) || !safeNewName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            safeNewName = currentFile;

        bool isGenericName = string.Equals(currentFile, "iToriBridge.exe", StringComparison.OrdinalIgnoreCase);
        string targetExePath = isGenericName ? currentExePath : (dir.EndsWith(sep) ? dir + safeNewName : dir + sep + safeNewName);
        bool samePath = string.Equals(currentExePath, targetExePath, StringComparison.OrdinalIgnoreCase);

        var scriptDir = Path.GetDirectoryName(downloadedExePath) ?? Path.Combine(Path.GetTempPath(), "iToriBridge-update");
        var scriptPath = Path.Combine(scriptDir, "apply-update-" + currentPid + ".cmd");

        var sb = new StringBuilder();
        sb.AppendLine("@echo off");
        sb.AppendLine("setlocal");
        sb.AppendLine("set \"PID=" + currentPid + "\"");
        sb.AppendLine("set \"OLD_EXE=" + currentExePath + "\"");
        sb.AppendLine("set \"NEW_SRC=" + downloadedExePath + "\"");
        sb.AppendLine("set \"TARGET_EXE=" + targetExePath + "\"");
        sb.AppendLine("set /a COUNT=0");
        sb.AppendLine(":waitloop");
        sb.AppendLine("tasklist /FI \"PID eq %PID%\" 2>NUL | find /I \"%PID%\" >NUL");
        sb.AppendLine("if \"%ERRORLEVEL%\"==\"0\" (");
        sb.AppendLine("  set /a COUNT+=1");
        sb.AppendLine("  if %COUNT% GEQ 30 goto proceed");
        sb.AppendLine("  ping -n 2 127.0.0.1 >NUL");
        sb.AppendLine("  goto waitloop");
        sb.AppendLine(")");
        sb.AppendLine(":proceed");
        sb.AppendLine("ping -n 2 127.0.0.1 >NUL");
        if (samePath)
        {
            sb.AppendLine("if exist \"%OLD_EXE%.old\" del /f /q \"%OLD_EXE%.old\" >NUL 2>&1");
            sb.AppendLine("move /y \"%OLD_EXE%\" \"%OLD_EXE%.old\" >NUL 2>&1");
            sb.AppendLine("move /y \"%NEW_SRC%\" \"%TARGET_EXE%\" >NUL 2>&1");
            sb.AppendLine("if not exist \"%TARGET_EXE%\" copy /y \"%NEW_SRC%\" \"%TARGET_EXE%\" >NUL 2>&1");
            sb.AppendLine("if exist \"%OLD_EXE%.old\" del /f /q \"%OLD_EXE%.old\" >NUL 2>&1");
        }
        else
        {
            sb.AppendLine("move /y \"%NEW_SRC%\" \"%TARGET_EXE%\" >NUL 2>&1");
            sb.AppendLine("if not exist \"%TARGET_EXE%\" copy /y \"%NEW_SRC%\" \"%TARGET_EXE%\" >NUL 2>&1");
            sb.AppendLine("if exist \"%TARGET_EXE%\" (");
            sb.AppendLine("  if exist \"%OLD_EXE%.old\" del /f /q \"%OLD_EXE%.old\" >NUL 2>&1");
            sb.AppendLine("  move /y \"%OLD_EXE%\" \"%OLD_EXE%.old\" >NUL 2>&1");
            sb.AppendLine("  del /f /q \"%OLD_EXE%.old\" >NUL 2>&1");
            sb.AppendLine(")");
        }
        sb.AppendLine("start \"\" \"%TARGET_EXE%\"");
        sb.AppendLine("del /f /q \"%~f0\" >NUL 2>&1");
        sb.AppendLine("endlocal");

        return new PatchScriptPlan(scriptPath, sb.ToString(), targetExePath);
    }

    public static void LaunchPatchScript(PatchScriptPlan plan)
    {
        if (!SelfUpdateEnabled) return; // Store build: never replace the installed exe
        var dir = Path.GetDirectoryName(plan.ScriptPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(plan.ScriptPath, plan.ScriptContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c \"" + plan.ScriptPath + "\"",
            CreateNoWindow = true,
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Hidden,
        });
    }
}
