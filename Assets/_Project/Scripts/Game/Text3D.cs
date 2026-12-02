using System.Collections.Generic;
using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Text as a 3D mesh fixed on a model (menu sign and buttons): it moves with the model as one piece.
    /// Same font rule as «Снежный двор» (MixedText): Latin, digits, punctuation → Lilita One, Cyrillic →
    /// Rounded M+ 1c Black, the same pixel size for both. All glyphs sit on one common baseline with float
    /// positions (no per-letter pixel rounding, so letters never jump in height). The mesh is centred on the
    /// middle of the capital letters, so scaling it grows the text from its own centre.
    /// </summary>
    public static class Text3D
    {
        const int Px = 96;                  // glyph size requested from the dynamic fonts
        static bool rebuilt;
        static bool hooked;

        /// <summary>True once after any font texture was rebuilt (UVs of existing labels are then stale).</summary>
        public static bool ConsumeRebuilt() { bool r = rebuilt; rebuilt = false; return r; }

        static void Hook()
        {
            if (hooked) return;
            hooked = true;
            Font.textureRebuilt += f => rebuilt = true;
        }

        static Font FontFor(char c) => c >= 'Ѐ' && c <= 'ԯ' ? MixedText.Cyrillic : MixedText.Latin;

        public static void Request(string text)
        {
            MixedText.Load();
            if (MixedText.Latin != null) MixedText.Latin.RequestCharactersInTexture(text, Px);
            if (MixedText.Cyrillic != null) MixedText.Cyrillic.RequestCharactersInTexture(text, Px);
        }

        /// <summary>Width of the text in world units for a capital height of 1.</summary>
        public static float Width(string text)
        {
            Request(text);
            float cap = CapPx(), x = 0;
            foreach (char c in text)
            {
                var f = FontFor(c);
                if (f != null && f.GetCharacterInfo(c, out var ci, Px)) x += ci.advance;
            }
            return x / cap;
        }

        static float CapPx()
        {
            var f = MixedText.Latin;
            if (f != null && f.GetCharacterInfo('H', out var ci, Px) && ci.maxY > 0) return ci.maxY;
            return Px * 0.7f;
        }

        /// <summary>Builds (or refills) the mesh: outline rings + soft shadow + fill, one submesh per font.</summary>
        public static void Fill(Mesh mesh, string text, float capHeight, Color fill, Color outline, float outlineEm, out Material[] mats)
        {
            Hook();
            Request(text + "H");
            var fonts = new[] { MixedText.Latin, MixedText.Cyrillic };
            mats = new[] { fonts[0] != null ? fonts[0].material : null, fonts[1] != null ? fonts[1].material : null };
            float cap = CapPx(), k = capHeight / cap;
            // total advance → centre the line
            float total = 0;
            foreach (char c in text) { var f = FontFor(c); if (f != null && f.GetCharacterInfo(c, out var ci, Px)) total += ci.advance; }
            var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var cols = new List<Color>();
            var tris = new[] { new List<int>(), new List<int>() };
            float ox = -total * 0.5f, oy = -cap * 0.5f;
            float o = outlineEm * Px;
            // layers: outline (12 directions), shadow, fill — drawn in this order (transparent, no depth write)
            var layers = new List<(Vector2 off, Color col)>();
            if (o > 0f)
            {
                for (int i = 0; i < 12; i++) { float a = i * Mathf.PI / 6f; layers.Add((new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * o, outline)); }
                var sh = outline; sh.a *= 0.45f; layers.Add((new Vector2(0, -o * 1.8f), sh));
            }
            layers.Add((Vector2.zero, fill));
            // the project renders in linear space: vertex colours go to the shader as they are, so convert
            for (int i = 0; i < layers.Count; i++) layers[i] = (layers[i].off, layers[i].col.linear);
            foreach (var (off, col) in layers)
            {
                float x = ox;
                foreach (char c in text)
                {
                    var f = FontFor(c);
                    if (f == null || !f.GetCharacterInfo(c, out var ci, Px)) continue;
                    int sub = f == fonts[0] ? 0 : 1;
                    if (ci.maxX > ci.minX && ci.maxY > ci.minY)
                    {
                        int b = verts.Count;
                        float x0 = x + ci.minX + off.x, x1 = x + ci.maxX + off.x, y0 = ci.minY + oy + off.y, y1 = ci.maxY + oy + off.y;
                        verts.Add(new Vector3(x0 * k, y0 * k, 0)); verts.Add(new Vector3(x1 * k, y0 * k, 0));
                        verts.Add(new Vector3(x1 * k, y1 * k, 0)); verts.Add(new Vector3(x0 * k, y1 * k, 0));
                        uvs.Add(ci.uvBottomLeft); uvs.Add(ci.uvBottomRight); uvs.Add(ci.uvTopRight); uvs.Add(ci.uvTopLeft);
                        for (int q = 0; q < 4; q++) cols.Add(col);
                        // facing −Z (towards the menu camera)
                        tris[sub].Add(b); tris[sub].Add(b + 2); tris[sub].Add(b + 1);
                        tris[sub].Add(b); tris[sub].Add(b + 3); tris[sub].Add(b + 2);
                    }
                    x += ci.advance;
                }
            }
            mesh.Clear();
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetColors(cols);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(tris[0], 0); mesh.SetTriangles(tris[1], 1);
            mesh.RecalculateBounds();
        }
    }
}
