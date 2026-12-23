// Taking an install back through its own manifest: what it wrote goes, what it displaced comes back,
// and what somebody changed since stays, said. Work.Uninstall runs this for every route.

using System.Text;

namespace AmdNr.Core;

public static partial class Transaction
{
    /// <summary>Whether what is there is the beginning of what was there before the install and no more: an uninstall cut off as it
    /// put that back, in place up to 1.0.4. Nobody's, and the backup is still the original.</summary>
    private static bool IsHalfPutBack(string dir, Entry entry)
    {
        if (entry.Backup.Length == 0) return false;
        try
        {
            using var a = File.OpenRead(Path.Combine(dir, entry.Name));
            using var b = File.OpenRead(Path.Combine(dir, entry.Backup));
            if (a.Length >= b.Length) return false;
            byte[] one = new byte[1 << 16], other = new byte[1 << 16];
            for (int read; (read = a.ReadAtLeast(one, one.Length, throwOnEndOfStream: false)) > 0;)
                if (b.ReadAtLeast(other.AsSpan(0, read), read, throwOnEndOfStream: false) != read || !one.AsSpan(0, read).SequenceEqual(other.AsSpan(0, read))) return false;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Undo an install using its own manifest. Files the installer did not own are left
    /// alone, files changed afterwards are kept with a warning, and anything displaced at install
    /// time is put back from its backup. <paramref name="ours"/> is asked about a changed file, by
    /// name and current hash: when it says the file is this app's anyway, it goes too.
    /// <paramref name="theirs"/> is asked first, by name: a file it knows as the person's stays, and the record of it goes.
    /// <paramref name="unknown"/>, by name and hash: this app's, but no build it published, so that a copy of it stays.</summary>
    public static void Uninstall(string dir, Route route, bool removeConfigs, List<string> log,
        Func<string, string, bool>? ours = null, string? manifestName = null, Func<string, bool>? theirs = null, Func<string, string, bool>? unknown = null)
    {
        dir = Disk.Real(Engine.Absolute(dir));
        Engine.SafePath(dir);
        if (manifestName is null) MigrateLegacyManifest(dir, route);
        var manifestPath = Path.Combine(dir, manifestName ?? route.ManifestFileName());
        Engine.SafePath(manifestPath);
        Engine.Require(File.Exists(manifestPath), "No install manifest");

        var m = Manifest.Decode(Engine.Read(manifestPath));
        m.FileName = manifestName;
        var keep = new List<Entry>();
        var stamp = ((ulong)(DateTime.UtcNow - DateTime.UnixEpoch).Ticks * 100).ToString();

        foreach (var e in m.Entries)
        {
            var dst = Path.Combine(dir, e.Name);
            Engine.SafePath(dst);

            if (!e.Owned)
            {
                log.Add($"PRESERVED pre-existing identical file: {e.Name}");
                continue;
            }

            if (e.Previous.Length > 0 && File.Exists(dst) && Engine.HashFile(dst) == e.Previous) e.Hash = e.Previous;
            var backupPath = Path.Combine(dir, e.Backup);
            // A file moved out that is back under its name already: the original put back by hand, which
            // is done, or another file, which is the person's now. Either way nothing is written over it,
            // and keeping the entry for it would count the folder as installed for ever.
            if (e.Hash == Engine.Sha([]) && File.Exists(dst) && Engine.HashFile(dst) is var back && back != e.Hash)
            {
                Engine.SafePath(backupPath);
                if (back == e.BackupHash) TryDelete(backupPath);
                log.Add(back == e.BackupHash ? $"RESTORED: {e.Name}" : $"PRESERVED put back by hand: {e.Name}");
                continue;
            }
            // What the install displaced was this app's own too -- an older copy of a file under a
            // name only this project writes. There is nobody else's file to put back, and putting it
            // back left the folder counting as installed after the uninstall said it was done.
            var discard = e.Backup.Length > 0 && ours?.Invoke(e.Name, e.BackupHash) == true;
            var restore = e.Backup.Length > 0 && !discard;
            if (discard) Engine.SafePath(backupPath);
            void Discard()
            {
                if (unknown?.Invoke(e.Name, e.BackupHash) == true && File.Exists(backupPath)) log.Add(StaysIn(e));
                else TryDelete(backupPath);
            }
            if (restore)
            {
                Engine.SafePath(backupPath);
                // Put back already, by an uninstall cut off before it could rewrite this manifest --
                // the window closed, the power went. The backup is gone because it was used, and the
                // file there is the original: done, not a backup that has to be read.
                if (!File.Exists(backupPath) && File.Exists(dst) && Engine.HashFile(dst) == e.BackupHash)
                {
                    log.Add($"RESTORED: {e.Name}");
                    continue;
                }
                // Deleted or damaged since: nothing to put back, and stopping here failed every uninstall.
                if (!File.Exists(backupPath) || Engine.HashFile(backupPath) != e.BackupHash)
                {
                    log.Add($"WARNING {e.Name}: {NoBackup}");
                    restore = false;
                }
            }

            var exists = File.Exists(dst);
            if (exists)
            {
                var current = Engine.HashFile(dst);
                if (current != e.Hash)
                {
                    // The original is there already: the install never got to it, or it was put back by hand.
                    if (restore && current == e.BackupHash)
                    {
                        TryDelete(backupPath);
                        log.Add($"RESTORED: {e.Name}");
                        continue;
                    }
                    var halfway = restore && IsHalfPutBack(dir, e);
                    if (!halfway && theirs?.Invoke(e.Name) == true)
                    {
                        if (LeaveTo(dir, e, log) is { } same) TryDelete(same);
                        continue;
                    }
                    // A file that no longer hashes to what was written is somebody else's work now --
                    // unless it is under a name only this project uses, or a build this app pins.
                    // Keeping one of those was a folder that said installed for ever: Castle
                    // Crashers, with the pair replaced by hand. Configuration is the person's
                    // either way, and goes only when they say so.
                    var take = halfway || (e.Configuration ? removeConfigs : ours?.Invoke(e.Name, current) == true);
                    if (!take)
                    {
                        log.Add(e.Configuration
                            ? $"PRESERVED personal/default configuration: {e.Name}"
                            : $"WARNING modified after install; retained with backup: {e.Name}");
                        keep.Add(e.Clone());
                        continue;
                    }
                    if (!e.Configuration) log.Add($"CHANGED: {e.Name}");
                    if (!halfway && current != e.BackupHash && unknown?.Invoke(e.Name, current) == true) KeepCopy(dir, stamp, e.Name, current, log);
                }
            }
            else if (!restore)
            {
                if (discard) Discard();
                continue;
            }

            if (e.Configuration && e.Backup.Length == 0 && !removeConfigs)
            {
                log.Add($"PRESERVED personal/default configuration: {e.Name}");
                keep.Add(e.Clone());
                continue;
            }

            if (restore)
            {
                Engine.MakeParent(dst);
                MoveInto(backupPath, dst);
                log.Add($"RESTORED: {e.Name}");
            }
            else if (TryDelete(dst))
            {
                if (discard) Discard();
                log.Add($"REMOVED: {e.Name}");
            }
            else
            {
                // The file is still there, so the manifest goes on owning it. Dropping the entry
                // here was the whole bug: a DLL the running game still had open could not be
                // deleted, the log said REMOVED anyway, the entry went, and from then on every
                // uninstall found nothing to do while the add-on was still in the folder.
                log.Add($"WARNING {StillOpen}: {e.Name}. Close the game and uninstall again.");
                keep.Add(e.Clone());
            }
        }

        // What an install cut off had moved aside or was writing, before or after its record was done. Every file is back by
        // now, and each one it moved is this app's or has its copy in the backup.
        TryDelete(manifestPath + ".tmp");
        var backups = Path.Combine(dir, Engine.BackupDir);
        if (Directory.Exists(backups))
            foreach (var left in Directory.GetDirectories(backups).Where(d => Path.GetExtension(d) is ".rollback" or ".new")) DropAside(dir, left);

        m.Created = m.Created.Where(f => !PruneCreated(dir, f, log)).ToList();
        if (keep.Count == 0)
        {
            TryDelete(manifestPath);
        }
        else
        {
            m.Entries = keep;
            m.State = "installed";
            Manifest.WriteAtomic(dir, m);
        }
        log.Add("Uninstall complete; retained files/backups are listed above.");
    }

    /// <summary>A folder the install recorded as its own (<see cref="Manifest.Created"/>), taken when nothing but
    /// empty folders is in it; one with any file in it, at any depth, is somebody's now and stays whole. True when
    /// it is gone.</summary>
    private static bool PruneCreated(string dir, string folder, List<string> log)
    {
        Engine.Require(Engine.Creatable.Contains(folder), $"Refusing to remove an unmanaged folder: {folder}");
        var path = Path.Combine(dir, folder);
        Engine.SafePath(path);
        if (!Directory.Exists(path)) return true;
        try
        {
            if (Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Any()
                || new DirectoryInfo(path).EnumerateDirectories("*", SearchOption.AllDirectories)
                    .Any(d => d.Attributes.HasFlag(FileAttributes.ReparsePoint)))
            {
                log.Add($"PRESERVED {folder}\\: it holds files that are not this app's (scripts, plugins, settings).");
                return false;
            }
            Directory.Delete(path, recursive: true);
            log.Add($"REMOVED: {folder}\\");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Add($"WARNING could not remove {folder}\\: {e.Message}");
            return false;
        }
    }

    /// <summary>The words a caller can look for to tell "the game still has it open" apart from
    /// "somebody changed it": one is waited out, the other is a decision.</summary>
    public const string StillOpen = "still open, so it is still here";

    /// <summary>A backup that is gone or no longer hashes to what was saved: nothing is put back.</summary>
    internal const string NoBackup = "its backup is gone or damaged, so there was no original to put back";

    /// <summary>True when the file is gone, which includes it never having been there. A file that
    /// will not delete does not fail the whole uninstall -- the rest still comes out -- but it is
    /// never reported as removed either, and the caller keeps its manifest entry so the next
    /// uninstall can finish the job.</summary>
    private static bool TryDelete(string path)
    {
        try
        {
            Engine.Writable(path);
            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
