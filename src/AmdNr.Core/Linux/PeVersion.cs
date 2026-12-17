// What a DLL says it is. FileVersionInfo reads a native DLL's version resource on Windows only (elsewhere it knows
// .NET assemblies and nothing else), and whose dxgi.dll is in the folder and which DLSS a game ships are read from it.

using System.Diagnostics;
using System.Text;

namespace AmdNr.Core;

public sealed record PeVersion(Version? File, string? Product, string? Description, string? ProductVersion)
{
    private static readonly PeVersion None = new(null, null, null, null);

    public static PeVersion Of(string path)
    {
        if (Host.Linux) return Read(path);
        var v = FileVersionInfo.GetVersionInfo(path);
        return new PeVersion(v.FileMajorPart == 0 && v.FileMinorPart == 0 ? null : new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart),
            v.ProductName, v.FileDescription, v.ProductVersion);
    }

    /// <summary>The version resource read off the file: the first RT_VERSION in the resource tree, its fixed numbers and
    /// the strings of its first language.</summary>
    internal static PeVersion Read(string path)
    {
        using var f = System.IO.File.OpenRead(path);
        try { return Parse(Resource(f)); }
        catch (Exception e) when (e is EndOfStreamException or ArgumentException or OverflowException or InstallException)
        {
            return None;
        }
    }

    private static byte[]? Resource(FileStream f)
    {
        byte[] At(long at, int length)
        {
            if (at < 0 || length is < 0 or > 1 << 20 || at + length > f.Length) throw new EndOfStreamException();
            var b = new byte[length];
            f.Position = at;
            f.ReadExactly(b);
            return b;
        }
        uint U32(long at) => BitConverter.ToUInt32(At(at, 4));
        ushort U16(long at) => BitConverter.ToUInt16(At(at, 2));

        var pe = U32(0x3c);
        if (U16(0) != 0x5a4d || U32(pe) != 0x4550) return null;
        var sections = U16(pe + 6);
        var optional = pe + 24L;
        var directory = optional + (U16(optional) == 0x20b ? 112 : 96) + 2 * 8;
        var rva = U32(directory);
        if (rva == 0) return null;
        long Offset(uint address)
        {
            for (var i = 0; i < Math.Min((int)sections, 96); i++)
            {
                var s = optional + U16(pe + 20) + i * 40L;
                var (size, va, rawSize, raw) = (U32(s + 8), U32(s + 12), U32(s + 16), U32(s + 20));
                if (address >= va && address < (ulong)va + Math.Max(size, rawSize)) return address - va + raw;
            }
            throw new EndOfStreamException();
        }
        var root = Offset(rva);
        // Type, then name, then language: a folder at each level, the last one holding the data's address and size.
        long? Child(long folder, uint? id)
        {
            int count = U16(folder + 12) + U16(folder + 14);
            for (var i = 0; i < Math.Min(count, 4096); i++)
                if (id is null || U32(folder + 16 + i * 8L) == id) return root + (U32(folder + 20 + i * 8L) & 0x7fffffff);
            return null;
        }
        if (Child(root, 16) is not { } type || Child(type, null) is not { } name || Child(name, null) is not { } data) return null;
        return At(Offset(U32(data)), (int)U32(data + 4));
    }

    private static PeVersion Parse(byte[]? b)
    {
        if (b is null || b.Length < 92) return None;
        Version? file = null;
        var strings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Each block: its length, its value's, whether that is text, its name, its value and its children, on 4 bytes.
        void Block(int at, int end, int depth)
        {
            while (at + 6 <= end && depth < 5)
            {
                int length = BitConverter.ToUInt16(b, at), value = BitConverter.ToUInt16(b, at + 2);
                if (length < 6 || at + length > b.Length) return;
                var (key, after) = Text(at + 6, at + length);
                var body = (after + 3) & ~3;
                if (depth == 0 && value >= 52 && body + 16 <= b.Length && BitConverter.ToUInt32(b, body) == 0xfeef04bd)
                {
                    uint high = BitConverter.ToUInt32(b, body + 8), low = BitConverter.ToUInt32(b, body + 12);
                    if (high != 0) file = new Version((int)(high >> 16), (int)(high & 0xffff), (int)(low >> 16));
                    Block(body + ((value + 3) & ~3), at + length, 1);
                }
                else if (depth == 3) { if (value > 0) strings.TryAdd(key, Text(body, at + length).Text); }
                else if (key != "VarFileInfo") Block(body, at + length, depth + 1);
                at = (at + length + 3) & ~3;
            }
        }
        (string Text, int After) Text(int at, int end)
        {
            var s = new StringBuilder();
            for (; at + 2 <= end; at += 2)
            {
                var c = (char)BitConverter.ToUInt16(b, at);
                if (c == 0) return (s.ToString(), at + 2);
                s.Append(c);
            }
            return (s.ToString(), at);
        }
        Block(0, b.Length, 0);
        return new PeVersion(file, strings.GetValueOrDefault("ProductName"), strings.GetValueOrDefault("FileDescription"),
            strings.GetValueOrDefault("ProductVersion"));
    }
}
