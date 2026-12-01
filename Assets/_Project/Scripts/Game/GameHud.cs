using System.Collections.Generic;
using OneMoreBite.Core;
using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// TEMPORARY prototype UI drawn with IMGUI: simple procedural wooden plaques, counter, warning,
    /// pause, winner plaque with confetti, stats and menus. Final animated wooden UI with twigs and
    /// leaves (and Unicode/emoji font fallback) is stage 5.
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
            plank = MakePlank(new Color(0.56f, 0.33f, 0.17f), new Color(0.36f, 0.20f, 0.10f));
            plankLight = MakePlank(new Color(0.86f, 0.64f, 0.40f), new Color(0.58f, 0.38f, 0.20f));
            plankDark = MakePlank(new Color(0.40f, 0.23f, 0.12f), new Color(0.26f, 0.14f, 0.07f));
            circle = MakeCircle();
            white = Texture2D.whiteTexture;
        }

        public void ResetRoundUi()
        {
            warningActive = false;
            confetti.Clear();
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
            float dt = Time.unscaledDeltaTime;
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
            big = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(64 * s), wordWrap = true };
            big.normal.textColor = new Color(1f, 0.95f, 0.84f);
            mid = new GUIStyle(big) { fontSize = Mathf.RoundToInt(34 * s) };
            small = new GUIStyle(big) { fontSize = Mathf.RoundToInt(22 * s), fontStyle = FontStyle.Normal };
            counter = new GUIStyle(big) { fontSize = Mathf.RoundToInt(52 * s) };
            button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(30 * s), fontStyle = FontStyle.Bold, wordWrap = true };
            button.normal.background = plankLight; button.hover.background = MakeOnce(ref hoverTex, new Color(0.93f, 0.74f, 0.50f), new Color(0.62f, 0.42f, 0.22f));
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
            SetupStyles();
            switch (gm.State)
            {
                case GameState.Menu: DrawMainMenu(); break;
                case GameState.TreeSelect: DrawTreeSelect(); break;
                case GameState.Playing: DrawRoundHud(); break;
                case GameState.Paused: DrawRoundHud(); DrawPause(); break;
                case GameState.Falling: DrawRoundHud(); break;
                case GameState.Winner: DrawWinner(); break;
                case GameState.Stats: DrawStats(); break;
            }
            DrawConfetti();
            var note = new GUIStyle(small) { alignment = TextAnchor.LowerRight, fontSize = Mathf.RoundToInt(16 * s) };
            note.normal.textColor = new Color(1, 1, 1, 0.55f);
            GUI.Label(new Rect(0, 0, Screen.width - 12 * s, Screen.height - 8 * s), Loc.Get("proto_note"), note);
        }

        Rect C(float w, float h, float cy) => new Rect((Screen.width - w * s) / 2f, cy * s - h * s / 2f, w * s, h * s);

        void Plank(Rect r, Texture2D tex = null) => GUI.DrawTexture(r, tex ?? plank, ScaleMode.StretchToFill);

        void DrawMainMenu()
        {
            var r = new Rect(80 * s, 120 * s, 560 * s, 640 * s);
            Plank(r);
            GUI.Label(new Rect(r.x, r.y + 30 * s, r.width, 150 * s), "ONE MORE\nBITE", big);
            float y = r.y + 210 * s;
            if (SaveSystem.HasSave)
            {
                if (GUI.Button(new Rect(r.x + 70 * s, y, r.width - 140 * s, 80 * s), Loc.Get("continue"), button)) gm.ContinueSaved();
                y += 100 * s;
            }
            if (GUI.Button(new Rect(r.x + 70 * s, y, r.width - 140 * s, 80 * s), Loc.Get("play"), button)) gm.OpenTreeSelect();
            y += 100 * s;
            if (GUI.Button(new Rect(r.x + 70 * s, y, r.width - 140 * s, 80 * s), Loc.Get("lang"), button))
                Loc.Current = Loc.Current == Lang.RU ? Lang.EN : Lang.RU;
            y += 100 * s;
            if (GUI.Button(new Rect(r.x + 70 * s, y, r.width - 140 * s, 80 * s), Loc.Get("quit"), button))
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        void DrawTreeSelect()
        {
            var r = C(760, 900, 540);
            Plank(r);
            GUI.Label(new Rect(r.x, r.y + 20 * s, r.width, 80 * s), Loc.Get("choose_tree"), mid);
            float y = r.y + 110 * s;
            for (int i = 0; i < TreeCatalog.Count; i++)
            {
                var sp = TreeCatalog.Get((TreeId)i);
                string name = (i + 1) + ". " + (Loc.Current == Lang.RU ? sp.NameRu : sp.NameEn);
                bool available = sp.Id == TreeId.Birch; // other locations are built in stage 5
                var br = new Rect(r.x + 80 * s, y, r.width - 160 * s, 74 * s);
                if (available)
                {
                    if (GUI.Button(br, name, button)) gm.StartNewRound(sp.Id);
                }
                else GUI.Label(br, name + "  (" + Loc.Get("not_yet") + ")", buttonDisabled);
                y += 86 * s;
            }
            if (GUI.Button(new Rect(r.x + 200 * s, r.yMax - 100 * s, r.width - 400 * s, 70 * s), Loc.Get("back"), button)) gm.EnterMenu();
        }

        void DrawRoundHud()
        {
            if (gm.Round == null) return;
            var d = gm.Round.Data;
            var cr = C(300, 92, 62);
            Plank(cr);
            GUI.Label(cr, d.progress.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("ru-RU")), counter);

            float nextY = 62 + 46 + 14;
            if (d.ice > 0)
            {
                var ir = C(420, 56, nextY + 28);
                GUI.color = new Color(0.75f, 0.9f, 1f);
                Plank(ir, plankLight);
                GUI.color = Color.white;
                var iceStyle = new GUIStyle(small) { fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(28 * s) };
                iceStyle.normal.textColor = new Color(0.1f, 0.25f, 0.45f);
                GUI.Label(ir, Loc.Get("thaw", d.ice), iceStyle);
                nextY += 70;
            }
            if (warningActive) DrawWarning(nextY);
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
            GUI.Label(new Rect(r.x, r.y + r.height * 0.08f, r.width, r.height * 0.6f), Loc.Get("cracking"), title);
            GUI.Label(new Rect(r.x, r.y + r.height * 0.62f, r.width, r.height * 0.3f), Loc.Get("cracking_sub"), sub);
        }

        void DrawPause()
        {
            GUI.color = new Color(0, 0, 0, 0.35f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), white);
            GUI.color = Color.white;
            var r = C(620, 520, 560);
            Plank(r);
            GUI.Label(new Rect(r.x, r.y + 20 * s, r.width, 90 * s), Loc.Get("pause"), big);
            float y = r.y + 140 * s;
            if (GUI.Button(new Rect(r.x + 80 * s, y, r.width - 160 * s, 80 * s), Loc.Get("resume"), button)) gm.Resume();
            y += 100 * s;
            if (GUI.Button(new Rect(r.x + 80 * s, y, r.width - 160 * s, 80 * s), Loc.Get("start_over"), button)) gm.RestartCurrentTree();
            y += 100 * s;
            if (GUI.Button(new Rect(r.x + 80 * s, y, r.width - 160 * s, 80 * s), Loc.Get("main_menu"), button)) gm.EnterMenu();
        }

        void DrawWinner()
        {
            var d = gm.Round.Data;
            var r = C(900, 420, 470);
            Plank(r);
            GUI.Label(new Rect(r.x, r.y + 25 * s, r.width, 80 * s), Loc.Get("felled_by"), mid);
            bool beaver = d.winner == null || d.winner.kind == ContributorKind.Beaver;
            string name = beaver ? Loc.Get("beaver") : "@" + d.winner.nick;
            // avatar (neutral icon until avatars are loaded in stage 3/6)
            var av = new Rect(r.x + 90 * s, r.y + 130 * s, 150 * s, 150 * s);
            GUI.color = beaver ? BeaverView.Fur : new Color(0.75f, 0.85f, 0.95f);
            GUI.DrawTexture(av, circle);
            GUI.color = Color.white;
            GUI.Label(av, beaver ? Loc.Get("beaver").Substring(0, 1) : "?", big);
            GUI.Label(new Rect(av.xMax + 20 * s, r.y + 120 * s, r.xMax - av.xMax - 60 * s, 170 * s), name, big);
            if (GUI.Button(new Rect(r.x + r.width / 2 - 160 * s, r.yMax - 110 * s, 320 * s, 80 * s), Loc.Get("next"), button)) gm.WinnerContinue();
        }

        void DrawStats()
        {
            var d = gm.Round.Data;
            var r = C(1000, 820, 540);
            Plank(r);
            GUI.Label(new Rect(r.x, r.y + 30 * s, r.width, 90 * s), Loc.Get("total_bites", d.progress), big);
            GUI.Label(new Rect(r.x, r.y + 140 * s, r.width, 60 * s), Loc.Get("top5"), mid);
            var top = gm.Round.TopContributors(5);
            float y = r.y + 210 * s;
            if (top.Count == 0) GUI.Label(new Rect(r.x, y, r.width, 60 * s), Loc.Get("no_viewers"), small);
            for (int i = 0; i < top.Count; i++)
            {
                var row = new Rect(r.x + 80 * s, y, r.width - 160 * s, 62 * s);
                Plank(row, plankDark);
                var left = new GUIStyle(mid) { alignment = TextAnchor.MiddleLeft, fontSize = Mathf.RoundToInt(28 * s) };
                var right = new GUIStyle(left) { alignment = TextAnchor.MiddleRight };
                GUI.Label(new Rect(row.x + 20 * s, row.y, 60 * s, row.height), (i + 1) + ".", left);
                GUI.Label(new Rect(row.x + 90 * s, row.y, row.width - 260 * s, row.height), "@" + top[i].nick, left);
                GUI.Label(new Rect(row.xMax - 160 * s, row.y, 140 * s, row.height), top[i].amount.ToString(), right);
                y += 72 * s;
            }
            float by = r.yMax - 130 * s;
            if (GUI.Button(new Rect(r.x + 60 * s, by, r.width / 2 - 90 * s, 90 * s), Loc.Get("repeat"), button)) gm.RestartCurrentTree();
            if (GUI.Button(new Rect(r.x + r.width / 2 + 30 * s, by, r.width / 2 - 90 * s, 90 * s), Loc.Get("other_tree"), button)) gm.OpenTreeSelect();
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
