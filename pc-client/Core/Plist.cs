using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace IToriBridge.Core;

/// <summary>Minimal XML property list writer/reader for the usbmuxd plist protocol.</summary>
public static class Plist
{
    public static string Write(Dictionary<string, object> root)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        sb.Append("<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n");
        sb.Append("<plist version=\"1.0\">\n");
        WriteValue(sb, root);
        sb.Append("\n</plist>\n");
        return sb.ToString();
    }

    private static void WriteValue(StringBuilder sb, object v)
    {
        switch (v)
        {
            case string s: sb.Append("<string>").Append(System.Security.SecurityElement.Escape(s)).Append("</string>"); break;
            case bool b: sb.Append(b ? "<true/>" : "<false/>"); break;
            case int or long: sb.Append("<integer>").Append(Convert.ToInt64(v)).Append("</integer>"); break;
            case Dictionary<string, object> d:
                sb.Append("<dict>");
                foreach (var kv in d) { sb.Append("<key>").Append(System.Security.SecurityElement.Escape(kv.Key)).Append("</key>"); WriteValue(sb, kv.Value); }
                sb.Append("</dict>");
                break;
            default: throw new NotSupportedException(v.GetType().Name);
        }
    }

    public static object? Read(string xml)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(xml), settings);
        var doc = XDocument.Load(reader);
        var first = doc.Root?.Elements().FirstOrDefault();
        return first == null ? null : ReadValue(first);
    }

    private static object? ReadValue(XElement e) => e.Name.LocalName switch
    {
        "dict" => ReadDict(e),
        "array" => e.Elements().Select(ReadValue).ToList(),
        "string" => e.Value,
        "integer" => long.TryParse(e.Value.Trim(), out var n) ? n : 0L,
        "real" => double.TryParse(e.Value.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : 0d,
        "true" => true,
        "false" => false,
        "data" => SafeBase64(e.Value),
        _ => e.Value,
    };

    private static byte[] SafeBase64(string s) { try { return Convert.FromBase64String(string.Concat(s.Where(c => !char.IsWhiteSpace(c)))); } catch { return Array.Empty<byte>(); } }

    private static Dictionary<string, object?> ReadDict(XElement e)
    {
        var d = new Dictionary<string, object?>(StringComparer.Ordinal);
        var items = e.Elements().ToList();
        for (int i = 0; i + 1 < items.Count; i += 2)
            if (items[i].Name.LocalName == "key") d[items[i].Value] = ReadValue(items[i + 1]);
        return d;
    }
}
