using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Ledge.Core;

public enum Indent { Minified, TwoSpaces, FourSpaces, Tab }

/// <summary>Developer text utilities. Every method is pure: string in, string out; invalid input throws FormatException.</summary>
public static class DevTools
{
    static string IndentString(Indent i) => i switch { Indent.TwoSpaces => "  ", Indent.FourSpaces => "    ", Indent.Tab => "\t", _ => "" };

    public static bool IsJson(string text)
    {
        var t = text.Trim();
        if (!(t.StartsWith('{') || t.StartsWith('['))) return false;
        try { using var _ = JsonDocument.Parse(t); return true; } catch { return false; }
    }

    static JsonNode ParseJson(string text)
    {
        try { return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }) ?? throw new FormatException("Empty JSON"); }
        catch (JsonException ex) { throw new FormatException("Invalid JSON: " + ex.Message, ex); }
    }

    public static string FormatJson(string text, Indent indent = Indent.TwoSpaces)
    {
        var node = ParseJson(text);
        var opts = new JsonSerializerOptions { WriteIndented = indent != Indent.Minified, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        var json = node.ToJsonString(opts);
        if (indent is Indent.FourSpaces or Indent.Tab)
        {
            var unit = IndentString(indent);
            json = Regex.Replace(json, "(?m)^((?:  )+)", m => string.Concat(Enumerable.Repeat(unit, m.Groups[1].Length / 2)));
        }
        return json;
    }

    /// <summary>Sorts object keys recursively (arrays keep their order).</summary>
    public static string SortJson(string text, Indent indent = Indent.TwoSpaces)
    {
        static JsonNode? Sort(JsonNode? n) => n switch
        {
            JsonObject o => new JsonObject(o.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Sort(p.Value?.DeepClone())))),
            JsonArray a => new JsonArray(a.Select(x => Sort(x?.DeepClone())).ToArray()),
            _ => n?.DeepClone(),
        };
        return FormatJson(Sort(ParseJson(text))!.ToJsonString(), indent);
    }

    public static string JsonToYaml(string text)
    {
        var sb = new StringBuilder();
        WriteYaml(ParseJson(text), sb, 0, inList: false);
        return sb.ToString().TrimEnd('\n') + "\n";
    }

    static void WriteYaml(JsonNode? n, StringBuilder sb, int level, bool inList)
    {
        var pad = new string(' ', level * 2);
        switch (n)
        {
            case JsonObject o when o.Count == 0: sb.Append("{}\n"); break;
            case JsonArray a when a.Count == 0: sb.Append("[]\n"); break;
            case JsonObject o:
                var first = true;
                foreach (var (k, v) in o)
                {
                    sb.Append(first && inList ? "" : pad).Append(YamlScalar(k)).Append(':');
                    first = false;
                    if (v is JsonObject { Count: > 0 } || v is JsonArray { Count: > 0 }) { sb.Append('\n'); WriteYaml(v, sb, level + 1, false); }
                    else { sb.Append(' '); WriteYaml(v, sb, level + 1, false); }
                }
                break;
            case JsonArray a:
                foreach (var v in a)
                {
                    sb.Append(pad).Append("- ");
                    if (v is JsonObject { Count: > 0 }) WriteYaml(v, sb, level + 1, true);
                    else if (v is JsonArray { Count: > 0 }) { sb.Append('\n'); WriteYaml(v, sb, level + 1, false); }
                    else WriteYaml(v, sb, level + 1, false);
                }
                break;
            case null: sb.Append("null\n"); break;
            case JsonValue val:
                var el = val.GetValue<JsonElement>();
                sb.Append(el.ValueKind switch
                {
                    JsonValueKind.String => YamlScalar(el.GetString()!),
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    _ => el.GetRawText(),
                }).Append('\n');
                break;
        }
    }

    static readonly Regex YamlPlain = new(@"^[A-Za-z_][A-Za-z0-9_ .\-/]*$");
    static readonly HashSet<string> YamlReserved = new(StringComparer.OrdinalIgnoreCase) { "true", "false", "null", "yes", "no", "on", "off", "~" };

    static string YamlScalar(string s) =>
        YamlPlain.IsMatch(s) && !YamlReserved.Contains(s) && !s.EndsWith(' ')
            ? s
            : "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t") + "\"";

    public static bool IsXml(string text)
    {
        var t = text.Trim();
        if (!t.StartsWith('<')) return false;
        try { XDocument.Parse(t); return true; } catch { return false; }
    }

    public static string FormatXml(string text, Indent indent = Indent.TwoSpaces)
    {
        XDocument doc;
        try { doc = XDocument.Parse(text.Trim(), LoadOptions.None); }
        catch (XmlException ex) { throw new FormatException("Invalid XML: " + ex.Message, ex); }
        var settings = new XmlWriterSettings
        {
            OmitXmlDeclaration = doc.Declaration == null,
            Indent = indent != Indent.Minified,
            IndentChars = IndentString(indent),
            NewLineChars = "\n",
        };
        var sb = new StringBuilder();
        using (var w = XmlWriter.Create(new StringWriterUtf8(sb), settings)) doc.Save(w);
        return sb.ToString();
    }

    sealed class StringWriterUtf8 : StringWriter
    {
        public StringWriterUtf8(StringBuilder sb) : base(sb, CultureInfo.InvariantCulture) { }
        public override Encoding Encoding => Encoding.UTF8;
    }

    static readonly Regex Base64Rx = new(@"^[A-Za-z0-9+/\r\n]+={0,2}$");
    public static bool IsBase64(string text)
    {
        var t = text.Trim();
        if (t.Length < 4 || t.Length % 4 != 0 || !Base64Rx.IsMatch(t)) return false;
        try { Convert.FromBase64String(t); return true; } catch { return false; }
    }

    public static string Base64Encode(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    public static string Base64Decode(string text)
    {
        var t = text.Trim().Replace('-', '+').Replace('_', '/');
        t = t.PadRight(t.Length + (4 - t.Length % 4) % 4, '=');
        try { return Encoding.UTF8.GetString(Convert.FromBase64String(t)); }
        catch (FormatException ex) { throw new FormatException("Not valid Base64", ex); }
    }

    public static bool HasEscapes(string text) => Regex.IsMatch(text, @"\\[nrtfb\\""u/]");

    public static string Unescape(string text)
    {
        var sb = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c != '\\' || i == text.Length - 1) { sb.Append(c); continue; }
            var n = text[++i];
            switch (n)
            {
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                case 'f': sb.Append('\f'); break;
                case 'b': sb.Append('\b'); break;
                case '0': sb.Append('\0'); break;
                case '\\': sb.Append('\\'); break;
                case '"': sb.Append('"'); break;
                case '\'': sb.Append('\''); break;
                case '/': sb.Append('/'); break;
                case 'u' when i + 4 < text.Length && int.TryParse(text.AsSpan(i + 1, 4), NumberStyles.HexNumber, null, out var code):
                    sb.Append((char)code); i += 4; break;
                default: sb.Append('\\').Append(n); break;
            }
        }
        return sb.ToString();
    }

    public static string Escape(string text) => JsonSerializer.Serialize(text, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping })[1..^1];

    public static string UrlEncode(string text) => Uri.EscapeDataString(text);
    public static string UrlDecode(string text) => Uri.UnescapeDataString(text.Replace('+', ' '));
    public static string HtmlEncode(string text) => System.Net.WebUtility.HtmlEncode(text);
    public static string HtmlDecode(string text) => System.Net.WebUtility.HtmlDecode(text);

    public static string Hash(string text, string algorithm)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var hash = algorithm.ToUpperInvariant() switch
        {
            "MD5" => MD5.HashData(bytes),
            "SHA1" => SHA1.HashData(bytes),
            "SHA256" => SHA256.HashData(bytes),
            "SHA512" => SHA512.HashData(bytes),
            _ => throw new ArgumentException(algorithm),
        };
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string NewGuid() => Guid.NewGuid().ToString();

    /// <summary>"1700000000" → local and UTC date; a date → Unix seconds.</summary>
    public static string Timestamp(string text)
    {
        var t = text.Trim();
        if (long.TryParse(t, out var n))
        {
            var dto = t.Length > 11 ? DateTimeOffset.FromUnixTimeMilliseconds(n) : DateTimeOffset.FromUnixTimeSeconds(n);
            return $"UTC:   {dto.UtcDateTime:yyyy-MM-dd HH:mm:ss}\nLocal: {dto.ToLocalTime():yyyy-MM-dd HH:mm:ss zzz}";
        }
        if (DateTimeOffset.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var d)) return d.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        throw new FormatException("Enter a Unix timestamp or a date");
    }
}

/// <summary>Offline text transformations offered by the Text sill.</summary>
public static class TextTools
{
    public static readonly string[] Actions = { "UPPERCASE", "lowercase", "Title Case", "Sentence case", "Trim lines", "Join lines", "Remove empty lines", "Sort lines", "Remove duplicate lines", "Reverse", "Slug" };

    public static string Apply(string action, string text) => action switch
    {
        "UPPERCASE" => text.ToUpper(CultureInfo.CurrentCulture),
        "lowercase" => text.ToLower(CultureInfo.CurrentCulture),
        "Title Case" => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(text.ToLower(CultureInfo.CurrentCulture)),
        "Sentence case" => SentenceCase(text),
        "Trim lines" => string.Join("\n", Lines(text).Select(l => l.Trim())),
        "Join lines" => string.Join(" ", Lines(text).Select(l => l.Trim()).Where(l => l.Length > 0)),
        "Remove empty lines" => string.Join("\n", Lines(text).Where(l => l.Trim().Length > 0)),
        "Sort lines" => string.Join("\n", Lines(text).OrderBy(l => l, NaturalComparer.Instance)),
        "Remove duplicate lines" => string.Join("\n", Lines(text).Distinct()),
        "Reverse" => new string(text.Reverse().ToArray()),
        "Slug" => Regex.Replace(Regex.Replace(RemoveDiacritics(text).ToLowerInvariant(), @"[^a-z0-9]+", "-"), "^-|-$", ""),
        _ => throw new ArgumentException(action),
    };

    static string[] Lines(string t) => t.Replace("\r\n", "\n").Split('\n');

    static string SentenceCase(string text)
    {
        var lower = text.ToLower(CultureInfo.CurrentCulture).ToCharArray();
        var start = true;
        for (var i = 0; i < lower.Length; i++)
        {
            if (start && char.IsLetter(lower[i])) { lower[i] = char.ToUpper(lower[i], CultureInfo.CurrentCulture); start = false; }
            else if (lower[i] is '.' or '!' or '?' or '\n') start = true;
        }
        return new string(lower);
    }

    static string RemoveDiacritics(string s)
    {
        var norm = s.Normalize(NormalizationForm.FormD);
        return new string(norm.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
    }

    public sealed record Stats(int Characters, int CharactersNoSpaces, int Words, int Lines, TimeSpan ReadingTime);

    public static Stats Count(string text)
    {
        var words = Regex.Matches(text, @"\b[\p{L}\p{N}'’-]+\b").Count;
        return new Stats(text.Length, text.Count(c => !char.IsWhiteSpace(c)), words, text.Length == 0 ? 0 : Lines(text).Length, TimeSpan.FromMinutes(words / 230.0));
    }
}
