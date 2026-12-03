using UnityEditor;
using UnityEngine;

namespace OneMoreBite.EditorTools
{
    /// <summary>
    /// Import settings for the characters built from Lisa's Tripo models (Art/Source/Tripo/rig_*.py):
    /// Generic rig, tangents for the normal map, our own material (assigned at runtime), looping clips,
    /// and the baked textures (albedo with smoothness in alpha, normal map).
    /// </summary>
    public class BeaverImport : AssetPostprocessor
    {
        const string Beaver = "Assets/_Project/Resources/Beaver/Beaver.fbx";
        const string Woodpecker = "Assets/_Project/Resources/Woodpecker/Woodpecker.fbx";

        static bool IsCharacter(string p) => p == Beaver || p == Woodpecker;
        static bool IsTool(string p) => (p.StartsWith("Assets/_Project/Resources/Tools/") || p.StartsWith("Assets/_Project/Resources/Menu/")) && p.EndsWith(".fbx");

        static bool Loops(string clip) =>
            clip.EndsWith("Idle") || clip.EndsWith("Walk") || clip.EndsWith("Run") ||
            clip.EndsWith("Fly") || clip.EndsWith("Peck");

        void OnPreprocessModel()
        {
            if ((assetPath.StartsWith("Assets/_Project/Resources/Trees/") || assetPath.StartsWith("Assets/_Project/Resources/Nature/")) && assetPath.EndsWith(".fbx"))
            {
                // Lisa's Meshy trees (Art/Source/Meshy/build_tree.py) and nature props: static meshes with baked
                // textures and wind weights in the vertex colour alpha; our TreeLit material at runtime
                var tr = (ModelImporter)assetImporter;
                tr.globalScale = 1f; tr.useFileScale = true; tr.bakeAxisConversion = true;
                tr.importCameras = false; tr.importLights = false; tr.importBlendShapes = false;
                tr.importNormals = ModelImporterNormals.Import;
                tr.importTangents = ModelImporterTangents.CalculateMikk;
                tr.materialImportMode = ModelImporterMaterialImportMode.None;
                tr.animationType = ModelImporterAnimationType.None;
                tr.importAnimation = false;
                tr.meshCompression = ModelImporterMeshCompression.Off;
                tr.indexFormat = ModelImporterIndexFormat.Auto;
                tr.isReadable = assetPath.EndsWith("/crown.fbx");      // the game measures the model's trunk (camera clearance)
                return;
            }
            if (assetPath.StartsWith("Assets/_Project/Resources/Glade/") && assetPath.EndsWith(".fbx"))
            {
                // clay nature kit: vertex colours carry colour + wind weight; our Foliage material at runtime
                var gi = (ModelImporter)assetImporter;
                gi.globalScale = 1f; gi.useFileScale = true; gi.bakeAxisConversion = true;
                gi.importCameras = false; gi.importLights = false; gi.importBlendShapes = false;
                gi.importNormals = ModelImporterNormals.Import;
                gi.importTangents = ModelImporterTangents.None;
                gi.materialImportMode = ModelImporterMaterialImportMode.None;
                gi.animationType = ModelImporterAnimationType.None;
                gi.importAnimation = false;
                gi.meshCompression = ModelImporterMeshCompression.Off;
                return;
            }
            if (IsTool(assetPath))
            {
                // axe / chainsaw: static meshes, our material at runtime
                var ti = (ModelImporter)assetImporter;
                ti.globalScale = 1f; ti.useFileScale = true; ti.bakeAxisConversion = true;
                ti.importCameras = false; ti.importLights = false; ti.importBlendShapes = false;
                ti.importNormals = ModelImporterNormals.Import;
                ti.importTangents = ModelImporterTangents.CalculateMikk;
                ti.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                ti.animationType = ModelImporterAnimationType.None;
                ti.importAnimation = false;
                ti.isReadable = assetPath.Contains("/Resources/Menu/");   // menu: leaves stir per vertex, buttons are re-shaped
                return;
            }
            if (!IsCharacter(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.bakeAxisConversion = true;
            mi.importBlendShapes = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importAnimation = true;
            mi.animationCompression = ModelImporterAnimationCompression.Optimal;
            mi.resampleCurves = true;
            mi.optimizeGameObjects = false; // bones stay as transforms (blink, beak tip, turn lean read them)
        }

        void OnPreprocessAnimation()
        {
            if (!IsCharacter(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            var clips = mi.defaultClipAnimations;
            for (int i = 0; i < clips.Length; i++)
            {
                var n = clips[i].name;
                clips[i].loopTime = Loops(n);
                clips[i].loopPose = false;
                clips[i].lockRootRotation = false;
                clips[i].keepOriginalPositionY = true;
                int bar = n.LastIndexOf('|');
                if (bar >= 0) clips[i].name = n.Substring(bar + 1);   // "Idle", "Walk", "Fly", ...
            }
            mi.clipAnimations = clips;
        }

        void OnPreprocessTexture()
        {
            if (assetPath.StartsWith("Assets/_Project/Resources/UI/"))
            {
                // wooden boards, twig, leaf: crisp UI images with real transparency
                var ui = (TextureImporter)assetImporter;
                ui.textureType = TextureImporterType.Default;
                ui.sRGBTexture = true;
                ui.alphaSource = TextureImporterAlphaSource.FromInput;
                ui.alphaIsTransparency = true;
                ui.mipmapEnabled = false;
                ui.wrapMode = TextureWrapMode.Clamp;
                ui.npotScale = TextureImporterNPOTScale.None;
                ui.textureCompression = TextureImporterCompression.Uncompressed;
                ui.maxTextureSize = 2048;
                return;
            }
            if (assetPath.StartsWith("Assets/_Project/Resources/Trees/") || assetPath.StartsWith("Assets/_Project/Resources/Nature/"))
            {
                var tt = (TextureImporter)assetImporter;
                bool big = assetPath.Contains("crown_albedo");
                tt.maxTextureSize = big ? 4096 : 2048;
                tt.mipmapEnabled = true;
                tt.anisoLevel = 4;
                tt.textureCompression = TextureImporterCompression.CompressedHQ;
                tt.textureType = assetPath.EndsWith("_normal.png") ? TextureImporterType.NormalMap : TextureImporterType.Default;
                tt.sRGBTexture = !assetPath.EndsWith("_normal.png");
                tt.wrapModeU = TextureWrapMode.Repeat;                       // bark strips wrap around the trunk
                tt.wrapModeV = assetPath.Contains("bark_") ? TextureWrapMode.Mirror : TextureWrapMode.Clamp;
                if (!assetPath.Contains("bark_")) tt.wrapMode = TextureWrapMode.Clamp;
                return;
            }
            if (!assetPath.StartsWith("Assets/_Project/Resources/Beaver/") &&
                !assetPath.StartsWith("Assets/_Project/Resources/Woodpecker/") &&
                !assetPath.StartsWith("Assets/_Project/Resources/Tools/") &&
                !assetPath.StartsWith("Assets/_Project/Resources/Menu/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.maxTextureSize = 2048;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 4;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            if (assetPath.EndsWith("_normal.png"))
            {
                ti.textureType = TextureImporterType.NormalMap;
            }
            else if (assetPath.EndsWith("_metallic.png"))
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;              // a mask, not a colour
                ti.alphaSource = TextureImporterAlphaSource.None;
            }
            else
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = false;      // alpha = smoothness, not cut-out
            }
        }
    }
}
