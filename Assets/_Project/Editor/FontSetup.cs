using UnityEditor;
using UnityEngine;

namespace OneMoreBite.EditorTools
{
    /// <summary>
    /// Reproduces the «Снежный двор» font stack in Unity:
    ///   @font-face Lilita → LilitaOne-Regular (Latin, digits, punctuation)
    ///   @font-face Lilita → RoundedMplus1c-Black (Cyrillic)
    ///   fallback 'Segoe UI Black', then system fonts for emoji / CJK in viewer nicks.
    /// Runs automatically whenever the font files are imported.
    /// </summary>
    public class FontSetup : AssetPostprocessor
    {
        public const string LilitaPath = "Assets/_Project/Resources/Fonts/LilitaOne-Regular.ttf";
        public const string RoundedPath = "Assets/_Project/Resources/Fonts/RoundedMplus1c-Black.ttf";

        static readonly string[] Fallbacks =
        {
            "Rounded Mplus 1c Black", "Segoe UI Black", "Segoe UI", "Segoe UI Emoji", "Segoe UI Symbol", "Microsoft YaHei", "Arial"
        };

        void OnPreprocessAsset()
        {
            if (assetPath != LilitaPath) return;
            var imp = (TrueTypeFontImporter)assetImporter;
            imp.fontTextureCase = FontTextureCase.Dynamic;
            imp.includeFontData = true;
            imp.fontNames = Fallbacks;
            var rounded = AssetDatabase.LoadAssetAtPath<Font>(RoundedPath);
            if (rounded != null) imp.fontReferences = new[] { rounded };
        }

        [MenuItem("One More Bite/Reapply Snowyard font setup")]
        public static void Reapply()
        {
            AssetDatabase.ImportAsset(RoundedPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(LilitaPath, ImportAssetOptions.ForceUpdate);
            var imp = (TrueTypeFontImporter)AssetImporter.GetAtPath(LilitaPath);
            Debug.Log($"[OMB] Lilita fallback names: {string.Join(", ", imp.fontNames)}; references: {imp.fontReferences?.Length ?? 0}");
        }
    }
}
