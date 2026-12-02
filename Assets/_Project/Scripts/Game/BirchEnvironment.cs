using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Birch location: sunny glade in a birch forest (reference level for the other six locations).
    /// Art: Art/Source/Glade/build_glade_kit.py (clay-style trees, bushes, stones, grass, flowers with vertex colours),
    /// shaders OMB_Foliage (wind, two-sided, back light), OMB_Ground (noise meadow), OMB_Sky (gradient + clouds).
    /// The play circle stays flat; hills rise only behind the bushes. Grass and flowers are drawn GPU-instanced.
    /// </summary>
    public class BirchEnvironment : MonoBehaviour
    {
        public float arenaRadius = 5.2f;

        Material foliage, ground, sky;
        readonly List<InstancedSet> instanced = new List<InstancedSet>();

        /// <summary>One kit model drawn many times: each sub-mesh with its own local matrix.</summary>
        class InstancedSet
        {
            public readonly List<(Mesh mesh, Matrix4x4 local)> parts = new List<(Mesh, Matrix4x4)>();
            public readonly List<Matrix4x4> placements = new List<Matrix4x4>();
            /// <summary>Per part: world matrices in batches of ≤ 1023 (computed once after building).</summary>
            public readonly List<List<Matrix4x4[]>> drawn = new List<List<Matrix4x4[]>>();
            public bool shadows;
        }

        public void Build()
        {
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
            instanced.Clear();
            var rnd = new System.Random(42);
            float R() => (float)rnd.NextDouble();

            foliage = new Material(Shader.Find("OneMoreBite/Foliage")) { name = "Glade_Foliage", enableInstancing = true };
            foliage.SetFloat("_Wind", 0.35f);
            ground = new Material(Shader.Find("OneMoreBite/Ground")) { name = "Glade_Ground" };
            ground.SetColor("_GrassDark", new Color(0.22f, 0.37f, 0.14f));
            ground.SetColor("_GrassMid", new Color(0.36f, 0.53f, 0.21f));
            ground.SetColor("_GrassLight", new Color(0.55f, 0.66f, 0.30f));
            sky = new Material(Shader.Find("OneMoreBite/Sky")) { name = "Glade_Sky" };

            // ── light & atmosphere: warm late-morning sun, sky-coloured ambient, haze matching the horizon
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.66f, 0.76f, 0.90f);
            RenderSettings.ambientEquatorColor = new Color(0.62f, 0.68f, 0.56f);
            RenderSettings.ambientGroundColor = new Color(0.30f, 0.34f, 0.22f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.76f, 0.86f, 0.94f);
            RenderSettings.fogStartDistance = 26f;
            RenderSettings.fogEndDistance = 95f;

            var sun = FindAnyObjectByType<Light>();
            if (sun == null || sun.type != LightType.Directional)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.color = new Color(1f, 0.93f, 0.80f);
            sun.intensity = 1.35f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.85f;
            sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            RenderSettings.sun = sun;

            // ── ground: flat play circle, gentle hills behind the bushes
            BuildGround();

            // ── forest: three tiers, each spread over equal angle sectors so no direction is bald when the
            //    camera orbits the tree. Nothing tall closer than 16.5 m (fall camera at 13 m, beaver, gifts).
            string[] birches = { "birch_bg_a", "birch_bg_b", "birch_bg_c" };
            void Tier(int count, float dMin, float dMax, float sMin, float sMax, float birchShare, float spruceShare)
            {
                for (int i = 0; i < count; i++)
                {
                    float a = (i + 0.15f + R() * 0.7f) / count * Mathf.PI * 2f, d = Mathf.Lerp(dMin, dMax, R());
                    var p = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
                    p.y = GroundHeight(p.x, p.z) - 0.05f;
                    float pick = R();
                    string kit = pick < birchShare ? birches[rnd.Next(3)] : pick < 1f - spruceShare ? "leafy_bg_a" : "spruce_bg_a";
                    Place(kit, p, R() * 360f, Mathf.Lerp(sMin, sMax, R()));
                    // undergrowth at the foot of many trees: the forest floor never shows bare between trunks
                    if (R() < 0.55f)
                    {
                        float ba = a + (R() - 0.5f) * 0.05f, bd = d + (R() - 0.5f) * 2.2f;
                        var bp = new Vector3(Mathf.Cos(ba) * bd, 0, Mathf.Sin(ba) * bd); bp.y = GroundHeight(bp.x, bp.z) - 0.05f;
                        Place(R() < 0.5f ? "bush_a" : "bush_b", bp, R() * 360f, 0.9f + R() * 0.8f);
                    }
                }
            }
            Tier(84, 16.5f, 23f, 0.85f, 1.2f, 0.78f, 0.06f);     // front row: birches, a few broad-leaved trees
            Tier(96, 23f, 36f, 0.9f, 1.3f, 0.68f, 0.14f);        // middle: denser crowns
            Tier(80, 36f, 62f, 1.0f, 1.45f, 0.6f, 0.22f);        // far: closes the horizon behind the haze

            // ── bushes: a double row just outside the play circle, more among the trees
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < 34; i++)
                {
                    float a = (i + row * 0.5f) / 34f * Mathf.PI * 2f + R() * 0.12f, d = arenaRadius + 3.0f + row * 2.2f + R() * 1.2f;
                    var p = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d); p.y = GroundHeight(p.x, p.z) - 0.05f;
                    Place(R() < 0.5f ? "bush_a" : "bush_b", p, R() * 360f, 0.8f + R() * 0.75f);
                }
            for (int i = 0; i < 90; i++)
            {
                float a = (i + R()) / 90f * Mathf.PI * 2f, d = Mathf.Lerp(12f, 40f, R());
                var p = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d); p.y = GroundHeight(p.x, p.z) - 0.05f;
                Place(R() < 0.5f ? "bush_a" : "bush_b", p, R() * 360f, 0.9f + R() * 0.9f);
            }

            // ── stones
            for (int i = 0; i < 16; i++)
            {
                float a = R() * Mathf.PI * 2f, d = Mathf.Lerp(6.2f, 22f, R());
                var p = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d); p.y = GroundHeight(p.x, p.z) - 0.04f;
                Place(R() < 0.6f ? "stone_a" : "stone_b", p, R() * 360f, 0.7f + R() * 0.9f);
            }

            // ── grass and flowers (instanced): dense near the play area, thinner far away, none on the trunk
            var grassA = LoadSet("grass_a", false); var grassB = LoadSet("grass_b", false);
            for (int i = 0; i < 9000; i++)
            {
                float a = R() * Mathf.PI * 2f, d = Mathf.Lerp(0.75f, 34f, R() * R());
                var p = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d); p.y = GroundHeight(p.x, p.z) - 0.01f;
                // short lawn where the beaver walks (paws stay visible), taller meadow grass towards the forest
                float s = Mathf.Lerp(0.42f, 1.25f, Mathf.InverseLerp(arenaRadius - 0.5f, arenaRadius + 4f, d)) * (0.8f + R() * 0.45f);
                Add(R() < 0.6f ? grassA : grassB, Matrix4x4.TRS(p, Quaternion.Euler(0, R() * 360f, 0), Vector3.one * s));
            }
            var flowers = new[] { LoadSet("flower_daisy", false), LoadSet("flower_yellow", false), LoadSet("flower_bell", false) };
            for (int i = 0; i < 650; i++)
            {
                float a = R() * Mathf.PI * 2f, d = Mathf.Lerp(1.2f, 26f, Mathf.Sqrt(R()));
                var p = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d); p.y = GroundHeight(p.x, p.z) - 0.01f;
                Add(flowers[rnd.Next(3)], Matrix4x4.TRS(p, Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (0.9f + R() * 0.6f)));
            }
            BakeInstances();
        }

        // ───────────────────────── ground ─────────────────────────

        /// <summary>Flat inside the glade (beaver, camera, falling tree), soft hills from 12 m outwards.</summary>
        public static float GroundHeight(float x, float z)
        {
            float d = Mathf.Sqrt(x * x + z * z);
            float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12f, 30f, d));
            float hills = (Mathf.PerlinNoise(x * 0.045f + 11f, z * 0.045f + 7f) - 0.35f) * 3.2f
                        + (Mathf.PerlinNoise(x * 0.12f + 3f, z * 0.12f + 5f) - 0.5f) * 0.6f;
            return Mathf.Max(0f, hills) * k;
        }

        void BuildGround()
        {
            const int rings = 60, segs = 120; const float maxR = 120f;
            var verts = new List<Vector3>(); var cols = new List<Color>(); var tris = new List<int>();
            verts.Add(new Vector3(0, 0, 0)); cols.Add(new Color(1, 1, 1, 0.55f));
            for (int r = 1; r <= rings; r++)
            {
                float t = r / (float)rings, rad = maxR * t * t;            // dense rings near the centre
                for (int s = 0; s < segs; s++)
                {
                    float a = s / (float)segs * Mathf.PI * 2f;
                    float x = Mathf.Cos(a) * rad, z = Mathf.Sin(a) * rad;
                    verts.Add(new Vector3(x, GroundHeight(x, z), z));
                    // trodden earth right around the trunk where the beaver walks
                    float earth = Mathf.InverseLerp(1.6f, 0.6f, rad);
                    cols.Add(new Color(1, 1, 1, 1f - 0.55f * earth));
                }
            }
            for (int s = 0; s < segs; s++) { tris.Add(0); tris.Add(1 + (s + 1) % segs); tris.Add(1 + s); }
            for (int r = 1; r < rings; r++)
                for (int s = 0; s < segs; s++)
                {
                    int a = 1 + (r - 1) * segs + s, b = 1 + (r - 1) * segs + (s + 1) % segs;
                    int c = 1 + r * segs + s, d = 1 + r * segs + (s + 1) % segs;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(b); tris.Add(d); tris.Add(c);
                }
            var mesh = new Mesh { name = "GladeGround", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject("Ground"); go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = ground;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = true;
        }

        // ───────────────────────── kit pieces ─────────────────────────

        void Place(string kit, Vector3 pos, float yaw, float scale)
        {
            var prefab = Resources.Load<GameObject>("Glade/" + kit);
            if (prefab == null) { Debug.LogWarning("[OMB] Glade/" + kit + " missing"); return; }
            var go = Instantiate(prefab, transform, false);
            go.name = kit;
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0) * go.transform.localRotation;
            go.transform.localScale = go.transform.localScale * scale;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                r.sharedMaterial = foliage;
                r.shadowCastingMode = ShadowCastingMode.On;
            }
        }

        InstancedSet LoadSet(string kit, bool shadows)
        {
            var set = new InstancedSet { shadows = shadows };
            var prefab = Resources.Load<GameObject>("Glade/" + kit);
            if (prefab == null) { Debug.LogWarning("[OMB] Glade/" + kit + " missing"); return set; }
            var root = prefab.transform.worldToLocalMatrix;
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>())
                set.parts.Add((mf.sharedMesh, root * mf.transform.localToWorldMatrix));
            instanced.Add(set);
            return set;
        }

        void Add(InstancedSet set, Matrix4x4 m) => set.placements.Add(m);

        /// <summary>The glade never moves: world matrices of every grass clump / flower are computed once.</summary>
        void BakeInstances()
        {
            var parent = transform.localToWorldMatrix;
            foreach (var set in instanced)
            {
                set.drawn.Clear();
                foreach (var (mesh, local) in set.parts)
                {
                    var batches = new List<Matrix4x4[]>();
                    for (int start = 0; start < set.placements.Count; start += 1023)
                    {
                        int n = Mathf.Min(1023, set.placements.Count - start);
                        var arr = new Matrix4x4[n];
                        for (int i = 0; i < n; i++) arr[i] = parent * set.placements[start + i] * local;
                        batches.Add(arr);
                    }
                    set.drawn.Add(batches);
                }
            }
        }

        void LateUpdate()
        {
            if (foliage == null) return;
            var rp = new RenderParams(foliage) { receiveShadows = true, worldBounds = new Bounds(Vector3.zero, Vector3.one * 240f) };
            foreach (var set in instanced)
            {
                rp.shadowCastingMode = set.shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                for (int p = 0; p < set.parts.Count && p < set.drawn.Count; p++)
                    foreach (var batch in set.drawn[p]) Graphics.RenderMeshInstanced(rp, set.parts[p].mesh, 0, batch);
            }
        }
    }
}
