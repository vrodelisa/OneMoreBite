using System.Collections.Generic;
using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Start screen made of Lisa's 3D models (Resources/Menu, from Art/Source/Tripo/split_sign.py):
    /// the hanging title sign (two ropes, one per side — it sways gently like a pendulum, ropes move with it,
    /// the leaves stir on their own) and wooden-frame buttons under it. The models hang in front of the game
    /// camera over the live glade. Text (our «Снежный двор» font) is drawn by GameHud on top, following the
    /// sign's swing and growing smoothly on hover.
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
        }

        const float Dist = 4f;            // metres in front of the camera
        const float SignScale = 1.25f;
        const float BoardCentreY = 1.08f;  // where the sign board hangs (camera-space metres at Dist)
        const float PivotLocalY = 3.0f;    // point on the ropes (above the screen) the sign swings from
        const float ButtonH = 0.31f;

        Transform stage, signPivot, sign, leavesPivot;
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
            // leaves get their own little pivot where they grow out of the board, so they can stir
            var leaves = FindChild(sign, "Leaves");
            var board = FindChild(sign, "Board");
            if (board != null) boardRenderer = board.GetComponent<Renderer>();
            if (leaves != null)
            {
                var b = leaves.GetComponent<MeshFilter>().sharedMesh.bounds;
                leavesPivot = new GameObject("LeavesPivot").transform;
                leavesPivot.SetParent(leaves.parent, false);
                leavesPivot.localPosition = new Vector3(b.max.x, b.center.y + b.extents.y * 0.6f, b.center.z);
                leaves.SetParent(leavesPivot, true);
            }
            var bmf = buttonPrefab.GetComponentInChildren<MeshFilter>();
            buttonSource = bmf.sharedMesh;
            // a one-mesh FBX keeps its axis-conversion rotation on the root itself: bake the whole transform
            buttonToRoot = Matrix4x4.Rotate(bmf.transform.rotation) * Matrix4x4.Scale(bmf.transform.lossyScale);
            Ready = true;
            SetVisible(false);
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
                views.Add(new View { id = it.id, label = it.label, enabled = it.enabled, tf = go.transform, width = it.width, height = ButtonH });
            }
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
            // gentle swing (two slow waves so it never looks mechanical) and a slight twist on the ropes
            float roll = Mathf.Sin(t * 1.15f) * 1.6f + Mathf.Sin(t * 0.47f + 1.3f) * 0.7f;
            float twist = Mathf.Sin(t * 0.8f + 0.4f) * 2.2f;
            signPivot.localRotation = Quaternion.Euler(0, twist, roll);
            if (leavesPivot != null)
                leavesPivot.localRotation = Quaternion.Euler(Mathf.Sin(t * 2.3f) * 2.5f, Mathf.Sin(t * 1.7f + 0.8f) * 3f, Mathf.Sin(t * 2.9f + 2f) * 4f);
            TitleAngle = -roll;
            foreach (var v in views) v.hover = Mathf.MoveTowards(v.hover, v.hoverTarget, dt / 0.16f);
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
            void Add(string id) => list.Add(new Item { id = id, label = Loc.Get(id == "newgame" ? "new_game" : id), enabled = true });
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
                bool ready = sp.Id == Core.TreeId.Birch;          // the other six locations are being built
                string name = (i + 1) + ". " + (Loc.Current == Lang.RU ? sp.NameRu : sp.NameEn);
                list.Add(new Item
                {
                    id = "map_" + i, label = ready ? name : name + " · " + Loc.Get("soon"), enabled = ready,
                    pos = new Vector2(i < 4 ? -0.98f : 0.98f, 0.32f - (i % 4) * 0.37f), width = 1.86f,
                });
            }
            list.Add(new Item { id = "back", label = Loc.Get("back"), enabled = true, pos = new Vector2(0.98f, 0.32f - 3 * 0.37f), width = 1.86f });
            return list;
        }
    }
}
