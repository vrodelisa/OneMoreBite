using System;
using System.Collections;
using OneMoreBite.Core;
using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Central tree. Stage 2: TEMPORARY birch built from procedural meshes and primitives.
    /// The lower trunk is two procedural pieces split at the notch height so that the upper part
    /// can fall while the stump with its light cut stays in place.
    /// </summary>
    public class TreeView : MonoBehaviour
    {
        public const int Segments = 64;

        public float TrunkRadius { get; private set; } = 0.34f;
        public float NotchY { get; private set; } = 0.5f;
        public float Height { get; private set; } = 10f;
        const float LowerTop = 1.15f;

        Transform upper;
        Mesh bottomMesh, topMesh;
        readonly float[] segDepth = new float[Segments];
        Func<float, float> radiusAtY;
        Func<float, float, Color> bark;
        public bool IsFalling { get; private set; }
        public Transform Upper => upper;

        public void Build(TreeId id)
        {
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
            Array.Clear(segDepth, 0, segDepth.Length);
            IsFalling = false;

            // Only the birch exists in stage 2; other species reuse it until stage 5.
            TrunkRadius = 0.34f; NotchY = 0.5f; Height = 10f;
            float r = TrunkRadius;
            radiusAtY = y => y <= LowerTop ? r : Mathf.Lerp(r, r * 0.42f, (y - LowerTop) / (Height - LowerTop));
            bark = TrunkMesh.BirchBark;

            bottomMesh = new Mesh { name = "TrunkBottom" };
            topMesh = new Mesh { name = "TrunkTop" };
            MakeMeshObject("TrunkBottom", transform, Vector3.zero, bottomMesh);

            upper = new GameObject("Upper").transform;
            upper.SetParent(transform, false);
            upper.localPosition = new Vector3(0, NotchY, 0);
            MakeMeshObject("TrunkTop", upper, Vector3.zero, topMesh);

            var upperTrunk = new Mesh { name = "TrunkUpper" };
            TrunkMesh.Build(upperTrunk, LowerTop, Height, 0.12f, radiusAtY, new float[Segments], -10f, bark, TrunkMesh.Cap.None, NotchY);
            MakeMeshObject("TrunkUpper", upper, Vector3.zero, upperTrunk);

            BuildBirchCrown(upper);
            RebuildLower();
        }

        void MakeMeshObject(string name, Transform parent, Vector3 pos, Mesh mesh)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = ProtoMaterials.VertexColored;
        }

        /// <summary>TEMPORARY crown: thin drooping branches with clusters of small leaf blobs.</summary>
        void BuildBirchCrown(Transform parent)
        {
            var rnd = new System.Random(1234);
            var leafA = new Color(0.47f, 0.70f, 0.25f);
            var leafB = new Color(0.36f, 0.60f, 0.20f);
            var branchCol = new Color(0.85f, 0.84f, 0.80f);
            float baseY = 4.2f - NotchY;
            for (int b = 0; b < 16; b++)
            {
                float h = baseY + b * 0.33f;
                float ang = b * 137.5f * Mathf.Deg2Rad;
                float len = Mathf.Lerp(2.0f, 0.8f, b / 15f);
                var dir = new Vector3(Mathf.Cos(ang), 0.75f, Mathf.Sin(ang)).normalized;
                float trunkR = radiusAtY(h + NotchY);
                var start = new Vector3(0, h, 0) + new Vector3(dir.x, 0, dir.z) * trunkR * 0.8f;
                var mid = start + dir * len * 0.5f;
                var br = ProtoMaterials.Prim(PrimitiveType.Cylinder, parent, mid, new Vector3(0.06f, len * 0.5f, 0.06f), branchCol, "Branch");
                br.transform.localRotation = Quaternion.FromToRotation(Vector3.up, dir);
                var tip = start + dir * len;
                for (int k = 0; k < 6; k++)
                {
                    var p = Vector3.Lerp(start + dir * len * 0.35f, tip, k / 5f) +
                            new Vector3((float)rnd.NextDouble() - 0.5f, (float)rnd.NextDouble() * 0.4f - 0.35f, (float)rnd.NextDouble() - 0.5f) * 0.7f;
                    float s = 0.55f + (float)rnd.NextDouble() * 0.45f;
                    ProtoMaterials.Prim(PrimitiveType.Sphere, parent, p, new Vector3(s, s * 0.8f, s), rnd.NextDouble() > 0.5 ? leafA : leafB, "Leaves");
                }
            }
            ProtoMaterials.Prim(PrimitiveType.Sphere, parent, new Vector3(0, Height - NotchY - 0.3f, 0), new Vector3(1.1f, 1.4f, 1.1f), leafA, "LeavesTop");
        }

        /// <summary>Recompute notch depths from the round state and rebuild the two lower meshes.</summary>
        public void UpdateDamage(RoundData d)
        {
            var sp = TreeCatalog.Get(d.tree);
            // early bites must already show light wood, later the notch deepens more slowly
            float frac = Mathf.Pow(Mathf.Clamp01(d.progress / (float)sp.FullAmount), 0.42f);
            var smoothed = new float[Segments];
            float max = 0f;
            const float sigma = 16f;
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
                    s += w * Mathf.Exp(-0.5f * diff * diff);
                }
                smoothed[i] = s;
                if (s > max) max = s;
            }
            for (int i = 0; i < Segments; i++)
                segDepth[i] = max <= 0f ? 0f : TrunkRadius * 0.82f * frac * Mathf.Pow(smoothed[i] / max, 0.6f);
            RebuildLower();
        }

        void RebuildLower()
        {
            TrunkMesh.Build(bottomMesh, 0f, NotchY, 0.03f, radiusAtY, segDepth, NotchY, bark, TrunkMesh.Cap.AtTop, 0f);
            TrunkMesh.Build(topMesh, NotchY, LowerTop, 0.03f, radiusAtY, segDepth, NotchY, bark, TrunkMesh.Cap.AtBottom, NotchY);
        }

        /// <summary>Distance from the trunk axis to its surface at a side angle and height (smaller inside the notch).</summary>
        public float SurfaceRadius(float angleDeg, float y)
        {
            int seg = Mathf.RoundToInt(angleDeg / 360f * Segments) % Segments;
            if (seg < 0) seg += Segments;
            return TrunkRadius - TrunkMesh.NotchProfile(y, NotchY, segDepth[seg]);
        }

        /// <summary>World point on the trunk surface at a side angle (for chips / effects).</summary>
        public Vector3 SurfacePoint(float angleDeg, float y)
        {
            float a = angleDeg * Mathf.Deg2Rad;
            int seg = Mathf.RoundToInt(angleDeg / 360f * Segments) % Segments;
            if (seg < 0) seg += Segments;
            float r = TrunkRadius - TrunkMesh.NotchProfile(y, NotchY, segDepth[seg]);
            return transform.position + new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
        }

        /// <summary>Fall away from the beaver: short creak, accelerating fall, small bounce.</summary>
        public IEnumerator FallRoutine(float fallAngleDeg, Action onGroundHit)
        {
            IsFalling = true;
            float a = fallAngleDeg * Mathf.Deg2Rad;
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var axis = Vector3.Cross(Vector3.up, dir).normalized;
            float target = 90f + Mathf.Asin(Mathf.Clamp01(NotchY / Height)) * Mathf.Rad2Deg;

            // creak / wobble
            for (float t = 0; t < 0.7f; t += Time.deltaTime)
            {
                float w = Mathf.Sin(t * 40f) * 0.8f * (1f - t / 0.7f) + t * 2.5f;
                upper.localRotation = Rotation(axis, dir, w);
                yield return null;
            }
            float start = 1.75f;
            const float dur = 2.4f;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                float k = t / dur;
                upper.localRotation = Rotation(axis, dir, Mathf.Lerp(start, target, k * k * k));
                yield return null;
            }
            upper.localRotation = Rotation(axis, dir, target);
            onGroundHit?.Invoke();
            // small bounce
            for (float t = 0; t < 0.5f; t += Time.deltaTime)
            {
                float bounce = Mathf.Sin(t / 0.5f * Mathf.PI) * 3.5f * (1f - t / 0.5f);
                upper.localRotation = Rotation(axis, dir, target - bounce);
                yield return null;
            }
            upper.localRotation = Rotation(axis, dir, target);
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
