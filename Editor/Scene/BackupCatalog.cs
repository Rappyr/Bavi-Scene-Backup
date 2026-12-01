using System.Collections.Generic;
using System.IO;

namespace BaviSceneBackup
{
    /// <summary>
    /// The store's sets as last read from the disk, for the main thread: the timer asks it every two seconds whether a
    /// file is due, and the window lists from it. It is read again after anything that changes the folder
    /// (<see cref="Invalidate"/>): a restore, a delete, the window coming to the front. A finished backup puts its own
    /// set in (<see cref="Replace"/>). A file's set is found by its kind and GUID at once, however many sets there are
    /// (a project where every prefab was saved once has thousands).
    /// </summary>
    internal static class BackupCatalog
    {
        static List<BackupSet> _sets;
        static Dictionary<string, BackupSet> _byFile;
        static string _root;

        /// <summary>Goes up whenever the list changes: the window draws again.</summary>
        public static int Version { get; private set; }

        public static BackupStore Store => new BackupStore(BackupPaths.StoreRoot);

        static string Key(BackupCategory category, string guid) => (int)category + ":" + guid;

        public static IReadOnlyList<BackupSet> Sets
        {
            get
            {
                string root = BackupPaths.StoreRoot;
                if (_sets == null || _root != root)
                {
                    _root = root;
                    try { _sets = Directory.Exists(root) ? new BackupStore(root).List() : new List<BackupSet>(); }
                    catch (IOException) { _sets = new List<BackupSet>(); }
                    catch (System.UnauthorizedAccessException) { _sets = new List<BackupSet>(); }
                    _byFile = new Dictionary<string, BackupSet>(_sets.Count);
                    foreach (BackupSet set in _sets) _byFile[Key(set.Category, set.Guid)] = set;
                }
                return _sets;
            }
        }

        public static BackupSet Find(BackupCategory category, string guid)
        {
            IReadOnlyList<BackupSet> _ = Sets;   // read from the disk when needed
            return _byFile.TryGetValue(Key(category, guid), out BackupSet set) ? set : null;
        }

        /// <summary>Puts a set as a finished job read it in place of the one listed.</summary>
        public static void Replace(BackupSet fresh)
        {
            if (fresh == null) return;
            var sets = (List<BackupSet>)Sets;
            string key = Key(fresh.Category, fresh.Guid);
            if (_byFile.TryGetValue(key, out BackupSet old))
            {
                int at = sets.IndexOf(old);
                if (at >= 0) sets[at] = fresh; else sets.Add(fresh);
            }
            else sets.Add(fresh);
            _byFile[key] = fresh;
            Version++;
        }

        /// <summary>Something the window shows changed (a status, a damaged file) without the list changing.</summary>
        public static void Touch() => Version++;

        /// <summary>The folder changed: read it again at the next use.</summary>
        public static void Invalidate()
        {
            _sets = null;
            _byFile = null;
            Version++;
        }
    }
}
