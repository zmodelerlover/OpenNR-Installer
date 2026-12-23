// ReShade.ini and amd-nr.ini, edited in place: every byte nobody asked to change stays as it was.

using System.Text;

namespace AmdNr.Core;

public static partial class Engine
{
    // -- INI -----------------------------------------------------------------------------------
    // Preserve all unedited INI bytes, including comments and unrelated preferences.

    /// <summary>An ini's bytes as text to edit. A byte that is no UTF-8 (an accent in one saved as ANSI) becomes a lone
    /// surrogate, which <see cref="IniBytes"/> writes back as that byte; read plainly it came back as U+FFFD, for good.</summary>
    internal static string IniText(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(Encoding.Unicode.Preamble)) return Encoding.Unicode.GetString(bytes[2..]);
        if (System.Text.Unicode.Utf8.IsValid(bytes)) return Encoding.UTF8.GetString(bytes);
        var o = new StringBuilder();
        while (bytes.Length > 0)
        {
            var known = Rune.DecodeFromUtf8(bytes, out var rune, out var used) == System.Buffers.OperationStatus.Done;
            if (known) o.Append(rune.ToString());
            else foreach (var b in bytes[..used]) o.Append((char)(0xDC00 | b));
            bytes = bytes[used..];
        }
        return o.ToString();
    }

    internal static byte[] IniBytes(string text)
    {
        var o = new MemoryStream();
        Span<byte> utf8 = stackalloc byte[4];
        for (var rest = text.AsSpan(); rest.Length > 0;)
        {
            if (Rune.DecodeFromUtf16(rest, out var rune, out var used) == System.Buffers.OperationStatus.Done) o.Write(utf8[..rune.EncodeToUtf8(utf8)]);
            else o.WriteByte((byte)rest[0]);
            rest = rest[used..];
        }
        return o.ToArray();
    }

    internal static string ReadIni(string path) => IniText(File.ReadAllBytes(path));

    internal static void WriteIni(string path, string text) => Replace(path, IniBytes(text));

    /// <summary>A small file written whole beside the old one and renamed over it: cut off in the middle, or with the disk
    /// full, the old one is still there. Throws what System.IO does.</summary>
    public static void Replace(string path, byte[] bytes)
    {
        if (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly)) throw new UnauthorizedAccessException($"{path} is read-only");
        var temp = path + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            if (File.Exists(path)) Disk.CopyMode(path, temp);
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    public static string GetIni(string s, string section, string key)
    {
        var sec = string.Empty;
        foreach (var line in s.Split('\n'))
        {
            var t = Trim(line);
            if (t.Length > 1 && t[0] == '[' && t[^1] == ']')
            {
                sec = Lower(t[1..^1]);
            }
            else if (sec == Lower(section))
            {
                var eq = t.IndexOf('=');
                if (eq >= 0 && Lower(Trim(t[..eq])) == Lower(key)) return t[(eq + 1)..];
            }
        }
        return string.Empty;
    }

    public static string SetIni(string s, string section, string key, string value)
    {
        var nl = s.Contains("\r\n") ? "\r\n" : "\n";
        var outText = s;
        var sec = string.Empty;
        var start = 0;
        int? insert = null;
        var found = false;

        while (start < outText.Length)
        {
            var newline = outText.IndexOf('\n', start);
            var end = newline >= 0 ? newline + 1 : outText.Length;
            var t = Trim(outText[start..end]);

            if (t.Length > 1 && t[0] == '[' && t[^1] == ']')
            {
                if (found && sec == Lower(section))
                {
                    insert = start;
                    break;
                }
                sec = Lower(t[1..^1]);
                if (sec == Lower(section))
                {
                    found = true;
                    insert = end;
                }
            }
            else if (sec == Lower(section))
            {
                var eq = t.IndexOf('=');
                if (eq >= 0 && Lower(Trim(t[..eq])) == Lower(key))
                    return string.Concat(outText.AsSpan(0, start), $"{key}={value}{nl}", outText.AsSpan(end));
                insert = end;
            }
            start = end;
        }

        if (found)
        {
            var at = insert ?? outText.Length;
            var lead = at > 0 && outText[at - 1] != '\n' ? nl : string.Empty;
            return outText.Insert(at, $"{lead}{key}={value}{nl}");
        }

        if (outText.Length > 0 && !outText.EndsWith('\n')) outText += nl;
        return $"{outText}{nl}[{section}]{nl}{key}={value}{nl}";
    }

    public static string FreshIni() =>
    // Skin=-1 is the engine's own "automatic": derive skin structure from local structure.
    // Writing 1 switched that off before the panel was ever opened, which is the bug the
    // add-on shipped and fixed in v0.6.5; a fresh 32-bit install was putting it back.
        "[amd-nr]\r\n; x86 fresh-install overrides. All other values follow upstream defaults.\r\nScale=1.0\r\nColourStrength=0.25\r\nStructure=1\r\nSkin=-1\r\nPasses=1\r\n";

    private static string? DockIdIn(string chunk)
    {
        var at = chunk.IndexOf("DockId=0x", StringComparison.Ordinal);
        if (at < 0) return null;
        var rest = chunk[(at + "DockId=".Length)..];
        var end = rest.Length;
        for (var i = 2; i < rest.Length; i++)
        {
            if (!Uri.IsHexDigit(rest[i]))
            {
                end = i;
                break;
            }
        }
        return rest[..end];
    }

    /// <summary>The window titles the add-ons register with reshade::register_overlay. ImGui keys
    /// the saved layout by title, so docking under the wrong one leaves the real panel floating.</summary>
    public const string PanelTitle = "OpenNR";
    public const string PanelTitle32 = "OpenNR (32-bit)";

    /// <summary>Dock the panel once, on a fresh layout only. A saved layout is authoritative even
    /// when the user undocked the panel, so this never rebuilds or guesses a target.</summary>
    public static string FirstDock(string ini, uint width, uint height, string title = PanelTitle)
    {
        var windows = GetIni(ini, "OVERLAY", "Window");
        var panel = $"[Window][{title}]";
        if (windows.Contains(panel, StringComparison.Ordinal)) return ini;

        var dock = string.Empty;
        var home = windows.IndexOf("[Window][###home]", StringComparison.Ordinal);
        if (home >= 0)
        {
            var next = windows.IndexOf("[Window]", home + 1, StringComparison.Ordinal);
            var chunk = next >= 0 ? windows[home..next] : windows[home..];
            dock = DockIdIn(chunk) ?? string.Empty;
        }

        if (dock.Length == 0)
        {
            // Respect an existing layout without a docked Home. No destructive rebuild, no guessed target.
            if (windows.Length > 0 || GetIni(ini, "OVERLAY", "Docking").Length > 0) return ini;
            Require(width >= 320 && height >= 240, "Viewport size unavailable for fresh docking");

            var left = width * 35 / 100;
            var layout =
                $"[Docking][Data],DockSpace   ID=0xB0DF600F Pos=0,,0 Size={width},,{height} Split=X,  DockNode  ID=0x00000001 Parent=0xB0DF600F SizeRef={left},,{height},  DockNode  ID=0x00000002 Parent=0xB0DF600F SizeRef={width - left},,{height} CentralNode=1";
            ini = SetIni(ini, "OVERLAY", "Docking", layout);
            dock = "0x00000001";

            var tabs = new[] { "###home", "###addons", "###settings", "###statistics", "###log", "###about" };
            var builder = new StringBuilder(windows);
            for (var tab = 0; tab < tabs.Length; tab++)
            {
                if (builder.Length > 0) builder.Append(',');
                builder.Append($"[Window][{tabs[tab]}],Collapsed=0,DockId={dock},,{tab}");
            }
            windows = builder.ToString();
        }

        if (windows.Length > 0) windows += ",";
        windows += $"{panel},Collapsed=0,DockId={dock}";
        return SetIni(ini, "OVERLAY", "Window", windows);
    }
}
