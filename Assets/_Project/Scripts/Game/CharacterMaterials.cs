using System.Collections.Generic;
using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Materials for the textured characters (Resources/&lt;Folder&gt;/&lt;prefix&gt;_albedo.png + _normal.png,
    /// baked from Lisa's Tripo models). One shared material per character and tint.
    /// </summary>
    public static class CharacterMaterials
    {
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        static Shader shader;

        public static Material Get(string folder, string prefix, Color tint)
        {
            string key = folder + "|" + ColorUtility.ToHtmlStringRGB(tint);
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            if (shader == null) shader = Shader.Find("OneMoreBite/CharacterLit");
            m = new Material(shader) { name = prefix + "_mat" };
            var albedo = Resources.Load<Texture2D>(folder + "/" + prefix + "_albedo");
            var normal = Resources.Load<Texture2D>(folder + "/" + prefix + "_normal");
            if (albedo == null) Debug.LogError("[OMB] missing texture " + folder + "/" + prefix + "_albedo");
            m.SetTexture("_BaseMap", albedo);
            if (normal != null) m.SetTexture("_NormalMap", normal);
            m.SetColor("_BaseColor", tint);
            cache[key] = m;
            return m;
        }
    }
}
