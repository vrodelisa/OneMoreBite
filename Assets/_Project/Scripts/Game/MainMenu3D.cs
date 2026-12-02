using System.Collections.Generic;
using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Start screen made of Lisa's 3D models (Resources/Menu, from Art/Source/Tripo/split_sign.py):
    /// the hanging title sign (two ropes, one per side — it sways gently like a pendulum, ropes move with it,
    /// the leaves stir on their own) and wooden-frame buttons under it. The models hang in front of the game
    /// camera over the live glade. All text is a 3D mesh fixed on the models (Text3D, «Снежный двор» fonts):
    /// the title moves with the board as one piece, button labels grow from their own centre on hover.
    /// </summary>
    public class MainMenu3D : MonoBehaviour
    {
        public struct Item { public string id, label; public bool enabled; public Vector2 pos; public float width; }

        public class View
        {
            public string id, label; public bool enabled;
            public Transform tf; public float width, height;
            public float hover, hoverTarget;
            public Rect screen;
            public MeshRenderer text; public Mesh textMesh; public Transform textTf; public string shown;
            public MaterialPropertyBlock mpb;
        }

        const float Dist = 4f;            // metres in front of the camera
        const float SignScale = 1.25f;
        const float BoardCentreY = 1.08f;  // where the sign board hangs (camera-space metres at Dist)
        const float PivotLocalY = 3.0f;    // point on the ropes (above the screen) the sign swings from
        const float ButtonH = 0.31f;

        Transform stage, signPivot, sign;
        // title: a mesh on the board's front face, child of the sign → swings with it
        Transform titleTf; MeshRenderer titleR; Mesh titleMesh; float titleCap, titleMaxW;
        // leaves: only the tips stir; the base where the sprig grows out of the board stays fixed
        Mesh leavesMesh; Vector3[] leafBase, leafNow; float[] leafW;
        const string TitleText = "ONE MORE BITE";
        static readonly Color TitleFill = new Color(1f, 0.95f, 0.84f), OutlineBrown = new Color(0.33f, 0.15f, 0.06f, 1f);
        static readonly Color LabelCol = new Color(0.30f, 0.16f, 0.07f), LabelHover = new Color(0.48f, 0.22f, 0.05f),
                              LabelOff = new Color(0.42f, 0.33f, 0.25f, 0.75f);
        Mesh buttonSource;
        Matrix4x4 buttonToRoot;     // the FBX child's own rotation (baked into the stretched copies)
        Renderer boardRenderer;
        Material signMat, buttonMat;
        readonly Dictionary<int, Mesh> stretched = new Dictionary<int, Mesh>();
        readonly List<View> views = new List<View>();
        string layoutKey = "";

        public bool Ready { get; private set; }
        public IReadOnlyList<View> Views => views;
        public Rect TitleRect { get; private set; }
        public float TitleAngle { get; private set; }
        public bool Visible { get; private set; }
        float clock;
        /// <summary>Recording/test hook: this button shows its hover state as if the mouse were over it.</summary>
        public static string ForcedHover;

        void Start() => Build();

        void Build()
        {
            var cam = Camera.main;
            var signPrefab = Resources.Load<GameObject>("Menu/Sign");
            var buttonPrefab = Resources.Load<GameObject>("Menu/Button");
            if (cam == null || signPrefab == null || buttonPrefab == null) { Debug.LogWarning("[OMB] menu models missing"); return; }
            signMat = CharacterMaterials.Get("Menu", "sign", Color.white);
            buttonMat = CharacterMaterials.Get("Menu", "button", Color.white);

            stage = new GameObject("MenuStage").transform;
            stage.SetParent(cam.transform, false);
            stage.localPosition = new Vector3(0, 0, Dist);
            stage.localRotation = Quaternion.identity;

            // pendulum: the pivot sits high on the ropes, off-screen; the whole sign (board + both ropes) hangs from it
            signPivot = new GameObject("SignPivot").transform;
            signPivot.SetParent(stage, false);
            signPivot.localPosition = new Vector3(0, BoardCentreY + (PivotLocalY + 0.375f) * SignScale, 0);
            sign = Instantiate(signPrefab, signPivot, false).transform;
            sign.name = "Sign";
            sign.localPosition = new Vector3(0, -PivotLocalY * SignScale, 0);
            sign.localScale = Vector3.one * SignScale;
            foreach (var r in sign.GetComponentsInChildren<Renderer>())
            {
                r.sharedMaterial = signMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var leaves = FindChild(sign, "Leaves");
            var board = FindChild(sign, "Board");
            if (board != null) boardRenderer = board.GetComponent<Renderer>();
            if (leaves != null && board != null) PinLeaves(leaves, board);
            if (boardRenderer != null)
            {
                // the plank (not the whole model with its leaves) hangs exactly over the column of buttons
                var off = PlankCentre();
                sign.localPosition += new Vector3(-off, 0, 0);
                BuildTitle();
            }
            var bmf = buttonPrefab.GetComponentInChildren<MeshFilter>();
            buttonSource = bmf.sharedMesh;
            // a one-mesh FBX keeps its axis-conversion rotation on the root itself: bake the whole transform
            buttonToRoot = Matrix4x4.Rotate(bmf.transform.rotation) * Matrix4x4.Scale(bmf.transform.lossyScale);
            Ready = true;
            SetVisible(false);
        }

        /// <summary>Weights for the leaf stir: 0 where a leaf vertex touches the board (the sprig's base stays on the
        /// sign), growing to 1 for the tips ~9 cm away. The motion itself is a few millimetres.</summary>
        void PinLeaves(Transform leaves, Transform board)
        {
            var lmf = leaves.GetComponent<MeshFilter>();
            leavesMesh = Instantiate(lmf.sharedMesh); lmf.sharedMesh = leavesMesh;
            leafBase = leavesMesh.vertices; leafNow = (Vector3[])leafBase.Clone(); leafW = new float[leafBase.Length];
            var bv = board.GetComponent<MeshFilter>().sharedMesh.vertices;
            var toLeaf = leaves.worldToLocalMatrix * board.localToWorldMatrix;
            float unit = leaves.lossyScale.x;            // world metres per local unit
            var bl = new Vector3[bv.Length];
            for (int i = 0; i < bv.Length; i++) bl[i] = toLeaf.MultiplyPoint3x4(bv[i]);
            for (int i = 0; i < leafBase.Length; i++)
            {
                float best = float.MaxValue; var p = leafBase[i];
                for (int j = 0; j < bl.Length; j += 2) { float d = (bl[j] - p).sqrMagnitude; if (d < best) best = d; }
                float dm = Mathf.Sqrt(best) * unit;
                leafW[i] = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.02f, 0.11f, dm));
            }
        }

        void StirLeaves(float t)
        {
            if (leavesMesh == null) return;
            for (int i = 0; i < leafBase.Length; i++)
            {
                float w = leafW[i];
                if (w <= 0f) { leafNow[i] = leafBase[i]; continue; }
                var p = leafBase[i];
                float ph = p.x * 9f + p.y * 7f + p.z * 5f;
                leafNow[i] = p + new Vector3(Mathf.Sin(t * 2.3f + ph), Mathf.Sin(t * 1.9f + ph * 1.3f), Mathf.Sin(t * 2.7f + ph * 0.7f)) * (0.006f * w);
            }
            leavesMesh.vertices = leafNow;
        }

        /// <summary>Horizontal middle of the plank in the stage's axes: its vertices below the rope rings.</summary>
        float PlankCentre()
        {
            var mesh = boardRenderer.GetComponent<MeshFilter>().sharedMesh;
            var toStage = stage.worldToLocalMatrix * boardRenderer.transform.localToWorldMatrix;
            var vs = mesh.vertices;
            float ymin = float.MaxValue, ymax = float.MinValue;
            foreach (var v in vs) { float y = toStage.MultiplyPoint3x4(v).y; ymin = Mathf.Min(ymin, y); ymax = Mathf.Max(ymax, y); }
            float h = ymax - ymin, xmin = float.MaxValue, xmax = float.MinValue;
            foreach (var v in vs)
            {
                var q = toStage.MultiplyPoint3x4(v);
                if (q.y > ymin + h * 0.12f && q.y < ymin + h * 0.40f) { xmin = Mathf.Min(xmin, q.x); xmax = Mathf.Max(xmax, q.x); }
            }
            return xmax > xmin ? (xmin + xmax) * 0.5f : 0f;
        }

        /// <summary>«ONE MORE BITE» as a mesh on the board's front face, parented to the sign.</summary>
        void BuildTitle()
        {
            // the board hangs straight at build time: its mesh bounds, measured in the menu stage's axes
            // (the stage faces the camera; world axes would be skewed by the camera's yaw)
            var mb = boardRenderer.GetComponent<MeshFilter>().sharedMesh.bounds;
            var toStage = stage.worldToLocalMatrix * boardRenderer.transform.localToWorldMatrix;
            Vector3 mn = Vector3.one * float.MaxValue, mx = Vector3.one * float.MinValue;
            for (int k = 0; k < 8; k++)
            {
                var c = toStage.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1)));
                mn = Vector3.Min(mn, c); mx = Vector3.Max(mx, c);
            }
            float h = mx.y - mn.y, w = mx.x - mn.x;
            // the plank is the lower ~46 % of the board mesh (rope knots and rings rise above it); the leaves take the left end
            // horizontal centre = middle of the plank itself (its vertices below the rope rings), not of the bounds:
            // the bounds also hold the rings and the wavy plank ends, which pulled the text off-centre
            float pxMin = float.MaxValue, pxMax = float.MinValue;
            foreach (var v in boardRenderer.GetComponent<MeshFilter>().sharedMesh.vertices)
            {
                var q = toStage.MultiplyPoint3x4(v);
                if (q.y > mn.y + h * 0.12f && q.y < mn.y + h * 0.40f) { pxMin = Mathf.Min(pxMin, q.x); pxMax = Mathf.Max(pxMax, q.x); }
            }
            float cx = pxMax > pxMin ? (pxMin + pxMax) * 0.5f : mn.x + w * 0.5f;
            // vertical centre = middle of the plank between its top and bottom edges, measured in the middle part
            // of the board (away from the rope rings at the ends)
            float pyMin = float.MaxValue, pyMax = float.MinValue;
            foreach (var v in boardRenderer.GetComponent<MeshFilter>().sharedMesh.vertices)
            {
                var q = toStage.MultiplyPoint3x4(v);
                if (Mathf.Abs(q.x - cx) < (pxMax - pxMin) * 0.18f) { pyMin = Mathf.Min(pyMin, q.y); pyMax = Mathf.Max(pyMax, q.y); }
            }
            // the menu camera looks up at the sign, so the plank's lower edge shows too: the visual middle sits ~3.5 cm lower
            float cy = (pyMax > pyMin ? (pyMin + pyMax) * 0.5f : mn.y + h * 0.30f) - 0.035f;
            var centre = stage.TransformPoint(new Vector3(cx, cy, mn.z - 0.004f));
            var go = new GameObject("Title");
            titleTf = go.transform;
            titleTf.SetParent(sign, true);
            titleTf.position = centre;
            titleTf.rotation = stage.rotation;
            titleTf.localScale = Vector3.one;
            titleMesh = new Mesh { name = "TitleText" };
            go.AddComponent<MeshFilter>().sharedMesh = titleMesh;
            titleR = go.AddComponent<MeshRenderer>();
            titleR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // size: fill the plank's width and at most ~a third of the board height (in sign-local units)
            float s = sign.lossyScale.x;
            titleMaxW = w * 0.80f / s;
            titleCap = Mathf.Min(h * 0.235f / s, titleMaxW / Mathf.Max(0.01f, Text3D.Width(TitleText)));
            FillTitle();
        }

        void FillTitle()
        {
            Text3D.Fill(titleMesh, TitleText, titleCap, TitleFill, OutlineBrown, 0.075f, out var mats);
            titleR.sharedMaterials = mats;
        }

        static Transform FindChild(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        public void SetVisible(bool v)
        {
            if (!Ready) return;
            if (stage.gameObject.activeSelf != v) stage.gameObject.SetActive(v);
            Visible = v;
        }

        /// <summary>Show these items (rebuilt only when the list changes).</summary>
        public void Layout(List<Item> items)
        {
            if (!Ready) return;
            var key = new System.Text.StringBuilder();
            foreach (var it in items) key.Append(it.id).Append(it.enabled ? '+' : '-').Append(it.label).Append('|');
            if (key.ToString() == layoutKey) return;
            layoutKey = key.ToString();
            foreach (var v in views) Destroy(v.tf.gameObject);
            views.Clear();
            foreach (var it in items)
            {
                var go = new GameObject("Button_" + it.id);
                go.transform.SetParent(stage, false);
                go.transform.localPosition = new Vector3(it.pos.x, it.pos.y, 0.25f);
                go.AddComponent<MeshFilter>().sharedMesh = Stretched(it.width, ButtonH);
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = buttonMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var v = new View { id = it.id, label = it.label, enabled = it.enabled, tf = go.transform, width = it.width, height = ButtonH };
                // label: mesh just in front of the plank, centred on the button
                var front = go.GetComponent<MeshFilter>().sharedMesh.bounds.min.z;
                var tgo = new GameObject("Label");
                v.textTf = tgo.transform;
                v.textTf.SetParent(go.transform, false);
                v.textTf.localPosition = new Vector3(0, 0, front - 0.004f);
                v.textMesh = new Mesh { name = "Label_" + it.id };
                tgo.AddComponent<MeshFilter>().sharedMesh = v.textMesh;
                v.text = tgo.AddComponent<MeshRenderer>();
                v.text.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                v.mpb = new MaterialPropertyBlock();
                FillLabel(v);
                views.Add(v);
            }
        }

        void FillLabel(View v)
        {
            // capital height ≈ a quarter of the plank, smaller only if a long label would not fit inside the frame
            float avail = v.width - 0.42f;
            float cap = Mathf.Min(0.072f, avail / Mathf.Max(0.01f, Text3D.Width(v.label)));
            Text3D.Fill(v.textMesh, v.label, cap, v.enabled ? LabelCol : LabelOff, Color.clear, 0f, out var mats);
            v.text.sharedMaterials = mats;
        }

        /// <summary>The square frame stretched to a wide button: the knotty frame keeps its thickness,
        /// only the plank in the middle gets wider (a 9-slice for a 3D model).</summary>
        Mesh Stretched(float width, float height)
        {
            int key = Mathf.RoundToInt(width * 1000) * 10000 + Mathf.RoundToInt(height * 1000);
            if (stretched.TryGetValue(key, out var m)) return m;
            var v = buttonSource.vertices;
            var n = buttonSource.normals;
            for (int i = 0; i < v.Length; i++) { v[i] = buttonToRoot.MultiplyPoint3x4(v[i]); n[i] = buttonToRoot.MultiplyVector(n[i]).normalized; }
            var b = GeometryUtility.CalculateBounds(v, Matrix4x4.identity);
            float s = height / b.size.y;                     // uniform scale from the height
            float half = b.extents.x, border = half * 0.3f, inner = half - border;
            float newHalf = width / (2f * s), newInner = Mathf.Max(0.01f, newHalf - border);
            for (int i = 0; i < v.Length; i++)
            {
                float x = v[i].x - b.center.x, ax = Mathf.Abs(x);
                float nx = ax <= inner ? ax * newInner / inner : newInner + (ax - inner);
                v[i] = new Vector3(Mathf.Sign(x) * nx, v[i].y - b.center.y, v[i].z - b.center.z) * s;
            }
            m = Instantiate(buttonSource);
            m.name = "Button_" + key;
            m.vertices = v;
            m.normals = n;
            m.RecalculateBounds();
            m.RecalculateTangents();
            stretched[key] = m;
            return m;
        }

        void LateUpdate()
        {
            if (!Ready || !Visible) return;
            // own clock: real time (the menu also runs while the game is paused), fixed steps while recording
            float dt = Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime;
            clock += dt; float t = clock;
            // a calm, small swing (two slow waves so it never looks mechanical) and a slight twist on the ropes:
            // at most ~0.65° — the plank stays over the buttons, drifting only a few centimetres
            float roll = Mathf.Sin(t * 1.0f) * 0.45f + Mathf.Sin(t * 0.43f + 1.3f) * 0.2f;
            float twist = Mathf.Sin(t * 0.7f + 0.4f) * 0.9f;
            signPivot.localRotation = Quaternion.Euler(0, twist, roll);
            StirLeaves(t);
            TitleAngle = -roll;
            // keep the glyphs in the font textures; rebuild the meshes if a texture was re-packed
            Text3D.Request(TitleText);
            foreach (var v in views) Text3D.Request(v.label);
            if (Text3D.ConsumeRebuilt())
            {
                if (titleMesh != null) FillTitle();
                foreach (var v in views) FillLabel(v);
            }
            foreach (var v in views)
            {
                v.hover = Mathf.MoveTowards(v.hover, v.hoverTarget, dt / 0.16f);
                float k = Mathf.SmoothStep(0f, 1f, v.hover);
                v.textTf.localScale = Vector3.one * (1f + 0.14f * k);          // grows from its own centre
                var tint = Color.Lerp(Color.white, new Color(LabelHover.r / LabelCol.r, LabelHover.g / LabelCol.g, LabelHover.b / LabelCol.b, 1f), k);
                v.mpb.SetColor("_Color", tint);
                v.text.SetPropertyBlock(v.mpb);
            }
        }

        /// <summary>Screen rectangles (GUI space, current screen size) of the title plank and the buttons.
        /// GameHud calls it right before drawing, so text always sits on the models at any resolution.</summary>
        public void RefreshRects()
        {
            if (!Ready || !Visible) return;
            var cam = Camera.main;
            if (cam == null) return;
            // title area: the board's front face, projected to the screen
            if (boardRenderer != null)
            {
                var bb = boardRenderer.bounds;
                float xmin = float.MaxValue, xmax = float.MinValue, ymin = float.MaxValue, ymax = float.MinValue;
                for (int k = 0; k < 8; k++)
                {
                    var corner = bb.center + Vector3.Scale(bb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                    var sp = ToGui(cam, corner);
                    xmin = Mathf.Min(xmin, sp.x); xmax = Mathf.Max(xmax, sp.x); ymin = Mathf.Min(ymin, sp.y); ymax = Mathf.Max(ymax, sp.y);
                }
                float w = xmax - xmin, h = ymax - ymin;
                // the plank is the lower ~46 % of the board mesh (rope knots and rings rise above it);
                // the lettering fills its middle, the leaves take the left end
                float bottom = Screen.height - ymin;
                TitleRect = Rect.MinMaxRect(xmin + w * 0.09f, bottom - h * 0.47f, xmax - w * 0.07f, bottom - h * 0.13f);
            }
            foreach (var v in views)
            {
                float hw = v.width * 0.5f - 0.11f, hh = v.height * 0.5f - 0.06f;
                v.screen = Project(cam, v.tf, new Vector3(-hw, -hh, -0.1f), new Vector3(hw, hh, -0.1f));
            }
        }

        // viewport → current GUI screen size (the camera's pixel size can differ, e.g. when rendering a capture)
        static Vector3 ToGui(Camera cam, Vector3 world)
        {
            var vp = cam.WorldToViewportPoint(world);
            return new Vector3(vp.x * Screen.width, vp.y * Screen.height, vp.z);
        }

        static Rect Project(Camera cam, Transform tf, Vector3 a, Vector3 b)
        {
            Vector3 p1 = ToGui(cam, tf.TransformPoint(a)), p2 = ToGui(cam, tf.TransformPoint(b));
            float xmin = Mathf.Min(p1.x, p2.x), xmax = Mathf.Max(p1.x, p2.x);
            float ymin = Screen.height - Mathf.Max(p1.y, p2.y), ymax = Screen.height - Mathf.Min(p1.y, p2.y);
            return Rect.MinMaxRect(xmin, ymin, xmax, ymax);
        }

        /// <summary>Main menu: one centred column under the sign.</summary>
        public static List<Item> MainItems(bool hasSave)
        {
            var list = new List<Item>();
            // plaque labels in capitals, like the game's title (RU and EN)
            void Add(string id) => list.Add(new Item { id = id, label = Loc.Get(id == "newgame" ? "new_game" : id).ToUpperInvariant(), enabled = true });
            if (hasSave) Add("continue");
            Add("newgame"); Add("settings"); Add("overlays"); Add("test_gifts"); Add("quit");
            float y = 0.32f;
            for (int i = 0; i < list.Count; i++) { var it = list[i]; it.pos = new Vector2(0, y); it.width = 1.8f; list[i] = it; y -= 0.37f; }
            return list;
        }

        /// <summary>«Новая игра»: the seven maps in two columns, then «Назад».</summary>
        public static List<Item> MapItems()
        {
            var list = new List<Item>();
            for (int i = 0; i < Core.TreeCatalog.Count; i++)
            {
                var sp = Core.TreeCatalog.Get((Core.TreeId)i);
                bool ready = true;                                 // all seven locations are built (stage 6)
                string name = (i + 1) + ". " + (Loc.Current == Lang.RU ? sp.NameRu : sp.NameEn);
                list.Add(new Item
                {
                    id = "map_" + i, label = (ready ? name : name + " · " + Loc.Get("soon")).ToUpperInvariant(), enabled = ready,
                    pos = new Vector2(i < 4 ? -0.98f : 0.98f, 0.32f - (i % 4) * 0.37f), width = 1.86f,
                });
            }
            list.Add(new Item { id = "back", label = Loc.Get("back").ToUpperInvariant(), enabled = true, pos = new Vector2(0.98f, 0.32f - 3 * 0.37f), width = 1.86f });
            return list;
        }
    }
}
