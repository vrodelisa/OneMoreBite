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

        /// <summary>Notch radius reduction at height <paramref name="y"/> for a side whose max depth is <paramref name="d"/>.</summary>
        public static float NotchProfile(float y, float notchY, float d)
        {
            if (d <= 0f) return 0f;
            float halfHeight = 0.10f + 1.0f * d;           // deeper notches are taller, like real beaver cuts
            float t = Mathf.Abs(y - notchY) / halfHeight;
            if (t >= 1f) return 0f;
            float p = 1f - t;
            p = p * (2f - p);                               // rounded bowl
            return d * p;
        }

        /// <param name="segDepth">Notch depth in metres per radial segment (length = segments).</param>
        /// <param name="yOrigin">Subtracted from all Y so the mesh can live under a pivot.</param>
        public static void Build(Mesh mesh, float y0, float y1, float ringStep, Func<float, float> radiusAtY,
            float[] segDepth, float notchY, Func<float, float, Color> barkColor, Cap cap, float yOrigin)
        {
            int segs = segDepth.Length;
            int rings = Mathf.Max(2, Mathf.CeilToInt((y1 - y0) / ringStep) + 1);
            var verts = new List<Vector3>((segs + 1) * rings + segs * 2 + 1);
            var cols = new List<Color>(verts.Capacity);
            var tris = new List<int>(segs * rings * 6 + segs * 6);

            for (int j = 0; j < rings; j++)
            {
                float y = Mathf.Lerp(y0, y1, j / (float)(rings - 1));
                float baseR = radiusAtY(y);
                for (int i = 0; i <= segs; i++)
                {
                    int si = i % segs;
                    float a = si / (float)segs * Mathf.PI * 2f;
                    float cut = NotchProfile(y, notchY, segDepth[si]);
                    float r = Mathf.Max(0.015f, baseR - cut);
                    verts.Add(new Vector3(Mathf.Cos(a) * r, y - yOrigin, Mathf.Sin(a) * r));
                    cols.Add(SurfaceColor(barkColor(a, y), cut, y));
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
                    float r = Mathf.Max(0.015f, baseR - NotchProfile(y, notchY, segDepth[i]));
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
            float wood = Mathf.Clamp01((cut - 0.001f) / 0.004f);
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
}
