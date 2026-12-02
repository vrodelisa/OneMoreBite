using System.Collections.Generic;
using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Materials for Lisa's textured Tripo models (Resources/&lt;Folder&gt;/&lt;prefix&gt;_albedo.png + _normal.png
    /// [+ _metallic.png for tools]). One shared material per model and tint.
    /// </summary>
    public static class CharacterMaterials
    {
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        static Shader shader;

        public static Material Get(string folder, string prefix, Color tint)
        {
            string key = folder + "/" + prefix + "|" + ColorUtility.ToHtmlStringRGB(tint);
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            if (shader == null) shader = Shader.Find("OneMoreBite/CharacterLit");
            m = new Material(shader) { name = prefix + "_mat" };
            var albedo = Resources.Load<Texture2D>(folder + "/" + prefix + "_albedo");
            var normal = Resources.Load<Texture2D>(folder + "/" + prefix + "_normal");
            if (albedo == null) Debug.LogError("[OMB] missing texture " + folder + "/" + prefix + "_albedo");
            m.SetTexture("_BaseMap", albedo);
            if (normal != null) m.SetTexture("_NormalMap", normal);
            var metal = Resources.Load<Texture2D>(folder + "/" + prefix + "_metallic");
            if (metal != null) m.SetTexture("_MetalMap", metal);
            m.SetColor("_BaseColor", tint);
            cache[key] = m;
            return m;
        }
    }
}
