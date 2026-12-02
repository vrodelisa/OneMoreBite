using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace OneMoreBite.Game
{
    /// <summary>
    /// The single "high" picture of the game (no quality switch in the menu, per the concept):
    /// post-processing look for the warm stylized clay world. Project-level parts live in the PC render
    /// pipeline asset (MSAA 4×, 4096 sun shadow map, soft shadows) and PC renderer (SSAO applied after opaques,
    /// so it also darkens contact areas of our custom clay shaders).
    /// </summary>
    public static class VisualQuality
    {
        public static void Apply(Camera cam)
        {
            if (cam == null) return;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.None;          // MSAA 4× from the pipeline asset keeps edges clean
            data.renderShadows = true;
            cam.allowMSAA = true;
            cam.allowHDR = true;

            var vol = Object.FindAnyObjectByType<Volume>();
            if (vol == null) vol = new GameObject("Global Volume").AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.sharedProfile = BuildProfile();
        }

        static VolumeProfile BuildProfile()
        {
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            p.name = "OMB_Look";

            // neutral tonemapping keeps the clay colours (ACES would darken and over-saturate them)
            var tm = p.Add<Tonemapping>(true); tm.mode.Override(TonemappingMode.Neutral);
            var ca = p.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0.12f);
            ca.contrast.Override(16f);
            ca.saturation.Override(10f);
            var wb = p.Add<WhiteBalance>(true); wb.temperature.Override(7f); wb.tint.Override(2f);
            // cool shadows, warm highlights: the soft "storybook" daylight
            var smh = p.Add<ShadowsMidtonesHighlights>(true);
            smh.shadows.Override(new Vector4(0.93f, 0.97f, 1.06f, -0.02f));
            smh.highlights.Override(new Vector4(1.04f, 1.01f, 0.95f, 0f));
            var bl = p.Add<Bloom>(true);
            bl.threshold.Override(0.92f); bl.intensity.Override(0.32f); bl.scatter.Override(0.68f);
            bl.tint.Override(new Color(1f, 0.95f, 0.85f));
            var vg = p.Add<Vignette>(true);
            vg.intensity.Override(0.22f); vg.smoothness.Override(0.5f); vg.color.Override(new Color(0.12f, 0.08f, 0.05f));
            return p;
        }
    }
}
