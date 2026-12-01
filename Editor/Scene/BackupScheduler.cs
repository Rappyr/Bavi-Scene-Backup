using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BaviSceneBackup
{
    /// <summary>
    /// Decides when a file is backed up. It looks every two seconds, costs next to nothing while nothing is due, and
    /// gives the worker at most one backup per look.
    ///
    /// | A backup of a file is made when | And |
    /// |---|---|
    /// | It has none yet: a scene just opened, a prefab Unity is about to save for the first time | At once. Before that first save, the file as it still is on disk is copied |
    /// | Its newest backup is older than the interval (30 minutes) | Its content is not in its backups already |
    /// | The user presses Back Up Now | The same, without waiting for the interval |
    ///
    /// | What is copied | When |
    /// |---|---|
    /// | The open scene as it is, unsaved changes included (<see cref="SceneCopy"/>) | The scene has unsaved changes, "Unsaved changes" is on, it was not copied within the interval, and something happened in the editor since its last copy (<see cref="EditorActivity"/>) |
    /// | The file on disk | Otherwise, when it was written after its newest backup |
    ///
    /// A copy costs one save's time, also when it finds nothing new (then no backup is made of it). So an editor left
    /// open with unsaved changes while the user is away, or busy in another program, is not copied again: no input in
    /// Unity and no change reported by Unity means nothing to copy. Changes made in a short burst before leaving are
    /// activity since the last copy: they are copied at the next interval, whether the user is still there or not.
    ///
    /// Nothing is backed up while <see cref="BackupGuards.Blocked"/> gives a reason. Which files: scenes under Assets
    /// that are open or were backed up before, scenes never saved (their unsaved changes), and prefabs under Assets
    /// that Unity saved. A package's files and hidden helper scenes (NDM Framework's preview scene) are left alone.
    ///
    /// | When a backup cannot be made | The timer |
    /// |---|---|
    /// | The store cannot take one (a newer version's, a disk nearly full): found before any scene is copied or file read | Says so once, and asks again after 1, 2, 4 … 30 minutes |
    /// | One file's backup fails | Says so once, leaves that file for 1, 2, 4 … 30 minutes, and goes on with the others |
    /// | Three fail in a row | Treats it as the store's: everything waits |
    ///
    /// The timer does not run in batch mode or in an import worker: tests call <see cref="Tick"/> themselves.
    /// </summary>
    [InitializeOnLoad]
    internal static class BackupScheduler
    {
        const double TickSeconds = 2.0, SweepSeconds = 30.0, FirstRetrySeconds = 60.0, MostRetrySeconds = 1800.0, MostHandsBusySeconds = 60.0;
        const int MostSweptPerLook = 200;
        const string ComparedKey = "BaviSceneBackup.Compared", CopiedKey = "BaviSceneBackup.Copied", WarnedKey = "BaviSceneBackup.WarnedDamaged";

        sealed class Retry
        {
            public int Failures;   // in a row, for this file
            public double At;
        }

        static double _nextTick, _nextSweep, _retryAt, _handsBusySince = -1;
        static int _sweepAt, _failuresInARow, _activityAtLook;
        static bool _storeDown, _saidSoSinceTheLastBackup;
        // A file (category and GUID) whose last backup failed, and when it is tried again.
        static readonly Dictionary<string, Retry> Retries = new Dictionary<string, Retry>();
        // GUIDs whose file is compared whatever its write time says (a scene just opened, Back Up Now).
        static readonly HashSet<string> Forced = new HashSet<string>();
        // Asset paths Unity saved: looked at on the next tick, once they are written.
        static readonly List<string> PendingPaths = new List<string>();
        // GUID to the file's write time when it was last read for a backup: not read again until it is written again.
        static Dictionary<string, long> _compared;
        // An open scene (its GUID, or empty for one never saved) to when it was last copied: not copied again within the interval.
        static Dictionary<string, long> _copied;
        // The same scene to the editor's activity count at that copy: not copied again until something happened since.
        static readonly Dictionary<string, int> CopiedAtActivity = new Dictionary<string, int>();
        static readonly Dictionary<string, long> ReadWithoutBackups = new Dictionary<string, long>();
        static readonly Dictionary<string, long> InspectedAt = new Dictionary<string, long>();

        /// <summary>The seconds the retry waits count in: the editor's own clock (a test puts its own in).</summary>
        internal static Func<double> RealTime = () => EditorApplication.timeSinceStartup;

        /// <summary>True in an editor with a user; false in batch mode and import workers, where nothing runs by itself.</summary>
        public static bool Active { get; }

        /// <summary>Why nothing is backed up right now ("Play Mode"), or null.</summary>
        public static string Waiting { get; private set; }
        /// <summary>Why the last backup failed, or null once one worked again.</summary>
        public static string LastError { get; private set; }
        /// <summary>Why the open scene's unsaved changes were not copied at the last try (<see cref="SaveBlockers"/>), or null.</summary>
        public static string CopyObjection { get; private set; }
        /// <summary>Files found damaged on disk, by GUID.</summary>
        public static readonly Dictionary<string, DamagedFile> Damaged = new Dictionary<string, DamagedFile>();

        static BackupScheduler()
        {
            Active = !Application.isBatchMode && !AssetDatabase.IsAssetImportWorkerProcess();
            if (!Active) return;
            EditorActivity.Hook();
            EditorApplication.update += Update;
            EditorSceneManager.sceneOpened += (scene, mode) => Guarded(() => SceneOpened(scene));
            EditorSceneManager.sceneSaving += (scene, path) => Guarded(() => WillSave(path, DateTimeOffset.Now));
            EditorSceneManager.sceneSaved += scene => Guarded(() => SceneSaved(scene));
            AssemblyReloadEvents.beforeAssemblyReload += () => BackupWorker.Wait(10000);
            EditorApplication.quitting += () => BackupWorker.Wait(10000);
        }

        static void Update()
        {
            double t = EditorApplication.timeSinceStartup;
            if (t < _nextTick) return;
            _nextTick = t + TickSeconds;
            Guarded(() =>
            {
                // The count as it was before this look listened for input: a copy made in this look remembers that one.
                // Input heard in this very look may be a click Unity has not acted on yet; what it changes lands after
                // the copy, so the scene is copied once more an interval later.
                int before = EditorActivity.Serial;
                EditorActivity.Sample();
                Tick(DateTimeOffset.Now, false, before);
            });
        }

        /// <summary>
        /// Runs the package's part of one of Unity's events. Whatever goes wrong in it stays here: an exception thrown
        /// from a scene-saving handler would stop the handlers of other tools that come after it, and one thrown every
        /// two seconds would fill the Console. It counts as a failed backup: said once, then a wait.
        /// </summary>
        internal static void Guarded(Action action)
        {
            try { action(); }
            catch (Exception e) { StoreFailed(e.Message); }
        }

        // ───────────────────────────────────────────────────────────── what Unity tells us

        internal static void SceneOpened(Scene scene)
        {
            if (!IsUserScene(scene) || string.IsNullOrEmpty(scene.path)) return;
            string guid = AssetDatabase.AssetPathToGUID(scene.path);
            if (!string.IsNullOrEmpty(guid)) Forced.Add(guid);
            _nextTick = 0;
        }

        internal static void SceneSaved(Scene scene)
        {
            if (!BackupSettings.Enabled || SceneCopy.Copying) return;   // off, or the package's own copy and not the user's save
            if (BackupPaths.IsUserAsset(scene.path) && !PendingPaths.Contains(scene.path)) PendingPaths.Add(scene.path);
            _nextTick = 0;
        }

        /// <summary>
        /// Unity is about to write a scene or prefab. A file the package has no backup of yet is read now, as it still
        /// is on disk: if this save goes wrong, that copy is the only one. Only the read happens here, inside the
        /// user's save; the backup is made of it on the worker thread. The path is then looked at on the next tick,
        /// when the new file is written.
        /// </summary>
        internal static void WillSave(string assetPath, DateTimeOffset now)
        {
            if (!BackupSettings.Enabled || SceneCopy.Copying) return;
            BackupCategory? category = BackupPaths.CategoryOf(assetPath);
            if (category == null || !BackupPaths.IsUserAsset(assetPath)) return;
            if (category == BackupCategory.Prefabs && !BackupSettings.Prefabs) return;
            if (BackupGuards.SaveIsNotTheUsers()) return;

            string guid = AssetDatabase.AssetPathToGUID(assetPath);
            if (!string.IsNullOrEmpty(guid) && BackupCatalog.Find(category.Value, guid) == null && !BackupWorker.Has(category.Value, guid))
            {
                BackupJob job = FileJob(category.Value, guid, assetPath, null, now, false);
                // In an editor: to the worker. When it has too much waiting already (a save of hundreds of prefabs), this
                // one is let go; the timer backs the file up after the save.
                if (job != null) Run(job, !Active);
            }
            if (!PendingPaths.Contains(assetPath)) PendingPaths.Add(assetPath);
            _nextTick = 0;
        }

        // ───────────────────────────────────────────────────────────── the tick

        /// <summary>
        /// One look: takes in finished backups, and starts the next one that is due, if any.
        /// <paramref name="inline"/>: run it here and now (tests); otherwise on the worker thread.
        /// <paramref name="activityBefore"/>: the editor's activity count before this look listened for input; a copy
        /// made in this look remembers it. Not given: the count as it is now.
        /// </summary>
        internal static void Tick(DateTimeOffset now, bool inline, int? activityBefore = null)
        {
            _activityAtLook = activityBefore ?? EditorActivity.Serial;
            Drain();
            if (!BackupSettings.Enabled) { Waiting = null; return; }
            if (BackupWorker.Busy) return;
            string waiting = BackupGuards.Blocked();
            // A held mouse button or a field being typed in is the user in the middle of something: wait, but not for
            // longer than a minute (a search field left with the cursor in it must not stop the backups).
            if (waiting == BackupGuards.MouseHeld || waiting == BackupGuards.Typing)
            {
                if (_handsBusySince < 0) _handsBusySince = RealTime();
                if (RealTime() - _handsBusySince > MostHandsBusySeconds) waiting = null;
            }
            else _handsBusySince = -1;
            if (waiting != Waiting) { Waiting = waiting; BackupCatalog.Touch(); }
            if (waiting != null) return;
            if (RealTime() < _retryAt) return;
            _storeDown = false;
            BackupJob job = NextJob(now);
            if (job != null) Run(job, inline);
        }

        static void Run(BackupJob job, bool inline)
        {
            if (inline) { job.Run(); Finish(job); }
            else if (!BackupWorker.TryStart(job)) job.Bytes = null;
        }

        /// <summary>Takes in the backups the worker finished.</summary>
        internal static void Drain()
        {
            while (BackupWorker.TryTake(out BackupJob job)) Finish(job);
        }

        static BackupJob NextJob(DateTimeOffset now)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                BackupJob job = SceneJob(SceneManager.GetSceneAt(i), now, false);
                if (job != null) return job;
            }
            while (PendingPaths.Count > 0)
            {
                string path = PendingPaths[0];
                PendingPaths.RemoveAt(0);
                BackupJob job = AssetJob(path, now, false);
                if (job != null) return job;
            }
            // Every file backed up before, a few at a time: one written since its newest backup is due again
            // (a prefab saved ten minutes after its backup, then not touched; a scene that is closed now; a file
            // changed outside Unity).
            double t = RealTime();
            if (t < _nextSweep) return null;
            IReadOnlyList<BackupSet> sets = BackupCatalog.Sets;
            // A project where thousands of prefabs were saved at once (an upgrade) has thousands of these: some per
            // look, so no single look is felt.
            for (int looked = 0; _sweepAt < sets.Count; looked++)
            {
                if (looked >= MostSweptPerLook) return null;   // the next look goes on from here
                BackupSet set = sets[_sweepAt++];
                if (set.IsUntitled) continue;
                string path = AssetDatabase.GUIDToAssetPath(set.Guid);
                if (string.IsNullOrEmpty(path)) continue;
                InspectSource(set, path);
                BackupJob job = AssetJob(path, now, false);
                if (job != null) return job;
            }
            _sweepAt = 0;
            _nextSweep = t + SweepSeconds;
            return null;
        }

        /// <summary>A scene the package backs up: loaded, the user's own (under Assets, or never saved), not a hidden helper scene.</summary>
        internal static bool IsUserScene(Scene scene) =>
            scene.IsValid() && scene.isLoaded && !scene.isSubScene && !EditorSceneManager.IsPreviewScene(scene)
            && (string.IsNullOrEmpty(scene.path) || BackupPaths.IsUserAsset(scene.path));

        /// <summary>The newest backup not dated in the future (a clock set back must not stop the backups until it catches up).</summary>
        static BackupEntry Latest(BackupSet set, DateTimeOffset now)
        {
            if (set == null) return null;
            DateTimeOffset limit = now.AddMinutes(2);
            foreach (BackupEntry entry in set.Entries)
                if (entry.Time <= limit) return entry;
            return null;
        }

        /// <summary>The file has no backup yet, or its newest one is older than the interval.</summary>
        internal static bool Due(BackupSet set, DateTimeOffset now)
        {
            BackupEntry latest = Latest(set, now);
            return latest == null || now - latest.Time >= TimeSpan.FromMinutes(BackupSettings.IntervalMinutes);
        }

        static string Key(BackupCategory category, string guid) => (int)category + ":" + guid;

        /// <param name="rightNow">Back Up Now: do not wait for the interval, the copy's own interval or a retry.</param>
        static BackupJob SceneJob(Scene scene, DateTimeOffset now, bool rightNow)
        {
            if (!IsUserScene(scene)) return null;
            string path = scene.path;
            bool untitled = string.IsNullOrEmpty(path);
            string guid = untitled ? string.Empty : AssetDatabase.AssetPathToGUID(path);
            if (!untitled && string.IsNullOrEmpty(guid)) return null;
            if (!rightNow && WaitsForRetry(Key(BackupCategory.Scenes, guid))) return null;
            BackupSet set = BackupCatalog.Find(BackupCategory.Scenes, guid);
            if (!rightNow && !Due(set, now)) return null;

            // Not a second copy within the interval, and none at all while nothing happened in the editor since the last
            // one: an editor left open with unsaved changes is not copied again and again while the user is away.
            if (scene.isDirty && BackupSettings.UnsavedChanges && BackupGuards.BlockedForSceneCopy() == null
                && (rightNow || (!CopiedWithinInterval(guid, now) && ActivitySinceCopy(guid))))
            {
                if (!StoreReady()) return null;
                // A scene another tool would not let Unity save (a broken VRCFury component) is not saved into a backup
                // either: its file on disk is backed up instead, and it is asked again an interval later.
                string objection = SaveBlockers.For(scene);
                if (objection != CopyObjection) { CopyObjection = objection; BackupCatalog.Touch(); }
                if (objection != null)
                {
                    SetCopied(guid, now);
                    return untitled ? null : FileJob(BackupCategory.Scenes, guid, path, set, now, rightNow);
                }
                byte[] bytes = SceneCopy.Copy(scene, out string error);
                SetCopied(guid, now);
                // In a timed look: the count from before the look listened (see Update). For Back Up Now: the count now.
                CopiedAtActivity[guid] = rightNow ? EditorActivity.Serial : _activityAtLook;
                if (bytes == null)
                {
                    FileFailed(BackupCategory.Scenes, guid, untitled ? BackupStore.UntitledFolder : Path.GetFileName(path), error, true);
                    return null;
                }
                return NewJob(BackupCategory.Scenes, guid, path, bytes, now, BackupKind.Unsaved);
            }
            return untitled ? null : FileJob(BackupCategory.Scenes, guid, path, set, now, rightNow);
        }

        static BackupJob AssetJob(string assetPath, DateTimeOffset now, bool rightNow)
        {
            BackupCategory? category = BackupPaths.CategoryOf(assetPath);
            if (category == null || !BackupPaths.IsUserAsset(assetPath)) return null;
            if (category == BackupCategory.Prefabs && !BackupSettings.Prefabs) return null;
            string guid = AssetDatabase.AssetPathToGUID(assetPath);
            if (string.IsNullOrEmpty(guid)) return null;
            if (!rightNow && WaitsForRetry(Key(category.Value, guid))) return null;
            BackupSet set = BackupCatalog.Find(category.Value, guid);
            if (!rightNow && !Due(set, now)) return null;
            return FileJob(category.Value, guid, assetPath, set, now, rightNow);
        }

        /// <summary>A backup of the file on disk, or null when it was not written since its newest backup (or cannot be read this moment).</summary>
        static BackupJob FileJob(BackupCategory category, string guid, string assetPath, BackupSet set, DateTimeOffset now, bool rightNow)
        {
            string absolute = BackupPaths.Absolute(assetPath);
            byte[] bytes;
            try
            {
                if (!File.Exists(absolute)) return null;
                long written = File.GetLastWriteTimeUtc(absolute).Ticks;
                bool forced = Forced.Remove(guid) || rightNow;
                // A file with backups: remembered across script reloads. One without (its first backup found it damaged):
                // remembered only until then, so a file whose backups were deleted is read and backed up afresh.
                bool hasBackups = set != null && set.Entries.Count > 0;
                Dictionary<string, long> read = hasBackups ? Compared : ReadWithoutBackups;
                if (!forced)
                {
                    // Read at this write time already (found in its backups, or damaged): not again until it is written again.
                    if (read.TryGetValue(guid, out long seen) && seen == written) return null;
                    BackupEntry latest = Latest(set, now);
                    if (latest != null && written <= latest.Time.UtcTicks) return null;
                }
                if (!StoreReady()) return null;
                bytes = File.ReadAllBytes(absolute);
                if (hasBackups) SetCompared(guid, written); else ReadWithoutBackups[guid] = written;
            }
            catch (IOException) { return null; }                   // held by another program this moment: the next tick tries again
            catch (UnauthorizedAccessException) { return null; }
            return NewJob(category, guid, assetPath, bytes, now, BackupKind.Saved);
        }

        internal static BackupJob NewJob(BackupCategory category, string guid, string assetPath, byte[] bytes, DateTimeOffset now, BackupKind kind)
        {
            return new BackupJob
            {
                StoreRoot = BackupPaths.StoreRoot, Category = category, Guid = guid ?? string.Empty,
                DisplayName = string.IsNullOrEmpty(assetPath) ? BackupStore.UntitledFolder : Path.GetFileNameWithoutExtension(assetPath),
                SourcePath = assetPath ?? string.Empty, Extension = BackupPaths.ExtensionOf(category),
                Bytes = bytes, Time = now, Kind = kind,
                KeepRecent = BackupSettings.KeepRecent, KeepDaily = BackupSettings.KeepDaily, KeepWeekly = BackupSettings.KeepWeekly,
            };
        }

        // ───────────────────────────────────────────────────────────── results

        internal static void Finish(BackupJob job)
        {
            switch (job.Outcome)
            {
                case BackupOutcome.Written:
                case BackupOutcome.Unchanged:
                    BackupCatalog.Replace(job.Set);
                    Damaged.Remove(job.Guid);
                    ReadWithoutBackups.Remove(job.Guid);   // it has backups now
                    Worked(Key(job.Category, job.Guid));
                    break;
                case BackupOutcome.Damaged:
                    // A copy of the open scene that came out damaged made no backup: the scene is copied again at the next
                    // interval, with or without a sign of activity (its interval still holds, so not every two seconds).
                    if (job.Kind == BackupKind.Unsaved) CopiedAtActivity.Remove(job.Guid);
                    MarkDamaged(job.Category, job.Guid, job.SourcePath, job.Content);
                    break;
                case BackupOutcome.Failed:
                    ForgetCompared(job.Guid);   // it was read, not backed up: read it again at the next try
                    FileFailed(job.Category, job.Guid, string.IsNullOrEmpty(job.SourcePath) ? job.DisplayName : Path.GetFileName(job.SourcePath),
                        job.Error, job.Kind == BackupKind.Unsaved);
                    break;
            }
        }

        // ───────────────────────────────────────────────────────────── when a backup cannot be made

        /// <summary>The wait before the n-th try after n failures: 1, 2, 4 … minutes, 30 at most.</summary>
        internal static double RetryDelay(int failures) =>
            Math.Min(MostRetrySeconds, FirstRetrySeconds * Math.Pow(2, Math.Max(0, failures - 1)));

        static bool WaitsForRetry(string key) => Retries.TryGetValue(key, out Retry retry) && RealTime() < retry.At;

        /// <summary>When everything waits until (in <see cref="RealTime"/>), after the store could not take a backup.</summary>
        internal static double RetryAt => _retryAt;

        /// <summary>
        /// Asked right before a scene is copied or a file is read: can the store take a backup at all? When it cannot,
        /// nothing is copied or read, in this look or until the wait is over.
        /// </summary>
        static bool StoreReady()
        {
            if (_storeDown) return false;
            if (BackupCatalog.Store.Ready(out string why)) return true;
            _storeDown = true;
            StoreFailed(why);
            return false;
        }

        /// <summary>The store cannot take a backup (or the package's own code failed): said once, then everything waits, longer each time.</summary>
        static void StoreFailed(string error)
        {
            _failuresInARow++;
            _retryAt = RealTime() + RetryDelay(_failuresInARow);
            Say(null, error, !_saidSoSinceTheLastBackup);
            _saidSoSinceTheLastBackup = true;
        }

        /// <summary>
        /// One file's backup failed: that file waits, longer each time, and the others go on. Three failures in a row
        /// with no backup between them are taken as the store's, and everything waits.
        /// </summary>
        static void FileFailed(BackupCategory category, string guid, string name, string error, bool wasCopy)
        {
            string key = Key(category, guid);
            if (!Retries.TryGetValue(key, out Retry retry)) Retries[key] = retry = new Retry();
            retry.Failures++;
            retry.At = RealTime() + RetryDelay(retry.Failures);
            if (wasCopy) ForgetCopied(guid);   // the retry copies it again, whatever the interval says
            _failuresInARow++;
            if (_failuresInARow >= 3) _retryAt = RealTime() + RetryDelay(_failuresInARow - 2);
            Say(name, error, retry.Failures == 1);   // one line per file until its backup works again, not one per try
        }

        /// <summary>The window's foot shows the reason; the Console gets it only when <paramref name="log"/>.</summary>
        static void Say(string name, string error, bool log)
        {
            if (string.IsNullOrEmpty(error)) error = "The backup could not be written.";
            LastError = name == null ? error : name + ": " + error;
            BackupCatalog.Touch();
            if (log) Debug.LogWarning(MenuPaths.LogPrefix + "No backup was made. " + LastError);
        }

        /// <summary>A backup was written, or its content was found in the store: the store works.</summary>
        static void Worked(string key)
        {
            Retries.Remove(key);
            _failuresInARow = 0;
            _saidSoSinceTheLastBackup = false;
            if (LastError != null) { LastError = null; BackupCatalog.Touch(); }
        }

        // ───────────────────────────────────────────────────────────── damaged files

        static void MarkDamaged(BackupCategory category, string guid, string assetPath, ContentState state)
        {
            if (string.IsNullOrEmpty(guid)) return;
            Damaged[guid] = new DamagedFile { Category = category, Guid = guid, AssetPath = assetPath, State = state };
            BackupCatalog.Touch();
            // Once per file and editor session, also across script reloads.
            string warned = SessionState.GetString(WarnedKey, string.Empty);
            if (warned.Contains(guid)) return;
            SessionState.SetString(WarnedKey, warned + guid + ";");
            Debug.LogWarning(MenuPaths.LogPrefix + assetPath + " is damaged (" + ContentCheck.Words(state) +
                ") and was not backed up. Its backups are in " + MenuPaths.WindowMenu.Replace("/", " > ") + ".");
        }

        /// <summary>Looks at a backed-up file's first and last bytes, once each time it is written: is it damaged now?</summary>
        static void InspectSource(BackupSet set, string assetPath)
        {
            try
            {
                string absolute = BackupPaths.Absolute(assetPath);
                if (!File.Exists(absolute)) { Damaged.Remove(set.Guid); return; }
                long written = File.GetLastWriteTimeUtc(absolute).Ticks;
                if (InspectedAt.TryGetValue(set.Guid, out long seen) && seen == written) return;
                InspectedAt[set.Guid] = written;
                ContentState state = ContentCheck.InspectFile(absolute);
                if (state == ContentState.Good)
                {
                    if (Damaged.Remove(set.Guid)) BackupCatalog.Touch();
                }
                else MarkDamaged(set.Category, set.Guid, assetPath, state);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>A file was put back from a backup: it is damaged no longer, and is looked at afresh.</summary>
        internal static void Restored(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return;
            InspectedAt.Remove(guid);
            if (Damaged.Remove(guid)) BackupCatalog.Touch();
        }

        // ───────────────────────────────────────────────────────────── Back Up Now

        /// <summary>
        /// Why the window's Back Up Now cannot run, or the open scene cannot be copied, right now ("Prefab Mode"); null
        /// when it can. Not the mouse: a click holds it.
        /// </summary>
        public static string WaitingReason()
        {
            string blocked = BackupGuards.Blocked(false);
            if (blocked != null) return blocked;
            if (!BackupSettings.UnsavedChanges || !AnyUnsavedScene())
            {
                CopyObjection = null;   // nothing unsaved is left to object to
                return null;
            }
            return BackupGuards.BlockedForSceneCopy();
        }

        static bool AnyUnsavedScene()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (IsUserScene(scene) && scene.isDirty) return true;
            }
            return false;
        }

        /// <summary>
        /// Backs up every open scene now, without waiting for the interval. Returns what happened in a few words.
        /// A scene whose content is in its backups already gets no copy.
        /// </summary>
        public static string BackUpNow(DateTimeOffset now)
        {
            string blocked = WaitingReason();
            if (blocked != null) return "Waiting: " + blocked;
            BackupWorker.Wait(10000);
            Drain();
            _storeDown = false;
            int written = 0, failed = 0;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!IsUserScene(scene)) continue;
                BackupJob job = SceneJob(scene, now, true);
                if (job == null) { if (_storeDown) failed++; continue; }
                Run(job, true);
                if (job.Outcome == BackupOutcome.Written) written++;
                else if (job.Outcome == BackupOutcome.Failed) failed++;
            }
            if (failed > 0) return "Backup failed: " + LastError;
            if (written == 0 && CopyObjection != null) return "Unsaved changes not backed up: " + CopyObjection;
            return written == 0 ? "Nothing new to back up" : written == 1 ? "1 scene backed up" : written + " scenes backed up";
        }

        /// <summary>Backs up one listed file now (its row's menu). Returns what happened in a few words.</summary>
        public static string BackUpNow(BackupSet set, DateTimeOffset now)
        {
            string blocked = BackupGuards.Blocked(false);
            if (blocked != null) return "Waiting: " + blocked;
            BackupWorker.Wait(10000);
            Drain();
            _storeDown = false;
            string path = set.IsUntitled ? string.Empty : AssetDatabase.GUIDToAssetPath(set.Guid);
            BackupJob job = null;
            bool found = false;
            if (set.Category == BackupCategory.Scenes)
            {
                for (int i = 0; i < SceneManager.sceneCount && !found; i++)
                {
                    Scene scene = SceneManager.GetSceneAt(i);
                    if (!IsUserScene(scene) || (scene.path ?? string.Empty) != path) continue;
                    found = true;
                    if (scene.isDirty && BackupSettings.UnsavedChanges && BackupGuards.BlockedForSceneCopy() != null)
                        return "Waiting: " + BackupGuards.BlockedForSceneCopy();
                    job = SceneJob(scene, now, true);
                }
            }
            if (!found && !string.IsNullOrEmpty(path)) job = AssetJob(path, now, true);
            if (job == null) return _storeDown ? "Backup failed: " + LastError : "Nothing new to back up";
            Run(job, true);
            switch (job.Outcome)
            {
                case BackupOutcome.Written: return "Backed up";
                case BackupOutcome.Damaged: return "The file is damaged: not backed up";
                case BackupOutcome.Failed: return "Backup failed: " + LastError;
                default: return "Nothing new to back up";
            }
        }

        // ───────────────────────────────────────────────────────────── remembered across script reloads

        static Dictionary<string, long> Compared => _compared ??= Load(ComparedKey);
        static Dictionary<string, long> Copied => _copied ??= Load(CopiedKey);

        /// <summary>
        /// Kept in the editor session, so it outlasts a script reload (entering Play Mode, a compile): files are not all
        /// read again after each, and an unsaved scene is not copied again before its interval is over.
        /// </summary>
        static Dictionary<string, long> Load(string sessionKey)
        {
            var map = new Dictionary<string, long>();
            if (!Active) return map;
            foreach (string line in SessionState.GetString(sessionKey, string.Empty).Split('\n'))
            {
                int space = line.LastIndexOf(' ');
                if (space >= 0 && long.TryParse(line.Substring(space + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out long ticks))
                    map[line.Substring(0, space)] = ticks;
            }
            return map;
        }

        static void Store(string sessionKey, Dictionary<string, long> map)
        {
            if (!Active) return;
            var text = new StringBuilder();
            foreach (KeyValuePair<string, long> pair in map)
                text.Append(pair.Key).Append(' ').Append(pair.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
            SessionState.SetString(sessionKey, text.ToString());
        }

        static void SetCompared(string guid, long writtenTicks)
        {
            if (string.IsNullOrEmpty(guid)) return;
            if (Compared.Count > 2000) Compared.Clear();
            Compared[guid] = writtenTicks;
            Store(ComparedKey, Compared);
        }

        static void ForgetCompared(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return;
            ReadWithoutBackups.Remove(guid);
            if (Compared.Remove(guid)) Store(ComparedKey, Compared);
        }

        /// <summary>The scene was copied less than an interval ago (a copy that found nothing new makes no backup, so the newest backup's time does not say).</summary>
        static bool CopiedWithinInterval(string guid, DateTimeOffset now)
        {
            if (!Copied.TryGetValue(guid, out long last)) return false;
            long since = now.UtcTicks - last;
            return since >= 0 && since < TimeSpan.FromMinutes(BackupSettings.IntervalMinutes).Ticks;
        }

        static void SetCopied(string guid, DateTimeOffset now)
        {
            if (Copied.Count > 500) Copied.Clear();
            Copied[guid] = now.UtcTicks;
            Store(CopiedKey, Copied);
        }

        static void ForgetCopied(string guid)
        {
            CopiedAtActivity.Remove(guid);
            if (Copied.Remove(guid)) Store(CopiedKey, Copied);
        }

        /// <summary>
        /// Something happened in the editor since this scene was last copied (<see cref="EditorActivity"/>), or it was not
        /// copied since the scripts were loaded. False: the scene is as it was at its last copy, as far as can be told,
        /// and is not copied again.
        /// </summary>
        static bool ActivitySinceCopy(string guid) =>
            !CopiedAtActivity.TryGetValue(guid, out int serial) || serial != EditorActivity.Serial;

        // ───────────────────────────────────────────────────────────── for tests

        /// <summary>The next tick looks at every file backed up before, without waiting for the sweep's own time.</summary>
        internal static void SweepSoon()
        {
            _nextSweep = 0;
            _sweepAt = 0;
        }

        /// <summary>Forgets everything remembered between ticks.</summary>
        internal static void ResetForTests()
        {
            RealTime = () => EditorApplication.timeSinceStartup;
            _nextTick = _nextSweep = _retryAt = 0;
            _handsBusySince = -1;
            CopyObjection = null;
            _sweepAt = _failuresInARow = 0;
            _storeDown = _saidSoSinceTheLastBackup = false;
            Retries.Clear();
            Forced.Clear();
            PendingPaths.Clear();
            _compared = new Dictionary<string, long>();
            _copied = new Dictionary<string, long>();
            CopiedAtActivity.Clear();
            EditorActivity.ResetForTests();
            ReadWithoutBackups.Clear();
            InspectedAt.Clear();
            Damaged.Clear();
            Waiting = null;
            LastError = null;
        }
    }
}
