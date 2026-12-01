using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace BaviSceneBackup
{
    /// <summary>
    /// Runs <see cref="BackupJob"/>s off the main thread, one at a time, in the order given: hashing, compressing and
    /// flushing a scene takes long enough to feel in the editor, and a save of many prefabs must not wait for each of
    /// them. A job's content was read on the main thread, and a job uses no Unity call. Finished jobs wait for the main
    /// thread (<see cref="TryTake"/>).
    ///
    /// | Rule | Why |
    /// |---|---|
    /// | A file counts as in hand from <see cref="TryStart"/> until the main thread has taken its result | Until then the list of backups does not have it, and the timer would make a second backup of it |
    /// | The content waiting in memory is limited (<see cref="MostWaitingBytes"/>); a job over it is refused | A save of hundreds of large prefabs must not hold them all in memory. A refused file is backed up after the save, by the timer |
    /// </summary>
    internal static class BackupWorker
    {
        /// <summary>How much content may wait at once. The first job is always taken, whatever its size.</summary>
        internal static long MostWaitingBytes = 256L << 20;

        static readonly object Gate = new object();
        static readonly Queue<BackupJob> Waiting = new Queue<BackupJob>();
        static readonly ConcurrentQueue<BackupJob> Done = new ConcurrentQueue<BackupJob>();
        static readonly HashSet<string> InHand = new HashSet<string>();
        static Task _task;
        static bool _working;
        static long _waitingBytes;

        static string Key(BackupCategory category, string guid) => (int)category + ":" + guid;

        /// <summary>A job is waiting, running, or finished and not yet taken.</summary>
        public static bool Busy
        {
            get { lock (Gate) return InHand.Count > 0; }
        }

        /// <summary>A backup of this file is waiting, running, or finished and not yet taken.</summary>
        public static bool Has(BackupCategory category, string guid)
        {
            lock (Gate) return InHand.Contains(Key(category, guid));
        }

        /// <summary>Takes the job, or refuses it (false) when too much content waits already or the file is in hand.</summary>
        public static bool TryStart(BackupJob job)
        {
            long size = job.Bytes?.LongLength ?? 0;
            lock (Gate)
            {
                string key = Key(job.Category, job.Guid);
                if (InHand.Contains(key)) return false;
                if (Waiting.Count > 0 && _waitingBytes + size > MostWaitingBytes) return false;
                InHand.Add(key);
                Waiting.Enqueue(job);
                _waitingBytes += size;
                if (!_working)
                {
                    _working = true;
                    _task = Task.Run(Work);
                }
            }
            return true;
        }

        static void Work()
        {
            while (true)
            {
                BackupJob job;
                lock (Gate)
                {
                    if (Waiting.Count == 0) { _working = false; return; }
                    job = Waiting.Dequeue();
                    _waitingBytes -= job.Bytes?.LongLength ?? 0;
                }
                job.Run();   // catches everything itself
                Done.Enqueue(job);
            }
        }

        /// <summary>The next finished job, for the main thread. Its file is in hand no longer.</summary>
        public static bool TryTake(out BackupJob job)
        {
            if (!Done.TryDequeue(out job)) return false;
            lock (Gate) InHand.Remove(Key(job.Category, job.Guid));
            return true;
        }

        /// <summary>
        /// Waits for the jobs given so far, before the scripts are reloaded or the editor quits: a stopped thread would
        /// leave a work file (deleted by a later prune), never half a backup, but a finished backup is better.
        /// </summary>
        public static void Wait(int milliseconds)
        {
            Task task;
            lock (Gate) task = _task;
            try { task?.Wait(milliseconds); }
            catch (AggregateException) { }
        }
    }
}
