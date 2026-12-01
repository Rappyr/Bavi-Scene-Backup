using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace BaviSceneBackup
{
    /// <summary>
    /// The backup folder (in a project: "SceneBackups" beside Assets, never inside it, so Unity imports none of it).
    ///
    ///     SceneBackups/
    ///       format.txt                 the store's format number (1)
    ///       README.txt                 what the files are and how to put one back by hand
    ///       .gitignore                 "*": backups are not for version control
    ///       Scenes/Main_0123…cdef/     one folder per scene, named by the file and its GUID
    ///         source.txt               the asset path it had when last backed up
    ///         2026-12-01_14-30-05+0100_saved_1a2b3c4d5e6f.unity.gz
    ///       Scenes/Untitled/           scenes never saved
    ///       Prefabs/Body_89ab…4567/
    ///
    /// | Rule | Why |
    /// |---|---|
    /// | No index: a folder's listing is the truth, a file's name says what it is | There is no single file whose damage loses every backup |
    /// | A backup is written beside its place as ".tmp", flushed to the disk, read back and compared, then renamed | A power cut leaves a whole backup or none, never half of one under a backup's name |
    /// | A backup, once written, is never rewritten: only deleted by the keep rules or by the user | |
    /// | A file whose name is not a backup's is never listed, pruned or deleted | The user's own files in the folder are theirs |
    /// | A store with a newer format number is not written to | A later version's layout is not guessed at |
    ///
    /// Nothing here uses Unity, and no method keeps state: a backup can be written on a worker thread.
    /// </summary>
    internal sealed class BackupStore
    {
        /// <summary>The format this version reads and writes. It is the first: there is no older one to read.</summary>
        public const int Format = 1;
        public const string UntitledFolder = "Untitled";
        const string FormatFile = "format.txt", SourceFile = "source.txt", ReadmeFile = "README.txt", IgnoreFile = ".gitignore";
        const string TempSuffix = ".tmp";
        /// <summary>No backup is written with less free room than this on the disk.</summary>
        const long LeastFreeBytes = 64L << 20;

        public readonly string Root;

        public BackupStore(string root) { Root = root; }

        public static string CategoryFolderName(BackupCategory category) => category == BackupCategory.Prefabs ? "Prefabs" : "Scenes";

        // ───────────────────────────────────────────────────────────── the root

        /// <summary>The number in format.txt; 0 when there is none yet; the current one when it cannot be read.</summary>
        public int ReadFormat()
        {
            string file = Path.Combine(Root, FormatFile);
            if (!File.Exists(file)) return 0;
            try
            {
                string text = File.ReadAllText(file).Trim();
                return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n > 0 ? n : Format;
            }
            catch (IOException) { return Format; }
            catch (UnauthorizedAccessException) { return Format; }
        }

        /// <summary>False when a newer version of the package made this store: it is then neither written to nor pruned.</summary>
        public bool CanWrite(out string why)
        {
            why = null;
            if (!Directory.Exists(Root)) return true;
            if (ReadFormat() <= Format) return true;
            why = "The backup folder was made by a newer version of Bavi Scene Backup. Update the package.";
            return false;
        }

        /// <summary>
        /// Whether a backup can be written now: the store is not a newer version's, and the disk has room. Asked before
        /// a scene is copied or a file is read for a backup, so a store that cannot take one costs no work.
        /// </summary>
        public bool Ready(out string why)
        {
            if (!CanWrite(out why)) return false;
            try
            {
                string folder = Root;
                while (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) folder = Path.GetDirectoryName(folder);
                if (!string.IsNullOrEmpty(folder)) RequireFreeRoom(folder, 0);
            }
            catch (IOException e) { why = e.Message; return false; }
            return true;
        }

        /// <summary>Makes the folder and its three small files where they are missing. Never rewrites one that is there.</summary>
        public void EnsureRoot()
        {
            Directory.CreateDirectory(Root);
            WriteIfMissing(Path.Combine(Root, FormatFile), Format.ToString(CultureInfo.InvariantCulture) + "\n");
            WriteIfMissing(Path.Combine(Root, IgnoreFile), "*\n");
            WriteIfMissing(Path.Combine(Root, ReadmeFile), Readme);
        }

        static void WriteIfMissing(string path, string text)
        {
            if (File.Exists(path)) return;
            try { File.WriteAllText(path, text, new UTF8Encoding(false)); }
            catch (IOException) { }                    // a note that could not be written stops no backup
            catch (UnauthorizedAccessException) { }
        }

        const string Readme =
            "Backups made by Bavi Scene Backup, a Unity editor package.\r\n" +
            "\r\n" +
            "Each folder is one scene or one prefab. Each .gz file in it is one backup:\r\n" +
            "\r\n" +
            "    2026-12-01_14-30-05+0100_saved_1a2b3c4d5e6f.unity.gz\r\n" +
            "\r\n" +
            "    2026-12-01_14-30-05+0100   when it was made (your clock, and its offset from UTC)\r\n" +
            "    saved                      a copy of the file on disk\r\n" +
            "    unsaved                    the open scene with changes that were not saved yet\r\n" +
            "    before-restore             the file as it was just before a backup was put back\r\n" +
            "    1a2b3c4d5e6f               a checksum of the content\r\n" +
            "\r\n" +
            "To put one back, use Tools > Bavi Scene Backup in Unity.\r\n" +
            "By hand, without the package: close Unity, extract the .gz (7-Zip, or Extract All in Windows 11),\r\n" +
            "and put the extracted file in place of the scene or prefab, under the same name.\r\n" +
            "\r\n" +
            "The package deletes old backups by its own rules. It never touches a file it did not make.\r\n" +
            "These are not version control and not a full project backup: only scenes and the prefabs you saved.\r\n" +
            "Deleting this whole folder is safe: the package starts again.\r\n";

        // ───────────────────────────────────────────────────────────── listing

        /// <summary>Every set in the store, in no order.</summary>
        public List<BackupSet> List()
        {
            var sets = new List<BackupSet>();
            foreach (BackupCategory category in new[] { BackupCategory.Scenes, BackupCategory.Prefabs })
            {
                string folder = Path.Combine(Root, CategoryFolderName(category));
                if (!Directory.Exists(folder)) continue;
                foreach (string dir in Directory.GetDirectories(folder))
                {
                    BackupSet set = LoadSet(dir, category);
                    if (set != null) sets.Add(set);
                }
            }
            return sets;
        }

        /// <summary>The set in <paramref name="folder"/>, or null when the folder's name is not a set's.</summary>
        public BackupSet LoadSet(string folder, BackupCategory category)
        {
            string name = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            string guid;
            if (name == UntitledFolder && category == BackupCategory.Scenes) guid = string.Empty;
            else
            {
                int at = name.LastIndexOf('_');
                if (at < 0 || name.Length - at - 1 != 32) return null;
                guid = name.Substring(at + 1).ToLowerInvariant();
                if (!IsHex(guid)) return null;
            }
            return new BackupSet
            {
                Folder = folder, Category = category, Guid = guid,
                SourcePath = ReadSource(folder), Entries = ListEntries(folder)
            };
        }

        public static List<BackupEntry> ListEntries(string folder)
        {
            var entries = new List<BackupEntry>();
            if (!Directory.Exists(folder)) return entries;
            foreach (string file in Directory.GetFiles(folder, "*.gz"))
            {
                if (!BackupName.TryParse(Path.GetFileName(file), out DateTimeOffset time, out BackupKind kind, out string hash, out string extension)) continue;
                long size;
                try { size = new FileInfo(file).Length; }
                catch (IOException) { continue; }
                entries.Add(new BackupEntry { FilePath = file, Time = time, Kind = kind, Hash = hash, Extension = extension, StoredBytes = size });
            }
            entries.Sort(NewestFirst);
            return entries;
        }

        static int NewestFirst(BackupEntry a, BackupEntry b)
        {
            int byTime = b.Time.CompareTo(a.Time);
            return byTime != 0 ? byTime : string.CompareOrdinal(b.FilePath, a.FilePath);
        }

        public BackupSet Find(BackupCategory category, string guid)
        {
            string folder = FindFolder(Path.Combine(Root, CategoryFolderName(category)), guid);
            return folder == null ? null : LoadSet(folder, category);
        }

        static string FindFolder(string categoryFolder, string guid)
        {
            if (!Directory.Exists(categoryFolder)) return null;
            if (guid.Length == 0)
            {
                string untitled = Path.Combine(categoryFolder, UntitledFolder);
                return Directory.Exists(untitled) ? untitled : null;
            }
            string[] found = Directory.GetDirectories(categoryFolder, "*_" + guid);
            return found.Length > 0 ? found[0] : null;
        }

        /// <summary>The file's set, made when it has none; its source path is brought up to date.</summary>
        public BackupSet FindOrCreate(BackupCategory category, string guid, string displayName, string sourcePath)
        {
            EnsureRoot();
            string categoryFolder = Path.Combine(Root, CategoryFolderName(category));
            Directory.CreateDirectory(categoryFolder);
            string folder = FindFolder(categoryFolder, guid)
                ?? Path.Combine(categoryFolder, guid.Length == 0 ? UntitledFolder : Sanitize(displayName) + "_" + guid);
            Directory.CreateDirectory(folder);
            if (!string.IsNullOrEmpty(sourcePath) && ReadSource(folder) != sourcePath)
            {
                try { File.WriteAllText(Path.Combine(folder, SourceFile), sourcePath + "\n", new UTF8Encoding(false)); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return LoadSet(folder, category);
        }

        static string ReadSource(string folder)
        {
            string file = Path.Combine(folder, SourceFile);
            try
            {
                if (!File.Exists(file)) return string.Empty;
                string[] lines = File.ReadAllLines(file);
                string path = lines.Length > 0 ? lines[0].Trim() : string.Empty;
                return path.IndexOf('\0') >= 0 ? string.Empty : path;   // a note cut short by a power cut
            }
            catch (IOException) { return string.Empty; }
            catch (UnauthorizedAccessException) { return string.Empty; }
        }

        /// <summary>A file's name as part of a folder's name: letters, digits and a few signs, 40 characters at most.</summary>
        public static string Sanitize(string name)
        {
            var text = new StringBuilder();
            foreach (char c in name ?? string.Empty)
            {
                if (text.Length >= 40) break;
                text.Append(char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '.' || c == '(' || c == ')' ? c : '_');
            }
            string result = text.ToString().Trim(' ', '.');
            return result.Length == 0 ? "File" : result;
        }

        static bool IsHex(string s)
        {
            foreach (char c in s)
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }

        // ───────────────────────────────────────────────────────────── writing and reading

        /// <summary>
        /// Writes one backup of <paramref name="bytes"/> into <paramref name="folder"/> and returns it. Throws
        /// <see cref="IOException"/> when the disk is nearly full or the written file does not read back as given;
        /// nothing under a backup's name is left behind then.
        /// </summary>
        public static BackupEntry Write(string folder, byte[] bytes, string fullHash, DateTimeOffset time, BackupKind kind, string extension)
        {
            Directory.CreateDirectory(folder);
            string hash = ContentHash.Short(fullHash);
            string final = Path.Combine(folder, BackupName.Format(time, kind, hash, extension));
            if (!File.Exists(final))
            {
                RequireFreeRoom(folder, bytes.LongLength);
                string temp = final + TempSuffix;
                try
                {
                    using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        using (var gzip = new GZipStream(file, CompressionLevel.Optimal, true)) gzip.Write(bytes, 0, bytes.Length);
                        file.Flush(true);   // onto the disk, not only into the system's cache: the point of a backup
                    }
                    if (HashOfStored(temp) != fullHash)
                        throw new IOException("The backup did not read back as it was written.");
                    File.Move(temp, final);
                }
                catch
                {
                    TryDelete(temp);
                    throw;
                }
            }
            return new BackupEntry
            {
                FilePath = final, Time = time, Kind = kind, Hash = hash, Extension = extension,
                StoredBytes = new FileInfo(final).Length
            };
        }

        /// <summary>
        /// The content of a backup. Throws <see cref="InvalidDataException"/> when the file no longer holds what its
        /// name says (it was damaged after it was written).
        /// </summary>
        public static byte[] Read(BackupEntry entry)
        {
            byte[] bytes;
            try { bytes = Decompress(entry.FilePath); }
            catch (InvalidDataException) { throw; }
            catch (IOException e) { throw new InvalidDataException("The backup file cannot be read: " + e.Message, e); }
            if (ContentHash.Short(ContentHash.Full(bytes)) != entry.Hash)
                throw new InvalidDataException("The backup file is damaged: its content does not match its checksum.");
            return bytes;
        }

        static byte[] Decompress(string path)
        {
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var gzip = new GZipStream(file, CompressionMode.Decompress))
            using (var memory = new MemoryStream())
            {
                gzip.CopyTo(memory);
                return memory.ToArray();
            }
        }

        /// <summary>The hash of a stored file's content, decompressed as it is read.</summary>
        static string HashOfStored(string path)
        {
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var gzip = new GZipStream(file, CompressionMode.Decompress))
                return ContentHash.Full(gzip);
        }

        static void RequireFreeRoom(string folder, long contentBytes)
        {
            long free;
            try { free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))).AvailableFreeSpace; }
            catch (Exception) { return; }   // a network path or a drive that does not say: the write itself will tell
            if (free < Math.Max(LeastFreeBytes, contentBytes * 2))
                throw new IOException("The disk is nearly full. No backup was made.");
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // ───────────────────────────────────────────────────────────── deleting

        /// <summary>
        /// Deletes the backups in <paramref name="folder"/> that <see cref="KeepRules"/> does not keep, and work files a
        /// stopped write left behind. Returns how many backups it deleted.
        /// </summary>
        /// <param name="justWritten">
        /// The backup this prune follows: never deleted by it, whatever its date says. When the clock ran ahead for a
        /// while and was set back, older backups are dated later than a new one, and the rules alone would delete the
        /// new one at once.
        /// </param>
        public static int Prune(string folder, int recent, int daily, int weekly, string justWritten = null)
        {
            List<BackupEntry> entries = ListEntries(folder);
            if (entries.Count == 0) return 0;
            HashSet<BackupEntry> keep = KeepRules.Keep(entries, recent, daily, weekly);
            int deleted = 0;
            foreach (BackupEntry entry in entries)
            {
                if (keep.Contains(entry) || entry.FilePath == justWritten) continue;
                try { File.Delete(entry.FilePath); deleted++; }
                catch (IOException) { }                    // in use (a virus scanner): the next prune takes it
                catch (UnauthorizedAccessException) { }
            }
            DeleteStaleTemps(folder);
            return deleted;
        }

        static void DeleteStaleTemps(string folder)
        {
            try
            {
                DateTime old = DateTime.UtcNow.AddMinutes(-10);
                foreach (string temp in Directory.GetFiles(folder, "*.gz" + TempSuffix))
                    if (File.GetLastWriteTimeUtc(temp) < old) TryDelete(temp);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>Deletes every backup of a set (the user's own choice), and its folder when nothing else is in it.</summary>
        public static void DeleteSet(BackupSet set)
        {
            foreach (BackupEntry entry in ListEntries(set.Folder)) TryDelete(entry.FilePath);
            try
            {
                foreach (string temp in Directory.GetFiles(set.Folder, "*.gz" + TempSuffix)) TryDelete(temp);
                TryDelete(Path.Combine(set.Folder, SourceFile));
                if (Directory.GetFileSystemEntries(set.Folder).Length == 0) Directory.Delete(set.Folder);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
