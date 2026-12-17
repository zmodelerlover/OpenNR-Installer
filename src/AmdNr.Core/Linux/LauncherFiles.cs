// The little of YAML that Lutris and Bottles write their games in: nested "key: value" maps, quoted or plain, long
// values wrapped onto the next line, and lists nobody here needs.

namespace AmdNr.Core;

internal sealed class Yaml
{
    public string? Value { get; private set; }
    public Dictionary<string, Yaml> Children { get; } = new(StringComparer.Ordinal);

    public Yaml? this[string key] => Children.GetValueOrDefault(key);

    public static Yaml Parse(string text)
    {
        var root = new Yaml();
        var open = new Stack<(int Indent, Yaml Node)>([(-1, root)]);
        Yaml? last = null;
        var lastIndent = 0;
        char quote = '\0';
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd();
            var trimmed = line.TrimStart();
            if (trimmed.Length == 0 || trimmed[0] == '#' || trimmed is "---" or "{}") continue;
            var indent = line.Length - trimmed.Length;
            // The rest of a value PyYAML folded at 80 columns: deeper than its key, and a space where it was cut.
            if (last is { Value: not null } && (quote != '\0' || indent > lastIndent))
            {
                last.Value += " " + trimmed;
                if (quote != '\0' && trimmed[^1] == quote) (last.Value, quote) = (Plain(last.Value!), '\0');
                continue;
            }
            if (trimmed[0] == '-') { last = null; continue; }
            if (Split(trimmed) is not var (key, value)) continue;
            while (open.Peek().Indent >= indent) open.Pop();
            var node = new Yaml();
            open.Peek().Node.Children[key] = node;
            lastIndent = indent;
            last = node;
            quote = '\0';
            if (value.Length == 0)
            {
                open.Push((indent, node));
                continue;
            }
            if (value[0] is '\'' or '"' && (value.Length == 1 || value[^1] != value[0])) (node.Value, quote) = (value, value[0]);
            else node.Value = Plain(value);
        }
        return root;
    }

    /// <summary>"key: value" or "key:", the key quoted or not.</summary>
    private static (string Key, string Value)? Split(string line)
    {
        var from = 0;
        if (line[0] is ('\'' or '"') and var q)
        {
            from = line.IndexOf(q, 1) + 1;
            if (from == 0) return null;
        }
        var colon = line.IndexOf(": ", from, StringComparison.Ordinal);
        if (colon < 0) colon = line.EndsWith(':') ? line.Length - 1 : -1;
        return colon <= 0 ? null : (Plain(line[..colon]), line[(colon + 1)..].Trim());
    }

    private static string Plain(string s) =>
        s.Length >= 2 && s[0] == '\'' && s[^1] == '\'' ? s[1..^1].Replace("''", "'")
        : s.Length >= 2 && s[0] == '"' && s[^1] == '"' ? Unescape(s[1..^1]) : s;

    private static string Unescape(string s) =>
        System.Text.RegularExpressions.Regex.Replace(s, @"\\(x[0-9A-Fa-f]{2}|u[0-9A-Fa-f]{4}|.)", m =>
            m.Groups[1].Value is { Length: > 1 } hex ? ((char)Convert.ToInt32(hex[1..], 16)).ToString()
                : m.Groups[1].Value switch { "n" => "\n", "t" => "\t", var c => c });
}
