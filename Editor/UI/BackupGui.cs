using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BaviSceneBackup
{
    /// <summary>
    /// The drawing pieces of the window, in Bavi-Geometry Tools' look (its page 37): a master bar, cards with a header
    /// bar, setting rows in two columns with a rule between them, On/Off switches, joined buttons, a list with a
    /// heading per file, the run bar at the foot; gray only for units and counts, color only for state. This package
    /// installs on its own, so it has its own copy of the few pieces it needs, with the same numbers.
    /// </summary>
    internal static class BackupGui
    {
        public const float HeaderHeight = 22f, RowHeight = 20f, CaptionHeight = 20f, Gap = 4f, CardGap = 8f;
        public const float SwitchWidth = 46f, NumberFieldWidth = 56f, MenuWidth = 18f;
        public const float MasterBarHeight = 30f, MasterSwitchWidth = 56f, MasterSwitchHeight = 22f, RunBarHeight = 30f;
        public static float LineHeight => EditorGUIUtility.singleLineHeight;

        static bool Pro => EditorGUIUtility.isProSkin;

        // The gray ladder of page 37, light to dark (dark skin): header highlight 0.40, header 0.335, caption 0.30,
        // card body 0.27, list 0.215, border 0.10.
        public static Color FrameBorder => Pro ? new Color(0.10f, 0.10f, 0.10f) : new Color(0.60f, 0.60f, 0.60f);
        public static Color RunBarFill => Pro ? new Color(0.255f, 0.255f, 0.255f) : new Color(0.80f, 0.80f, 0.80f);
        public static Color CardHeaderFill => Pro ? new Color(0.335f, 0.335f, 0.335f) : new Color(0.88f, 0.88f, 0.88f);
        public static Color CardHeaderLight => Pro ? new Color(0.40f, 0.40f, 0.40f) : new Color(0.96f, 0.96f, 0.96f);
        public static Color CardBodyFill => Pro ? new Color(0.27f, 0.27f, 0.27f) : new Color(0.82f, 0.82f, 0.82f);
        public static Color CaptionFill => Pro ? new Color(0.30f, 0.30f, 0.30f) : new Color(0.86f, 0.86f, 0.86f);
        public static Color ListFill => Pro ? new Color(0.215f, 0.215f, 0.215f) : new Color(0.87f, 0.87f, 0.87f);
        public static Color BoxBodyFill => Pro ? new Color(0.24f, 0.24f, 0.24f) : new Color(0.78f, 0.78f, 0.78f);
        public static Color ListBorder => Pro ? new Color(0.145f, 0.145f, 0.145f) : new Color(0.68f, 0.68f, 0.68f);
        public static Color RowRule => Pro ? new Color(1f, 1f, 1f, 0.085f) : new Color(0f, 0f, 0f, 0.10f);
        public static Color RowSeparator => Pro ? new Color(1f, 1f, 1f, 0.035f) : new Color(0f, 0f, 0f, 0.05f);
        public static Color HeadingRule => Pro ? new Color(0f, 0f, 0f, 0.38f) : new Color(0f, 0f, 0f, 0.16f);
        public static Color ToggleOnTint => Pro ? new Color(0.55f, 0.72f, 1f) : new Color(0.62f, 0.78f, 1f);
        public static Color WarningText => Pro ? new Color(0.96f, 0.76f, 0.30f) : new Color(0.60f, 0.40f, 0.00f);
        public static Color WarningFill => Pro ? new Color(0.96f, 0.76f, 0.30f, 0.10f) : new Color(0.85f, 0.60f, 0.10f, 0.16f);
        public static Color ErrorText => Pro ? new Color(0.95f, 0.45f, 0.40f) : new Color(0.70f, 0.10f, 0.05f);
        public static Color DimText => Pro ? new Color(0.62f, 0.62f, 0.62f) : new Color(0.40f, 0.40f, 0.40f);
        public static Color HeaderDimText => Pro ? new Color(0.72f, 0.72f, 0.72f) : new Color(0.32f, 0.32f, 0.32f);
        public static Color TitleText => Pro ? new Color(0.86f, 0.86f, 0.86f) : new Color(0.10f, 0.10f, 0.10f);
        public static Color BadgeFill => Pro ? new Color(1f, 1f, 1f, 0.10f) : new Color(0f, 0f, 0f, 0.09f);

        // ───────────────────────────────────────────────────────────── styles (made on first use)

        static GUIStyle _cardTitle, _rowName, _rowNameBold, _dimMini, _dimMiniRight, _dimLabel, _pill, _masterSwitch,
            _masterStatus, _primary, _frame, _body, _badge, _warningStrip, _iconButton, _listNote, _boxCaption, _box;

        /// <summary>A box's caption, on its strip: bold and a size down from the settings in it.</summary>
        static GUIStyle BoxCaptionStyle => _boxCaption ??= new GUIStyle(EditorStyles.boldLabel)
        {
            fontSize = 11, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, padding = new RectOffset(0, 0, 0, 0)
        };

        static GUIStyle BoxStyle => _box ??= new GUIStyle { padding = new RectOffset((int)BoxIndent, (int)BoxIndent, 1, 3), margin = new RectOffset(0, 0, 0, 0) };

        public static GUIStyle CardTitleStyle => _cardTitle ??= new GUIStyle(EditorStyles.boldLabel)
        {
            fontSize = 13, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, padding = new RectOffset(0, 0, 0, 0),
            normal = { textColor = TitleText }, hover = { textColor = TitleText },
        };

        public static GUIStyle RowNameStyle => _rowName ??= new GUIStyle(EditorStyles.label)
        {
            alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, padding = new RectOffset(2, 2, 0, 0)
        };

        public static GUIStyle RowNameBoldStyle => _rowNameBold ??= new GUIStyle(RowNameStyle) { fontStyle = FontStyle.Bold };

        public static GUIStyle DimMiniStyle => _dimMini ??= new GUIStyle(EditorStyles.miniLabel)
        {
            alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, normal = { textColor = DimText }
        };

        public static GUIStyle DimMiniRightStyle => _dimMiniRight ??= new GUIStyle(EditorStyles.miniLabel)
        {
            alignment = TextAnchor.MiddleRight, clipping = TextClipping.Clip, normal = { textColor = DimText }
        };

        public static GUIStyle DimLabelStyle => _dimLabel ??= new GUIStyle(EditorStyles.label)
        {
            alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, normal = { textColor = DimText }
        };

        /// <summary>The one line a list shows when it is empty.</summary>
        public static GUIStyle ListNoteStyle => _listNote ??= new GUIStyle(EditorStyles.label)
        {
            alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, padding = new RectOffset(8, 8, 0, 0), normal = { textColor = DimText }
        };

        static GUIStyle PillStyle => _pill ??= new GUIStyle(EditorStyles.miniButton)
        {
            alignment = TextAnchor.MiddleCenter, fixedHeight = 0, margin = new RectOffset(0, 0, 0, 0)
        };

        static GUIStyle MasterSwitchStyle => _masterSwitch ??= new GUIStyle(PillStyle)
        {
            fontSize = 12, fontStyle = FontStyle.Bold, contentOffset = new Vector2(0f, 1f),
        };

        static GUIStyle MasterStatusStyle => _masterStatus ??= new GUIStyle(EditorStyles.label)
        {
            alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, normal = { textColor = HeaderDimText },
        };

        static GUIStyle PrimaryButtonStyle => _primary ??= new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold, fixedHeight = 0 };

        /// <summary>A card: a 1 px frame, no inner padding (the header bar touches the frame).</summary>
        public static GUIStyle FrameStyle => _frame ??= new GUIStyle { padding = new RectOffset(1, 1, 1, 1), margin = new RectOffset(0, 0, 0, 0) };

        static GUIStyle BodyStyle => _body ??= new GUIStyle { padding = new RectOffset(6, 6, 4, 4) };

        static GUIStyle BadgeStyle => _badge ??= new GUIStyle(EditorStyles.miniLabel)
        {
            alignment = TextAnchor.MiddleCenter, padding = new RectOffset(0, 0, 0, 0), fontStyle = FontStyle.Bold, normal = { textColor = DimText }
        };

        static GUIStyle WarningStripStyle => _warningStrip ??= new GUIStyle(EditorStyles.miniLabel)
        {
            wordWrap = true, padding = new RectOffset(26, 6, 3, 3), normal = { textColor = WarningText }
        };

        static GUIStyle IconButtonStyle => _iconButton ??= new GUIStyle(EditorStyles.iconButton) { alignment = TextAnchor.MiddleCenter };

        static readonly Dictionary<(GUIStyle, Color), GUIStyle> TintedStyles = new Dictionary<(GUIStyle, Color), GUIStyle>();

        /// <summary>The style with its text in the color, made once (a shared style is never recolored in place).</summary>
        public static GUIStyle Tinted(GUIStyle style, Color color)
        {
            if (!TintedStyles.TryGetValue((style, color), out GUIStyle tinted))
                TintedStyles[(style, color)] = tinted = new GUIStyle(style) { normal = { textColor = color }, hover = { textColor = color } };
            return tinted;
        }

        // ───────────────────────────────────────────────────────────── rectangles and text

        public static Rect Middle(Rect r, float height) => new Rect(r.x, r.y + Mathf.Floor((r.height - height) * 0.5f), r.width, height);

        public static float Fit(GUIStyle style, string text, float extra = 0f) => Mathf.Ceil(style.CalcSize(new GUIContent(text)).x + extra);

        /// <summary>The text cut at its end with "…" to fit the width.</summary>
        public static string Ellipsize(string text, GUIStyle style, float width)
        {
            if (string.IsNullOrEmpty(text) || width <= 0f) return string.Empty;
            if (style.CalcSize(new GUIContent(text)).x <= width) return text;
            int lo = 0, hi = text.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (style.CalcSize(new GUIContent(text.Substring(0, mid) + "…")).x <= width) lo = mid; else hi = mid - 1;
            }
            return lo > 0 ? text.Substring(0, lo) + "…" : "…";
        }

        /// <summary>A label cut to its rectangle; the whole text is its tooltip when it was cut.</summary>
        public static void FittedLabel(Rect r, string text, GUIStyle style, string tooltip = null)
        {
            if (r.width <= 0f) return;
            string shown = Ellipsize(text, style, r.width);
            GUI.Label(r, new GUIContent(shown, tooltip ?? (shown != text ? text : null)), style);
        }

        public static void Fill(Rect r, Color c)
        {
            if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(r, c);
        }

        public static void DrawFrame(Rect r, Color border)
        {
            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 1f), border);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - 1f, r.width, 1f), border);
            EditorGUI.DrawRect(new Rect(r.x, r.y, 1f, r.height), border);
            EditorGUI.DrawRect(new Rect(r.xMax - 1f, r.y, 1f, r.height), border);
        }

        // ───────────────────────────────────────────────────────────── the master bar

        /// <summary>
        /// The switch everything depends on: 30 px, a card header's fill in a frame, the name 13 px bold, a 56 × 22
        /// switch, and beside it words only when they say something (Off, a problem). Returns the new state.
        /// </summary>
        public static bool MasterSwitchBar(bool on, GUIContent label, string status, StatusKind kind)
        {
            Rect r = GUILayoutUtility.GetRect(0f, MasterBarHeight, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(r, CardHeaderFill);
                EditorGUI.DrawRect(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, 1f), CardHeaderLight);
            }
            DrawFrame(r, FrameBorder);
            // The name in the label column and the switch at the start of the control column, as a setting's row in a
            // card under it (a card's frame and body padding, 1 + 6, then the column).
            float x = r.x + 7f;
            float column = Mathf.Min(LabelColumnWidth(r.width), Mathf.Max(0f, r.width - 7f - MasterSwitchWidth - 12f));
            GUI.Label(Middle(new Rect(x, r.y, column - Gap, r.height), LineHeight), label, CardTitleStyle);
            x += column;
            Rect sw = Middle(new Rect(x, r.y, MasterSwitchWidth, r.height), MasterSwitchHeight);
            Color background = GUI.backgroundColor;
            if (on) GUI.backgroundColor = ToggleOnTint;
            bool now = GUI.Toggle(sw, on, new GUIContent(on ? "On" : "Off", label.tooltip), MasterSwitchStyle);
            GUI.backgroundColor = background;
            x = sw.xMax + 8f;
            if (!string.IsNullOrEmpty(status) && r.xMax - 6f - x >= 40f)
            {
                GUIStyle style = kind == StatusKind.Warning ? Tinted(MasterStatusStyle, WarningText)
                    : kind == StatusKind.Error ? Tinted(MasterStatusStyle, ErrorText) : MasterStatusStyle;
                FittedLabel(Middle(Rect.MinMaxRect(x, r.y, r.xMax - 6f, r.yMax), LineHeight), status, style, status);
            }
            return now;
        }

        // ───────────────────────────────────────────────────────────── cards

        static bool _afterRow;
        // How far a box moves its content in: the label column is that much narrower inside one, so the controls line up.
        const float BoxIndent = 6f;
        static float _indent;

        /// <summary>
        /// Starts a card: the header bar with the title (13 px bold) and, when it <paramref name="folds"/>, a fold arrow.
        /// <paramref name="headerRest"/> is the room right of the title for the caller's header controls. Returns
        /// whether it is open. End it with <see cref="EndCard"/>.
        /// </summary>
        public static bool BeginCard(bool open, string title, bool folds, out Rect headerRest, params GUILayoutOption[] options)
        {
            Rect frame = EditorGUILayout.BeginVertical(FrameStyle, options);
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(new Rect(frame.x + 1f, frame.y + 1f, frame.width - 2f, frame.height - 2f), CardBodyFill);
            DrawFrame(frame, FrameBorder);
            Rect bar = GUILayoutUtility.GetRect(0f, HeaderHeight, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(bar, CardHeaderFill);
                EditorGUI.DrawRect(new Rect(bar.x, bar.y, bar.width, 1f), CardHeaderLight);
                if (open) EditorGUI.DrawRect(new Rect(bar.x, bar.yMax - 1f, bar.width, 1f), FrameBorder);
            }
            float x = bar.x + (folds ? 4f : 6f);
            if (folds)
            {
                open = EditorGUI.Foldout(Middle(new Rect(x, bar.y, 12f, bar.height), LineHeight), open, GUIContent.none, true);
                x += 12f + Gap;
            }
            var titleRect = new Rect(x, bar.y, Mathf.Min(Fit(CardTitleStyle, title, 2f), Mathf.Max(0f, bar.xMax - 6f - x)), bar.height);
            Event e = Event.current;
            if (folds && e.type == EventType.MouseDown && e.button == 0 && titleRect.Contains(e.mousePosition))
            {
                open = !open;
                e.Use();
            }
            GUI.Label(Middle(titleRect, LineHeight), title, CardTitleStyle);
            headerRest = Rect.MinMaxRect(Mathf.Min(titleRect.xMax + 8f, bar.xMax - 6f), bar.y, bar.xMax - 6f, bar.yMax);
            return open;
        }

        public static void EndCard() => EditorGUILayout.EndVertical();

        /// <summary>A card's padded body, for setting rows.</summary>
        public static void BeginBody()
        {
            EditorGUILayout.BeginVertical(BodyStyle);
            _afterRow = false;
        }

        public static void EndBody() => EditorGUILayout.EndVertical();

        /// <summary>
        /// Starts a box for settings that work together: a caption strip (11 px bold) over a body a step darker than the
        /// card's, framed, 4 px off what is before and after it. It does not fold. End it with <see cref="EndBox"/>.
        /// </summary>
        public static void BeginFixedBox(GUIContent caption)
        {
            GUILayout.Space(Gap);
            Rect r = EditorGUILayout.BeginVertical(BoxStyle);
            Rect strip = GUILayoutUtility.GetRect(0f, CaptionHeight, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(r, BoxBodyFill);
                EditorGUI.DrawRect(new Rect(r.x + 1f, strip.y, r.width - 2f, strip.height), CaptionFill);
                EditorGUI.DrawRect(new Rect(r.x + 1f, strip.yMax, r.width - 2f, 1f), ListBorder);
            }
            DrawFrame(r, ListBorder);
            GUI.Label(Middle(new Rect(strip.x + 2f, strip.y, strip.width - 2f, strip.height), LineHeight), caption, BoxCaptionStyle);
            GUILayout.Space(1f);
            _indent = BoxIndent;
            _afterRow = false;
        }

        public static void EndBox()
        {
            EditorGUILayout.EndVertical();
            GUILayout.Space(Gap);
            _indent = 0f;
            _afterRow = false;
        }

        // ───────────────────────────────────────────────────────────── setting rows

        /// <summary>The label column: 160 px, less in a narrow window (at most 42% of it), 110 at least.</summary>
        public static float LabelColumnWidth(float width) => Mathf.Max(110f, Mathf.Min(160f, Mathf.Floor(width * 0.42f)));

        /// <summary>
        /// A setting's row: its name in the label column, and <paramref name="control"/>, the control column. A faint
        /// rule is drawn above a row that follows another.
        /// </summary>
        public static void LabelRow(GUIContent label, out Rect control)
        {
            Rect r = GUILayoutUtility.GetRect(0f, RowHeight, GUILayout.ExpandWidth(true));
            if (_afterRow) Fill(new Rect(r.x, r.y, r.width, 1f), RowRule);
            _afterRow = true;
            float column = LabelColumnWidth(r.width + 14f + 2f * _indent) - _indent;
            GUI.Label(Middle(new Rect(r.x, r.y, column - Gap, r.height), LineHeight), label, RowNameStyle);
            control = Rect.MinMaxRect(r.x + column, r.y, r.xMax, r.yMax);
        }

        /// <summary>A whole number with its unit in gray after it. The value changes when the field is left or Enter is pressed.</summary>
        public static int NumberRow(GUIContent label, int value, string unit)
        {
            LabelRow(label, out Rect control);
            var field = Middle(new Rect(control.x, control.y, Mathf.Min(NumberFieldWidth, control.width), control.height), LineHeight);
            int now = EditorGUI.DelayedIntField(field, value);
            if (!string.IsNullOrEmpty(unit))
                GUI.Label(Middle(Rect.MinMaxRect(field.xMax + Gap, control.y, control.xMax, control.yMax), LineHeight), unit, DimMiniStyle);
            return now;
        }

        public static bool SwitchRow(GUIContent label, bool on)
        {
            LabelRow(label, out Rect control);
            return Switch(control, on, label.tooltip);
        }

        /// <summary>An On/Off switch at the start of the rectangle: blue while on, neutral while off.</summary>
        public static bool Switch(Rect r, bool on, string tooltip)
        {
            Rect box = Middle(new Rect(r.x, r.y, Mathf.Min(r.width, SwitchWidth), r.height), LineHeight);
            Color background = GUI.backgroundColor;
            if (on) GUI.backgroundColor = ToggleOnTint;
            bool result = GUI.Toggle(box, on, new GUIContent(on ? "On" : "Off", tooltip), PillStyle);
            GUI.backgroundColor = background;
            return result;
        }

        /// <summary>Two or three short options as joined buttons of one width, the chosen one blue. Returns the chosen index.</summary>
        public static int Segments(Rect r, int selected, GUIContent[] items)
        {
            r = Middle(r, LineHeight);
            int n = items.Length;
            float x = r.x;
            for (int i = 0; i < n; i++)
            {
                float w = i == n - 1 ? r.xMax - x : Mathf.Floor(r.width / n);
                GUIStyle style = n == 1 ? EditorStyles.miniButton : i == 0 ? EditorStyles.miniButtonLeft
                    : i == n - 1 ? EditorStyles.miniButtonRight : EditorStyles.miniButtonMid;
                bool on = i == selected;
                Color background = GUI.backgroundColor;
                if (on) GUI.backgroundColor = ToggleOnTint;
                if (GUI.Toggle(new Rect(x, r.y, w, r.height), on, items[i], style) && !on) selected = i;
                GUI.backgroundColor = background;
                x += w;
            }
            return selected;
        }

        public static float SegmentsWidth(GUIContent[] items)
        {
            float widest = 52f;
            foreach (GUIContent item in items) widest = Mathf.Max(widest, Fit(EditorStyles.miniButtonMid, item.text, 10f));
            return widest * items.Length;
        }

        // ───────────────────────────────────────────────────────────── list rows

        static GUIContent _menuIcon;

        /// <summary>The ⋮ at a row's right end. True when clicked: the caller shows its menu.</summary>
        public static bool MenuButton(Rect r, string tooltip)
        {
            _menuIcon ??= EditorGUIUtility.TrIconContent("_Menu");
            return GUI.Button(Middle(new Rect(r.x + Mathf.Floor((r.width - 16f) * 0.5f), r.y, 16f, r.height), 16f),
                new GUIContent(_menuIcon.image, tooltip), IconButtonStyle);
        }

        /// <summary>A small rounded word on a row ("unsaved", "open").</summary>
        public static void Badge(Rect r, string text, string tooltip, Color textColor)
        {
            Rect badge = Middle(r, 14f);
            if (Event.current.type == EventType.Repaint)
                GUI.DrawTexture(badge, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, BadgeFill, 0f, 4f);
            GUI.Label(badge, new GUIContent(text, tooltip), Tinted(BadgeStyle, textColor));
        }

        public static float BadgeWidth(string text) => Fit(BadgeStyle, text, 10f);

        // ───────────────────────────────────────────────────────────── warnings and the run bar

        /// <summary>A warning across the window in one tinted strip, wrapped when narrow.</summary>
        public static void WarningStrip(string text)
        {
            var content = new GUIContent(text);
            Rect r = GUILayoutUtility.GetRect(content, WarningStripStyle, GUILayout.ExpandWidth(true));
            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(r, WarningFill);
            EditorGUI.DrawRect(new Rect(r.x, r.y, 2f, r.height), WarningText);
            Texture icon = EditorGUIUtility.IconContent("console.warnicon.sml")?.image;
            if (icon != null) GUI.DrawTexture(new Rect(r.x + 6f, r.y + Mathf.Min(3f, Mathf.Floor((r.height - 16f) * 0.5f)), 16f, 16f), icon);
            WarningStripStyle.Draw(r, content, false, false, false, false);
        }

        /// <summary>
        /// The bar pinned at the window's foot: the status at the left, in the color of <paramref name="kind"/>, and the
        /// window's one primary button at the right. True when it was clicked.
        /// </summary>
        public static bool RunBar(Rect r, GUIContent button, bool enabled, string status, StatusKind kind)
        {
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(r, RunBarFill);
                EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 1f), FrameBorder);
            }
            float buttonWidth = Fit(PrimaryButtonStyle, button.text, 28f);
            var b = new Rect(r.xMax - 8f - buttonWidth, r.y + 1f, buttonWidth, r.height - 1f);
            bool clicked;
            using (new EditorGUI.DisabledScope(!enabled))
                clicked = GUI.Button(Middle(b, 22f), button, PrimaryButtonStyle);
            GUIStyle style = kind == StatusKind.Done ? EditorStyles.label
                : kind == StatusKind.Warning ? Tinted(DimLabelStyle, WarningText)
                : kind == StatusKind.Error ? Tinted(DimLabelStyle, ErrorText) : DimLabelStyle;
            FittedLabel(Middle(Rect.MinMaxRect(r.x + 8f, r.y + 1f, b.x - 8f, r.yMax), LineHeight), status ?? string.Empty, style, status);
            return clicked;
        }
    }
}
