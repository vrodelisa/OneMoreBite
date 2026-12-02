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

        static bool Loops(string clip) =>
            clip.EndsWith("Idle") || clip.EndsWith("Walk") || clip.EndsWith("Run") ||
            clip.EndsWith("Fly") || clip.EndsWith("Peck");

        void OnPreprocessModel()
        {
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
            if (!assetPath.StartsWith("Assets/_Project/Resources/Beaver/") &&
                !assetPath.StartsWith("Assets/_Project/Resources/Woodpecker/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.maxTextureSize = 2048;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 4;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            if (assetPath.EndsWith("_normal.png"))
            {
                ti.textureType = TextureImporterType.NormalMap;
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
