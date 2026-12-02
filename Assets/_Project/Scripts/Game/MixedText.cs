using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Draws IMGUI text exactly like the CSS font stack of «Снежный двор»:
    ///   U+0000–00FF and U+2000–206F → Lilita One
    ///   U+0400–052F (Cyrillic)       → Rounded M+ 1c Black
    ///   anything else (emoji, CJK…)  → Lilita One asset, whose importer falls back to system fonts.
    /// Unity's own dynamic-font fallback to a project font did not pick Rounded M+ (Cyrillic came out
    /// in thin Segoe UI), so every string is split into runs and each run is drawn with its own font.
    /// </summary>
    public static class MixedText
    {
        public static Font Latin;
        public static Font Cyrillic;

        static GUIStyle scratch;
        static readonly List<(string text, Font font)> runs = new List<(string, Font)>();
        static readonly List<string> lines = new List<string>();

        public static bool Ready => Latin != null && Cyrillic != null;

        public static void Load()
        {
            if (Latin == null) Latin = Resources.Load<Font>("Fonts/LilitaOne-Regular");
            if (Cyrillic == null) Cyrillic = Resources.Load<Font>("Fonts/RoundedMplus1c-Black");
        }

        static Font FontFor(char c)
        {
            if (c >= 'Ѐ' && c <= 'ԯ') return Cyrillic;
            return Latin; // Latin-1, punctuation and everything else (system fallback via the Lilita importer)
        }

        static void SplitRuns(string text)
        {
            runs.Clear();
            if (string.IsNullOrEmpty(text)) return;
            var sb = new StringBuilder();
            Font cur = null;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                // keep surrogate pairs (emoji) together; a space is U+0020 → Lilita, exactly like the CSS unicode-range
                Font f = FontFor(c);
                if (cur != null && f != cur) { runs.Add((sb.ToString(), cur)); sb.Clear(); }
                cur = f;
                sb.Append(c);
                if (char.IsHighSurrogate(c) && i + 1 < text.Length) sb.Append(text[++i]);
            }
            if (sb.Length > 0) runs.Add((sb.ToString(), cur));
        }

        static GUIStyle Scratch(GUIStyle st, Font f)
        {
            if (scratch == null) scratch = new GUIStyle(GUIStyle.none) { richText = false, wordWrap = false, clipping = TextClipping.Overflow };
            scratch.font = f;
            scratch.fontSize = st.fontSize;
            scratch.fontStyle = st.fontStyle;
            scratch.alignment = TextAnchor.MiddleLeft;
            scratch.padding = new RectOffset(0, 0, 0, 0);
            return scratch;
        }

        /// <summary>IMGUI's CalcSize ignores trailing spaces, so they are added explicitly.</summary>
        static float RunWidth(string text, Font f, GUIStyle st)
        {
            var sc = Scratch(st, f);
            int trailing = 0;
            for (int i = text.Length - 1; i >= 0 && text[i] == ' '; i--) trailing++;
            float space = trailing > 0 ? sc.CalcSize(new GUIContent("x x")).x - sc.CalcSize(new GUIContent("xx")).x : 0f;
            if (trailing == text.Length) return trailing * space; // a run of spaces only
            return sc.CalcSize(new GUIContent(text.TrimEnd(' '))).x + trailing * space;
        }

        public static float LineWidth(string text, GUIStyle st)
        {
            SplitRuns(text);
            float w = 0f;
            foreach (var r in runs) w += RunWidth(r.text, r.font, st);
            return w;
        }

        static float LineHeight(GUIStyle st) => Mathf.Ceil(st.fontSize * 1.25f);

        /// <summary>Size the text needs (with wrapping inside <paramref name="maxWidth"/> when the style wraps).</summary>
        public static Vector2 Measure(string text, GUIStyle st, float maxWidth = float.MaxValue)
        {
            Wrap(text, st, st.wordWrap ? maxWidth - st.padding.horizontal : float.MaxValue);
            float w = 0f;
            foreach (var l in lines) w = Mathf.Max(w, LineWidth(l, st));
            return new Vector2(w + st.padding.horizontal, lines.Count * LineHeight(st) + st.padding.vertical);
        }

        static void Wrap(string text, GUIStyle st, float maxWidth)
        {
            lines.Clear();
            if (string.IsNullOrEmpty(text)) { lines.Add(""); return; }
            foreach (var para in text.Split('\n'))
            {
                if (maxWidth == float.MaxValue || LineWidth(para, st) <= maxWidth) { lines.Add(para); continue; }
                var words = para.Split(' ');
                var line = "";
                foreach (var word in words)
                {
                    var candidate = line.Length == 0 ? word : line + " " + word;
                    if (line.Length > 0 && LineWidth(candidate, st) > maxWidth) { lines.Add(line); line = word; }
                    else line = candidate;
                }
                lines.Add(line);
            }
        }

        /// <summary>Draw <paramref name="text"/> inside <paramref name="r"/> honouring the style's alignment, padding, wrap and colour.</summary>
        public static void Draw(Rect r, string text, GUIStyle st, Color? colorOverride = null)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (!Ready) { GUI.Label(r, text, st); return; }
            var inner = new Rect(r.x + st.padding.left, r.y + st.padding.top, r.width - st.padding.horizontal, r.height - st.padding.vertical);
            Wrap(text, st, st.wordWrap ? inner.width : float.MaxValue);
            var linesCopy = new List<string>(lines);
            float lh = LineHeight(st);
            float total = linesCopy.Count * lh;
            var a = st.alignment;
            float y = inner.y;
            if (a == TextAnchor.MiddleLeft || a == TextAnchor.MiddleCenter || a == TextAnchor.MiddleRight) y = inner.y + (inner.height - total) / 2f;
            else if (a == TextAnchor.LowerLeft || a == TextAnchor.LowerCenter || a == TextAnchor.LowerRight) y = inner.yMax - total;
            var color = colorOverride ?? st.normal.textColor;
            var keep = GUI.color;
            foreach (var line in linesCopy)
            {
                float w = LineWidth(line, st);
                float x = inner.x;
                if (a == TextAnchor.UpperCenter || a == TextAnchor.MiddleCenter || a == TextAnchor.LowerCenter) x = inner.x + (inner.width - w) / 2f;
                else if (a == TextAnchor.UpperRight || a == TextAnchor.MiddleRight || a == TextAnchor.LowerRight) x = inner.xMax - w;
                SplitRuns(line);
                foreach (var run in runs)
                {
                    var sc = Scratch(st, run.font);
                    sc.normal.textColor = color;
                    float rw = RunWidth(run.text, run.font, st);
                    sc = Scratch(st, run.font);
                    sc.normal.textColor = color;
                    GUI.Label(new Rect(x, y, rw + 2f, lh), run.text, sc);
                    x += rw;
                }
                y += lh;
            }
            GUI.color = keep;
        }

        // ───────────── IMGUI wrappers ─────────────

        public static void Label(Rect r, string text, GUIStyle st) => Draw(r, text, st);

        /// <summary>Text with a thick dark outline (the cream-on-brown lettering of the wooden plaques).</summary>
        public static void LabelOutlined(Rect r, string text, GUIStyle st, Color outline, float px)
        {
            if (Event.current.type == EventType.Repaint && px > 0.5f)
            {
                const int n = 12;
                for (int i = 0; i < n; i++)
                {
                    float a = i * Mathf.PI * 2f / n;
                    Draw(new Rect(r.x + Mathf.Cos(a) * px, r.y + Mathf.Sin(a) * px, r.width, r.height), text, st, outline);
                }
                // soft drop shadow under the outline
                var sh = outline; sh.a *= 0.45f;
                Draw(new Rect(r.x, r.y + px * 1.8f, r.width, r.height), text, st, sh);
            }
            Draw(r, text, st);
        }

        /// <summary>Optional custom button face (rect, style, hovered, pressed) — the wooden boards of GameHud.</summary>
        public static System.Action<Rect, GUIStyle, bool, bool> ButtonBackground;

        public static bool Button(Rect r, string text, GUIStyle st)
        {
            bool clicked;
            if (ButtonBackground != null)
            {
                bool hover = r.Contains(Event.current.mousePosition);
                if (Event.current.type == EventType.Repaint)
                    ButtonBackground(r, st, hover, hover && GUIUtility.hotControl != 0);
                clicked = GUI.Button(r, GUIContent.none, GUIStyle.none);
            }
            else clicked = GUI.Button(r, GUIContent.none, st);
            var col = r.Contains(Event.current.mousePosition) ? st.hover.textColor : st.normal.textColor;
            // wooden plaques: labels in capitals, like the game's title
            Draw(r, ButtonBackground != null ? text.ToUpperInvariant() : text, st, col);
            return clicked;
        }

        public static void LayoutLabel(string text, GUIStyle st, params GUILayoutOption[] opts)
        {
            var r = GUILayoutUtility.GetRect(new GUIContent(text), st, opts);
            Draw(r, text, st);
        }

        public static bool LayoutButton(string text, GUIStyle st, params GUILayoutOption[] opts)
        {
            var r = GUILayoutUtility.GetRect(new GUIContent(text), st, opts);
            return Button(r, text, st);
        }

        public static bool LayoutToggle(bool value, string text, GUIStyle st)
        {
            var r = GUILayoutUtility.GetRect(new GUIContent("    " + text), st);
            bool v = GUI.Toggle(new Rect(r.x, r.y, r.height, r.height), value, GUIContent.none);
            Draw(new Rect(r.x + r.height + 6f, r.y, r.width - r.height - 6f, r.height), text, st);
            if (Event.current.type == EventType.MouseUp && r.Contains(Event.current.mousePosition) && !new Rect(r.x, r.y, r.height, r.height).Contains(Event.current.mousePosition))
            {
                v = !value; Event.current.Use();
            }
            return v;
        }
    }
}
