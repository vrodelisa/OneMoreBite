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
