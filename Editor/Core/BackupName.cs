using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace BaviSceneBackup
{
    /// <summary>
    /// A backup's file name, which is all the package knows about it (there is no index file to lose or damage):
    ///
    ///     2026-12-01_14-30-05+0100_saved_1a2b3c4d5e6f.unity.gz
    ///
    /// | Part | Is |
    /// |---|---|
    /// | 2026-12-01_14-30-05 | The clock time it was made, as the user's clock showed it |
    /// | +0100 | That clock's offset from UTC, so the exact moment is known after a time zone or summer time change |
    /// | saved | The <see cref="BackupKind"/> |
    /// | 1a2b3c4d5e6f | The first 12 hex digits of the SHA-256 of the file's content (before compression) |
    /// | unity | The extension of the file it is a copy of |
    /// | .gz | gzip, so any archive tool opens it without the package |
    ///
    /// A name that does not match is not a backup: such a file is never listed, pruned or deleted.
    /// </summary>
    internal static class BackupName
    {
        public const int HashLength = 12;

        static readonly Regex Pattern = new Regex(
            @"^(\d{4})-(\d{2})-(\d{2})_(\d{2})-(\d{2})-(\d{2})([+-])(\d{2})(\d{2})_([a-z-]+)_([0-9a-f]{12})\.([A-Za-z0-9]+)\.gz$",
            RegexOptions.CultureInvariant);

        public static string KindWord(BackupKind kind)
        {
            switch (kind)
            {
                case BackupKind.Unsaved: return "unsaved";
                case BackupKind.BeforeRestore: return "before-restore";
                default: return "saved";
            }
        }

        public static bool TryKind(string word, out BackupKind kind)
        {
            switch (word)
            {
                case "saved": kind = BackupKind.Saved; return true;
                case "unsaved": kind = BackupKind.Unsaved; return true;
                case "before-restore": kind = BackupKind.BeforeRestore; return true;
                default: kind = BackupKind.Saved; return false;
            }
        }

        public static string Format(DateTimeOffset time, BackupKind kind, string hash, string extension)
        {
            TimeSpan offset = time.Offset;
            char sign = offset < TimeSpan.Zero ? '-' : '+';
            offset = offset.Duration();
            return string.Format(CultureInfo.InvariantCulture, "{0}{1}{2:00}{3:00}_{4}_{5}.{6}.gz",
                time.DateTime.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture), sign, offset.Hours, offset.Minutes,
                KindWord(kind), hash, extension);
        }

        public static bool TryParse(string fileName, out DateTimeOffset time, out BackupKind kind, out string hash, out string extension)
        {
            time = default;
            kind = BackupKind.Saved;
            hash = extension = null;
            if (string.IsNullOrEmpty(fileName)) return false;
            Match m = Pattern.Match(fileName);
            if (!m.Success || !TryKind(m.Groups[10].Value, out kind)) return false;
            try
            {
                var offset = new TimeSpan(Int(m, 8), Int(m, 9), 0);
                if (m.Groups[7].Value == "-") offset = offset.Negate();
                time = new DateTimeOffset(Int(m, 1), Int(m, 2), Int(m, 3), Int(m, 4), Int(m, 5), Int(m, 6), offset);
            }
            catch (ArgumentException) { return false; }   // 2026-13-45, or an offset past 14 hours: not one of ours
            hash = m.Groups[11].Value;
            extension = m.Groups[12].Value;
            return true;
        }

        static int Int(Match m, int group) => int.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);
    }
}
