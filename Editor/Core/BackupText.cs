using System;
using System.Globalization;

namespace BaviSceneBackup
{
    /// <summary>
    /// How the window words a backup's time and size. Times are the clock time written in the backup's name, as the
    /// user's own date and time settings show them.
    ///
    /// | Asked | Reads |
    /// |---|---|
    /// | <see cref="When"/> | "Today 14:30", "Yesterday 18:12", "Mon 24 Nov 18:12" within the year, "24 Nov 2025 18:12" before |
    /// | <see cref="Age"/> | "just now", "12 min ago", "3 h ago", "2 days ago" |
    /// | <see cref="Size"/> | "512 B", "138 KB", "3.2 MB" |
    /// </summary>
    internal static class BackupText
    {
        public static string When(DateTimeOffset time, DateTimeOffset now) => When(time, now, CultureInfo.CurrentCulture);

        public static string When(DateTimeOffset time, DateTimeOffset now, CultureInfo culture)
        {
            DateTime clock = time.DateTime, today = now.DateTime.Date;
            string hour = clock.ToString("t", culture);
            if (clock.Date == today) return "Today " + hour;
            if (clock.Date == today.AddDays(-1)) return "Yesterday " + hour;
            if (clock.Year == today.Year) return clock.ToString("ddd d MMM", culture) + " " + hour;
            return clock.ToString("d MMM yyyy", culture) + " " + hour;
        }

        /// <summary>The same moment inside a sentence: "today at 14:30", "yesterday at 18:12", "on Mon 24 Nov at 18:12".</summary>
        public static string WhenInSentence(DateTimeOffset time, DateTimeOffset now) => WhenInSentence(time, now, CultureInfo.CurrentCulture);

        public static string WhenInSentence(DateTimeOffset time, DateTimeOffset now, CultureInfo culture)
        {
            DateTime clock = time.DateTime, today = now.DateTime.Date;
            string hour = clock.ToString("t", culture);
            if (clock.Date == today) return "today at " + hour;
            if (clock.Date == today.AddDays(-1)) return "yesterday at " + hour;
            if (clock.Year == today.Year) return "on " + clock.ToString("ddd d MMM", culture) + " at " + hour;
            return "on " + clock.ToString("d MMM yyyy", culture) + " at " + hour;
        }

        public static string Age(DateTimeOffset time, DateTimeOffset now)
        {
            TimeSpan age = now - time;
            if (age < TimeSpan.FromMinutes(1)) return "just now";
            if (age < TimeSpan.FromHours(1)) return (int)age.TotalMinutes + " min ago";
            if (age < TimeSpan.FromDays(1)) return (int)age.TotalHours + " h ago";
            int days = (int)age.TotalDays;
            return days == 1 ? "1 day ago" : days + " days ago";
        }

        public static string Size(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            return (bytes / (1024.0 * 1024 * 1024)).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
        }

        /// <summary>The kind as a row's badge; nothing for a plain copy of the saved file.</summary>
        public static string KindBadge(BackupKind kind)
        {
            switch (kind)
            {
                case BackupKind.Unsaved: return "unsaved";
                case BackupKind.BeforeRestore: return "before restore";
                default: return null;
            }
        }

        public static string KindTooltip(BackupKind kind)
        {
            switch (kind)
            {
                case BackupKind.Unsaved: return "The open scene as it was then, with changes that were not saved yet.";
                case BackupKind.BeforeRestore: return "The file as it was just before a backup was put back in its place.";
                default: return "A copy of the file as it was saved.";
            }
        }
    }
}
