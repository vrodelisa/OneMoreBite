using UnityEditor;
using UnityEngine;

namespace OneMoreBite.EditorTools
{
    /// <summary>
    /// Import settings for the beaver built by Art/Source/build_beaver.py:
    /// Generic rig, our own materials (assigned at runtime), looping Idle / Walk / Run.
    /// </summary>
    public class BeaverImport : AssetPostprocessor
    {
        const string Path = "Assets/_Project/Resources/Beaver/Beaver.fbx";

        void OnPreprocessModel()
        {
            if (assetPath != Path) return;
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.bakeAxisConversion = true;
            mi.importBlendShapes = false;
            mi.importCameras = false;
            mi.importLights = false;
            // keep the slot names (Fur / Dark / White / Black / Tuft); BeaverRig swaps in our materials by name
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importAnimation = true;
            mi.animationCompression = ModelImporterAnimationCompression.Optimal;
            mi.resampleCurves = true;
            mi.optimizeGameObjects = false; // bones stay as transforms (blink / turn lean read them)
        }

        void OnPreprocessAnimation()
        {
            if (assetPath != Path) return;
            var mi = (ModelImporter)assetImporter;
            var clips = mi.defaultClipAnimations;
            for (int i = 0; i < clips.Length; i++)
            {
                var n = clips[i].name;
                bool loop = n.EndsWith("Idle") || n.EndsWith("Walk") || n.EndsWith("Run");
                clips[i].loopTime = loop;
                clips[i].loopPose = false;
                clips[i].lockRootRotation = false;
                clips[i].keepOriginalPositionY = true;
                // short, readable names in code: "Idle", "Walk", ...
                int bar = n.LastIndexOf('|');
                if (bar >= 0) clips[i].name = n.Substring(bar + 1);
            }
            mi.clipAnimations = clips;
        }
    }
}
