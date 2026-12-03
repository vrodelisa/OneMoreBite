using System;
using System.Collections.Generic;
using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Procedural trunk section with local bite notches. A notch is a smooth bowl around the bite
    /// height; its depth varies per side of the trunk. Where the bark is chewed through the vertex
    /// colour switches to light cream wood (concept: "Светлая древесина в местах укусов").
    /// </summary>
    public static class TrunkMesh
    {
        public enum Cap { None, AtTop, AtBottom }

        public static readonly Color WoodLight = new Color(0.95f, 0.86f, 0.68f);
        public static readonly Color WoodDeep = new Color(0.90f, 0.78f, 0.58f);

        /// <summary>Notch radius reduction at height <paramref name="y"/> for a side whose max depth is <paramref name="d"/>
        /// (birch-style bowl around <paramref name="notchY"/>).</summary>
        public static float NotchProfile(float y, float notchY, float d) => Bowl.Cut(y, d, notchY);

        static readonly NotchShape Bowl = new NotchShape();

        /// <param name="segDepth">Notch depth in metres per radial segment (length = segments).</param>
        public static void Build(Mesh mesh, float y0, float y1, float ringStep, Func<float, float> radiusAtY,
            float[] segDepth, float notchY, Func<float, float, Color> barkColor, Cap cap, float yOrigin)
            => Build(mesh, y0, y1, ringStep, radiusAtY, segDepth, notchY, barkColor, cap, yOrigin, Bowl);

        /// <param name="segDepth">Notch depth in metres per radial segment (length = segments).</param>
        /// <param name="yOrigin">Subtracted from all Y so the mesh can live under a pivot.</param>
        public static void Build(Mesh mesh, float y0, float y1, float ringStep, Func<float, float> radiusAtY,
            float[] segDepth, float notchY, Func<float, float, Color> barkColor, Cap cap, float yOrigin, NotchShape shape)
        {
            int segs = segDepth.Length;
            // ring heights: even steps plus the shape's sharp edges (the ledge floor must be flat, not a ramp)
            var heights = new List<float>();
            int n0 = Mathf.Max(1, Mathf.CeilToInt((y1 - y0) / ringStep));
            for (int j = 0; j <= n0; j++) heights.Add(Mathf.Lerp(y0, y1, j / (float)n0));
            foreach (var e in shape.Edges())
                if (e > y0 + 0.0005f && e < y1 - 0.0005f) heights.Add(e);
            heights.Sort();
            for (int j = heights.Count - 1; j > 0; j--) if (heights[j] - heights[j - 1] < 0.0004f) heights.RemoveAt(j);
            int rings = heights.Count;
            float dTop = 0f;
            foreach (var dd in segDepth) if (dd > dTop) dTop = dd;
            var verts = new List<Vector3>((segs + 1) * rings + segs * 2 + 1);
            var cols = new List<Color>(verts.Capacity);
            var tris = new List<int>(segs * rings * 6 + segs * 6);

            for (int j = 0; j < rings; j++)
            {
                float y = heights[j];
                float baseR = radiusAtY(y);
                for (int i = 0; i <= segs; i++)
                {
                    int si = i % segs;
                    float a = si / (float)segs * Mathf.PI * 2f;
                    float cut = shape.Cut(y, segDepth[si], notchY, a, dTop);
                    float r = Mathf.Max(0.015f, baseR - cut);
                    verts.Add(new Vector3(Mathf.Cos(a) * r, y - yOrigin, Mathf.Sin(a) * r));
                    // colour looks 1.5 mm higher: the ring just under the ledge floor is wood, so the floor is all light wood
                    float cutC = shape.Ledge ? shape.Cut(y + 0.0015f, segDepth[si], notchY, a, dTop) : cut;
                    cols.Add(SurfaceColor(barkColor(a, y), cutC, y));
                }
            }
            int row = segs + 1;
            for (int j = 0; j < rings - 1; j++)
                for (int i = 0; i < segs; i++)
                {
                    int a = j * row + i, b = a + 1, c = a + row, d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }

            int sideVertCount = verts.Count;
            if (cap != Cap.None)
            {
                float y = cap == Cap.AtTop ? y1 : y0;
                int centre = verts.Count;
                verts.Add(new Vector3(0, y - yOrigin, 0));
                var cw = WoodLight * 1.03f; cw.a = 0f; cols.Add(cw);
                float baseR = radiusAtY(y);
                int ringStart = verts.Count;
                for (int i = 0; i < segs; i++)
                {
                    float a = i / (float)segs * Mathf.PI * 2f;
                    float r = Mathf.Max(0.015f, baseR - shape.Cut(y, segDepth[i], notchY, a, dTop));
                    verts.Add(new Vector3(Mathf.Cos(a) * r * 0.9f, y - yOrigin, Mathf.Sin(a) * r * 0.9f));
                    var wd = WoodDeep; wd.a = 0f; cols.Add(wd);
                    verts.Add(new Vector3(Mathf.Cos(a) * r, y - yOrigin, Mathf.Sin(a) * r));
                    var we = Color.Lerp(WoodDeep, new Color(0.55f, 0.42f, 0.3f), 0.35f); we.a = 0f; cols.Add(we);
                }
                for (int i = 0; i < segs; i++)
                {
                    int inner = ringStart + i * 2, outer = inner + 1;
                    int inner2 = ringStart + ((i + 1) % segs) * 2, outer2 = inner2 + 1;
                    if (cap == Cap.AtTop)
                    {
                        tris.Add(centre); tris.Add(inner2); tris.Add(inner);
                        tris.Add(inner); tris.Add(inner2); tris.Add(outer2);
                        tris.Add(inner); tris.Add(outer2); tris.Add(outer);
                    }
                    else
                    {
                        tris.Add(centre); tris.Add(inner); tris.Add(inner2);
                        tris.Add(inner); tris.Add(outer2); tris.Add(inner2);
                        tris.Add(inner); tris.Add(outer); tris.Add(outer2);
                    }
                }
            }

            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();

            // Weld seam normals (first and last column share positions) and make cap normals flat.
            var normals = new List<Vector3>(); mesh.GetNormals(normals);
            for (int j = 0; j < rings; j++)
            {
                int a = j * row, b = a + segs;
                var n = (normals[a] + normals[b]).normalized;
                normals[a] = n; normals[b] = n;
            }
            var up = cap == Cap.AtTop ? Vector3.up : Vector3.down;
            for (int k = sideVertCount; k < normals.Count; k++) normals[k] = up;
            mesh.SetNormals(normals);
            mesh.RecalculateBounds();
        }

        /// <summary>RGB = fresh wood colour where the bark is chewed through (bark colour elsewhere, as a fallback);
        /// A = how much bark is left (1 = intact bark, drawn crisply per pixel by OMB_Trunk; 0 = bare wood).</summary>
        static Color SurfaceColor(Color bark, float cut, float y)
        {
            // a soft ramp over ~2 cm of depth: the shader cuts it sharp per pixel at 0.5, so the edge of the
            // notch is a clean line instead of following the mesh's vertices (no saw-teeth)
            float wood = Mathf.Clamp01((cut - 0.002f) / 0.02f);
            if (wood <= 0f) { bark.a = 1f; return bark; }
            // fibres: subtle vertical streaks of slightly darker cream
            float fibre = 0.5f + 0.5f * Mathf.Sin(y * 90f);
            var w = Color.Lerp(WoodLight, WoodDeep, Mathf.Clamp01(cut * 6f) * 0.6f + fibre * 0.12f);
            var c = Color.Lerp(bark, w, wood);
            c.a = 1f - wood;
            return c;
        }

        /// <summary>Birch bark (TEMPORARY procedural pattern): white with dark horizontal lenticels, darker base.</summary>
        public static Color BirchBark(float angle, float y)
        {
            var white = new Color(0.93f, 0.92f, 0.88f);
            var dark = new Color(0.13f, 0.12f, 0.11f);
            float n = Mathf.PerlinNoise(angle * 2.2f + 3.1f, y * 9f);
            float dash = Mathf.PerlinNoise(angle * 5f + 17f, y * 22f);
            var c = white;
            if (dash > 0.72f) c = Color.Lerp(white, dark, Mathf.Clamp01((dash - 0.72f) * 9f));
            c = Color.Lerp(c, c * 0.88f, n * 0.5f);
            float baseDark = Mathf.Clamp01(1f - y / 0.35f) * 0.55f;
            return Color.Lerp(c, new Color(0.36f, 0.33f, 0.29f), baseDark);
        }
    }

    /// <summary>
    /// Shape of the bite notch over the height, for a side chewed <c>d</c> metres deep at angle <c>a</c> (radians).
    /// It starts as a small gnawed mark round the beaver's mouth (<see cref="BiteY"/>) and grows taller with depth;
    /// its rim is ragged (noise along the edge) and scored by tooth marks, like chewed wood.
    /// Ledge (thick trees): once the notch is really deep, its lower part flattens into a floor at
    /// <see cref="FloorY"/> — the surviving lower trunk the beaver jumps on — with the cut going straight in above it.
    /// </summary>
    public sealed class NotchShape
    {
        public bool Ledge;
        public float FloorY = 0.24f;
        /// <summary>Height of the beaver's mouth when it bites from the ground: the centre of a fresh mark.</summary>
        public float BiteY = 0.48f;
        /// <summary>Half height of the mark = (0.05 + BowlK × depth) × ragged edge.</summary>
        public float BowlK = 1.1f;

        static float Ragged(float a, float y, float seed) =>
            1f + 0.38f * (Mathf.PerlinNoise(a * 2.6f + seed, y * 4.5f + 1.7f) - 0.5f) + 0.16f * (Mathf.PerlinNoise(a * 9f + seed, y * 15f) - 0.5f);

        /// <param name="d">depth on this side</param>
        /// <param name="dTop">deepest point of the whole notch: sets its height, so the outline is a rounded oval
        /// (narrow sides are as tall as the middle) instead of narrowing to a point at the top</param>
        public float Cut(float y, float d, float notchY, float a = 0f, float dTop = -1f)
        {
            if (d <= 0f) return 0f;
            if (dTop < d) dTop = d;
            float centre = Ledge ? BiteY : notchY;
            // gnawed mark: a rounded hollow whose rim wanders
            float half = (0.05f + BowlK * 0.8f * dTop) * Ragged(a, dTop * 3f, 3.1f) * (y > centre ? 1.1f : 0.95f);
            float t = Mathf.Abs(y - centre) / half;
            float cut = 0f;
            if (t < 1f)
            {
                float p = 1f - t;
                cut = d * p * (2f - p);
            }
            if (Ledge && y >= FloorY)
            {
                // deep enough: the lower half becomes the flat floor, the cut goes straight in above it
                float s = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.10f, 0.34f, dTop));
                if (s > 0f)
                {
                    // an arch: highest in the middle of the notch, lower towards its sides
                    float arch = 0.5f + 0.5f * Mathf.Sqrt(Mathf.Clamp01(d / dTop));
                    float top = FloorY + (WallTop(dTop) - FloorY) * arch * Ragged(a, 7.3f, 11.7f);
                    float box;
                    if (y <= top) box = d;
                    else
                    {
                        float roof = (0.12f + 0.55f * dTop) * Ragged(a, 2.1f, 5.5f);
                        float k = (y - top) / roof;
                        float q = Mathf.Max(0f, 1f - k);
                        box = d * q * q * (3f - 2f * q);
                    }
                    cut = Mathf.Max(cut, box * s);
                }
            }
            if (cut <= 0f) return 0f;
            // tooth marks: fine grooves across the chewed surface
            float tooth = Mathf.Pow(Mathf.Abs(Mathf.Sin(y * 120f + a * 11f + Mathf.PerlinNoise(a * 5f, y * 3f) * 4f)), 6f);
            return cut * (1f - 0.1f * tooth * Mathf.Clamp01(cut / 0.03f));
        }

        /// <summary>Top of the straight wall above the floor (room for the beaver standing on the floor).</summary>
        public float WallTop(float d) => FloorY + Mathf.Lerp(0.30f, 0.88f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.45f, d)));

        /// <summary>Heights where the surface has a sharp edge (extra mesh rings there).</summary>
        public IEnumerable<float> Edges()
        {
            if (!Ledge) yield break;
            yield return FloorY - 0.003f;
            yield return FloorY - 0.001f;
            yield return FloorY;
            yield return FloorY + 0.004f;
        }
    }
}
