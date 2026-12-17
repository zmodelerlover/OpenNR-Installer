// A prefix's user.reg, edited as text: the DLL override that makes Wine load OptiScaler, for one executable.
// [Software\\Wine\\AppDefaults\\Game.exe\\DllOverrides] "winmm"="native,builtin" is what winecfg writes, and Wine
// reads it after WINEDLLOVERRIDES and before its own default (dlls/ntdll/unix/loadorder.c). Nothing else in the file
// changes, byte for byte. The wineserver keeps the registry in memory and writes it over at the end, so this is done
// only while nothing runs in the prefix.

using System.Globalization;
using System.Text;

namespace AmdNr.Core;

public static class WineRegistry
{
    public const string Ours = "native,builtin";

    /// <summary>Latin-1 both ways keeps every byte as it is.</summary>
    private static readonly Encoding Bytes = Encoding.Latin1;

    /// <summary>The override an executable has for a DLL ("winmm", without .dll), or null.</summary>
    public static string? Get(string text, string exe, string dll)
    {
        var lines = text.Split('\n');
        return Section(lines, exe) is var (_, from, to) && Value(lines, from, to, dll) is { } at ? ValueOf(lines[at]) : null;
    }

    /// <summary>The file with the override set, or taken out when <paramref name="value"/> is null: a section left with
    /// nothing in it goes too.</summary>
    public static string Set(string text, string exe, string dll, string? value)
    {
        var lines = text.Split('\n').ToList();
        var cr = text.Contains("\r\n") ? "\r" : "";
        if (Section(lines, exe) is not var (head, from, to))
        {
            if (value is null) return text;
            var tail = text.EndsWith('\n') ? text : text + cr + "\n";
            return $"{tail}{cr}\n[{Key(exe)}] {DateTimeOffset.UtcNow.ToUnixTimeSeconds()}{cr}\n\"{Escape(dll, '"')}\"=\"{Escape(value, '"')}\"{cr}\n";
        }
        if (Value(lines, from, to, dll) is { } at)
        {
            if (value is not null) lines[at] = $"\"{Escape(dll, '"')}\"=\"{Escape(value, '"')}\"{cr}";
            else
            {
                lines.RemoveAt(at);
                var rest = lines.Skip(from).Take(to - 1 - from).Select(l => l.Trim()).ToList();
                if (rest.All(l => l.Length == 0 || l[0] == '#'))
                {
                    // The section with the empty line before it.
                    var start = head > 0 && lines[head - 1].Trim().Length == 0 ? head - 1 : head;
                    var last = from + rest.FindLastIndex(l => l.Length > 0);
                    lines.RemoveRange(start, last - start + 1);
                }
            }
        }
        else if (value is not null)
        {
            var after = from;
            for (var i = from; i < to; i++) if (lines[i].Trim().Length > 0) after = i + 1;
            lines.Insert(after, $"\"{Escape(dll, '"')}\"=\"{Escape(value, '"')}\"{cr}");
        }
        return string.Join('\n', lines);
    }

    private static string Key(string exe) => $@"Software\\Wine\\AppDefaults\\{Escape(exe, '[', ']')}\\DllOverrides";

    /// <summary>The section's header line, and where what is under it starts and ends.</summary>
    private static (int Head, int From, int To)? Section(IReadOnlyList<string> lines, string exe)
    {
        var wanted = "[" + Key(exe) + "]";
        for (var i = 0; i < lines.Count; i++)
        {
            if (!lines[i].StartsWith(wanted, StringComparison.OrdinalIgnoreCase)) continue;
            var end = i + 1;
            while (end < lines.Count && !lines[end].StartsWith('[')) end++;
            return (i, i + 1, end);
        }
        return null;
    }

    private static int? Value(IReadOnlyList<string> lines, int from, int to, string dll)
    {
        var wanted = $"\"{Escape(dll, '"')}\"=";
        for (var i = from; i < to; i++) if (lines[i].StartsWith(wanted, StringComparison.OrdinalIgnoreCase)) return i;
        return null;
    }

    private static string? ValueOf(string line) =>
        line.Trim()[(line.IndexOf("\"=", StringComparison.Ordinal) + 2)..] is ['"', .., '"'] quoted ? quoted[1..^1] : null;

    /// <summary>As the wineserver writes a string (server/unicode.c): a backslash doubled, the closing character escaped,
    /// anything past ASCII as \x and its hex digits.</summary>
    internal static string Escape(string s, params char[] special)
    {
        var o = new StringBuilder();
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c > 127) o.Append(@"\x").Append(((int)c).ToString(i + 1 < s.Length && char.IsAsciiHexDigit(s[i + 1]) ? "x4" : "x", CultureInfo.InvariantCulture));
            else if (c == '\\' || special.Contains(c)) o.Append('\\').Append(c);
            else o.Append(c);
        }
        return o.ToString();
    }

    /// <summary>Changes the override in a prefix and says what it was before. Throws an InstallException, with the file as
    /// it was, when something runs in the prefix or the file cannot be written.</summary>
    public static string? Change(string prefix, string exe, string dll, string? value)
    {
        var file = Path.Combine(prefix, "user.reg");
        LinuxProcesses.Forget();
        // The wineserver stays a few seconds after a game closes.
        for (var i = 0; i < 6 && LinuxProcesses.InUse(prefix); i++)
        {
            Thread.Sleep(500);
            LinuxProcesses.Forget();
        }
        Engine.Require(!LinuxProcesses.InUse(prefix), "The game's Proton is still running: close the game (and its launcher) first.");
        try
        {
            Engine.Require(!Engine.IsLink(new FileInfo(file)), $"{file} is a link, so it is left alone.");
            var text = Bytes.GetString(File.ReadAllBytes(file));
            Engine.Require(text.StartsWith("WINE REGISTRY Version 2", StringComparison.Ordinal), $"{file} is not a Wine registry this app knows.");
            var had = Get(text, exe, dll);
            if (string.Equals(had, value, StringComparison.Ordinal)) return had;
            var temp = file + ".opennr";
            File.WriteAllBytes(temp, Bytes.GetBytes(Set(text, exe, dll, value)));
            Disk.CopyMode(file, temp);
            Engine.CommitRename(temp, file);
            return had;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new InstallException($"{file} could not be changed: {e.Message}");
        }
    }
}
