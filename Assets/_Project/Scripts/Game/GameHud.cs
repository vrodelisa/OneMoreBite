using System.Collections.Generic;
using OneMoreBite.Core;
using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Game UI drawn with IMGUI: wooden plaques (rendered boards, 9-sliced) with living twigs and swaying
    /// leaves on the big boards, counter, warning, pause, winner plaque with confetti, stats and menus.
    /// </summary>
    public class GameHud : MonoBehaviour
    {
        GameManager gm;
        Texture2D plank, plankLight, plankDark, circle, white;
        GUIStyle big, mid, small, button, buttonDisabled, counter;
        float s = 1f;

        // warning
        bool warningActive;
        float warningShownAt;
        bool warningPinnedFromStart;

        // confetti
        struct Bit { public Vector2 p, v; public float rot, vr; public Color c; public Vector2 size; }
        readonly List<Bit> confetti = new List<Bit>();
        float lastConfettiTime;

        void Awake()
        {
            gm = GetComponent<GameManager>();
            if (GameFont == null) GameFont = Resources.Load<Font>("Fonts/LilitaOne-Regular");
            MixedText.Load();
            if (GameFont == null) Debug.LogWarning("[OMB] Font Fonts/LilitaOne-Regular not found — using the default font");
            plank = MakePlank(new Color(0.56f, 0.33f, 0.17f), new Color(0.36f, 0.20f, 0.10f));
            plankLight = MakePlank(new Color(0.86f, 0.64f, 0.40f), new Color(0.58f, 0.38f, 0.20f));
            plankDark = MakePlank(new Color(0.40f, 0.23f, 0.12f), new Color(0.26f, 0.14f, 0.07f));
            circle = MakeCircle();
            white = Texture2D.whiteTexture;
            LoadWoodArt();
        }

        // ───────────────────────── wooden plaques with twigs (Art/Source/UI/build_plaques.py) ─────────────────────────

        Texture2D boardMain, boardLight, boardDark, twigTex, leafTex;

        void LoadWoodArt()
        {
            boardMain = Resources.Load<Texture2D>("UI/board_main");
            boardLight = Resources.Load<Texture2D>("UI/board_light");
            boardDark = Resources.Load<Texture2D>("UI/board_dark");
            twigTex = Resources.Load<Texture2D>("UI/twig");
            leafTex = Resources.Load<Texture2D>("UI/leaf");
            if (boardMain == null) { Debug.LogWarning("[OMB] UI/board_main missing — procedural planks"); return; }
            // buttons use IMGUI's own 9-slice (border in texture pixels): give them board copies of button size
            // buttons: light boards drawn by us (IMGUI's own border slicing cannot scale the hand-cut corners)
            MixedText.ButtonBackground = (r, st, hover, pressed) =>
            {
                var keep = GUI.color;
                bool disabled = st == buttonDisabled;
                GUI.color = disabled ? new Color(0.8f, 0.78f, 0.74f, 0.85f) : hover ? new Color(1.12f, 1.08f, 1.02f, 1f) : Color.white;
                var rr = pressed ? new Rect(r.x + 1.5f, r.y + 2f, r.width - 3f, r.height - 3f) : r;
                NineSlice(rr, pressed ? boardMain : boardLight, 96f, Mathf.Clamp(rr.height * 0.38f, 8f, 34f * s));
                GUI.color = keep;
            };
        }

        /// <summary>Board stretched by 9 parts so the hand-cut corners and the dark rim keep their shape at any size.</summary>
        static void NineSlice(Rect r, Texture2D t, float srcBorder, float dstBorder)
        {
            float bu = srcBorder / t.width, bv = srcBorder / t.height;
            float bx = Mathf.Min(dstBorder, r.width * 0.5f), by = Mathf.Min(dstBorder, r.height * 0.5f);
            float[] xs = { Mathf.Round(r.xMin), Mathf.Round(r.xMin + bx), Mathf.Round(r.xMax - bx), Mathf.Round(r.xMax) };
            float[] ys = { Mathf.Round(r.yMin), Mathf.Round(r.yMin + by), Mathf.Round(r.yMax - by), Mathf.Round(r.yMax) };
            float[] us = { 0f, bu, 1f - bu, 1f };
            float[] vs = { 1f, 1f - bv, bv, 0f };   // texture v grows upwards, GUI y downwards
            for (int iy = 0; iy < 3; iy++)
                for (int ix = 0; ix < 3; ix++)
                {
                    // 1 px overlap between neighbouring parts: no hairline gaps where the slices meet
                    var dst = Rect.MinMaxRect(xs[ix] - (ix > 0 ? 1f : 0f), ys[iy] - (iy > 0 ? 1f : 0f), xs[ix + 1], ys[iy + 1]);
                    if (dst.width <= 0.5f || dst.height <= 0.5f) continue;
                    var uv = Rect.MinMaxRect(us[ix], vs[iy + 1], us[ix + 1], vs[iy]);
                    GUI.DrawTextureWithTexCoords(dst, t, uv);
                }
        }

        /// <summary>A twig with swaying leaves growing out of a board corner (corner: 0 = top-right, 1 = bottom-left,
        /// 2 = top-left, 3 = bottom-right). The twig base sits on the board, the leaves move gently.</summary>
        void Twig(Rect board, int corner, float size, float phase)
        {
            if (twigTex == null || leafTex == null) return;
            float t = Time.unscaledTime;
            float tw = size, th = size * twigTex.height / twigTex.width;
            Vector2 anchor; float angle;
            switch (corner)
            {
                case 0: anchor = new Vector2(board.xMax - size * 0.55f, board.yMin + size * 0.06f); angle = 14f; break;
                case 1: anchor = new Vector2(board.xMin + size * 0.55f, board.yMax - size * 0.06f); angle = 194f; break;
                case 2: anchor = new Vector2(board.xMin + size * 0.10f, board.yMin + size * 0.12f); angle = -148f; break;
                default: anchor = new Vector2(board.xMax - size * 0.10f, board.yMax - size * 0.12f); angle = 30f; break;
            }
            angle += Mathf.Sin(t * 0.9f + phase) * 2.5f;            // the whole twig breathes a little
            var keep = GUI.matrix;
            // the twig sprite's base is at (0.056, 0.80) of the image: put that on the anchor
            var twRect = new Rect(anchor.x - tw * 0.056f, anchor.y - th * 0.80f, tw, th);
            GUIUtility.RotateAroundPivot(angle, anchor);
            GUI.DrawTexture(twRect, twigTex);
            GUI.matrix = keep;
            // leaves at the main tip and the side shoot (stem points turned with the twig), each swaying on its stem
            Vector2 Turn(Vector2 p)
            {
                float a = angle * Mathf.Deg2Rad, c = Mathf.Cos(a), sn = Mathf.Sin(a);
                var d = p - anchor;
                return anchor + new Vector2(d.x * c - d.y * sn, d.x * sn + d.y * c);
            }
            var tip = Turn(new Vector2(twRect.x + tw * 0.917f, twRect.y + th * 0.15f));
            var shoot = Turn(new Vector2(twRect.x + tw * 0.597f, twRect.y + th * 0.075f));
            DrawLeaf(tip, size * 0.78f, angle + 48f + Mathf.Sin(t * 1.7f + phase) * 9f);
            DrawLeaf(tip, size * 0.68f, angle + 118f + Mathf.Sin(t * 1.4f + phase + 1.3f) * 8f);
            DrawLeaf(shoot, size * 0.7f, angle - 8f + Mathf.Sin(t * 1.9f + phase + 2.1f) * 10f);
        }

        void DrawLeaf(Vector2 stem, float h, float angle)
        {
            float w = h * leafTex.width / leafTex.height;
            var keep = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, stem);
            // leaf image: stem (base) at (0.5, 0.875)
            GUI.DrawTexture(new Rect(stem.x - w * 0.5f, stem.y - h * 0.875f, w, h), leafTex);
            GUI.matrix = keep;
        }

        public void ResetRoundUi()
        {
            warningActive = false;
            confetti.Clear();
            counterRoll.Reset();
        }

        // ───────────────────────── font & counter from «Снежный двор» ─────────────────────────

        /// <summary>
        /// «Снежный двор» font: Lilita One for Latin, digits and punctuation, Rounded M+ 1c Black for Cyrillic
        /// (fallback set in the font importer), then Segoe UI / emoji / CJK system fonts for anything else in nicks.
        /// </summary>
        public static Font GameFont { get; private set; }
        /// <summary>Lilita is already heavy: like the web game (font-synthesis:none) we never add fake bold.</summary>
        static FontStyle Weight => GameFont != null ? FontStyle.Normal : FontStyle.Bold;

        readonly RollingCounter counterRoll = new RollingCounter();
        /// <summary>Number currently shown on the top counter (animated). The real value is Round.Data.progress.</summary>
        public int ShownProgress => counterRoll.Printed;

        static readonly Color CounterFill = new Color32(0xFF, 0xDF, 0xAC, 0xFF);    // .snow-count strong color
        static readonly Color CounterOutline = new Color32(0x33, 0x25, 0x1F, 0xFF); // --outline
        static readonly Color CounterShadow = new Color32(0x12, 0x15, 0x1C, 0xD9);  // text-shadow

        static readonly System.Globalization.CultureInfo Ru = System.Globalization.CultureInfo.GetCultureInfo("ru-RU");
        /// <summary>Same grouping as Intl.NumberFormat('ru-RU',{useGrouping:'always'}): 1 000, 12 345.</summary>
        public static string FormatNumber(int n) => n.ToString("#,0", Ru);

        /// <summary>Text with an outline and a drop shadow, like the counter in «Снежный двор».</summary>
        void OutlinedLabel(Rect r, string text, GUIStyle st, Color fill, Color outline, Color shadow)
        {
            float o = Mathf.Max(1.5f, st.fontSize * 0.06f);
            var keep = st.normal.textColor;
            st.normal.textColor = shadow;
            MixedText.Label(new Rect(r.x, r.y + st.fontSize * 0.075f + o, r.width, r.height), text, st);
            st.normal.textColor = outline;
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                MixedText.Label(new Rect(r.x + Mathf.Cos(a) * o, r.y + Mathf.Sin(a) * o, r.width, r.height), text, st);
            }
            st.normal.textColor = fill;
            MixedText.Label(r, text, st);
            st.normal.textColor = keep;
        }

        public void ShowWarning(bool pinnedImmediately)
        {
            warningActive = true;
            warningPinnedFromStart = pinnedImmediately;
            warningShownAt = Time.unscaledTime;
        }

        public void HideWarning() => warningActive = false;

        public bool WarningVisible => warningActive;
        public bool WarningPinned => warningActive && (warningPinnedFromStart || Time.unscaledTime - warningShownAt > 3.7f);

        public void StartConfetti()
        {
            confetti.Clear();
            for (int side = 0; side < 2; side++)
                for (int i = 0; i < 90; i++)
                {
                    var b = new Bit
                    {
                        p = new Vector2(side == 0 ? -10f : Screen.width + 10f, Screen.height * Random.Range(0.55f, 0.85f)),
                        v = new Vector2((side == 0 ? 1 : -1) * Random.Range(250f, 700f), -Random.Range(450f, 1000f)) * (Screen.height / 1080f),
                        rot = Random.Range(0, 360f),
                        vr = Random.Range(-360f, 360f),
                        c = Color.HSVToRGB(Random.value, 0.65f, 1f),
                        size = new Vector2(Random.Range(8f, 16f), Random.Range(5f, 9f)) * (Screen.height / 1080f),
                    };
                    confetti.Add(b);
                }
            lastConfettiTime = Time.unscaledTime;
        }

        void Update()
        {
            // clicks on the test panel must not become bites
            bool over = false;
            if (gm != null && gm.TestMode && UnityEngine.InputSystem.Mouse.current != null)
            {
                var mp = UnityEngine.InputSystem.Mouse.current.position.ReadValue();
                over = panelRect.Contains(new Vector2(mp.x, Screen.height - mp.y));
            }
            BeaverController.UiBlocksMouse = over;

            float dt = Time.unscaledDeltaTime;
            if (gm != null && gm.Round != null) counterRoll.Update(gm.Round.Data.progress, dt);
            for (int i = 0; i < confetti.Count; i++)
            {
                var b = confetti[i];
                b.v.y += 900f * (Screen.height / 1080f) * dt;
                b.v.x *= 1f - 0.9f * dt;
                b.p += b.v * dt;
                b.rot += b.vr * dt;
                confetti[i] = b;
            }
            confetti.RemoveAll(b => b.p.y > Screen.height + 40f);
        }

        // ───────────────────────── drawing ─────────────────────────

        void SetupStyles()
        {
            s = Screen.height / 1080f;
            big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = Weight, fontSize = Mathf.RoundToInt(64 * s), wordWrap = true };
            big.normal.textColor = new Color(1f, 0.95f, 0.84f);
            mid = new GUIStyle(big) { fontSize = Mathf.RoundToInt(34 * s) };
            small = new GUIStyle(big) { fontSize = Mathf.RoundToInt(22 * s), fontStyle = FontStyle.Normal };
            counter = new GUIStyle(big) { fontSize = Mathf.RoundToInt(52 * s) };
            button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(30 * s), fontStyle = Weight, wordWrap = true };
            button.normal.background = plankLight;
            button.hover.background = MakeOnce(ref hoverTex, new Color(0.93f, 0.74f, 0.50f), new Color(0.62f, 0.42f, 0.22f));
            button.active.background = plank;
            button.normal.textColor = button.hover.textColor = new Color(0.30f, 0.16f, 0.07f);
            button.active.textColor = new Color(1f, 0.95f, 0.84f);
            button.border = new RectOffset(6, 6, 6, 6);
            buttonDisabled = new GUIStyle(button);
            buttonDisabled.normal.textColor = buttonDisabled.hover.textColor = new Color(0.45f, 0.35f, 0.28f);
            buttonDisabled.hover.background = plankLight;
        }
        Texture2D hoverTex;
        Texture2D MakeOnce(ref Texture2D t, Color a, Color b) { if (t == null) t = MakePlank(a, b); return t; }

        void OnGUI()
        {
            if (gm == null) return;
            if (GameFont != null) GUI.skin.font = GameFont;
            SetupStyles();
            if (menu3D == null) { menu3D = GetComponent<MainMenu3D>(); if (menu3D == null) menu3D = gameObject.AddComponent<MainMenu3D>(); }
            if (menu3D.Ready)
                menu3D.SetVisible((gm.State == GameState.Menu && !overlayScreen && !settingsScreen) || gm.State == GameState.TreeSelect);
            if (gm.State != GameState.Paused && gm.State != GameState.Menu && settingsScreen) { settingsScreen = false; PlayerPrefs.Save(); }
            switch (gm.State)
            {
                case GameState.Menu: DrawMainMenu(); break;
                case GameState.TreeSelect: if (!Draw3DMenu(false)) DrawTreeSelect(); break;
                case GameState.Playing: DrawNickLabels(); DrawRoundHud(); break;
                case GameState.Paused: DrawNickLabels(); DrawRoundHud(); DrawPause(); break;
                case GameState.Falling: DrawRoundHud(); break;
                case GameState.Winner: DrawWinner(); break;
                case GameState.Stats: DrawStats(); break;
            }
            DrawConfetti();
            if (gm.TestMode && gm.State != GameState.Paused) DrawTestPanel();
            var note = new GUIStyle(small) { alignment = TextAnchor.LowerRight, fontSize = Mathf.RoundToInt(16 * s) };
            note.normal.textColor = new Color(1, 1, 1, 0.55f);
            MixedText.Label(new Rect(0, 0, Screen.width - 12 * s, Screen.height - 8 * s), Loc.Get("proto_note"), note);
        }

        static readonly Color OutlineBrown = new Color(0.33f, 0.15f, 0.06f, 1f);
        /// <summary>Cream lettering with a thick dark-brown outline, as on the concept plaques.</summary>
        void Title(Rect r, string text, GUIStyle st) => MixedText.LabelOutlined(r, text, st, OutlineBrown, Mathf.Max(2f, st.fontSize * 0.075f));

        Rect C(float w, float h, float cy) => new Rect((Screen.width - w * s) / 2f, cy * s - h * s / 2f, w * s, h * s);

        void Plank(Rect r, Texture2D tex = null)
        {
            if (boardMain == null) { GUI.DrawTexture(r, tex ?? plank, ScaleMode.StretchToFill); return; }
            var board = tex == plankLight ? boardLight : tex == plankDark ? boardDark : boardMain;
            float srcBorder = board == boardMain ? 110f : 96f;
            float dst = Mathf.Clamp(Mathf.Min(r.height, r.width) * 0.32f, 10f * s, 64f * s);
            NineSlice(r, board, srcBorder, dst);
            // living twigs on the big boards (menus, notices, winner) — like the concept
            if (board == boardMain && r.height >= 120f * s && r.width >= 240f * s)
            {
                float tsz = Mathf.Clamp(r.height * 0.5f, 140f * s, 210f * s);
                float ph = (r.width * 0.013f) % 6.28f;
                Twig(r, 0, tsz, ph);
                Twig(r, 1, tsz * 0.85f, ph + 2f);
            }
        }

        bool overlayScreen;
        bool confirmNewStream;
        string copiedUrl;
        float copiedUntil;

        // ───────────────────────── 3D start screen (MainMenu3D) ─────────────────────────

        MainMenu3D menu3D;

        /// <summary>Title on the swinging sign and the labels of the 3D buttons; returns false if the models are missing.</summary>
        bool Draw3DMenu(bool main)
        {
            if (menu3D == null || !menu3D.Ready) return false;
            menu3D.Layout(main ? MainMenu3D.MainItems(SaveSystem.HasSave) : MainMenu3D.MapItems());
            menu3D.RefreshRects();
            var e = Event.current;

            // ONE MORE BITE on the board, turning with the swing
            var tr = menu3D.TitleRect;
            if (tr.width > 10f)
            {
                var keep = GUI.matrix;
                GUIUtility.RotateAroundPivot(menu3D.TitleAngle, tr.center);
                var logo = new GUIStyle(big) { fontSize = Mathf.RoundToInt(Mathf.Min(tr.height * 0.72f, tr.width * 0.115f)), wordWrap = false };
                Title(tr, "ONE MORE BITE", logo);
                GUI.matrix = keep;
            }
            if (!main)
            {
                var sub = new GUIStyle(mid) { fontSize = Mathf.RoundToInt(30 * s) };
                var first = menu3D.Views.Count > 0 ? menu3D.Views[0].screen : new Rect(0, Screen.height * 0.5f, Screen.width, 0);
                Title(new Rect(0, first.y - 78 * s, Screen.width, 50 * s), Loc.Get("choose_tree"), sub);
            }

            foreach (var v in menu3D.Views)
            {
                var r = v.screen;
                if (r.width < 4f) continue;
                bool over = v.enabled && (r.Contains(e.mousePosition) || v.id == MainMenu3D.ForcedHover);
                v.hoverTarget = over ? 1f : 0f;
                // label: grows smoothly on hover (up to +16 %), always inside its own plank
                var st = new GUIStyle(button) { wordWrap = false, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow };
                st.normal.background = null; st.hover.background = null; st.active.background = null;
                float baseSize = Mathf.Min(r.height * 0.62f, r.width * 0.075f);
                float k = Mathf.SmoothStep(0f, 1f, v.hover);
                st.fontSize = Mathf.RoundToInt(baseSize * (1f + 0.16f * k));
                var col = v.enabled ? Color.Lerp(new Color(0.30f, 0.16f, 0.07f), new Color(0.48f, 0.22f, 0.05f), k) : new Color(0.42f, 0.33f, 0.25f, 0.75f);
                MixedText.Draw(r, v.label, st, col);
                if (over && e.type == EventType.MouseDown && e.button == 0)
                {
                    e.Use();
                    Activate(v.id);
                }
            }
            return true;
        }

        void Activate(string id)
        {
            switch (id)
            {
                case "continue": gm.ContinueSaved(); break;
                case "newgame": gm.OpenTreeSelect(); break;      // choosing a map does not touch the saved round
                case "settings": settingsScreen = true; break;
                case "overlays": overlayScreen = true; confirmNewStream = false; break;
                case "test_gifts": gm.EnterTestMode(); break;
                case "back": gm.EnterMenu(); break;
                case "quit":
#if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying = false;
#else
                    Application.Quit();
#endif
                    break;
                default:
                    if (id.StartsWith("map_") && int.TryParse(id.Substring(4), out int i))
                        gm.StartNewRound((TreeId)i);                  // only now the single save is replaced
                    break;
            }
        }

        void DrawMainMenu()
        {
            if (overlayScreen) { DrawOverlayScreen(); return; }
            if (settingsScreen) { DrawSettings(); return; }
            if (Draw3DMenu(true)) return;
            var r = new Rect(80 * s, 60 * s, 560 * s, 900 * s);
            Plank(r);
            var logo = new GUIStyle(big) { fontSize = Mathf.RoundToInt(88 * s) };
            Title(new Rect(r.x, r.y + 28 * s, r.width, 190 * s), "ONE MORE\nBITE", logo);
            float y = r.y + 245 * s;
            const float step = 100f, bh = 82f;
            var br = new System.Func<float, Rect>(yy => new Rect(r.x + 70 * s, yy, r.width - 140 * s, bh * s));
            if (SaveSystem.HasSave)
            {
                if (MixedText.Button(br(y), Loc.Get("continue"), button)) gm.ContinueSaved();
                y += step * s;
            }
            if (MixedText.Button(br(y), Loc.Get("play"), button)) gm.OpenTreeSelect();
            y += step * s;
            if (MixedText.Button(br(y), Loc.Get("settings"), button)) settingsScreen = true;
            y += step * s;
            if (MixedText.Button(br(y), Loc.Get("overlays"), button)) { overlayScreen = true; confirmNewStream = false; }
            y += step * s;
            if (MixedText.Button(br(y), Loc.Get("test_gifts"), button)) gm.EnterTestMode();
            y += step * s;
            if (MixedText.Button(br(y), Loc.Get("quit"), button))
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        // ───────────────────────── «Настройки»: gift durations, sound volumes, language ─────────────────────────

        bool settingsScreen;

        void DrawSettings()
        {
            var r = C(1320, 940, 540);
            Plank(r);
            Title(new Rect(r.x, r.y + 22 * s, r.width, 90 * s), Loc.Get("settings"), big);
            var head = new GUIStyle(mid) { fontSize = Mathf.RoundToInt(34 * s) };
            var lab = new GUIStyle(mid) { alignment = TextAnchor.MiddleLeft, fontSize = Mathf.RoundToInt(28 * s) };
            var val = new GUIStyle(lab) { alignment = TextAnchor.MiddleCenter };
            float colW = (r.width - 180 * s) / 2f;
            float lx = r.x + 60 * s, rx = lx + colW + 60 * s;

            // left column: gift durations (seconds, saved for the next launch)
            float y = r.y + 140 * s;
            var box = new Rect(lx, y, colW, 420 * s);
            Plank(box, plankDark);
            Title(new Rect(box.x, box.y + 14 * s, box.width, 60 * s), Loc.Get("gift_times"), head);
            float ry = box.y + 100 * s;
            DurationSetting(new Rect(box.x + 24 * s, ry, box.width - 48 * s, 70 * s), Loc.Get("woodpecker"), ref gm.Settings.woodpeckerSeconds, lab, val); ry += 95 * s;
            DurationSetting(new Rect(box.x + 24 * s, ry, box.width - 48 * s, 70 * s), Loc.Get("helper"), ref gm.Settings.helperSeconds, lab, val); ry += 95 * s;
            DurationSetting(new Rect(box.x + 24 * s, ry, box.width - 48 * s, 70 * s), Loc.Get("chainsaw"), ref gm.Settings.chainsawSeconds, lab, val);

            // right column: sound (applied at once, kept between launches)
            var sbox = new Rect(rx, y, colW, 420 * s);
            Plank(sbox, plankDark);
            Title(new Rect(sbox.x, sbox.y + 14 * s, sbox.width, 60 * s), Loc.Get("sound"), head);
            float sy = sbox.y + 92 * s;
            string[] keys = { "vol_master", "vol_music", "vol_ambience", "vol_effects" };
            for (int i = 0; i < 4; i++)
            {
                var ch = (SoundSettings.Channel)i;
                MixedText.Label(new Rect(sbox.x + 28 * s, sy, sbox.width - 56 * s, 34 * s), Loc.Get(keys[i]), lab);
                float v = WoodSlider(new Rect(sbox.x + 36 * s, sy + 38 * s, sbox.width - 190 * s, 30 * s), SoundSettings.Get(ch), 7100 + i);
                SoundSettings.Set(ch, v);
                MixedText.Label(new Rect(sbox.xMax - 122 * s, sy + 30 * s, 100 * s, 44 * s), Mathf.RoundToInt(v * 100f) + "%", val);
                sy += 80 * s;
            }

            // language
            float ly = y + 450 * s;
            MixedText.Label(new Rect(lx, ly, colW * 0.45f, 80 * s), Loc.Get("language") + ":", lab);
            if (MixedText.Button(new Rect(lx + colW * 0.45f, ly, colW * 0.55f, 80 * s), Loc.Get("lang_name"), button))
            {
                Loc.Current = Loc.Current == Lang.RU ? Lang.EN : Lang.RU;
                StatsStore.Publish(); // overlay titles follow the game language
            }
            if (MixedText.Button(new Rect(r.x + r.width / 2 - 170 * s, r.yMax - 120 * s, 340 * s, 86 * s), Loc.Get("back"), button))
            {
                settingsScreen = false;
                PlayerPrefs.Save();
            }
        }

        void DurationSetting(Rect row, string label, ref float seconds, GUIStyle lab, GUIStyle val)
        {
            MixedText.Label(new Rect(row.x, row.y, row.width * 0.56f, row.height), label, lab);
            float bx = row.x + row.width * 0.56f, bw = row.height;
            var pm = new GUIStyle(button) { fontSize = Mathf.RoundToInt(row.height * 0.62f) };
            if (MixedText.Button(new Rect(bx, row.y, bw, row.height), "−", pm)) { seconds = Mathf.Max(1f, seconds - 1f); gm.SaveSettings(); }
            MixedText.Label(new Rect(bx + bw, row.y, row.width * 0.44f - bw * 2, row.height), Loc.Get("sec", seconds.ToString("0")), val);
            if (MixedText.Button(new Rect(row.xMax - bw, row.y, bw, row.height), "+", pm)) { seconds = Mathf.Min(120f, seconds + 1f); gm.SaveSettings(); }
        }

        /// <summary>Slider made of wood: dark groove, light filled part, round light knob. Click or drag anywhere on it.</summary>
        float WoodSlider(Rect r, float value, int hint)
        {
            int id = GUIUtility.GetControlID(hint, FocusType.Passive, r);
            var e = Event.current;
            var hit = new Rect(r.x - 10 * s, r.y - 12 * s, r.width + 20 * s, r.height + 24 * s);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown:
                    if (hit.Contains(e.mousePosition) && e.button == 0) { GUIUtility.hotControl = id; value = Mathf.InverseLerp(r.x, r.xMax, e.mousePosition.x); GUI.changed = true; e.Use(); }
                    break;
                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == id) { value = Mathf.InverseLerp(r.x, r.xMax, e.mousePosition.x); GUI.changed = true; e.Use(); }
                    break;
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == id) { GUIUtility.hotControl = 0; e.Use(); }
                    break;
                case EventType.Repaint:
                    var groove = new Rect(r.x, r.y + r.height * 0.25f, r.width, r.height * 0.5f);
                    NineSlice(groove, boardDark != null ? boardDark : plankDark, 96f, groove.height * 0.5f);
                    if (value > 0.01f)
                    {
                        var fill = new Rect(groove.x, groove.y, Mathf.Max(groove.height, groove.width * value), groove.height);
                        NineSlice(fill, boardLight != null ? boardLight : plankLight, 96f, fill.height * 0.5f);
                    }
                    float kx = Mathf.Lerp(r.x, r.xMax, value), kr = r.height * 0.75f;
                    var knob = new Rect(kx - kr, r.center.y - kr, kr * 2, kr * 2);
                    GUI.color = OutlineBrown; GUI.DrawTexture(new Rect(knob.x - 2, knob.y - 1, knob.width + 4, knob.height + 4), circle);
                    GUI.color = new Color(0.95f, 0.78f, 0.55f); GUI.DrawTexture(knob, circle);
                    GUI.color = Color.white;
                    break;
            }
            return Mathf.Clamp01(value);
        }

        /// <summary>«Оверлеи для эфира»: two independent links with copy buttons, live preview, «Новый эфир».</summary>
        void DrawOverlayScreen()
        {
            var r = C(1500, 960, 540);
            Plank(r);
            MixedText.Label(new Rect(r.x, r.y + 18 * s, r.width, 70 * s), Loc.Get("overlays"), mid);
            var srv = gm.Server;
            var t = new GUIStyle(small) { alignment = TextAnchor.MiddleLeft, fontSize = Px(24), wordWrap = false };
            var link = new GUIStyle(t) { fontSize = Px(22) };
            link.normal.textColor = new Color(1f, 0.87f, 0.6f);
            var b = new GUIStyle(button) { fontSize = Px(24) };
            float x0 = r.x + 50 * s, w = r.width - 100 * s;

            if (srv == null || !srv.Running)
            {
                MixedText.Label(new Rect(x0, r.y + 100 * s, w, 60 * s), Loc.Get("server_error") + " " + srv?.LastError, t);
            }
            else
            {
                float y = r.y + 100 * s;
                foreach (var (label, url) in new[] { (Loc.Get("overlay_wins"), srv.WinsUrl), (Loc.Get("overlay_donors"), srv.DonorsUrl) })
                {
                    MixedText.Label(new Rect(x0, y, 330 * s, 60 * s), label, t);
                    var lr = new Rect(x0 + 330 * s, y + 6 * s, w - 330 * s - 300 * s, 48 * s);
                    GUI.color = new Color(0, 0, 0, 0.35f); GUI.DrawTexture(lr, white); GUI.color = Color.white;
                    MixedText.Label(new Rect(lr.x + 12 * s, lr.y, lr.width - 12 * s, lr.height), url, link);
                    bool justCopied = copiedUrl == url && Time.unscaledTime < copiedUntil;
                    if (MixedText.Button(new Rect(x0 + w - 280 * s, y, 280 * s, 60 * s), justCopied ? Loc.Get("copied") : Loc.Get("copy"), b))
                    {
                        GUIUtility.systemCopyBuffer = url;
                        copiedUrl = url; copiedUntil = Time.unscaledTime + 2f;
                    }
                    y += 76 * s;
                }
                MixedText.Label(new Rect(x0, y, w, 70 * s), Loc.Get("overlay_hint"), new GUIStyle(t) { fontSize = Px(18), wordWrap = true, alignment = TextAnchor.UpperLeft });
            }

            // live preview of both tops (what the overlays show right now)
            float py = r.y + 372 * s, colW = (w - 40 * s) / 2f;
            DrawTopPreview(new Rect(x0, py, colW, 420 * s), Loc.Get("overlay_wins"), StatsStore.Wins.Top(5), "👑");
            DrawTopPreview(new Rect(x0 + colW + 40 * s, py, colW, 420 * s), Loc.Get("overlay_donors"), StatsStore.Donors.Top(5), "🪙");

            float by = r.yMax - 120 * s;
            if (!confirmNewStream)
            {
                if (MixedText.Button(new Rect(x0, by, 420 * s, 80 * s), Loc.Get("new_stream"), b)) confirmNewStream = true;
            }
            else
            {
                MixedText.Label(new Rect(x0, by - 50 * s, w, 44 * s), Loc.Get("new_stream_confirm"), t);
                if (MixedText.Button(new Rect(x0, by, 300 * s, 80 * s), Loc.Get("yes_reset"), b)) { StatsStore.NewStream(); confirmNewStream = false; gm.Log("Новый эфир: топ дарителей обнулён"); }
                if (MixedText.Button(new Rect(x0 + 320 * s, by, 240 * s, 80 * s), Loc.Get("no"), b)) confirmNewStream = false;
            }
            if (MixedText.Button(new Rect(r.xMax - 330 * s, by, 280 * s, 80 * s), Loc.Get("back"), b)) { overlayScreen = false; confirmNewStream = false; }
        }

        void DrawTopPreview(Rect r, string title, List<LeaderEntry> top, string icon)
        {
            GUI.color = new Color(0, 0, 0, 0.25f); GUI.DrawTexture(r, white); GUI.color = Color.white;
            var h = new GUIStyle(small) { fontSize = Px(26), alignment = TextAnchor.MiddleCenter };
            var row = new GUIStyle(small) { fontSize = Px(22), alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };
            var right = new GUIStyle(row) { alignment = TextAnchor.MiddleRight };
            MixedText.Label(new Rect(r.x, r.y + 6 * s, r.width, 50 * s), title, h);
            if (top.Count == 0) MixedText.Label(new Rect(r.x, r.y + 80 * s, r.width, 50 * s), Loc.Get("empty_top"), new GUIStyle(h) { fontSize = Px(20) });
            for (int i = 0; i < top.Count; i++)
            {
                var rr = new Rect(r.x + 14 * s, r.y + 66 * s + i * 68 * s, r.width - 28 * s, 60 * s);
                Plank(rr, plankDark);
                MixedText.Label(new Rect(rr.x + 14 * s, rr.y, 50 * s, rr.height), (i + 1) + ".", row);
                MixedText.Label(new Rect(rr.x + 66 * s, rr.y, rr.width - 230 * s, rr.height), "@" + Ellipsize(top[i].nick, 26), row);
                MixedText.Label(new Rect(rr.xMax - 170 * s, rr.y, 156 * s, rr.height), FormatNumber((int)top[i].value) + " " + icon, right);
            }
        }

        void DrawTreeSelect()
        {
            var r = C(760, 900, 540);
            Plank(r);
            Title(new Rect(r.x, r.y + 20 * s, r.width, 80 * s), Loc.Get("choose_tree"), mid);
            float y = r.y + 110 * s;
            for (int i = 0; i < TreeCatalog.Count; i++)
            {
                var sp = TreeCatalog.Get((TreeId)i);
                string name = (i + 1) + ". " + (Loc.Current == Lang.RU ? sp.NameRu : sp.NameEn);
                bool available = sp.Id == TreeId.Birch; // other locations are built in stage 5
                var br = new Rect(r.x + 80 * s, y, r.width - 160 * s, 74 * s);
                if (available)
                {
                    if (MixedText.Button(br, name, button)) gm.StartNewRound(sp.Id);
                }
                else MixedText.Button(br, name + "  (" + Loc.Get("not_yet") + ")", buttonDisabled);   // dimmed, does nothing
                y += 86 * s;
            }
            if (MixedText.Button(new Rect(r.x + 200 * s, r.yMax - 100 * s, r.width - 400 * s, 70 * s), Loc.Get("back"), button)) gm.EnterMenu();
        }

        void DrawRoundHud()
        {
            if (gm.Round == null) return;
            var d = gm.Round.Data;
            var cr = C(300, 92, 62);
            Plank(cr);
            // animated like «Снежный двор»; ShownProgress is advanced in Update toward the exact Round.Data.progress
            if (!counterRoll.HasValue) counterRoll.Update(d.progress, 0f);
            OutlinedLabel(cr, FormatNumber(counterRoll.Printed), counter, CounterFill, CounterOutline, CounterShadow);

            float nextY = 62 + 46 + 14;
            if (d.ice > 0)
            {
                var ir = C(420, 56, nextY + 28);
                GUI.color = new Color(0.75f, 0.9f, 1f);
                Plank(ir, plankLight);
                GUI.color = Color.white;
                var iceStyle = new GUIStyle(small) { fontStyle = Weight, fontSize = Mathf.RoundToInt(28 * s) };
                iceStyle.normal.textColor = new Color(0.1f, 0.25f, 0.45f);
                MixedText.Label(ir, Loc.Get("thaw", d.ice), iceStyle);
                nextY += 70;
            }
            if (warningActive) DrawWarning(nextY);
            DrawEventPlaques();
            if (gm.TestMode)
            {
                var badge = new GUIStyle(small) { fontStyle = Weight, fontSize = Mathf.RoundToInt(24 * s) };
                badge.normal.textColor = new Color(1f, 0.85f, 0.3f);
                var br = new Rect(20 * s, Screen.height - 70 * s, 520 * s, 50 * s);
                GUI.color = new Color(0, 0, 0, 0.55f); GUI.DrawTexture(br, white); GUI.color = Color.white;
                MixedText.Label(br, Loc.Get("test_badge"), badge);
            }
        }

        // ───────────────────────── viewer effects: nicks and plaques ─────────────────────────

        readonly List<Rect> placed = new List<Rect>();

        /// <summary>Scaled font size that never gets unreadably small in a small Game window.</summary>
        int Px(float size1080) => Mathf.Max(13, Mathf.RoundToInt(size1080 * s));

        static string Ellipsize(string nick, int maxElements)
        {
            if (string.IsNullOrEmpty(nick)) return "";
            var si = new System.Globalization.StringInfo(nick);
            if (si.LengthInTextElements <= maxElements) return nick;
            return si.SubstringByTextElements(0, maxElements - 1) + "…";
        }

        void DrawNickLabels()
        {
            var cam = Camera.main;
            if (cam == null || gm.Effects == null) return;
            var st = new GUIStyle(small) { fontStyle = Weight, fontSize = Px(20), wordWrap = false, clipping = TextClipping.Clip };
            // keep nick tags out of the counter / warning area and stop them piling on top of each other
            float topLimit = (gm.Round != null && gm.Round.Data.ice > 0 ? 180f : 112f) * s;
            if (WarningPinned) topLimit += 130f * s;
            placed.Clear();
            foreach (var l in gm.Effects.Labels)
            {
                var sp = cam.WorldToScreenPoint(l.world);
                if (sp.z <= 0f) continue;
                string text = "@" + Ellipsize(l.nick, 22);
                var size = st.CalcSize(new GUIContent(text));
                float w = Mathf.Min(size.x + 18 * s, 360 * s), h = Mathf.Max(34 * s, st.fontSize + 10);
                var r = new Rect(sp.x - w / 2f, Mathf.Max(topLimit, Screen.height - sp.y - h), w, h);
                for (int guard = 0; guard < 8; guard++)
                {
                    bool hit = false;
                    foreach (var p in placed) if (p.Overlaps(r)) { r.y = p.yMax + 2f; hit = true; break; }
                    if (!hit) break;
                }
                placed.Add(r);
                GUI.color = new Color(0.18f, 0.10f, 0.05f, 0.75f * l.alpha);
                GUI.DrawTexture(r, plankDark);
                GUI.color = new Color(1, 1, 1, l.alpha);
                MixedText.Label(r, text, st);
                GUI.color = Color.white;
            }
        }

        void DrawEventPlaques()
        {
            var items = new List<string>();
            if (gm.Engine != null)
                foreach (var e in gm.Engine.State.active)
                {
                    if (e.kind == ActionKind.Rain) items.Add(Loc.Get("plaque_rain") + " · @" + Ellipsize(e.ev.sender?.nick, 22) + "  −" + e.total);
                    else if (e.kind == ActionKind.Reconstruct) items.Add(Loc.Get("plaque_reconstruct") + " · @" + Ellipsize(e.ev.sender?.nick, 22) + "  −" + e.total);
                }
            foreach (var p in gm.EventPlaques)
                if (p.kind == ActionKind.Freeze) items.Add(Loc.Get("plaque_freeze") + " · @" + Ellipsize(p.nick, 22) + "  +" + GiftSettings.FreezeAmount);
            float y = 24 * s;
            var st = new GUIStyle(small) { fontStyle = Weight, fontSize = Mathf.RoundToInt(22 * s), alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip, padding = new RectOffset(Mathf.RoundToInt(16 * s), 8, 0, 0) };
            foreach (var t in items)
            {
                var r = new Rect(24 * s, y, 470 * s, 46 * s);
                Plank(r);
                MixedText.Label(r, t, st);
                y += 54 * s;
            }
        }

        // ───────────────────────── test panel (simulator) ─────────────────────────

        static readonly (string id, string nick)[] SampleViewers =
        {
            ("tv-01", "ёжик"), ("tv-02", "зайчик"), ("tv-03", "бегемот_из_леса"), ("tv-04", "енот"), ("tv-05", "лисичка"),
            ("tv-06", "Ада Лавлейс 🌸✨"), ("tv-07", "очень_длинный_ник_зрителя_который_точно_не_помещается_в_одну_строку_2026"),
            ("tv-08", "sun ☀"), ("tv-09", "李小龙"), ("tv-10", "Ωmega_Δelta"),
        };
        int viewerIndex;
        bool asStreamer;
        string amountText = "10", percentText = "10", rainText = "50", reconstructText = "250";
        ViewerEvent lastTestEvent;
        Vector2 panelScroll;
        Rect panelRect;
        int testCounter;

        public static string StreamerNick
        {
            get => PlayerPrefs.GetString("omb_streamer_nick", "Лиза");
            set { PlayerPrefs.SetString("omb_streamer_nick", value); PlayerPrefs.Save(); }
        }

        Contributor CurrentSender()
        {
            if (asStreamer) return new Contributor { kind = ContributorKind.Streamer, viewerId = "streamer", nick = StreamerNick, avatarUrl = "" };
            var v = SampleViewers[viewerIndex];
            return Contributor.Viewer(v.id, v.nick, "");
        }

        ViewerEvent NewTestEvent(ActionKind k, Contributor sender, int value = 0) => new ViewerEvent
        {
            eventId = "test-" + System.DateTime.Now.Ticks + "-" + (++testCounter),
            action = k,
            sender = sender,
            value = value,
            isTest = true,
        };

        void Send(ActionKind k, int value = 0)
        {
            lastTestEvent = NewTestEvent(k, CurrentSender(), value);
            gm.ReceiveEvent(lastTestEvent);
        }

        static int ParseInt(string t, int fallback) => int.TryParse(t, out var v) && v > 0 ? v : fallback;

        void DrawTestPanel()
        {
            float w = Mathf.Max(470 * s, Mathf.Min(420f, Screen.width * 0.42f));
            panelRect = new Rect(Screen.width - w - 12 * s, 12 * s, w, Screen.height - 24 * s);
            GUI.color = new Color(1, 1, 1, 0.96f);
            Plank(panelRect, plankDark);
            GUI.color = Color.white;

            // the Snowyard font is wider than the old default: smaller sizes, no mid-word wrapping on buttons
            var h = new GUIStyle(small) { fontStyle = Weight, fontSize = Px(20), alignment = TextAnchor.MiddleLeft, wordWrap = true };
            var t = new GUIStyle(small) { fontSize = Px(15), alignment = TextAnchor.MiddleLeft, wordWrap = true };
            var b = new GUIStyle(button) { fontSize = Px(15), wordWrap = false, clipping = TextClipping.Clip, padding = new RectOffset(4, 4, 2, 2) };
            var tf = new GUIStyle(GUI.skin.textField) { fontSize = Px(16), alignment = TextAnchor.MiddleCenter };
            float bh = Mathf.Max(38 * s, b.fontSize * 2.2f);

            GUILayout.BeginArea(new Rect(panelRect.x + 12 * s, panelRect.y + 10 * s, panelRect.width - 24 * s, panelRect.height - 20 * s));
            panelScroll = GUILayout.BeginScrollView(panelScroll);
            MixedText.LayoutLabel(Loc.Get("test_title"), h);

            // sender
            GUILayout.BeginHorizontal();
            if (MixedText.LayoutButton("<", b, GUILayout.Width(44 * s), GUILayout.Height(bh))) { asStreamer = false; viewerIndex = (viewerIndex + SampleViewers.Length - 1) % SampleViewers.Length; }
            MixedText.LayoutLabel((asStreamer ? Loc.Get("t_manual", StreamerNick) : "@" + Ellipsize(SampleViewers[viewerIndex].nick, 26)), t, GUILayout.Height(bh));
            if (MixedText.LayoutButton(">", b, GUILayout.Width(44 * s), GUILayout.Height(bh))) { asStreamer = false; viewerIndex = (viewerIndex + 1) % SampleViewers.Length; }
            GUILayout.EndHorizontal();
            asStreamer = MixedText.LayoutToggle(asStreamer, " " + Loc.Get("test_as_streamer"), t);

            // gifts
            MixedText.LayoutLabel(Loc.Get("test_gifts_header"), h);
            Row(b, bh, (Loc.Get("t_axe"), () => Send(ActionKind.Axe)), (Loc.Get("t_woodpecker"), () => Send(ActionKind.Woodpecker)));
            Row(b, bh, (Loc.Get("t_chainsaw"), () => Send(ActionKind.Chainsaw)), (Loc.Get("t_helper"), () => Send(ActionKind.Helper)));
            Row(b, bh, (Loc.Get("t_freeze"), () => Send(ActionKind.Freeze)), (Loc.Get("t_restart"), () => Send(ActionKind.FullRestart)));
            GUILayout.BeginHorizontal();
            if (MixedText.LayoutButton(Loc.Get("t_rain"), b, GUILayout.Height(bh))) Send(ActionKind.Rain, ParseInt(rainText, 50));
            rainText = GUILayout.TextField(rainText, 5, tf, GUILayout.Width(70 * s), GUILayout.Height(bh));
            if (MixedText.LayoutButton(Loc.Get("t_repair"), b, GUILayout.Height(bh))) Send(ActionKind.Reconstruct, ParseInt(reconstructText, 250));
            reconstructText = GUILayout.TextField(reconstructText, 5, tf, GUILayout.Width(70 * s), GUILayout.Height(bh));
            GUILayout.EndHorizontal();

            // commands
            MixedText.LayoutLabel(Loc.Get("test_commands_header"), h);
            GUILayout.BeginHorizontal();
            MixedText.LayoutLabel("N =", t, GUILayout.Width(40 * s), GUILayout.Height(bh));
            amountText = GUILayout.TextField(amountText, 6, tf, GUILayout.Width(80 * s), GUILayout.Height(bh));
            MixedText.LayoutLabel("% =", t, GUILayout.Width(40 * s), GUILayout.Height(bh));
            percentText = GUILayout.TextField(percentText, 3, tf, GUILayout.Width(70 * s), GUILayout.Height(bh));
            GUILayout.EndHorizontal();
            Row(b, bh, (Loc.Get("t_dmg_n"), () => Send(ActionKind.DamageAmount, ParseInt(amountText, 10))), (Loc.Get("t_dmg_p"), () => Send(ActionKind.DamagePercent, ParseInt(percentText, 10))));
            Row(b, bh, (Loc.Get("t_heal_n"), () => Send(ActionKind.HealAmount, ParseInt(amountText, 10))), (Loc.Get("t_heal_p"), () => Send(ActionKind.HealPercent, ParseInt(percentText, 10))));
            Row(b, bh, (Loc.Get("t_dmg_100"), () => Send(ActionKind.DamagePercent, 100)), (Loc.Get("t_repeat"), () => { if (lastTestEvent != null) gm.ReceiveEvent(lastTestEvent.Clone()); }));

            // scenario checks from the concept
            MixedText.LayoutLabel(Loc.Get("test_scenarios_header"), h);
            Row(b, bh, (Loc.Get("t_two_wp"), () =>
            {
                gm.ReceiveEvent(NewTestEvent(ActionKind.Woodpecker, Contributor.Viewer("tv-01", SampleViewers[0].nick, "")));
                gm.ReceiveEvent(NewTestEvent(ActionKind.Woodpecker, Contributor.Viewer("tv-02", SampleViewers[1].nick, "")));
            }), (Loc.Get("t_two_follow"), () =>
            {
                gm.ReceiveEvent(NewTestEvent(ActionKind.Axe, Contributor.Viewer("tv-03", SampleViewers[2].nick, "")));
                gm.ReceiveEvent(NewTestEvent(ActionKind.Axe, Contributor.Viewer("tv-05", SampleViewers[4].nick, "")));
            }));
            Row(b, bh, (Loc.Get("t_18_helpers"), () =>
            {
                for (int i = 0; i < 18; i++)
                {
                    var v = SampleViewers[i % SampleViewers.Length];
                    gm.ReceiveEvent(NewTestEvent(ActionKind.Helper, Contributor.Viewer(v.id, v.nick, "")));
                }
            }), (Loc.Get("t_6_saws"), () =>
            {
                for (int i = 0; i < 6; i++)
                {
                    var v = SampleViewers[(i + 3) % SampleViewers.Length];
                    gm.ReceiveEvent(NewTestEvent(ActionKind.Chainsaw, Contributor.Viewer(v.id, v.nick, "")));
                }
            }));

            // durations (persisted setting)
            MixedText.LayoutLabel(Loc.Get("test_durations_header"), h);
            DurationRow(Loc.Get("woodpecker"), ref gm.Settings.woodpeckerSeconds, t, b, bh);
            DurationRow(Loc.Get("helper"), ref gm.Settings.helperSeconds, t, b, bh);
            DurationRow(Loc.Get("chainsaw"), ref gm.Settings.chainsawSeconds, t, b, bh);

            // status
            if (gm.Engine != null)
            {
                var es = gm.Engine.State;
                MixedText.LayoutLabel(Loc.Get("t_status", es.active.Count, gm.Engine.ActiveCount(ActionKind.Helper), es.spatialQueue.Count, es.helperQueue.Count, es.healQueue.Count), t);
            }
            foreach (var line in gm.EventLog) MixedText.LayoutLabel(line, t);

            if (MixedText.LayoutButton(Loc.Get("test_exit"), button, GUILayout.Height(56 * s))) gm.ExitTestMode();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void Row(GUIStyle b, float bh, params (string label, System.Action act)[] items)
        {
            GUILayout.BeginHorizontal();
            foreach (var it in items)
                if (MixedText.LayoutButton(it.label, b, GUILayout.Height(bh))) it.act();
            GUILayout.EndHorizontal();
        }

        void DurationRow(string label, ref float seconds, GUIStyle t, GUIStyle b, float bh)
        {
            GUILayout.BeginHorizontal();
            MixedText.LayoutLabel(label, t, GUILayout.Width(150 * s), GUILayout.Height(bh));
            if (MixedText.LayoutButton("−", b, GUILayout.Width(50 * s), GUILayout.Height(bh))) { seconds = Mathf.Max(1f, seconds - 1f); gm.SaveSettings(); }
            MixedText.LayoutLabel(Loc.Get("sec", seconds.ToString("0")), t, GUILayout.Width(70 * s), GUILayout.Height(bh));
            if (MixedText.LayoutButton("+", b, GUILayout.Width(50 * s), GUILayout.Height(bh))) { seconds = Mathf.Min(120f, seconds + 1f); gm.SaveSettings(); }
            GUILayout.EndHorizontal();
        }

        void DrawWarning(float pinnedTopY)
        {
            float t = Time.unscaledTime - warningShownAt;
            if (warningPinnedFromStart) t = 100f;
            // phase 1 (0–3 s): big in the centre, pops in; phase 2 (3–3.7 s): shrinks to the top; then pinned + soft pulse
            float pop = Mathf.Clamp01(t / 0.25f);
            float bigScale = Mathf.Lerp(0.6f, 1f, 1f - (1f - pop) * (1f - pop));
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 3f) / 0.7f));
            float w = Mathf.Lerp(1100f, 560f, k), h = Mathf.Lerp(260f, 110f, k);
            float cy = Mathf.Lerp(540f, pinnedTopY + 60f, k);
            float scale = k < 1f ? bigScale : 1f + 0.035f * Mathf.Sin((t - 3.7f) * Mathf.PI * 2f / 3f) * Mathf.Sin((t - 3.7f) * Mathf.PI * 2f / 3f);
            var r = C(w * scale, h * scale, cy);
            Plank(r);
            var title = new GUIStyle(big) { fontSize = Mathf.RoundToInt(Mathf.Lerp(80f, 38f, k) * scale * s) };
            var sub = new GUIStyle(small) { fontSize = Mathf.RoundToInt(Mathf.Lerp(32f, 22f, k) * scale * s) };
            Title(new Rect(r.x, r.y + r.height * 0.08f, r.width, r.height * 0.6f), Loc.Get("cracking"), title);
            MixedText.Label(new Rect(r.x, r.y + r.height * 0.62f, r.width, r.height * 0.3f), Loc.Get("cracking_sub"), sub);
        }

        void DrawPause()
        {
            GUI.color = new Color(0, 0, 0, 0.35f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), white);
            GUI.color = Color.white;
            if (settingsScreen) { DrawSettings(); return; }
            var r = C(620, 720, 560);
            Plank(r);
            Title(new Rect(r.x, r.y + 20 * s, r.width, 90 * s), Loc.Get("pause"), big);
            float y = r.y + 140 * s;
            if (MixedText.Button(new Rect(r.x + 80 * s, y, r.width - 160 * s, 80 * s), Loc.Get("resume"), button)) gm.Resume();
            y += 100 * s;
            if (MixedText.Button(new Rect(r.x + 80 * s, y, r.width - 160 * s, 80 * s), gm.TestMode ? Loc.Get("test_exit") : Loc.Get("test_gifts"), button))
            {
                if (gm.TestMode) { gm.Resume(); gm.ExitTestMode(); } else gm.EnterTestMode();
            }
            y += 100 * s;
            if (MixedText.Button(new Rect(r.x + 80 * s, y, r.width - 160 * s, 80 * s), Loc.Get("settings"), button)) settingsScreen = true;
            y += 100 * s;
            if (MixedText.Button(new Rect(r.x + 80 * s, y, r.width - 160 * s, 80 * s), Loc.Get("start_over"), button)) gm.RestartCurrentTree();
            y += 100 * s;
            if (MixedText.Button(new Rect(r.x + 80 * s, y, r.width - 160 * s, 80 * s), Loc.Get("main_menu"), button)) gm.EnterMenu();
        }

        void DrawWinner()
        {
            var d = gm.Round.Data;
            var r = C(900, 420, 470);
            Plank(r);
            Title(new Rect(r.x, r.y + 25 * s, r.width, 80 * s), Loc.Get("felled_by"), mid);
            bool beaver = d.winner == null || d.winner.kind == ContributorKind.Beaver;
            string name = beaver ? Loc.Get("beaver") : "@" + d.winner.nick;
            // avatar (neutral icon until avatars are loaded in stage 3/6)
            var av = new Rect(r.x + 90 * s, r.y + 130 * s, 150 * s, 150 * s);
            GUI.color = beaver ? BeaverRig.Fur : new Color(0.75f, 0.85f, 0.95f);
            GUI.DrawTexture(av, circle);
            GUI.color = Color.white;
            MixedText.Label(av, beaver ? Loc.Get("beaver").Substring(0, 1) : "?", big);
            Title(new Rect(av.xMax + 20 * s, r.y + 120 * s, r.xMax - av.xMax - 60 * s, 170 * s), name, big);
            if (MixedText.Button(new Rect(r.x + r.width / 2 - 160 * s, r.yMax - 110 * s, 320 * s, 80 * s), Loc.Get("next"), button)) gm.WinnerContinue();
        }

        void DrawStats()
        {
            var d = gm.Round.Data;
            var r = C(1000, 820, 540);
            Plank(r);
            Title(new Rect(r.x, r.y + 30 * s, r.width, 90 * s), Loc.Get("total_bites", FormatNumber(d.progress)), big);
            Title(new Rect(r.x, r.y + 140 * s, r.width, 60 * s), Loc.Get("top5"), mid);
            var top = gm.Round.TopContributors(5);
            float y = r.y + 210 * s;
            if (top.Count == 0) MixedText.Label(new Rect(r.x, y, r.width, 60 * s), Loc.Get("no_viewers"), small);
            for (int i = 0; i < top.Count; i++)
            {
                var row = new Rect(r.x + 80 * s, y, r.width - 160 * s, 62 * s);
                Plank(row, plankDark);
                var left = new GUIStyle(mid) { alignment = TextAnchor.MiddleLeft, fontSize = Mathf.RoundToInt(28 * s) };
                var right = new GUIStyle(left) { alignment = TextAnchor.MiddleRight };
                MixedText.Label(new Rect(row.x + 20 * s, row.y, 60 * s, row.height), (i + 1) + ".", left);
                MixedText.Label(new Rect(row.x + 90 * s, row.y, row.width - 260 * s, row.height), "@" + top[i].nick, left);
                MixedText.Label(new Rect(row.xMax - 160 * s, row.y, 140 * s, row.height), FormatNumber(top[i].amount), right);
                y += 72 * s;
            }
            float by = r.yMax - 130 * s;
            if (MixedText.Button(new Rect(r.x + 60 * s, by, r.width / 2 - 90 * s, 90 * s), Loc.Get("repeat"), button)) gm.RestartCurrentTree();
            if (MixedText.Button(new Rect(r.x + r.width / 2 + 30 * s, by, r.width / 2 - 90 * s, 90 * s), Loc.Get("other_tree"), button)) gm.OpenTreeSelect();
        }

        void DrawConfetti()
        {
            foreach (var b in confetti)
            {
                var m = GUI.matrix;
                GUIUtility.RotateAroundPivot(b.rot, b.p);
                GUI.color = b.c;
                GUI.DrawTexture(new Rect(b.p.x - b.size.x / 2, b.p.y - b.size.y / 2, b.size.x, b.size.y), white);
                GUI.matrix = m;
            }
            GUI.color = Color.white;
        }

        // ───────────────────────── procedural textures (temporary) ─────────────────────────

        static Texture2D MakePlank(Color baseCol, Color edge)
        {
            const int W = 256, H = 96, B = 6;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float grain = Mathf.PerlinNoise(x * 0.02f, y * 0.35f) * 0.18f + Mathf.PerlinNoise(x * 0.11f, y * 0.9f) * 0.06f;
                    var c = Color.Lerp(baseCol, baseCol * 0.78f, grain * 2f);
                    int d = Mathf.Min(Mathf.Min(x, W - 1 - x), Mathf.Min(y, H - 1 - y));
                    if (d < B) c = Color.Lerp(edge, c, d / (float)B);
                    // rounded corners
                    float cx = Mathf.Max(0, Mathf.Max(14 - x, x - (W - 15))), cy = Mathf.Max(0, Mathf.Max(14 - y, y - (H - 15)));
                    if (cx * cx + cy * cy > 14 * 14) c.a = 0f; else c.a = 1f;
                    px[y * W + x] = c;
                }
            t.SetPixels(px); t.Apply();
            return t;
        }

        static Texture2D MakeCircle()
        {
            const int N = 128;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(N / 2f, N / 2f));
                    float a = Mathf.Clamp01(N / 2f - d);
                    float ring = d > N / 2f - 7 ? 0.55f : 1f;
                    px[y * N + x] = new Color(ring, ring, ring, a);
                }
            t.SetPixels(px); t.Apply();
            return t;
        }
    }
}
