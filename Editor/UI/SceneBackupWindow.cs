using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BaviSceneBackup
{
    /// <summary>
    /// The window (Tools ▸ Bavi Scene Backup), top to bottom:
    ///
    ///     ┌ Automatic Backups       [ On ]                                   ┐  the master switch
    ///     │ ⚠ Lobby.unity is damaged (filled with zeros). Restore one of …   │  only while a file is damaged
    ///     ┌ ▸ Settings                                                       ┐  closed at first
    ///     ┌ Backups                                       [Scenes | Prefabs] ┐
    ///     │ ▾ Main.unity  open                                             ⋮ │  one heading per file
    ///     │     Today 14:30   unsaved                    138 KB [Restore…] ⋮ │  its backups, the newest first
    ///     │     Today 14:00                              137 KB [Restore…] ⋮ │
    ///     │ ▸ Lobby.unity                                       2 days ago ⋮ │  folded: when it was last backed up
    ///     └──────────────────────────────────────────────────────────────────┘
    ///     Last backup 12 min ago                               [Back Up Now]    the run bar, pinned
    ///
    /// | Rule | Why |
    /// |---|---|
    /// | The headings are worked out only when the backups, the open scenes, the project or the filter changed | Listing and looking at files on every pass of the GUI would be felt in a project with many scenes |
    /// | The rows are put together in the Layout pass only, and drawn from that list in every pass; which rows are in sight comes from the list's height at the last repaint | The same controls exist in every pass of a frame |
    /// | A dialog, a restore or a backup asked for by a click runs after the GUI pass | They change scenes and files; not in the middle of drawing |
    /// </summary>
    internal sealed class SceneBackupWindow : EditorWindow
    {
        sealed class Row
        {
            public BackupSet Set;
            public BackupEntry Entry;     // null: the file's heading
            public string Name, Where, Path;
            public bool Loaded, Missing, Damaged, NameIsShared;
        }

        const string SettingsOpenKey = "BaviSceneBackup.Window.SettingsOpen", CategoryKey = "BaviSceneBackup.Window.Category";
        const int SearchFrom = 9;
        static readonly GUIContent[] CategoryItems = { new GUIContent("Scenes"), new GUIContent("Prefabs") };

        /// <summary>The time the window words ages against (a capture sets a fixed one).</summary>
        internal static Func<DateTimeOffset> Clock = () => DateTimeOffset.Now;

        readonly List<Row> _headings = new List<Row>();
        readonly List<Row> _rows = new List<Row>();
        readonly Dictionary<string, bool> _open = new Dictionary<string, bool>();
        readonly List<string> _damagedLines = new List<string>();
        Vector2 _scroll;
        float _listHeight = 200f;
        string _search = string.Empty, _storeProblem, _flash;
        string _builtScenes, _builtSearch;
        int _category, _builtVersion = -1, _builtCategory = -1, _filesInCategory;
        bool _showSearch, _projectChanged = true;
        long _totalBytes;
        DateTimeOffset? _newest;
        double _flashUntil, _nextAgeRepaint, _lastFocusRead;

        [MenuItem(MenuPaths.WindowMenu)]
        public static void Open() => GetWindow<SceneBackupWindow>(false, MenuPaths.WindowTitle, true);

        void OnEnable()
        {
            titleContent = new GUIContent(MenuPaths.WindowTitle);
            minSize = new Vector2(380f, 260f);
            _category = Mathf.Clamp(EditorPrefs.GetInt(CategoryKey, 0), 0, 1);
            EditorApplication.projectChanged += ProjectChanged;
        }

        void OnDisable() => EditorApplication.projectChanged -= ProjectChanged;

        void ProjectChanged() => _projectChanged = true;   // a file renamed, moved or deleted: the headings' names

        void OnFocus()
        {
            // The folder may have been changed by hand. Not on every click into the window, though.
            if (EditorApplication.timeSinceStartup - _lastFocusRead < 5.0) return;
            _lastFocusRead = EditorApplication.timeSinceStartup;
            BackupCatalog.Invalidate();
        }

        void OnInspectorUpdate()
        {
            if (BackupCatalog.Version != _builtVersion || EditorApplication.timeSinceStartup >= _nextAgeRepaint) Repaint();
        }

        void Flash(string text)
        {
            _flash = text;
            _flashUntil = EditorApplication.timeSinceStartup + 5.0;
            Repaint();
        }

        // ───────────────────────────────────────────────────────────── the rows

        /// <summary>The GUIDs of the user's open scenes (empty for one never saved), and one line that changes when they do.</summary>
        static HashSet<string> OpenScenes(out string key)
        {
            var guids = new HashSet<string>();
            var text = new StringBuilder();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!BackupScheduler.IsUserScene(scene)) continue;
                string guid = string.IsNullOrEmpty(scene.path) ? string.Empty : AssetDatabase.AssetPathToGUID(scene.path);
                guids.Add(guid);
                text.Append(guid).Append('|');
            }
            key = text.ToString();
            return guids;
        }

        void BuildRows()
        {
            HashSet<string> open = OpenScenes(out string scenes);
            if (_projectChanged || BackupCatalog.Version != _builtVersion || scenes != _builtScenes || _category != _builtCategory || _search != _builtSearch)
                BuildHeadings(open, scenes);

            _rows.Clear();
            foreach (Row heading in _headings)
            {
                _rows.Add(heading);
                if (!IsOpen(heading)) continue;
                foreach (BackupEntry entry in heading.Set.Entries) _rows.Add(new Row { Set = heading.Set, Entry = entry });
            }
        }

        void BuildHeadings(HashSet<string> open, string scenes)
        {
            _projectChanged = false;
            _builtVersion = BackupCatalog.Version;
            _builtScenes = scenes;
            _builtCategory = _category;
            _builtSearch = _search;
            _headings.Clear();
            _damagedLines.Clear();
            _storeProblem = BackupCatalog.Store.CanWrite(out string why) ? null : why;

            _totalBytes = 0;
            _newest = null;
            var withBackups = new HashSet<string>();
            foreach (BackupSet set in BackupCatalog.Sets)
            {
                _totalBytes += set.StoredBytes;
                if (set.Entries.Count == 0) continue;
                if (_newest == null || set.Newest.Time > _newest.Value) _newest = set.Newest.Time;
                withBackups.Add(set.Guid);
                if ((int)set.Category == _category) _headings.Add(Heading(set, open));
            }
            foreach (DamagedFile damaged in BackupScheduler.Damaged.Values)
                _damagedLines.Add(Path.GetFileName(damaged.AssetPath) + " is damaged (" + ContentCheck.Words(damaged.State) + "). " +
                    (withBackups.Contains(damaged.Guid) ? "Restore one of its backups." : "It has no backup."));

            _filesInCategory = _headings.Count;
            _showSearch = _filesInCategory >= SearchFrom;
            if (_showSearch && _search.Length > 0)
                _headings.RemoveAll(h => h.Name.IndexOf(_search, StringComparison.OrdinalIgnoreCase) < 0);

            // Two files of one name are told apart by their folders; a name that is the only one needs none.
            var names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (Row heading in _headings) names[heading.Name] = names.TryGetValue(heading.Name, out int n) ? n + 1 : 1;
            foreach (Row heading in _headings) heading.NameIsShared = names[heading.Name] > 1;

            // The open scenes first, then the file backed up last.
            _headings.Sort((a, b) =>
            {
                if (a.Loaded != b.Loaded) return a.Loaded ? -1 : 1;
                int byTime = b.Set.Newest.Time.CompareTo(a.Set.Newest.Time);
                return byTime != 0 ? byTime : string.CompareOrdinal(a.Name, b.Name);
            });
        }

        static Row Heading(BackupSet set, HashSet<string> open)
        {
            var row = new Row { Set = set };
            if (set.IsUntitled)
            {
                row.Name = "Untitled Scenes";
                row.Where = row.Path = string.Empty;
                row.Loaded = open.Contains(string.Empty);
                return row;
            }
            string path = AssetDatabase.GUIDToAssetPath(set.Guid);
            bool exists = !string.IsNullOrEmpty(path) && File.Exists(BackupPaths.Absolute(path));
            if (!exists) path = set.SourcePath;
            row.Missing = !exists;
            row.Path = path ?? string.Empty;
            row.Name = string.IsNullOrEmpty(path) ? Path.GetFileName(set.Folder) : Path.GetFileName(path);
            row.Where = string.IsNullOrEmpty(path) ? string.Empty : (Path.GetDirectoryName(path) ?? string.Empty).Replace('\\', '/');
            row.Loaded = exists && set.Category == BackupCategory.Scenes && open.Contains(set.Guid);
            row.Damaged = exists && BackupScheduler.Damaged.ContainsKey(set.Guid);
            return row;
        }

        bool IsOpen(Row heading) =>
            _open.TryGetValue(heading.Set.Folder, out bool open) ? open : heading.Loaded || heading.Damaged;

        // ───────────────────────────────────────────────────────────── drawing

        void OnGUI()
        {
            DateTimeOffset now = Clock();
            if (Event.current.type == EventType.Layout) BuildRows();
            if (Event.current.type == EventType.Repaint) _nextAgeRepaint = EditorApplication.timeSinceStartup + 20.0;

            // The run bar first: its button's control id then does not depend on how many rows are in sight.
            float barHeight = BackupGui.RunBarHeight;
            DrawRunBar(new Rect(0f, position.height - barHeight, position.width, barHeight), now);

            GUILayout.BeginArea(new Rect(6f, 6f, position.width - 12f, position.height - barHeight - 10f));
            DrawMaster();
            GUILayout.Space(BackupGui.CardGap);
            foreach (string line in _damagedLines)
            {
                BackupGui.WarningStrip(line);
                GUILayout.Space(BackupGui.Gap);
            }
            DrawSettings();
            GUILayout.Space(BackupGui.CardGap);
            DrawBackups(now);
            GUILayout.EndArea();
        }

        void DrawMaster()
        {
            bool on = BackupSettings.Enabled;
            string status = _storeProblem ?? (on ? null : "Off: no automatic backups");
            var label = new GUIContent("Automatic Backups",
                "Backs up scenes, and the prefabs you save, by itself. Off: only Back Up Now makes a backup. Restore works either way.");
            bool now = BackupGui.MasterSwitchBar(on, label, status, _storeProblem != null ? StatusKind.Warning : StatusKind.Waiting);
            if (now != on) BackupSettings.Enabled = now;
        }

        static string Unit(int n, string one, string many) => n == 1 ? one : many;

        void DrawSettings()
        {
            bool open = EditorPrefs.GetBool(SettingsOpenKey, false);
            bool now = BackupGui.BeginCard(open, "Settings", true, out _);
            if (now != open)
            {
                // The body is drawn as the Layout pass had it; the next pass shows the new state.
                EditorPrefs.SetBool(SettingsOpenKey, now);
                Repaint();
            }
            if (open)
            {
                BackupGui.BeginBody();
                int interval = BackupGui.NumberRow(new GUIContent("Back up every",
                    "The least time between two backups of one file. A file is backed up only when it changed."), BackupSettings.IntervalMinutes, "min");
                if (interval != BackupSettings.IntervalMinutes) BackupSettings.IntervalMinutes = interval;

                BackupGui.BeginFixedBox(new GUIContent("Backups kept per file",
                    "Each scene and each prefab keeps its own. Older backups are deleted after a new one is made."));
                int recent = BackupGui.NumberRow(new GUIContent("Recent",
                    "The newest backups of the file. A lower number takes effect at the file's next backup."),
                    BackupSettings.KeepRecent, Unit(BackupSettings.KeepRecent, "backup", "backups"));
                if (recent != BackupSettings.KeepRecent) BackupSettings.KeepRecent = recent;

                int daily = BackupGui.NumberRow(new GUIContent("Daily",
                    "Also kept: the last backup of each earlier day, for this many days."),
                    BackupSettings.KeepDaily, Unit(BackupSettings.KeepDaily, "day", "days"));
                if (daily != BackupSettings.KeepDaily) BackupSettings.KeepDaily = daily;

                int weekly = BackupGui.NumberRow(new GUIContent("Weekly",
                    "Also kept: the last backup of each earlier week, for this many weeks."),
                    BackupSettings.KeepWeekly, Unit(BackupSettings.KeepWeekly, "week", "weeks"));
                if (weekly != BackupSettings.KeepWeekly) BackupSettings.KeepWeekly = weekly;
                BackupGui.EndBox();

                bool unsaved = BackupGui.SwitchRow(new GUIContent("Unsaved changes",
                    "A timed backup copies the open scene as it is, with unsaved changes. The scene's own file is not saved."), BackupSettings.UnsavedChanges);
                if (unsaved != BackupSettings.UnsavedChanges) BackupSettings.UnsavedChanges = unsaved;

                bool prefabs = BackupGui.SwitchRow(new GUIContent("Prefabs",
                    "A prefab gets backups when Unity saves it: Prefab Mode, Apply Overrides, Save Project."), BackupSettings.Prefabs);
                if (prefabs != BackupSettings.Prefabs) BackupSettings.Prefabs = prefabs;

                BackupGui.LabelRow(new GUIContent("Folder", "Where the backups are: in the project folder, beside Assets."), out Rect control);
                float buttonWidth = BackupGui.Fit(EditorStyles.miniButton, "Open", 16f);
                var button = new Rect(control.xMax - buttonWidth, control.y, buttonWidth, control.height);
                if (GUI.Button(BackupGui.Middle(button, 18f), new GUIContent("Open", "Shows the backup folder in the file manager."), EditorStyles.miniButton))
                {
                    BackupCatalog.Store.EnsureRoot();
                    EditorUtility.RevealInFinder(BackupPaths.StoreRoot);
                }
                Rect text = Rect.MinMaxRect(control.x, control.y, button.x - BackupGui.Gap, control.yMax);
                float nameWidth = Mathf.Min(BackupGui.Fit(BackupGui.RowNameStyle, BackupPaths.StoreFolderName, 2f), text.width);
                GUI.Label(BackupGui.Middle(new Rect(text.x, text.y, nameWidth, text.height), BackupGui.LineHeight),
                    new GUIContent(BackupPaths.StoreFolderName, BackupPaths.StoreRoot), BackupGui.RowNameStyle);
                // The size only where it fits whole: a number cut short reads as another number.
                string size = BackupText.Size(_totalBytes);
                Rect sizeRect = Rect.MinMaxRect(text.x + nameWidth + BackupGui.Gap, text.y, text.xMax, text.yMax);
                if (sizeRect.width >= BackupGui.Fit(BackupGui.DimMiniStyle, size, 2f))
                    GUI.Label(BackupGui.Middle(sizeRect, BackupGui.LineHeight),
                        new GUIContent(size, "The size of every backup together, compressed."), BackupGui.DimMiniStyle);
                BackupGui.EndBody();
            }
            BackupGui.EndCard();
        }

        void DrawBackups(DateTimeOffset now)
        {
            BackupGui.BeginCard(true, "Backups", false, out Rect headerRest, GUILayout.ExpandHeight(true));
            float segments = Mathf.Min(BackupGui.SegmentsWidth(CategoryItems), headerRest.width);
            int category = BackupGui.Segments(new Rect(headerRest.xMax - segments, headerRest.y, segments, headerRest.height), _category, CategoryItems);
            if (category != _category)
            {
                _category = category;
                EditorPrefs.SetInt(CategoryKey, category);
                _scroll = Vector2.zero;
                Repaint();
            }

            if (_showSearch)
            {
                Rect searchRow = GUILayoutUtility.GetRect(0f, 22f, GUILayout.ExpandWidth(true));
                string search = EditorGUI.TextField(BackupGui.Middle(new Rect(searchRow.x + 4f, searchRow.y, searchRow.width - 8f, searchRow.height), 18f),
                    _search, EditorStyles.toolbarSearchField);
                if (search != _search) { _search = search; Repaint(); }
            }

            Rect list = GUILayoutUtility.GetRect(0f, 44f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (Event.current.type == EventType.Repaint)
            {
                _listHeight = list.height;
                EditorGUI.DrawRect(list, BackupGui.ListFill);
                EditorGUI.DrawRect(new Rect(list.x, list.y, list.width, 1f), BackupGui.ListBorder);
            }
            DrawList(list, now);
            BackupGui.EndCard();
        }

        string EmptyLine()
        {
            if (_filesInCategory > 0) return "No file matches the search.";
            if (_category == (int)BackupCategory.Prefabs)
                return BackupSettings.Prefabs ? "No backups yet. A prefab is backed up when Unity saves it." : "Prefabs is off in Settings.";
            return "No backups yet. A scene is backed up when it is opened.";
        }

        void DrawList(Rect list, DateTimeOffset now)
        {
            const float h = BackupGui.RowHeight;
            if (_rows.Count == 0)
            {
                BackupGui.FittedLabel(new Rect(list.x, list.y + 2f, list.width, 22f), EmptyLine(), BackupGui.ListNoteStyle);
                return;
            }
            float content = _rows.Count * h;
            bool scrolls = content > _listHeight;
            var view = new Rect(0f, 0f, list.width - (scrolls ? GUI.skin.verticalScrollbar.fixedWidth : 0f), content);
            _scroll = GUI.BeginScrollView(list, _scroll, view, false, false, GUIStyle.none, GUI.skin.verticalScrollbar);
            int first = Mathf.Clamp(Mathf.FloorToInt(_scroll.y / h), 0, _rows.Count - 1);
            int last = Mathf.Clamp(Mathf.CeilToInt((_scroll.y + _listHeight) / h), first, _rows.Count - 1);
            for (int i = first; i <= last; i++)
            {
                var r = new Rect(0f, i * h, view.width, h);
                if (_rows[i].Entry == null) DrawHeading(r, _rows[i], now);
                else DrawEntry(r, _rows[i], now);
            }
            GUI.EndScrollView();
        }

        void DrawHeading(Rect r, Row row, DateTimeOffset now)
        {
            bool open = IsOpen(row);
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(r, BackupGui.CaptionFill);
                EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 1f), BackupGui.HeadingRule);
            }
            var menu = new Rect(r.xMax - BackupGui.MenuWidth - 2f, r.y, BackupGui.MenuWidth, r.height);
            if (BackupGui.MenuButton(menu, "More actions for this file")) ShowSetMenu(row);

            Event e = Event.current;
            Rect hit = Rect.MinMaxRect(r.x, r.y, menu.x, r.yMax);
            if (e.type == EventType.MouseDown && e.button == 0 && hit.Contains(e.mousePosition))
            {
                _open[row.Set.Folder] = !open;   // the next Layout pass puts the rows together again
                e.Use();
                Repaint();
            }
            var arrow = new Rect(r.x + 4f, r.y, 12f, r.height);
            if (e.type == EventType.Repaint)
                EditorStyles.foldout.Draw(BackupGui.Middle(arrow, BackupGui.LineHeight), GUIContent.none, false, false, open, false);

            float x = arrow.xMax + 2f, right = menu.x - 4f;

            // At the right: a state in a word, or when a folded file was last backed up.
            string state = null, stateTip = null;
            GUIStyle stateStyle = BackupGui.DimMiniRightStyle;
            if (row.Damaged)
            {
                state = "damaged";
                stateTip = "The file on disk is damaged. It is not backed up while it is. Restore one of its backups.";
                stateStyle = BackupGui.Tinted(BackupGui.DimMiniRightStyle, BackupGui.WarningText);
            }
            else if (row.Missing)
            {
                state = "missing";
                stateTip = "The file is not in the project now. Restore writes it at its old path, with the GUID it had.";
            }
            else if (!open)
            {
                int n = row.Set.Entries.Count;
                state = BackupText.Age(row.Set.Newest.Time, now);
                stateTip = (n == 1 ? "1 backup" : n + " backups") + ". The newest was made " + BackupText.WhenInSentence(row.Set.Newest.Time, now) + ".";
            }
            float nameWidth = BackupGui.Fit(BackupGui.RowNameBoldStyle, row.Name, 2f);
            if (state != null)
            {
                float stateWidth = Mathf.Min(BackupGui.Fit(stateStyle, state, 4f), Mathf.Max(0f, right - x - Mathf.Min(nameWidth, 120f) - 8f));
                if (stateWidth >= 30f)
                {
                    BackupGui.FittedLabel(BackupGui.Middle(new Rect(right - stateWidth, r.y, stateWidth, r.height), BackupGui.LineHeight), state, stateStyle, stateTip);
                    right -= stateWidth + 8f;
                }
            }

            nameWidth = Mathf.Min(nameWidth, Mathf.Max(0f, right - x));
            BackupGui.FittedLabel(BackupGui.Middle(new Rect(x, r.y, nameWidth, r.height), BackupGui.LineHeight), row.Name, BackupGui.RowNameBoldStyle,
                string.IsNullOrEmpty(row.Path) ? null : row.Path);
            x += nameWidth + 6f;
            if (row.Loaded)
            {
                float badge = BackupGui.BadgeWidth("open");
                if (right - x >= badge)
                {
                    BackupGui.Badge(new Rect(x, r.y, badge, r.height), "open", "This scene is open now.", BackupGui.DimText);
                    x += badge + 6f;
                }
            }
            if (row.NameIsShared && !string.IsNullOrEmpty(row.Where) && right - x >= 40f)
                BackupGui.FittedLabel(BackupGui.Middle(Rect.MinMaxRect(x, r.y, right, r.yMax), BackupGui.LineHeight), row.Where, BackupGui.DimMiniStyle);
        }

        void DrawEntry(Rect r, Row row, DateTimeOffset now)
        {
            BackupGui.Fill(new Rect(r.x, r.yMax - 1f, r.width, 1f), BackupGui.RowSeparator);
            BackupEntry entry = row.Entry;
            var menu = new Rect(r.xMax - BackupGui.MenuWidth - 2f, r.y, BackupGui.MenuWidth, r.height);
            if (BackupGui.MenuButton(menu, "More actions for this backup")) ShowEntryMenu(row);

            float buttonWidth = BackupGui.Fit(EditorStyles.miniButton, "Restore…", 14f);
            var button = new Rect(menu.x - 4f - buttonWidth, r.y, buttonWidth, r.height);
            if (GUI.Button(BackupGui.Middle(button, 18f),
                    new GUIContent("Restore…", "Puts this backup in the file's place. The file as it is now is backed up first."), EditorStyles.miniButton))
                EditorApplication.delayCall += () => AskRestore(row.Set, entry);   // a dialog, after this GUI pass

            float right = button.x - 6f;
            if (r.width >= 400f)
            {
                var size = new Rect(right - 56f, r.y, 56f, r.height);
                GUI.Label(BackupGui.Middle(size, BackupGui.LineHeight),
                    new GUIContent(BackupText.Size(entry.StoredBytes), "The backup's size on disk, compressed."), BackupGui.DimMiniRightStyle);
                right = size.x - 4f;
            }

            float x = r.x + 20f;
            string when = BackupText.When(entry.Time, now);
            float whenWidth = Mathf.Min(BackupGui.Fit(BackupGui.RowNameStyle, when, 2f), Mathf.Max(0f, right - x));
            GUI.Label(BackupGui.Middle(new Rect(x, r.y, whenWidth, r.height), BackupGui.LineHeight),
                new GUIContent(when, entry.Time.DateTime.ToString("F")), BackupGui.RowNameStyle);
            x += whenWidth + 6f;

            string badge = BackupText.KindBadge(entry.Kind);
            if (badge != null && right - x >= BackupGui.BadgeWidth(badge))
                BackupGui.Badge(new Rect(x, r.y, BackupGui.BadgeWidth(badge), r.height), badge, BackupText.KindTooltip(entry.Kind), BackupGui.DimText);
        }

        void DrawRunBar(Rect bar, DateTimeOffset now)
        {
            string waiting = BackupScheduler.WaitingReason();
            string status;
            StatusKind kind = StatusKind.Waiting;
            if (_flash != null && EditorApplication.timeSinceStartup < _flashUntil) { status = _flash; kind = StatusKind.Done; }
            else if (BackupScheduler.LastError != null) { status = "Last backup failed: " + BackupScheduler.LastError; kind = StatusKind.Error; }
            else if (waiting != null) status = "Waiting: " + waiting;
            else if (BackupScheduler.CopyObjection != null) { status = "Unsaved changes not backed up: " + BackupScheduler.CopyObjection; kind = StatusKind.Warning; }
            // Nothing where the list says it already: no backups yet, or the switch above is off.
            else if (!BackupSettings.Enabled || _newest == null) status = string.Empty;
            else status = "Last backup " + BackupText.Age(_newest.Value, now);

            var button = new GUIContent("Back Up Now", waiting != null ? "Not now: " + waiting + "."
                : "Backs up every open scene now, without waiting for the interval.");
            if (BackupGui.RunBar(bar, button, waiting == null, status, kind))
                EditorApplication.delayCall += () => Flash(BackupScheduler.BackUpNow(DateTimeOffset.Now));   // saves a copy: not inside a GUI pass
        }

        // ───────────────────────────────────────────────────────────── actions

        static string RevealLabel =>
            Application.platform == RuntimePlatform.OSXEditor ? "Reveal in Finder"
            : Application.platform == RuntimePlatform.WindowsEditor ? "Show in Explorer" : "Open Containing Folder";

        void ShowSetMenu(Row row)
        {
            BackupSet set = row.Set;
            var menu = new GenericMenu();
            bool canBackUp = !row.Missing && (!set.IsUntitled || row.Loaded);
            if (canBackUp) menu.AddItem(new GUIContent("Back Up Now"), false, () => Flash(BackupScheduler.BackUpNow(set, DateTimeOffset.Now)));
            else menu.AddDisabledItem(new GUIContent("Back Up Now"));
            menu.AddItem(new GUIContent(RevealLabel), false, () => EditorUtility.RevealInFinder(set.Folder));
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("Delete Backups…"), false, () =>
            {
                int n = set.Entries.Count;
                string what = n == 1 ? "the backup" : "all " + n + " backups";
                if (!EditorUtility.DisplayDialog("Delete Backups", "Delete " + what + " of " + row.Name + "?\n\nThis cannot be undone.", "Delete", "Cancel")) return;
                BackupWorker.Wait(10000);
                BackupScheduler.Drain();
                BackupStore.DeleteSet(set);
                BackupCatalog.Invalidate();
                Flash("Backups of " + row.Name + " deleted");
            });
            menu.ShowAsContext();
        }

        void ShowEntryMenu(Row row)
        {
            // Restore… is the row's own button; the menu has what the row has no room for.
            BackupSet set = row.Set;
            BackupEntry entry = row.Entry;
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Restore as Copy"), false, () => RestoreAsCopy(set, entry));
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent(RevealLabel), false, () => EditorUtility.RevealInFinder(entry.FilePath));
            menu.ShowAsContext();
        }

        void AskRestore(BackupSet set, BackupEntry entry)
        {
            string cannot = BackupRestore.CannotRestore(set);
            if (cannot != null)
            {
                EditorUtility.DisplayDialog(MenuPaths.WindowTitle, cannot, "OK");
                return;
            }
            string path = BackupRestore.TargetPath(set);
            string file = Path.GetFileName(path);
            string when = BackupText.WhenInSentence(entry.Time, Clock());
            string message;
            if (!File.Exists(BackupPaths.Absolute(path)))
                message = "Put " + file + " back from the backup made " + when + "?\n\nIt is written at " + path + ", with the GUID it had.";
            else
            {
                Scene open = SceneManager.GetSceneByPath(path);
                bool unsaved = set.Category == BackupCategory.Scenes && open.IsValid() && open.isLoaded && open.isDirty;
                message = "Replace " + file + " with the backup made " + when + "?\n\nThe file as it is now is backed up first" +
                    (unsaved ? ", and so are the unsaved changes in the open scene." : ".");
            }
            if (!EditorUtility.DisplayDialog("Restore Backup", message, "Restore", "Cancel")) return;
            bool restored = BackupRestore.Restore(set, entry, DateTimeOffset.Now, out string note);
            if (restored) Flash(file + " restored");
            if (note != null) EditorUtility.DisplayDialog(MenuPaths.WindowTitle, note, "OK");
        }

        void RestoreAsCopy(BackupSet set, BackupEntry entry)
        {
            string path;
            if (string.IsNullOrEmpty(BackupRestore.TargetPath(set)))
            {
                path = EditorUtility.SaveFilePanelInProject("Restore as Copy", "Scene (Backup)", entry.Extension, "Where the copy is saved.");
                if (string.IsNullOrEmpty(path)) return;
            }
            else path = BackupRestore.SuggestCopyPath(set, entry);

            if (!BackupRestore.RestoreAsCopy(entry, path, out string error))
            {
                EditorUtility.DisplayDialog(MenuPaths.WindowTitle, error, "OK");
                return;
            }
            EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath(path));
            Flash("Copy written: " + Path.GetFileName(path));
        }
    }
}
