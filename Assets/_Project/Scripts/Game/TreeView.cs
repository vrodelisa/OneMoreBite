using System;
using System.Collections;
using OneMoreBite.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Central tree. The lower trunk (ground → <see cref="TreeLook.LowerTop"/>) is built here: a straight trunk the
    /// beaver can walk around, split at <see cref="NotchY"/> so the upper part can fall while the stump stays,
    /// with the bite notch cut where the beaver chews. Above it sits Lisa's Meshy model (birch: procedural bark
    /// + clay crown). The lower trunk of the Meshy trees wears bark baked from the model's own trunk.
    /// The stump part has a real collider: the beaver stands on the notch floor of thick trees.
    /// </summary>
    public class TreeView : MonoBehaviour
    {
        public const int Segments = 192;   // around the trunk: a first bite mark is several segments wide even on the baobab

        public TreeId Id { get; private set; }
        public TreeLook Look { get; private set; }
        public float TrunkRadius { get; private set; } = 0.34f;
        public float NotchY { get; private set; } = 0.5f;
        public float Height { get; private set; } = 10f;
        public float LowerTop { get; private set; } = 1.15f;
        public NotchShape Shape { get; private set; } = new NotchShape();
        public bool Ledge => Shape.Ledge;
        public float FloorY => Shape.FloorY;
        /// <summary>Collider of the stump part (ground → NotchY), rebuilt with every bite / heal.</summary>
        public MeshCollider StumpCollider { get; private set; }

        Transform upper, hinge;
        Mesh bottomMesh, topMesh;
        readonly float[] segDepth = new float[Segments];
        float deepest;
        Func<float, float> radiusAtY;
        Func<float, float, Color> bark;
        public bool IsFalling { get; private set; }
        public Transform Upper => upper;
        /// <summary>Half the width of the crown (for the resting angle after the fall).</summary>
        float crownHalfWidth = 3f;

        public void Build(TreeId id)
        {
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
            Array.Clear(segDepth, 0, segDepth.Length);
            deepest = 0f;
            IsFalling = false;
            transform.rotation = Quaternion.identity;

            Id = id;
            Look = TreeLook.Get(id);
            TrunkRadius = Look.TrunkRadius; NotchY = Look.NotchY; Height = Look.Height; LowerTop = Look.LowerTop;
            Shape = new NotchShape { Ledge = Look.Ledge, FloorY = Look.FloorY, BowlK = id == TreeId.Maple ? 0.8f : 1.0f };
            float r = TrunkRadius;
            bool birch = Look.Folder == null;
            if (birch)
            {
                float lt = LowerTop, h = Height;
                radiusAtY = y => y <= lt ? r : Mathf.Lerp(r, r * 0.42f, (y - lt) / (h - lt));
                bark = TrunkMesh.BirchBark;
            }
            else
            {
                // straight trunk, a hint of root flare in the last few centimetres (the beaver still reaches it)
                // above the top it tucks a few centimetres into Lisa's model, closing the slivers between the
                // round lower trunk and the model's (decimated) bottom ring
                float lt = LowerTop;
                radiusAtY = y => y > lt ? r * 0.995f : y >= 0.12f ? r : r * (1f + 0.05f * Sq(1f - y / 0.12f));
                bark = (a, y) => Color.white;
            }

            bottomMesh = new Mesh { name = "TrunkBottom" };
            topMesh = new Mesh { name = "TrunkTop" };
            var bottom = MakeMeshObject("TrunkBottom", transform, bottomMesh, 0f);
            StumpCollider = bottom.AddComponent<MeshCollider>();

            upper = new GameObject("Upper").transform;
            upper.SetParent(transform, false);
            upper.localPosition = new Vector3(0, NotchY, 0);
            MakeMeshObject("TrunkTop", upper, topMesh, NotchY);

            if (birch)
            {
                var upperTrunk = new Mesh { name = "TrunkUpper" };
                TrunkMesh.Build(upperTrunk, LowerTop, Height, 0.12f, radiusAtY, new float[Segments], -10f, bark, TrunkMesh.Cap.None, NotchY);
                MakeMeshObject("TrunkUpper", upper, upperTrunk, NotchY);
                BuildBirchCrown(upper);
                crownHalfWidth = 2.6f;
            }
            else BuildModelCrown(upper);
            RebuildLower();
        }

        static float Sq(float x) => x * x;

        static Material birchTrunkMat;
        static readonly System.Collections.Generic.Dictionary<TreeId, Material> trunkMats = new System.Collections.Generic.Dictionary<TreeId, Material>();
        static readonly System.Collections.Generic.Dictionary<TreeId, Material> crownMats = new System.Collections.Generic.Dictionary<TreeId, Material>();

        Material TrunkMaterial()
        {
            var sh = Shader.Find("OneMoreBite/Trunk");
            if (Look.Folder == null)
            {
                if (birchTrunkMat == null) birchTrunkMat = sh != null ? new Material(sh) { name = "BirchTrunk" } : ProtoMaterials.VertexColored;
                return birchTrunkMat;
            }
            if (trunkMats.TryGetValue(Id, out var m) && m != null) return m;
            m = new Material(sh) { name = Look.Folder + "Trunk" };
            var albedo = Resources.Load<Texture2D>("Trees/" + Look.Folder + "/bark_albedo");
            var normal = Resources.Load<Texture2D>("Trees/" + Look.Folder + "/bark_normal");
            if (albedo == null) Debug.LogError("[OMB] missing bark for " + Look.Folder);
            m.SetTexture("_BarkMap", albedo);
            if (normal != null) m.SetTexture("_BarkNormal", normal);
            m.SetFloat("_BarkTop", LowerTop);
            m.SetFloat("_BarkBand", Look.BarkBand);
            m.SetFloat("_BarkFlipU", 1f);
            m.SetVector("_BarkDetail", Look.BarkDetail);                 // the FBX axis conversion mirrors the strip around the trunk
            m.EnableKeyword("_BARK_TEXTURE");
            trunkMats[Id] = m;
            return m;
        }

        /// <param name="yOffset">Height of this mesh's pivot above the ground, so the bark is continuous.</param>
        GameObject MakeMeshObject(string name, Transform parent, Mesh mesh, float yOffset)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = TrunkMaterial();
            var mpb = new MaterialPropertyBlock(); mpb.SetFloat("_YOffset", yOffset); mr.SetPropertyBlock(mpb);
            return go;
        }

        static Material crownMat;

        /// <summary>Crown of the birch: Lisa-style clay leaves from Art/Source/Glade (birch_main_crown), with wind.</summary>
        void BuildBirchCrown(Transform parent)
        {
            var prefab = Resources.Load<GameObject>("Glade/birch_main_crown");
            if (prefab == null) { Debug.LogWarning("[OMB] Glade/birch_main_crown missing"); return; }
            var go = Instantiate(prefab, parent, false);
            go.name = "Crown";
            go.transform.localPosition = new Vector3(0, -NotchY, 0);   // the crown model is measured from the ground
            if (crownMat == null) crownMat = new Material(Shader.Find("OneMoreBite/Foliage")) { name = "BirchCrown" };
            crownMat.SetFloat("_Wind", 0.4f);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = crownMat;
        }

        /// <summary>Lisa's Meshy tree above the lower trunk (Resources/Trees/&lt;Folder&gt;/crown.fbx).</summary>
        void BuildModelCrown(Transform parent)
        {
            var prefab = Resources.Load<GameObject>("Trees/" + Look.Folder + "/crown");
            if (prefab == null) { Debug.LogError("[OMB] Trees/" + Look.Folder + "/crown missing"); return; }
            var go = Instantiate(prefab, parent, false);
            go.name = "Crown";
            go.transform.localPosition = new Vector3(0, -NotchY, 0);   // the model is measured from the ground
            var mat = CrownMaterial(Id, Look);
            var b = new Bounds(); bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.On;
                if (any) b.Encapsulate(r.bounds); else { b = r.bounds; any = true; }
            }
            crownHalfWidth = any ? Mathf.Max(b.extents.x, b.extents.z) : 3f;
            MeasureModelTrunk(go);
        }

        /// <summary>Per 0.25 m of height: how far the model's trunk / thick branches (low wind weight) reach from the
        /// axis — the camera keeps outside it (the model is a shell: inside it the tree would look hollow).</summary>
        readonly float[] trunkReach = new float[80];

        void MeasureModelTrunk(GameObject crown)
        {
            Array.Clear(trunkReach, 0, trunkReach.Length);
            var mf = crown.GetComponentInChildren<MeshFilter>();
            if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;
            var v = mf.sharedMesh.vertices; var c = mf.sharedMesh.colors;
            var m = transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            for (int i = 0; i < v.Length; i++)
            {
                if (c.Length == v.Length && c[i].a > 0.12f) continue;           // leaves and twigs may be passed through
                var p = m.MultiplyPoint3x4(v[i]);
                int k = Mathf.FloorToInt(p.y / 0.25f);
                if (k < 0 || k >= trunkReach.Length) continue;
                float r = new Vector2(p.x, p.z).magnitude;
                if (r < TrunkRadius * 3.5f && r > trunkReach[k]) trunkReach[k] = r;
            }
        }

        /// <summary>Radius around the axis the camera must stay outside at height y (lower trunk or the model).</summary>
        public float SolidRadiusAt(float y)
        {
            float r = TrunkRadius;
            int k = Mathf.FloorToInt(y / 0.25f);
            for (int j = k - 1; j <= k + 1; j++)
                if (j >= 0 && j < trunkReach.Length) r = Mathf.Max(r, trunkReach[j]);
            return r;
        }

        public static Material CrownMaterial(TreeId id, TreeLook look)
        {
            if (crownMats.TryGetValue(id, out var m) && m != null) return m;
            m = new Material(Shader.Find("OneMoreBite/TreeLit")) { name = look.Folder + "Crown" };
            m.SetTexture("_BaseMap", Resources.Load<Texture2D>("Trees/" + look.Folder + "/crown_albedo"));
            var n = Resources.Load<Texture2D>("Trees/" + look.Folder + "/crown_normal");
            if (n != null) m.SetTexture("_NormalMap", n);
            m.SetFloat("_Wind", look.Wind);
            m.SetFloat("_FocusFade", 1f);      // the central tree's leaves make way for the beaver (camera → beaver line)
            m.SetVector("_BarkDetail", look.BarkDetail);
            m.SetTexture("_BarkMap", Resources.Load<Texture2D>("Trees/" + look.Folder + "/bark_albedo"));
            m.SetFloat("_BarkTop", look.LowerTop);
            m.SetFloat("_BarkBand", look.BarkBand);
            m.SetFloat("_JoinBlend", 1f);
            m.SetVector("_JoinU", new Vector4(-1f, 0.5f, 0f, 0f));       // the import mirrors the model and turns it half round
            crownMats[id] = m;
            return m;
        }

        /// <summary>Recompute notch depths from the round state and rebuild the two lower meshes.
        /// The mark is as wide as it is deep (about 3.5 cm either side after the first bite, at most ~0.3 m),
        /// so it grows from a small chip at the beaver's mouth whatever the trunk's thickness.</summary>
        public void UpdateDamage(RoundData d)
        {
            var sp = TreeCatalog.Get(d.tree);
            // early bites must already show light wood, later the notch deepens more slowly
            float frac = Mathf.Pow(Mathf.Clamp01(d.progress / (float)sp.FullAmount), 0.42f);
            float dmax = TrunkRadius * 0.82f * frac;
            float sigmaM = Mathf.Clamp(0.035f + 0.6f * dmax, 0.035f, 0.32f);
            float sigma = Mathf.Max(sigmaM / TrunkRadius * Mathf.Rad2Deg, 1.4f * 360f / Segments);
            var smoothed = new float[Segments];
            float max = 0f;
            for (int i = 0; i < Segments; i++)
            {
                float a = i * 360f / Segments;
                float s = 0f;
                for (int b = 0; b < RoundData.SideBins; b++)
                {
                    float w = d.sideDamage[b];
                    if (w <= 0f) continue;
                    float centre = (b + 0.5f) * 360f / RoundData.SideBins;
                    float diff = Mathf.DeltaAngle(a, centre) / sigma;
                    if (diff > 4f || diff < -4f) continue;
                    s += w * Mathf.Exp(-0.5f * diff * diff);
                }
                smoothed[i] = s;
                if (s > max) max = s;
            }
            for (int i = 0; i < Segments; i++)
            {
                float k = max <= 0f ? 0f : smoothed[i] / max;
                // ragged outline around the trunk (fixed per tree, so it does not flicker as the notch grows)
                float rag = 0.82f + 0.36f * Mathf.PerlinNoise(i * 0.45f, 7.1f);
                segDepth[i] = dmax * Mathf.Clamp01(k * rag) * Mathf.Clamp01(k * 4f);
            }
            deepest = 0f;
            foreach (var dd in segDepth) if (dd > deepest) deepest = dd;
            RebuildLower();
        }

        void RebuildLower()
        {
            // the stump reaches 1.2 cm up into the upper part: no hairline crack along the break line while standing
            TrunkMesh.Build(bottomMesh, 0f, NotchY + 0.012f, 0.015f, radiusAtY, segDepth, NotchY, bark, TrunkMesh.Cap.AtTop, 0f, Shape);
            float top = Look != null && Look.Folder != null ? LowerTop + 0.08f : LowerTop;
            TrunkMesh.Build(topMesh, NotchY, top, 0.015f, radiusAtY, segDepth, NotchY, bark, TrunkMesh.Cap.AtBottom, NotchY, Shape);
            if (StumpCollider != null)
            {
                StumpCollider.sharedMesh = null;       // re-cook with the new notch
                StumpCollider.sharedMesh = bottomMesh;
            }
        }

        /// <summary>Notch depth at a side angle (interpolated between the mesh segments).</summary>
        public float DepthAt(float angleDeg)
        {
            float f = Mathf.Repeat(angleDeg, 360f) / 360f * Segments;
            int i0 = Mathf.FloorToInt(f) % Segments, i1 = (i0 + 1) % Segments;
            return Mathf.Lerp(segDepth[i0], segDepth[i1], f - Mathf.Floor(f));
        }

        /// <summary>Distance from the trunk axis to its surface at a side angle and height (smaller inside the notch).</summary>
        public float SurfaceRadius(float angleDeg, float y)
        {
            float baseR = radiusAtY != null ? radiusAtY(Mathf.Max(0f, y)) : TrunkRadius;
            return baseR - Shape.Cut(y, DepthAt(angleDeg), NotchY, Mathf.Repeat(angleDeg, 360f) * Mathf.Deg2Rad, deepest);
        }

        /// <summary>World point on the trunk surface at a side angle (for chips / effects).</summary>
        public Vector3 SurfacePoint(float angleDeg, float y)
        {
            float a = angleDeg * Mathf.Deg2Rad;
            float r = SurfaceRadius(angleDeg, y);
            return transform.position + new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
        }

        /// <summary>Fired when the falling tree hits the ground (world position of the crown's impact).</summary>
        public event Action<Vector3> Landed;

        /// <summary>Fall away from the beaver: short creak, accelerating fall around the hinge, a small bounce.
        /// Big trees fall slower; a wide crown props the trunk up a little when it lands.</summary>
        public IEnumerator FallRoutine(float fallAngleDeg, Action onGroundHit)
        {
            IsFalling = true;
            float a = fallAngleDeg * Mathf.Deg2Rad;
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var axis = Vector3.Cross(Vector3.up, dir).normalized;
            // hinge on the side the tree falls to, at the break height (the trunk tips over its own edge)
            hinge = new GameObject("Hinge").transform;
            hinge.SetParent(transform, false);
            hinge.localPosition = dir * TrunkRadius * 0.8f + Vector3.up * NotchY;
            upper.SetParent(hinge, true);
            float rest = Mathf.Atan2(crownHalfWidth * 0.45f, Height * 0.62f) * Mathf.Rad2Deg;
            float target = 90f + Mathf.Asin(Mathf.Clamp01(NotchY / Height)) * Mathf.Rad2Deg - (Look != null && Look.Folder != null ? rest : 0f);
            float slow = Mathf.Sqrt(Height / 10f);

            // creak / wobble
            float creak = 0.7f * slow;
            for (float t = 0; t < creak; t += Time.deltaTime)
            {
                float w = Mathf.Sin(t * 40f) * 0.8f * (1f - t / creak) + t / slow * 2.5f;
                hinge.localRotation = Rotation(axis, dir, w);
                yield return null;
            }
            float start = 1.75f;
            float dur = 2.4f * slow;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                float k = t / dur;
                hinge.localRotation = Rotation(axis, dir, Mathf.Lerp(start, target, k * k * k));
                yield return null;
            }
            hinge.localRotation = Rotation(axis, dir, target);
            onGroundHit?.Invoke();
            Landed?.Invoke(transform.position + dir * Height * 0.62f);
            // small bounce
            for (float t = 0; t < 0.5f; t += Time.deltaTime)
            {
                float bounce = Mathf.Sin(t / 0.5f * Mathf.PI) * 3.5f * (1f - t / 0.5f);
                hinge.localRotation = Rotation(axis, dir, target - bounce);
                yield return null;
            }
            hinge.localRotation = Rotation(axis, dir, target);
            IsFalling = false;
        }

        /// <summary>Rotation that tips the tree's up axis toward <paramref name="dir"/> by <paramref name="deg"/>.</summary>
        static Quaternion Rotation(Vector3 axis, Vector3 dir, float deg)
        {
            // Pick the sign that tips the top toward dir (independent of handedness conventions).
            float sign = Vector3.Dot(Quaternion.AngleAxis(10f, axis) * Vector3.up, dir) > 0f ? 1f : -1f;
            return Quaternion.AngleAxis(sign * deg, axis);
        }
    }
}
