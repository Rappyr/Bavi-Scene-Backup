using System;
using System.Collections.Generic;

namespace BaviSceneBackup
{
    /// <summary>
    /// Which backups of one file are kept. The others are deleted after each new backup (<see cref="BackupStore.Prune"/>).
    /// The owner's staggered plan (2026-12-01): a few recent ones, one from a day before, one from a week before.
    ///
    /// | Step | Keeps | Default |
    /// |---|---|---|
    /// | Recent | The newest N backups | 4 |
    /// | Daily | Then, for each of the N days before the oldest of those that has a backup: that day's last backup | 1 |
    /// | Weekly | Then, for each of the N weeks (Monday to Sunday) before the oldest of those that has a backup: that week's last backup | 1 |
    ///
    /// Each step looks only at backups older than what the step before kept, so the steps never pick the same backup
    /// and the kept ones reach back as far as the counts allow: 4 + 1 + 1 gives six backups, spread from now to a week
    /// or more ago. A day or a week with no backup does not use up a count: a scene left alone for a year keeps what it has.
    ///
    /// Days and weeks are those of the clock time written in each backup's name. Nothing here reads the current time,
    /// so the result depends only on the list, and pruning twice changes nothing.
    /// </summary>
    internal static class KeepRules
    {
        /// <param name="newestFirst">Every backup of one file, the newest first.</param>
        public static HashSet<BackupEntry> Keep(IReadOnlyList<BackupEntry> newestFirst, int recent, int daily, int weekly)
        {
            var keep = new HashSet<BackupEntry>();
            int n = newestFirst.Count;
            int i = 0;
            for (int most = Math.Max(1, recent); i < n && i < most; i++) keep.Add(newestFirst[i]);
            if (i >= n) return keep;

            // The oldest backup kept so far: a daily one must be of an earlier day, a weekly one of an earlier week.
            DateTime oldestDay = newestFirst[i - 1].Day;
            for (int days = 0; i < n && days < daily; i++)
            {
                DateTime day = newestFirst[i].Day;
                if (day >= oldestDay) continue;
                keep.Add(newestFirst[i]);
                oldestDay = day;
                days++;
            }

            DateTime oldestWeek = WeekStart(oldestDay);
            for (int weeks = 0; i < n && weeks < weekly; i++)
            {
                DateTime week = WeekStart(newestFirst[i].Day);
                if (week >= oldestWeek) continue;
                keep.Add(newestFirst[i]);
                oldestWeek = week;
                weeks++;
            }
            return keep;
        }

        /// <summary>The Monday of the day's week.</summary>
        public static DateTime WeekStart(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));
    }
}
