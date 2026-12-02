using System.Collections.Generic;
using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Material cache for TEMPORARY prototype geometry. Will be replaced by authored materials in stage 5.
    /// </summary>
    public static class ProtoMaterials
    {
        static Shader shader;
        static readonly Dictionary<Color32, Material> cache = new Dictionary<Color32, Material>();
        static Material vertexColor;

        static Shader Shader
        {
            get
            {
                if (shader == null) shader = Resources.Load<Shader>("Shaders/OMB_SimpleLit");
                if (shader == null) shader = Shader.Find("OneMoreBite/SimpleLit");
                return shader;
            }
        }

        public static Material Solid(Color c)
        {
            Color32 key = c;
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(Shader) { name = "Proto_" + ColorUtility.ToHtmlStringRGB(c) };
            m.SetColor("_BaseColor", c);
            m.SetFloat("_UseVertexColor", 0f);
            cache[key] = m;
            return m;
        }

        public static Material VertexColored
        {
            get
            {
                if (vertexColor != null) return vertexColor;
                vertexColor = new Material(Shader) { name = "Proto_VertexColor" };
                vertexColor.SetColor("_BaseColor", Color.white);
                vertexColor.SetFloat("_UseVertexColor", 1f);
                return vertexColor;
            }
        }

        static Shader transparentShader;
        static readonly Dictionary<Color32, Material> transparentCache = new Dictionary<Color32, Material>();

        /// <summary>Unique (not shared) transparent material — callers may animate its colour.</summary>
        public static Material NewTransparent(Color c)
        {
            if (transparentShader == null) transparentShader = Resources.Load<Shader>("Shaders/OMB_SimpleTransparent");
            if (transparentShader == null) transparentShader = Shader.Find("OneMoreBite/SimpleTransparent");
            var m = new Material(transparentShader) { name = "ProtoTransparent" };
            m.SetColor("_BaseColor", c);
            return m;
        }

        public static Material Transparent(Color c)
        {
            Color32 key = c;
            if (transparentCache.TryGetValue(key, out var m) && m != null) return m;
            m = NewTransparent(c);
            transparentCache[key] = m;
            return m;
        }

        static Shader softParticleShader;
        /// <summary>Round soft particle material (smoke: soft edge; sawdust: crisper edge). White colour, the
        /// particles' own colour tints it.</summary>
        public static Material SoftParticle(float softness)
        {
            if (softParticleShader == null) softParticleShader = Resources.Load<Shader>("Shaders/OMB_SoftParticle");
            if (softParticleShader == null) softParticleShader = Shader.Find("OneMoreBite/SoftParticle");
            var m = new Material(softParticleShader) { name = "SoftParticle" };
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Softness", softness);
            return m;
        }

        /// <summary>Create a primitive without collider, with a solid proto material.</summary>
        public static GameObject Prim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Color color, string name = null)
        {
            var go = GameObject.CreatePrimitive(type);
            if (name != null) go.name = name;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.Destroy(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<MeshRenderer>().sharedMaterial = Solid(color);
            return go;
        }
    }
}
