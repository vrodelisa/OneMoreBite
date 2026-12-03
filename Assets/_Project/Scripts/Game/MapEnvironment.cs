using System;
using System.Collections.Generic;
using OneMoreBite.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace OneMoreBite.Game
{
    /// <summary>
    /// The seven locations, one per tree. Each has its own light and sky, ground, forest, ground cover and weather:
    ///   Birch  — sunny green glade with small flowers, birch forest with other trees mixed in;
    ///   Maple  — autumn: fallen leaves everywhere, mushrooms at the tree, bright autumn forest, leaves fall from the maple;
    ///   Spruce — winter: snow, snowfall, dense snowy spruce forest;
    ///   Sakura — spring: tender grass, pink-white petals on the ground, blossoming sakuras and bushes, petals in the air;
    ///   Oak    — green glade in a dense deep forest, acorns at the trunk;
    ///   Willow — island in a lake, trees across the water, cattails, splash and rings when the willow falls in;
    ///   Baobab — warm savanna: golden grass, red earth, rocks, acacias and baobabs on the horizon, thorny thickets.
    /// The play circle is always flat and round and its edge keeps the beaver near the tree; tall things stand far
    /// enough out that the orbiting camera never has them between itself and the beaver.
    /// Background trees are Lisa's own trees (light "far" versions from build_tree.py) and the clay kits
    /// (Art/Source/Glade, Art/Source/Nature), drawn GPU-instanced.
    /// </summary>
    public class MapEnvironment : MonoBehaviour
    {
        public float arenaRadius = 5.2f;
        public TreeId Map { get; private set; } = (TreeId)(-1);
        /// <summary>Lake level (willow) or NaN.</summary>
        public float WaterLevel { get; private set; } = float.NaN;
        public float IslandRadius { get; private set; }

        Material foliage, ground, sky, particleLeaf;
        readonly Dictionary<string, Material> tinted = new Dictionary<string, Material>();
        readonly List<InstancedSet> instanced = new List<InstancedSet>();
        System.Random rnd;
        float R() => (float)rnd.NextDouble();
        Func<float, float, float> heightFn = (x, z) => 0f;
        Func<float, float, float> islandEdge = (x, z) => 0f, shoreEdge = (x, z) => 0f;
        /// <summary>Ground cover placement filter (willow: only on the island / beyond the lake).</summary>
        Func<float, float, bool> allow;
        Func<float, float, float, float> sandMask;

        static float Wave(float a, float b, Vector4 amp, Vector4 ph) =>
            b + amp.x * Mathf.Sin(a + ph.x) + amp.y * Mathf.Sin(2f * a + ph.y) + amp.z * Mathf.Sin(3f * a + ph.z) + amp.w * Mathf.Sin(5f * a + ph.w);
        TreeView tree;
        GameObject crownFall;           // leaves / petals falling from the central tree (one system per colour)
        readonly List<ParticleSystem> crownFallSystems = new List<ParticleSystem>();
        Material water;
        readonly Vector4[] rings = new Vector4[4];
        readonly float[] ringAge = { -1, -1, -1, -1 };

        /// <summary>One model drawn many times: each sub-mesh with its own local matrix and material.</summary>
        class InstancedSet
        {
            public readonly List<(Mesh mesh, Matrix4x4 local, Material mat)> parts = new List<(Mesh, Matrix4x4, Material)>();
            public readonly List<Matrix4x4> placements = new List<Matrix4x4>();
            public readonly List<List<Matrix4x4[]>> drawn = new List<List<Matrix4x4[]>>();
            public bool shadows;
        }

        // ───────────────────────── build ─────────────────────────

        public void Build(TreeId id, TreeView centralTree)
        {
            tree = centralTree;
            if (Map == id) { AttachCrownFall(); return; }
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
            instanced.Clear(); tinted.Clear();
            crownFall = null; water = null; WaterLevel = float.NaN; IslandRadius = 0f;
            for (int i = 0; i < 4; i++) { ringAge[i] = -1; rings[i] = Vector4.zero; }
            Map = id;
            arenaRadius = TreeLook.Get(id).ArenaRadius;
            rnd = new System.Random(42 + (int)id * 97);

            foliage = new Material(Shader.Find("OneMoreBite/Foliage")) { name = "Env_Foliage", enableInstancing = true };
            foliage.SetFloat("_Wind", 0.35f);
            ground = new Material(Shader.Find("OneMoreBite/Ground")) { name = "Env_Ground" };
            sky = new Material(Shader.Find("OneMoreBite/Sky")) { name = "Env_Sky" };
            particleLeaf = new Material(Shader.Find("OneMoreBite/Foliage")) { name = "Env_FallingLeaf" };
            particleLeaf.SetFloat("_Wind", 0f);

            switch (id)
            {
                case TreeId.Birch: BuildBirch(); break;
                case TreeId.Maple: BuildMaple(); break;
                case TreeId.Spruce: BuildSpruce(); break;
                case TreeId.Sakura: BuildSakura(); break;
                case TreeId.Oak: BuildOak(); break;
                case TreeId.Willow: BuildWillow(); break;
                case TreeId.Baobab: BuildBaobab(); break;
            }
            BakeInstances();
            AttachCrownFall();
        }

        float HillStart => Mathf.Max(12f, arenaRadius + 7f);
        /// <summary>Nothing tall closer than this: the fall camera, the beaver and the gifts keep a clear view.</summary>
        float ForestStart => Mathf.Max(Mathf.Max(16.5f, arenaRadius + 11.5f), TreeLook.Get(Map).FallDistance + 4.5f);

        public float GroundHeight(float x, float z) => heightFn(x, z);

        void Atmosphere(Color sunCol, float sunI, Vector3 sunEuler, Color skyAmb, Color eqAmb, Color gndAmb, Color fogCol, float fogStart, float fogEnd,
                        Color skyTop, Color skyHorizon, Color skyGround, float clouds, Color? cloudShade = null)
        {
            sky.SetColor("_Top", skyTop); sky.SetColor("_Horizon", skyHorizon); sky.SetColor("_Ground", skyGround);
            sky.SetFloat("_CloudCover", clouds);
            if (cloudShade.HasValue) sky.SetColor("_CloudShade", cloudShade.Value);
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = skyAmb; RenderSettings.ambientEquatorColor = eqAmb; RenderSettings.ambientGroundColor = gndAmb;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = fogCol; RenderSettings.fogStartDistance = fogStart; RenderSettings.fogEndDistance = fogEnd;
            var sun = FindAnyObjectByType<Light>();
            if (sun == null || sun.type != LightType.Directional)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.color = sunCol; sun.intensity = sunI;
            sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.85f;
            sun.transform.rotation = Quaternion.Euler(sunEuler);
            RenderSettings.sun = sun;
        }

        void GroundColours(Color dark, Color mid, Color light, Color earth)
        {
            ground.SetColor("_GrassDark", dark); ground.SetColor("_GrassMid", mid);
            ground.SetColor("_GrassLight", light); ground.SetColor("_Earth", earth);
        }

        /// <summary>Gentle hills behind the play area (flat inside, so the beaver, the camera and the falling tree are on level ground).</summary>
        Func<float, float, float> Hills(float amp)
        {
            float hs = HillStart;
            return (x, z) =>
            {
                float d = Mathf.Sqrt(x * x + z * z);
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hs, hs + 18f, d));
                float hills = (Mathf.PerlinNoise(x * 0.045f + 11f, z * 0.045f + 7f) - 0.35f) * amp
                            + (Mathf.PerlinNoise(x * 0.12f + 3f, z * 0.12f + 5f) - 0.5f) * 0.6f;
                return Mathf.Max(0f, hills) * k;
            };
        }

        Vector3 OnGround(float a, float d, float sink = 0.05f)
        {
            var p = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
            p.y = GroundHeight(p.x, p.z) - sink;
            return p;
        }

        // ───────────────────────── 1. birch ─────────────────────────

        void BuildBirch()
        {
            ground.SetColor("_GrassDark", new Color(0.22f, 0.37f, 0.14f));
            ground.SetColor("_GrassMid", new Color(0.36f, 0.53f, 0.21f));
            ground.SetColor("_GrassLight", new Color(0.55f, 0.66f, 0.30f));
            Atmosphere(new Color(1f, 0.93f, 0.80f), 1.35f, new Vector3(42f, -35f, 0f),
                new Color(0.66f, 0.76f, 0.90f), new Color(0.62f, 0.68f, 0.56f), new Color(0.30f, 0.34f, 0.22f),
                new Color(0.76f, 0.86f, 0.94f), 26f, 95f,
                new Color(0.30f, 0.55f, 0.88f), new Color(0.78f, 0.88f, 0.96f), new Color(0.55f, 0.65f, 0.55f), 0.45f);
            heightFn = Hills(3.2f);
            BuildGround(earthR: 1.6f);

            // birch forest with broad-leaved trees, spruces and some of Lisa's oaks mixed in
            string[] birches = { "birch_bg_a", "birch_bg_b", "birch_bg_c" };
            var oak = Far("Oak", 0.95f, new Color(0.9f, 1.0f, 0.85f));
            void Tier(int count, float dMin, float dMax, float sMin, float sMax, float birchShare, float spruceShare, float oakShare, bool shadows)
            {
                for (int i = 0; i < count; i++)
                {
                    float a = (i + 0.15f + R() * 0.7f) / count * Mathf.PI * 2f, d = Mathf.Lerp(dMin, dMax, R());
                    var p = OnGround(a, d);
                    float pick = R();
                    if (pick < oakShare) Add(oak, Matrix4x4.TRS(p, Quaternion.Euler(0, R() * 360f, 0), Vector3.one * Mathf.Lerp(0.55f, 0.75f, R())));
                    else
                    {
                        pick = R();
                        string kit = pick < birchShare ? birches[rnd.Next(3)] : pick < 1f - spruceShare ? "leafy_bg_a" : "spruce_bg_a";
                        Place("Glade/" + kit, p, R() * 360f, Mathf.Lerp(sMin, sMax, R()), foliage);
                    }
                    if (R() < 0.55f) Add(Kit(R() < 0.5f ? "Glade/bush_a" : "Glade/bush_b", foliage, false), Matrix4x4.TRS(OnGround(a + (R() - 0.5f) * 0.05f, d + (R() - 0.5f) * 2.2f), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (0.9f + R() * 0.8f)));
                }
            }
            float fs = ForestStart;
            Tier(84, fs, fs + 6.5f, 0.85f, 1.2f, 0.80f, 0.06f, 0.10f, true);
            Tier(96, fs + 6.5f, fs + 19.5f, 0.9f, 1.3f, 0.70f, 0.14f, 0.14f, true);
            Tier(80, fs + 19.5f, fs + 45f, 1.0f, 1.45f, 0.6f, 0.22f, 0.16f, false);
            BushRing(Kit("Glade/bush_a", foliage, true), Kit("Glade/bush_b", foliage, true), 34);
            Stones("Glade/stone_a", "Glade/stone_b", foliage, 16, 1f);
            Grass(9000, 1f, foliage, 34f);
            var flowers = new[] { Kit("Glade/flower_daisy", foliage, false), Kit("Glade/flower_yellow", foliage, false), Kit("Glade/flower_bell", foliage, false) };
            Scatter(flowers, 650, 1.2f, 26f, 0.9f, 1.5f, sqrtSpread: true);
        }

        // ───────────────────────── 2. autumn maple ─────────────────────────

        void BuildMaple()
        {
            GroundColours(new Color(0.42f, 0.20f, 0.07f), new Color(0.66f, 0.33f, 0.09f), new Color(0.84f, 0.56f, 0.16f), new Color(0.34f, 0.23f, 0.13f));
            Atmosphere(new Color(1f, 0.84f, 0.62f), 1.3f, new Vector3(30f, -50f, 0f),
                new Color(0.70f, 0.72f, 0.80f), new Color(0.74f, 0.60f, 0.44f), new Color(0.34f, 0.22f, 0.12f),
                new Color(0.86f, 0.78f, 0.66f), 24f, 88f,
                new Color(0.38f, 0.56f, 0.82f), new Color(0.92f, 0.84f, 0.72f), new Color(0.60f, 0.44f, 0.28f), 0.4f,
                new Color(0.86f, 0.74f, 0.66f));
            heightFn = Hills(3.0f);
            BuildGround(earthR: 1.4f);

            // bright autumn forest: Lisa's maples in many shades, oaks turned yellow-brown, red and orange bushes
            var maple = Far("Maple", 1f, Color.white);
            var oakYellow = Far("Oak", 1f, new Color(1.35f, 0.95f, 0.38f), "oak_autumn");
            var bushRed = Tint("autumn_red", new Color(1.6f, 0.55f, 0.3f));
            var bushOrange = Tint("autumn_orange", new Color(1.7f, 1.0f, 0.35f));
            Forest(new[] { (maple, 0.62f, 0.75f, 1.05f), (oakYellow, 0.38f, 0.5f, 0.7f) }, 230,
                   () => Place(R() < 0.5f ? "Glade/bush_a" : "Glade/bush_b", R() < 0.5f ? bushRed : bushOrange, 0.9f, 1.6f));
            BushRing(Kit("Glade/bush_a", bushOrange, true), Kit("Glade/bush_b", bushRed, true), 34);
            // fallen leaves cover the ground, thickest under the maple
            var litter = new[] { Kit("Nature/litter_a", foliage, false), Kit("Nature/litter_b", foliage, false) };
            Scatter(litter, 2600, TreeLook.Get(TreeId.Maple).TrunkRadius + 0.05f, 36f, 0.5f, 0.85f, sqrtSpread: false, squared: true);
            Grass(2600, 0.85f, Tint("dry_grass", new Color(1.5f, 1.05f, 0.55f)), 30f);
            // mushrooms at the foot of the maple and here and there in the glade
            var mush = new[] { Kit("Nature/mushroom_red", foliage, true), Kit("Nature/mushroom_brown", foliage, true) };
            float tr = TreeLook.Get(TreeId.Maple).TrunkRadius;
            for (int i = 0; i < 26; i++)
            {
                float a = R() * Mathf.PI * 2f, d = tr + 0.75f + R() * 1.6f;
                Add(mush[rnd.Next(2)], Matrix4x4.TRS(OnGround(a, d, 0.01f), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (0.7f + R() * 0.7f)));
            }
            Scatter(mush, 50, arenaRadius - 1f, 22f, 0.7f, 1.3f, sqrtSpread: true);
            Stones("Glade/stone_a", "Glade/stone_b", foliage, 12, 1f);
        }

        // ───────────────────────── 3. winter spruce ─────────────────────────

        void BuildSpruce()
        {
            GroundColours(new Color(0.80f, 0.85f, 0.93f), new Color(0.90f, 0.93f, 0.98f), new Color(0.98f, 0.99f, 1.0f), new Color(0.70f, 0.74f, 0.82f));
            Atmosphere(new Color(0.92f, 0.94f, 1f), 1.05f, new Vector3(28f, -20f, 0f),
                new Color(0.70f, 0.76f, 0.88f), new Color(0.72f, 0.76f, 0.84f), new Color(0.62f, 0.66f, 0.74f),
                new Color(0.84f, 0.88f, 0.94f), 18f, 70f,
                new Color(0.56f, 0.64f, 0.76f), new Color(0.86f, 0.89f, 0.94f), new Color(0.80f, 0.84f, 0.90f), 0.82f,
                new Color(0.74f, 0.78f, 0.86f));
            heightFn = Hills(3.6f);
            BuildGround(earthR: 1.5f);
            // dense snowy spruce forest (Lisa's spruce), snowy bushes and drifts
            var spruce = Far("Spruce", 1f, Color.white);
            var snowyA = Kit("Nature/snowy_bush_a", foliage, true); var snowyB = Kit("Nature/snowy_bush_b", foliage, true);
            Forest(new[] { (spruce, 1f, 0.6f, 1.0f) }, 300, () => Add(R() < 0.5f ? snowyA : snowyB, Matrix4x4.TRS(lastForestSpot, Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (0.9f + R() * 0.8f))), density: 1.25f);
            BushRing(snowyA, snowyB, 34);
            var mound = Kit("Nature/snow_mound", foliage, false);
            Scatter(new[] { mound }, 70, arenaRadius + 1.5f, 30f, 0.8f, 2.2f, sqrtSpread: true);
            Stones("Glade/stone_a", "Glade/stone_b", Tint("frosty_stone", new Color(1.1f, 1.15f, 1.25f)), 8, 1f);
            Snowfall();
        }

        // ───────────────────────── 4. spring sakura ─────────────────────────

        void BuildSakura()
        {
            GroundColours(new Color(0.36f, 0.56f, 0.25f), new Color(0.50f, 0.70f, 0.32f), new Color(0.70f, 0.82f, 0.44f), new Color(0.52f, 0.40f, 0.30f));
            ground.SetColor("_Earth", new Color(0.86f, 0.66f, 0.72f));      // petal-strewn ground round the trunk
            Atmosphere(new Color(1f, 0.95f, 0.88f), 1.3f, new Vector3(46f, -30f, 0f),
                new Color(0.72f, 0.80f, 0.94f), new Color(0.76f, 0.74f, 0.72f), new Color(0.36f, 0.40f, 0.26f),
                new Color(0.88f, 0.86f, 0.92f), 26f, 95f,
                new Color(0.36f, 0.60f, 0.90f), new Color(0.90f, 0.88f, 0.94f), new Color(0.62f, 0.66f, 0.56f), 0.35f,
                new Color(0.86f, 0.80f, 0.88f));
            heightFn = Hills(2.6f);
            BuildGround(earthR: 1.9f);
            var sakura = Far("Sakura", 1f, Color.white);
            var leafy = Kit("Glade/leafy_bg_a", Tint("spring_leafy", new Color(1.05f, 1.15f, 0.85f)), true);
            var blossomA = Kit("Nature/blossom_bush_a", foliage, true); var blossomB = Kit("Nature/blossom_bush_b", foliage, true);
            Forest(new[] { (sakura, 0.75f, 0.55f, 0.85f) }, 200, () => Add(R() < 0.5f ? blossomA : blossomB, Matrix4x4.TRS(lastForestSpot, Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (0.9f + R() * 0.7f))));
            Forest(new[] { (leafy, 1f, 0.85f, 1.25f) }, 50, null);
            BushRing(blossomA, blossomB, 30);
            Grass(5200, 0.62f, Tint("tender_grass", new Color(1.12f, 1.18f, 0.9f)), 34f);   // short, so the petals show
            // fallen petals, pink and white: a thick carpet at the foot of the sakura, drifts across the glade
            // (patchy, from a noise), thinning towards the forest
            var petalSets = new[] { Kit("Nature/petals_a", foliage, false), Kit("Nature/petals_b", foliage, false) };
            float tr = TreeLook.Get(TreeId.Sakura).TrunkRadius;
            for (int i = 0, placed = 0; i < 40000 && placed < 2600; i++)
            {
                float a = R() * Mathf.PI * 2f, d = Mathf.Lerp(tr + 0.05f, 30f, R() * R());
                float x = Mathf.Cos(a) * d, z = Mathf.Sin(a) * d;
                float near = Mathf.Clamp01(1f - (d - tr) / 3.2f);
                float drift = Mathf.SmoothStep(0.35f, 0.75f, Mathf.PerlinNoise(x * 0.18f + 3.3f, z * 0.18f + 8.1f));
                if (R() > Mathf.Max(near, drift * 0.85f) + 0.06f) continue;
                Add(petalSets[rnd.Next(2)], Matrix4x4.TRS(OnGround(a, d, 0.0f), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (0.85f + R() * 0.45f)));
                placed++;
            }
            Scatter(new[] { Kit("Nature/tulip_pink", foliage, false), Kit("Nature/tulip_white", foliage, false), Kit("Glade/flower_daisy", foliage, false) }, 700, 1.6f, 26f, 0.9f, 1.5f, sqrtSpread: true);
        }

        // ───────────────────────── 5. oak ─────────────────────────

        void BuildOak()
        {
            GroundColours(new Color(0.17f, 0.32f, 0.11f), new Color(0.29f, 0.48f, 0.17f), new Color(0.46f, 0.62f, 0.24f), new Color(0.38f, 0.28f, 0.17f));
            Atmosphere(new Color(1f, 0.92f, 0.76f), 1.3f, new Vector3(38f, -60f, 0f),
                new Color(0.72f, 0.82f, 0.92f), new Color(0.62f, 0.70f, 0.54f), new Color(0.30f, 0.36f, 0.22f),
                new Color(0.66f, 0.78f, 0.80f), 26f, 95f,
                new Color(0.28f, 0.52f, 0.84f), new Color(0.74f, 0.84f, 0.90f), new Color(0.44f, 0.54f, 0.40f), 0.5f);
            heightFn = Hills(4.0f);
            BuildGround(earthR: 2.0f);
            // a beautiful dense forest: big oaks, broad-leaved trees, a few dark spruces, thick undergrowth
            var oak = Far("Oak", 1f, Color.white);
            var leafy = Kit("Glade/leafy_bg_a", foliage, true);
            var spruce = Kit("Glade/spruce_bg_a", foliage, true);
            Forest(new[] { (oak, 0.6f, 0.8f, 1.15f), (leafy, 0.3f, 1.1f, 1.5f), (spruce, 0.1f, 1.0f, 1.4f) }, 300,
                   () => Add(Kit(R() < 0.5f ? "Glade/bush_a" : "Glade/bush_b", foliage, false), Matrix4x4.TRS(lastForestSpot, Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (1.0f + R() * 0.9f))),
                   density: 1.2f);
            BushRing(Kit("Glade/bush_a", foliage, true), Kit("Glade/bush_b", foliage, true), 40);
            Grass(9500, 1.05f, foliage, 34f);
            Scatter(new[] { Kit("Glade/flower_daisy", foliage, false), Kit("Glade/flower_bell", foliage, false) }, 260, 1.8f, 24f, 0.9f, 1.4f, sqrtSpread: true);
            // acorns: lots right at the trunk, fewer further out
            var ac = new[] { Kit("Nature/acorns_a", foliage, false), Kit("Nature/acorns_b", foliage, false) };
            float tr = TreeLook.Get(TreeId.Oak).TrunkRadius;
            for (int i = 0; i < 160; i++)
            {
                float a = R() * Mathf.PI * 2f, d = tr + 0.08f + Mathf.Pow(R(), 1.6f) * 4.5f;
                Add(ac[rnd.Next(2)], Matrix4x4.TRS(OnGround(a, d, 0.0f), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (1.1f + R() * 0.5f)));
            }
            Scatter(new[] { Kit("Nature/mushroom_brown", foliage, true) }, 20, arenaRadius, 20f, 0.8f, 1.3f, sqrtSpread: true);
            Stones("Glade/stone_a", "Glade/stone_b", foliage, 14, 1.1f);
        }

        // ───────────────────────── 6. willow island ─────────────────────────

        void BuildWillow()
        {
            GroundColours(new Color(0.24f, 0.40f, 0.15f), new Color(0.38f, 0.56f, 0.22f), new Color(0.58f, 0.70f, 0.30f), new Color(0.66f, 0.58f, 0.40f));
            Atmosphere(new Color(1f, 0.94f, 0.80f), 1.3f, new Vector3(40f, -15f, 0f),
                new Color(0.66f, 0.78f, 0.92f), new Color(0.62f, 0.70f, 0.64f), new Color(0.28f, 0.34f, 0.26f),
                new Color(0.76f, 0.86f, 0.92f), 30f, 110f,
                new Color(0.30f, 0.56f, 0.90f), new Color(0.80f, 0.89f, 0.96f), new Color(0.50f, 0.62f, 0.60f), 0.4f);
            // the island's edge and the far bank wander: the water comes close to the willow on one side
            // (never closer than the beaver's walk round the trunk) and leaves a wide meadow on another
            float minIsland = arenaRadius + 0.45f;
            var isl = new Vector4(1.25f, 0.55f, 0.35f, 0.2f); var islP = new Vector4(0.6f, 2.2f, 4.1f, 1.3f);
            var sho = new Vector4(3.4f, 1.8f, 1.0f, 0.5f); var shoP = new Vector4(2.9f, 0.4f, 5.2f, 3.3f);
            float islandBase = minIsland + 1.35f + 0.25f, shoreBase = 24f;
            islandEdge = (x, z) => Mathf.Max(minIsland, Wave(Mathf.Atan2(z, x), islandBase, isl, islP));
            shoreEdge = (x, z) => Wave(Mathf.Atan2(z, x), shoreBase, sho, shoP);
            IslandRadius = minIsland;
            float hs = shoreBase + 6f;
            WaterLevel = -0.14f;
            // island flat in the middle, a sandy bank into the lake, lake bottom, far banks rising into hills
            heightFn = (x, z) =>
            {
                float d = Mathf.Sqrt(x * x + z * z);
                float ie = islandEdge(x, z), se = shoreEdge(x, z);
                if (d < ie) return 0.03f * Mathf.PerlinNoise(x * 0.4f, z * 0.4f);
                if (d < ie + 1.6f) return Mathf.Lerp(0f, -0.9f, Mathf.SmoothStep(0f, 1f, (d - ie) / 1.6f));
                if (d < se - 1.5f) return -0.9f;
                if (d < se + 1.5f) return Mathf.Lerp(-0.9f, 0.15f, Mathf.SmoothStep(0f, 1f, (d - se + 1.5f) / 3f));
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(hs, hs + 18f, d));
                float hills = (Mathf.PerlinNoise(x * 0.045f + 11f, z * 0.045f + 7f) - 0.35f) * 3.0f + (Mathf.PerlinNoise(x * 0.12f + 3f, z * 0.12f + 5f) - 0.5f) * 0.6f;
                return 0.15f + Mathf.Max(0f, hills) * k;
            };
            // sand where the ground meets the water
            sandMask = (x, z, h) => Mathf.Clamp01(1f - Mathf.Abs(h - WaterLevel - 0.02f) / 0.2f) * (Mathf.Sqrt(x * x + z * z) > minIsland - 0.3f ? 1f : 0f);
            BuildGround(earthR: 1.6f);
            sandMask = null;
            BuildWater(isl, islP, islandBase, minIsland, sho, shoP, shoreBase);
            float island = islandBase, shore = shoreBase;
            // trees across the lake: willows, birches, broad-leaved trees, a few oaks
            var willow = Far("Willow", 1f, Color.white);
            var oak = Far("Oak", 0.8f, Color.white);
            var birch = Kit("Glade/birch_bg_a", foliage, true);
            var leafy = Kit("Glade/leafy_bg_a", foliage, true);
            for (int i = 0; i < 230; i++)
            {
                float a = (i + R() * 0.8f) / 230f * Mathf.PI * 2f;
                float fs = shoreEdge(Mathf.Cos(a), Mathf.Sin(a)) + 4f, d = Mathf.Lerp(fs, fs + 40f, Mathf.Pow(R(), 1.3f));
                var p = OnGround(a, d);
                float pick = R();
                var m = Matrix4x4.TRS(p, Quaternion.Euler(0, R() * 360f, 0), Vector3.one * Mathf.Lerp(0.5f, 0.85f, R()));
                if (pick < 0.35f) Add(willow, m);
                else if (pick < 0.5f) Add(oak, Matrix4x4.TRS(p, Quaternion.Euler(0, R() * 360f, 0), Vector3.one * Mathf.Lerp(0.55f, 0.75f, R())));
                else Add(pick < 0.78f ? birch : leafy, Matrix4x4.TRS(p, Quaternion.Euler(0, R() * 360f, 0), Vector3.one * Mathf.Lerp(0.9f, 1.35f, R())));
                if (R() < 0.6f) Add(Kit(R() < 0.5f ? "Glade/bush_a" : "Glade/bush_b", foliage, false), Matrix4x4.TRS(OnGround(a + (R() - 0.5f) * 0.05f, d + (R() - 0.5f) * 2.2f), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (0.9f + R() * 0.8f)));
            }
            // cattails: thick along the far shore, small clumps at the island's bank (they make way for the camera)
            var cat = Model("Nature/cattails", CattailMaterial(), true);
            for (int i = 0; i < 260; i++)
            {
                float a = R() * Mathf.PI * 2f, d = shoreEdge(Mathf.Cos(a), Mathf.Sin(a)) - 2.4f + R() * 2.6f;
                Add(cat, Matrix4x4.TRS(OnGround(a, d, 0.02f), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (0.8f + R() * 0.55f)));
            }
            for (int i = 0; i < 26; i++)
            {
                float a = (i + R() * 0.6f) / 26f * Mathf.PI * 2f, d = islandEdge(Mathf.Cos(a), Mathf.Sin(a)) + 0.4f + R() * 0.8f;
                Add(cat, Matrix4x4.TRS(OnGround(a, d, 0.02f), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (0.55f + R() * 0.3f)));
            }
            // water lilies: loose clusters of different kinds and sizes, some lone pads, nothing in rows
            var padKinds = new[] { Kit("Nature/lily_pads", foliage, false), Kit("Nature/lily_pads_b", foliage, false), Kit("Nature/lily_pads_c", foliage, false),
                                   Kit("Nature/lily_pads", Tint("pads_yellow", new Color(1.15f, 1.1f, 0.8f)), false) };
            for (int c = 0; c < 26; c++)
            {
                float a = R() * Mathf.PI * 2f, ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                float d = Mathf.Lerp(islandEdge(ca, sa) + 2.2f, shoreEdge(ca, sa) - 2.6f, Mathf.Pow(R(), 0.8f));
                var centre = new Vector3(ca * d, WaterLevel + 0.01f, sa * d);
                int n = 1 + (int)(R() * R() * 9f);
                for (int k = 0; k < n; k++)
                {
                    var off = new Vector3((R() - 0.5f), 0, (R() - 0.5f)) * (0.6f + n * 0.35f);
                    Add(padKinds[rnd.Next(padKinds.Length)], Matrix4x4.TRS(centre + off, Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (0.55f + R() * 1.25f)));
                }
            }
            // the island itself: soft grass, a few flowers, bushes only at its far edge
            allow = (x, z) => Mathf.Sqrt(x * x + z * z) < islandEdge(x, z) - 0.25f;
            Grass(4200, 0.95f, foliage, island + 3.4f);
            Scatter(new[] { Kit("Glade/flower_daisy", foliage, false), Kit("Glade/flower_yellow", foliage, false) }, 160, 1.4f, island + 3f, 0.9f, 1.4f, sqrtSpread: true);
            allow = (x, z) => Mathf.Sqrt(x * x + z * z) > shoreEdge(x, z) + 0.5f;
            Grass(5000, 1.2f, foliage, 60f, minR: shore - 3f);
            allow = null;
        }

        // ───────────────────────── 7. savanna baobab ─────────────────────────

        void BuildBaobab()
        {
            GroundColours(new Color(0.62f, 0.48f, 0.22f), new Color(0.78f, 0.62f, 0.30f), new Color(0.90f, 0.78f, 0.44f), new Color(0.62f, 0.32f, 0.18f));
            Atmosphere(new Color(1f, 0.90f, 0.72f), 1.5f, new Vector3(52f, -40f, 0f),
                new Color(0.70f, 0.76f, 0.86f), new Color(0.80f, 0.66f, 0.48f), new Color(0.46f, 0.30f, 0.18f),
                new Color(0.92f, 0.84f, 0.70f), 30f, 120f,
                new Color(0.34f, 0.58f, 0.88f), new Color(0.96f, 0.88f, 0.74f), new Color(0.72f, 0.56f, 0.40f), 0.18f,
                new Color(0.90f, 0.80f, 0.72f));
            heightFn = (x, z) =>
            {
                float d = Mathf.Sqrt(x * x + z * z);
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(HillStart, HillStart + 30f, d));
                return (Mathf.PerlinNoise(x * 0.03f + 2f, z * 0.03f + 9f) - 0.3f) * 1.8f * k;
            };
            BuildGround(earthR: 2.4f);
            // red earth patches stronger than in the meadows
            ground.SetColor("_Earth", new Color(0.56f, 0.30f, 0.18f));
            var thorn = Kit("Nature/dry_bush", foliage, true);
            var acaciaA = Kit("Nature/acacia_a", foliage, true); var acaciaB = Kit("Nature/acacia_b", foliage, true);
            var baobab = Far("Baobab", 1f, Color.white);
            // the edge of the play area: thickets of thorny bushes and acacias
            for (int row = 0; row < 3; row++)
                for (int i = 0; i < 30; i++)
                {
                    float a = (i + row * 0.33f) / 30f * Mathf.PI * 2f + R() * 0.1f, d = arenaRadius + 3f + row * 1.8f + R() * 1.2f;
                    Add(thorn, Matrix4x4.TRS(OnGround(a, d), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (1.0f + R() * 0.9f)));
                }
            float fs = ForestStart;
            for (int i = 0; i < 60; i++)
            {
                float a = (i + R() * 0.8f) / 60f * Mathf.PI * 2f, d = Mathf.Lerp(fs, fs + 12f, R());
                Add(R() < 0.5f ? acaciaA : acaciaB, Matrix4x4.TRS(OnGround(a, d), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (0.85f + R() * 0.45f)));
                if (R() < 0.6f) Add(thorn, Matrix4x4.TRS(OnGround(a + 0.03f, d + 1.5f), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (1.0f + R() * 0.8f)));
            }
            // horizon: lone baobabs and acacias spread over the plain
            for (int i = 0; i < 44; i++)
            {
                float a = (i + R()) / 44f * Mathf.PI * 2f, d = Mathf.Lerp(fs + 18f, 95f, R());
                if (R() < 0.4f) Add(baobab, Matrix4x4.TRS(OnGround(a, d), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * Mathf.Lerp(0.55f, 0.9f, R())));
                else Add(R() < 0.5f ? acaciaA : acaciaB, Matrix4x4.TRS(OnGround(a, d), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (0.9f + R() * 0.6f)));
            }
            var grassA = Kit("Nature/savanna_grass_a", foliage, false); var grassB = Kit("Nature/savanna_grass_b", foliage, false);
            for (int i = 0; i < 7000; i++)
            {
                float a = R() * Mathf.PI * 2f, d = Mathf.Lerp(TreeLook.Get(TreeId.Baobab).TrunkRadius + 0.6f, 60f, R() * R());
                // short where the beaver walks (paws and the notch stay visible), tall golden grass beyond
                float s = Mathf.Lerp(0.35f, 1.25f, Mathf.InverseLerp(arenaRadius - 0.5f, arenaRadius + 3f, d)) * (0.75f + R() * 0.5f);
                Add(R() < 0.6f ? grassA : grassB, Matrix4x4.TRS(OnGround(a, d, 0.01f), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * s));
            }
            Scatter(new[] { Kit("Nature/rock_red_a", foliage, true), Kit("Nature/rock_red_b", foliage, true) }, 40, arenaRadius + 1.2f, 45f, 0.7f, 1.6f, sqrtSpread: true);
        }

        // ───────────────────────── shared pieces ─────────────────────────

        Vector3 lastForestSpot;

        /// <summary>Forest in three rings from <see cref="ForestStart"/> outwards, spread over equal angle sectors so
        /// no direction is bald when the camera orbits. kinds: (set, share, scale min, scale max).</summary>
        void Forest((InstancedSet set, float share, float sMin, float sMax)[] kinds, int count, Action undergrowth, float density = 1f)
        {
            float fs = ForestStart;
            (int n, float d0, float d1)[] tiers = { ((int)(count * 0.33f * density), fs, fs + 7f), ((int)(count * 0.37f * density), fs + 7f, fs + 20f), ((int)(count * 0.30f * density), fs + 20f, fs + 48f) };
            foreach (var (n, d0, d1) in tiers)
                for (int i = 0; i < n; i++)
                {
                    float a = (i + 0.15f + R() * 0.7f) / n * Mathf.PI * 2f, d = Mathf.Lerp(d0, d1, R());
                    var p = OnGround(a, d);
                    float pick = R(), acc = 0f;
                    foreach (var k in kinds)
                    {
                        acc += k.share;
                        if (pick > acc && k.set != kinds[kinds.Length - 1].set) continue;
                        Add(k.set, Matrix4x4.TRS(p, Quaternion.Euler(0, R() * 360f, 0), Vector3.one * Mathf.Lerp(k.sMin, k.sMax, R())));
                        break;
                    }
                    if (undergrowth != null && R() < 0.55f)
                    {
                        lastForestSpot = OnGround(a + (R() - 0.5f) * 0.05f, d + (R() - 0.5f) * 2.2f);
                        undergrowth();
                    }
                }
        }

        void Place(string kit, Material m, float sMin, float sMax) =>
            Add(Kit(kit, m, false), Matrix4x4.TRS(lastForestSpot, Quaternion.Euler(0, R() * 360f, 0), Vector3.one * Mathf.Lerp(sMin, sMax, R())));

        /// <summary>A double row of bushes just outside the play circle (its visible edge).</summary>
        void BushRing(InstancedSet a, InstancedSet b, int perRow)
        {
            for (int row = 0; row < 2; row++)
                for (int i = 0; i < perRow; i++)
                {
                    float ang = (i + row * 0.5f) / perRow * Mathf.PI * 2f + R() * 0.12f, d = arenaRadius + 3.0f + row * 2.2f + R() * 1.2f;
                    Add(R() < 0.5f ? a : b, Matrix4x4.TRS(OnGround(ang, d), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (0.8f + R() * 0.75f)));
                }
            for (int i = 0; i < 90; i++)
            {
                float ang = (i + R()) / 90f * Mathf.PI * 2f, d = Mathf.Lerp(arenaRadius + 7f, ForestStart + 24f, R());
                Add(R() < 0.5f ? a : b, Matrix4x4.TRS(OnGround(ang, d), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (0.9f + R() * 0.9f)));
            }
        }

        void Stones(string a, string b, Material m, int count, float scale)
        {
            var sa = Kit(a, m, true); var sb = Kit(b, m, true);
            for (int i = 0; i < count; i++)
            {
                float ang = R() * Mathf.PI * 2f, d = Mathf.Lerp(arenaRadius + 1f, 22f, R());
                Add(R() < 0.6f ? sa : sb, Matrix4x4.TRS(OnGround(ang, d, 0.04f), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * (0.7f + R() * 0.9f) * scale));
            }
        }

        /// <summary>Grass clumps: short lawn where the beaver walks (paws visible), taller meadow grass further out.</summary>
        void Grass(int count, float scale, Material m, float maxR, float minR = -1f)
        {
            var ga = Kit("Glade/grass_a", m, false); var gb = Kit("Glade/grass_b", m, false);
            float tr = minR >= 0f ? minR : (tree != null ? tree.TrunkRadius : 0.34f) + 0.4f;
            for (int i = 0; i < count; i++)
            {
                float a = R() * Mathf.PI * 2f, d = Mathf.Lerp(tr, maxR, R() * R());
                float s = Mathf.Lerp(0.42f, 1.25f, Mathf.InverseLerp(arenaRadius - 0.5f, arenaRadius + 4f, d)) * (0.8f + R() * 0.45f) * scale;
                if (allow != null && !allow(Mathf.Cos(a) * d, Mathf.Sin(a) * d)) continue;
                Add(R() < 0.6f ? ga : gb, Matrix4x4.TRS(OnGround(a, d, 0.01f), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * s));
            }
        }

        void Scatter(InstancedSet[] sets, int count, float minR, float maxR, float sMin, float sMax, bool sqrtSpread, bool squared = false)
        {
            for (int i = 0; i < count; i++)
            {
                float u = R();
                float t = squared ? u * u : sqrtSpread ? Mathf.Sqrt(u) : u;
                float a = R() * Mathf.PI * 2f, d = Mathf.Lerp(minR, maxR, t);
                if (allow != null && !allow(Mathf.Cos(a) * d, Mathf.Sin(a) * d)) continue;
                Add(sets[rnd.Next(sets.Length)], Matrix4x4.TRS(OnGround(a, d, 0.01f), Quaternion.Euler(0, R() * 360f, 0), Vector3.one * Mathf.Lerp(sMin, sMax, R())));
            }
        }

        Material Tint(string key, Color tint)
        {
            if (tinted.TryGetValue(key, out var m)) return m;
            m = new Material(foliage) { name = "Env_" + key, enableInstancing = true };
            m.SetColor("_Tint", tint);
            tinted[key] = m;
            return m;
        }

        Material CattailMaterial()
        {
            var m = new Material(Shader.Find("OneMoreBite/TreeLit")) { name = "Env_Cattails", enableInstancing = true };
            m.SetTexture("_BaseMap", Resources.Load<Texture2D>("Nature/cattails_albedo"));
            var n = Resources.Load<Texture2D>("Nature/cattails_normal");
            if (n != null) m.SetTexture("_NormalMap", n);
            m.SetFloat("_Wind", 0.4f);
            m.SetFloat("_FocusFade", 1f);
            return m;
        }

        /// <summary>Lisa's tree as a background tree (light far version), instanced; each one a slightly different shade.</summary>
        InstancedSet Far(string folder, float scale, Color tint, string key = null)
        {
            var mat = new Material(Shader.Find("OneMoreBite/TreeLit")) { name = "Env_Far" + (key ?? folder), enableInstancing = true };
            mat.SetTexture("_BaseMap", Resources.Load<Texture2D>("Trees/" + folder + "/far_albedo"));
            mat.SetColor("_BaseColor", tint);
            mat.SetFloat("_Wind", 0.04f);
            mat.SetFloat("_HueShift", 1f);
            mat.SetFloat("_NormalStrength", 0f);
            var set = Model("Trees/" + folder + "/far", mat, true);
            if (Mathf.Abs(scale - 1f) > 0.001f)
                for (int i = 0; i < set.parts.Count; i++) set.parts[i] = (set.parts[i].mesh, Matrix4x4.Scale(Vector3.one * scale) * set.parts[i].local, set.parts[i].mat);
            return set;
        }

        readonly Dictionary<string, InstancedSet> kitCache = new Dictionary<string, InstancedSet>();

        /// <summary>A clay kit piece (vertex colours) drawn instanced with the given material.</summary>
        InstancedSet Kit(string path, Material m, bool shadows)
        {
            string key = path + "|" + m.name + "|" + shadows;
            if (kitCache.TryGetValue(key, out var s) && instanced.Contains(s)) return s;
            s = Model(path, m, shadows);
            kitCache[key] = s;
            return s;
        }

        InstancedSet Model(string path, Material m, bool shadows)
        {
            var set = new InstancedSet { shadows = shadows };
            var prefab = Resources.Load<GameObject>(path);
            if (prefab == null) { Debug.LogWarning("[OMB] " + path + " missing"); return set; }
            // keep the model root's own rotation / scale (a single-mesh FBX carries its axis conversion there),
            // drop only its position
            var root = Matrix4x4.TRS(Vector3.zero, prefab.transform.localRotation, prefab.transform.localScale) * prefab.transform.worldToLocalMatrix;
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>())
                set.parts.Add((mf.sharedMesh, root * mf.transform.localToWorldMatrix, m));
            instanced.Add(set);
            return set;
        }

        void Add(InstancedSet set, Matrix4x4 m) => set.placements.Add(m);

        /// <summary>A few big kit trees as real objects (birch forest: the same as before).</summary>
        void Place(string kit, Vector3 pos, float yaw, float scale, Material m)
        {
            Add(Kit(kit, m, true), Matrix4x4.TRS(pos, Quaternion.Euler(0, yaw, 0), Vector3.one * scale));
        }

        // ───────────────────────── ground & water ─────────────────────────

        void BuildGround(float earthR, float sandFrom = -1f, float sandTo = -1f, float sandFrom2 = -1f, float sandTo2 = -1f)
        {
            const int rings = 60, segs = 120; const float maxR = 130f;
            var verts = new List<Vector3>(); var cols = new List<Color>(); var tris = new List<int>();
            verts.Add(new Vector3(0, 0, 0)); cols.Add(new Color(1, 1, 1, 0.55f));
            float tr = tree != null ? tree.TrunkRadius : 0.34f;
            for (int r = 1; r <= rings; r++)
            {
                float t = r / (float)rings, rad = maxR * t * t;            // dense rings near the centre
                for (int s = 0; s < segs; s++)
                {
                    float a = s / (float)segs * Mathf.PI * 2f;
                    float x = Mathf.Cos(a) * rad, z = Mathf.Sin(a) * rad;
                    float gh = GroundHeight(x, z);
                    verts.Add(new Vector3(x, gh, z));
                    // trodden earth right around the trunk where the beaver walks; sandy banks at the water
                    float earth = Mathf.InverseLerp(tr + earthR, tr + 0.3f, rad);
                    if (sandFrom >= 0f) earth = Mathf.Max(earth, Mathf.InverseLerp(sandFrom, sandFrom + 0.8f, rad) * Mathf.InverseLerp(sandTo + 0.6f, sandTo, rad));
                    if (sandMask != null) earth = Mathf.Max(earth, sandMask(x, z, gh));
                    if (sandFrom2 >= 0f) earth = Mathf.Max(earth, Mathf.InverseLerp(sandFrom2, sandFrom2 + 1f, rad) * Mathf.InverseLerp(sandTo2 + 1f, sandTo2, rad));
                    cols.Add(new Color(1, 1, 1, 1f - 0.6f * earth));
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
            var mesh = new Mesh { name = "Ground", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject("Ground"); go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = ground;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = true;
        }

        void BuildWater(Vector4 isl, Vector4 islP, float islandBase, float islandMin, Vector4 sho, Vector4 shoP, float shoreBase)
        {
            water = new Material(Shader.Find("OneMoreBite/Water")) { name = "Env_Water" };
            water.SetFloat("_IslandR", islandBase); water.SetFloat("_IslandMin", islandMin);
            water.SetVector("_IslandA", isl); water.SetVector("_IslandP", islP);
            water.SetFloat("_ShoreR", shoreBase);
            water.SetVector("_ShoreA", sho); water.SetVector("_ShoreP", shoP);
            float island = islandMin, shore = shoreBase + 7.5f;   // the shore wanders up to ±7 m
            const int segs = 160, rings = 24;
            var verts = new List<Vector3>(); var tris = new List<int>();
            float r0 = island - 0.5f, r1 = shore + 1.2f;   // the ground hides the water outside the lake
            for (int r = 0; r <= rings; r++)
                for (int s = 0; s < segs; s++)
                {
                    float rad = Mathf.Lerp(r0, r1, r / (float)rings), a = s / (float)segs * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * rad, WaterLevel, Mathf.Sin(a) * rad));
                }
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < segs; s++)
                {
                    int a = r * segs + s, b = r * segs + (s + 1) % segs, c = (r + 1) * segs + s, d = (r + 1) * segs + (s + 1) % segs;
                    tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(b); tris.Add(d); tris.Add(c);
                }
            var mesh = new Mesh { name = "Lake" };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject("Lake"); go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = water;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ───────────────────────── weather & the tree's own particles ─────────────────────────

        static Mesh leafMesh, petalMesh;

        static Mesh LeafMesh(bool petal)
        {
            if (petal && petalMesh != null) return petalMesh;
            if (!petal && leafMesh != null) return leafMesh;
            var m = new Mesh { name = petal ? "Petal" : "Leaf" };
            // petal: narrow base, round top with the notch at its tip (as on the ground); leaf: a pointed maple-ish leaf
            Vector2[] outline = petal
                ? new[] { new Vector2(0, -0.5f), new Vector2(0.16f, -0.38f), new Vector2(0.3f, -0.12f), new Vector2(0.36f, 0.12f), new Vector2(0.32f, 0.32f),
                          new Vector2(0.2f, 0.46f), new Vector2(0.07f, 0.5f), new Vector2(0, 0.4f), new Vector2(-0.07f, 0.5f), new Vector2(-0.2f, 0.46f),
                          new Vector2(-0.32f, 0.32f), new Vector2(-0.36f, 0.12f), new Vector2(-0.3f, -0.12f), new Vector2(-0.16f, -0.38f) }
                : new[] { new Vector2(0, -0.5f), new Vector2(0.12f, -0.2f), new Vector2(0.42f, -0.12f), new Vector2(0.26f, 0.06f), new Vector2(0.4f, 0.3f),
                          new Vector2(0.14f, 0.24f), new Vector2(0, 0.5f), new Vector2(-0.14f, 0.24f), new Vector2(-0.4f, 0.3f), new Vector2(-0.26f, 0.06f),
                          new Vector2(-0.42f, -0.12f), new Vector2(-0.12f, -0.2f) };
            var top = new List<Vector3> { new Vector3(0, 0.03f, 0) };
            foreach (var o in outline) top.Add(new Vector3(o.x, 0.12f * Mathf.Abs(o.x) / 0.4f + 0.04f * o.y, o.y));
            var verts = new List<Vector3>(top); verts.AddRange(top);
            int n = top.Count;
            var tris = new List<int>();
            for (int k = 1; k < n; k++)
            {
                int a = k, b = k + 1 < n ? k + 1 : 1;
                tris.Add(0); tris.Add(a); tris.Add(b);            // front
                tris.Add(n); tris.Add(n + b); tris.Add(n + a);    // back
            }
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            var white = new List<Color>(); for (int k = 0; k < verts.Count; k++) white.Add(Color.white);
            m.SetColors(white);
            m.RecalculateNormals();
            if (petal) petalMesh = m; else leafMesh = m;
            return m;
        }

        /// <summary>Leaves (maple) or petals (sakura) drifting down from the central crown during the round.</summary>
        void AttachCrownFall()
        {
            if (crownFall != null) Destroy(crownFall);
            crownFall = null; crownFallSystems.Clear();
            if (tree == null || (Map != TreeId.Maple && Map != TreeId.Sakura)) return;
            bool petals = Map == TreeId.Sakura;
            crownFall = new GameObject(petals ? "FallingPetals" : "FallingLeaves");
            crownFall.transform.SetParent(transform, false);
            // per-particle colours do not reach the lit material on mesh particles (they came out black), so each
            // colour is its own small system with a plain coloured material
            var colours = petals
                ? new[] { new Color(0.96f, 0.50f, 0.66f), new Color(1f, 0.72f, 0.82f), new Color(1f, 0.93f, 0.95f) }
                : new[] { new Color(0.84f, 0.26f, 0.10f), new Color(0.95f, 0.52f, 0.12f), new Color(0.98f, 0.74f, 0.20f), new Color(0.70f, 0.20f, 0.10f) };
            foreach (var colour in colours) crownFallSystems.Add(FallSystem(petals, colour, 1f / colours.Length));
        }

        ParticleSystem FallSystem(bool petals, Color colour, float share)
        {
            var look = TreeLook.Get(Map);
            var go = new GameObject("Fall");
            go.transform.SetParent(crownFall.transform, false);
            go.transform.position = new Vector3(0, look.Height * 0.62f, 0);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false;
            main.duration = 10f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(petals ? 10f : 9f, petals ? 16f : 14f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.3f);
            main.startSize = petals ? new ParticleSystem.MinMaxCurve(0.12f, 0.2f) : new ParticleSystem.MinMaxCurve(0.11f, 0.18f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2); main.startRotationY = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.gravityModifier = petals ? 0.012f : 0.03f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 900;
            main.startColor = Color.white;
            var em = ps.emission; em.rateOverTime = (petals ? 22f : 9f) * share;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = look.Height * 0.28f; sh.scale = new Vector3(1f, 0.5f, 1f);
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(-2f, 2f); rot.y = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f); rot.z = new ParticleSystem.MinMaxCurve(-2f, 2f);
            var noise = ps.noise; noise.enabled = true; noise.strength = petals ? 0.5f : 0.35f; noise.frequency = 0.25f; noise.scrollSpeed = 0.3f;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.15f, 0.45f); vel.y = new ParticleSystem.MinMaxCurve(-0.35f, -0.2f); vel.z = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
            var col = ps.collision; col.enabled = true; col.type = ParticleSystemCollisionType.Planes;
            var plane = new GameObject("FallGround"); plane.transform.SetParent(go.transform, false); plane.transform.position = Vector3.up * 0.01f;
            col.AddPlane(plane.transform); col.dampen = 1f; col.bounce = 0f; col.lifetimeLoss = 0f;
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 0.4f), new Keyframe(0.05f, 1f), new Keyframe(0.9f, 1f), new Keyframe(1f, 0f)));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = LeafMesh(petals);
            r.sharedMaterial = ProtoMaterials.Solid(colour);
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        void Snowfall()
        {
            var go = new GameObject("Snowfall");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(0, 16f, 0);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false; main.prewarm = true; main.duration = 10f;
            main.startLifetime = 22f; main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.075f);
            main.startColor = new Color(1f, 1f, 1f, 0.95f);
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 14000;
            var em = ps.emission; em.rateOverTime = 620f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(56f, 0.5f, 56f);
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.05f, 0.35f); vel.y = new ParticleSystem.MinMaxCurve(-0.95f, -0.65f); vel.z = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.35f; noise.frequency = 0.3f; noise.scrollSpeed = 0.2f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = ProtoMaterials.SoftParticle(0.6f);
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
        }

        /// <summary>The fallen tree hit the ground (or the lake): willow → splash, rings, sound; others → a thud.</summary>
        public void OnTreeLanded(Vector3 at)
        {
            if (Map == TreeId.Willow && water != null)
            {
                Splash(at);
                Sfx.PlaySplash(at);
            }
            else Sfx.PlayThud(at);
        }

        void Splash(Vector3 at)
        {
            // rings spreading from where the crown and the trunk hit the water
            var trunkPoint = Vector3.Lerp(Vector3.zero, at, 0.55f);
            StartRing(new Vector2(at.x, at.z), 0f);
            StartRing(new Vector2(trunkPoint.x, trunkPoint.z), 0.15f);
            StartRing(new Vector2(at.x, at.z) * 1.15f, 0.35f);
            StartRing(new Vector2(trunkPoint.x, trunkPoint.z) * 0.85f, 0.5f);
            foreach (var p in new[] { at, trunkPoint, at * 0.8f, at * 1.2f })
            {
                var go = new GameObject("Splash"); go.transform.SetParent(transform, false);
                go.transform.position = new Vector3(p.x, WaterLevel + 0.05f, p.z);
                var ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = false; main.playOnAwake = false; main.duration = 0.4f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 10f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.6f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.88f, 0.95f, 1f, 0.9f), new Color(0.7f, 0.85f, 0.92f, 0.75f));
                main.gravityModifier = 1.1f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.stopAction = ParticleSystemStopAction.Destroy;
                var em = ps.emission; em.rateOverTime = 0; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 420), new ParticleSystem.Burst(0.15f, 220) });
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 26f; sh.radius = 2.2f; sh.rotation = new Vector3(-90, 0, 0);
                var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0.3f));
                var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = ProtoMaterials.SoftParticle(0.5f);
                ps.Play();
            }
        }

        void StartRing(Vector2 c, float delay)
        {
            int slot = 0;
            for (int i = 0; i < 4; i++) if (ringAge[i] < 0f && pendingDelay[i] <= 0f) { slot = i; break; }
            pendingDelay[slot] = Mathf.Max(0.0001f, delay);
            ringAge[slot] = -1f;
            rings[slot] = new Vector4(c.x, c.y, 0f, 0f);
        }

        readonly float[] pendingDelay = new float[4];

        void Update()
        {
            if (water != null)
            {
                for (int i = 0; i < 4; i++)
                {
                    if (pendingDelay[i] > 0f)
                    {
                        pendingDelay[i] -= Time.deltaTime;
                        if (pendingDelay[i] <= 0f) ringAge[i] = 0f;
                        continue;
                    }
                    if (ringAge[i] < 0f) continue;
                    ringAge[i] += Time.deltaTime;
                    float age = ringAge[i];
                    rings[i].z = 0.5f + age * 2.6f;
                    rings[i].w = Mathf.Clamp01(1.2f - age / 6f) * 1.3f;
                    if (age > 6f) { ringAge[i] = -1f; rings[i].w = 0f; }
                }
                water.SetVector("_Ring0", rings[0]); water.SetVector("_Ring1", rings[1]);
                water.SetVector("_Ring2", rings[2]); water.SetVector("_Ring3", rings[3]);
            }
            // the crown only sheds while the tree stands
            if (tree != null)
                foreach (var ps in crownFallSystems)
                {
                    if (ps == null) continue;
                    var em = ps.emission;
                    em.enabled = !tree.IsFalling && tree.Upper != null && tree.Upper.parent == tree.transform;
                }
        }

        // ───────────────────────── instanced drawing ─────────────────────────

        /// <summary>The location never moves: world matrices of every instance are computed once.</summary>
        void BakeInstances()
        {
            var parent = transform.localToWorldMatrix;
            foreach (var set in instanced)
            {
                set.drawn.Clear();
                foreach (var (mesh, local, _) in set.parts)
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
            var bounds = new Bounds(Vector3.zero, Vector3.one * 260f);
            foreach (var set in instanced)
            {
                for (int p = 0; p < set.parts.Count && p < set.drawn.Count; p++)
                {
                    var rp = new RenderParams(set.parts[p].mat)
                    {
                        receiveShadows = true, worldBounds = bounds,
                        shadowCastingMode = set.shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    };
                    foreach (var batch in set.drawn[p]) Graphics.RenderMeshInstanced(rp, set.parts[p].mesh, 0, batch);
                }
            }
        }
    }
}
