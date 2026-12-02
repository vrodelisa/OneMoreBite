using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// TEMPORARY birch location: green glade with small flowers, round play area, birch forest
    /// mixed with other common trees around it. Final art comes in stage 5.
    /// </summary>
    public class BirchEnvironment : MonoBehaviour
    {
        public float arenaRadius = 5.2f;

        public void Build()
        {
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
            var rnd = new System.Random(42);
            float R() => (float)rnd.NextDouble();

            // Lighting & atmosphere
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.72f, 0.85f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.62f, 0.50f);
            RenderSettings.ambientGroundColor = new Color(0.30f, 0.32f, 0.22f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.72f, 0.82f, 0.90f);
            RenderSettings.fogStartDistance = 28f;
            RenderSettings.fogEndDistance = 80f;

            var sun = FindAnyObjectByType<Light>();
            if (sun == null || sun.type != LightType.Directional)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.color = new Color(1f, 0.95f, 0.85f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            // Ground
            var ground = ProtoMaterials.Prim(PrimitiveType.Cylinder, transform, new Vector3(0, -0.05f, 0), new Vector3(160f, 0.05f, 160f), new Color(0.36f, 0.56f, 0.22f), "Ground");
            ProtoMaterials.Prim(PrimitiveType.Cylinder, transform, new Vector3(0, -0.035f, 0), new Vector3(arenaRadius * 2.3f, 0.04f, arenaRadius * 2.3f), new Color(0.42f, 0.63f, 0.26f), "Glade");

            // Small flowers on the glade (kept low so they never block the beaver)
            var flowerCols = new[] { new Color(1f, 1f, 0.95f), new Color(1f, 0.86f, 0.25f), new Color(0.75f, 0.6f, 0.95f), new Color(1f, 0.7f, 0.8f) };
            for (int i = 0; i < 220; i++)
            {
                float a = R() * Mathf.PI * 2f, d = Mathf.Lerp(0.9f, 14f, Mathf.Sqrt(R()));
                var p = new Vector3(Mathf.Cos(a) * d, 0.04f, Mathf.Sin(a) * d);
                ProtoMaterials.Prim(PrimitiveType.Sphere, transform, p, Vector3.one * (0.06f + R() * 0.05f), flowerCols[rnd.Next(flowerCols.Length)], "Flower");
            }

            // Boundary bushes, just outside the play circle
            for (int i = 0; i < 26; i++)
            {
                float a = i / 26f * Mathf.PI * 2f + R() * 0.15f, d = arenaRadius + 3.2f + R() * 1.2f;
                var p = new Vector3(Mathf.Cos(a) * d, 0.25f, Mathf.Sin(a) * d);
                float s = 0.9f + R() * 0.7f;
                ProtoMaterials.Prim(PrimitiveType.Sphere, transform, p, new Vector3(s * 1.3f, s * 0.8f, s * 1.3f), new Color(0.24f, 0.45f, 0.17f), "Bush");
            }

            // Forest ring: mostly birches, some other common trees
            int trees = 90;
            for (int i = 0; i < trees; i++)
            {
                // starts beyond the fall-camera distance (13 m) so background crowns never sit in front of the camera
                float a = R() * Mathf.PI * 2f, d = Mathf.Lerp(16.5f, 42f, Mathf.Sqrt(R()));
                var p = new Vector3(Mathf.Cos(a) * d, 0, Mathf.Sin(a) * d);
                if (R() < 0.7f) BackgroundBirch(p, 0.8f + R() * 0.6f, rnd);
                else BackgroundSpruceOrLeafy(p, 0.8f + R() * 0.6f, R() < 0.5f);
            }
        }

        void BackgroundBirch(Vector3 p, float s, System.Random rnd)
        {
            var t = new GameObject("BgBirch").transform; t.SetParent(transform, false); t.localPosition = p;
            ProtoMaterials.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 4f * s, 0), new Vector3(0.28f * s, 4f * s, 0.28f * s), new Color(0.9f, 0.89f, 0.85f), "Trunk");
            for (int k = 0; k < 4; k++)
            {
                float ang = (float)rnd.NextDouble() * Mathf.PI * 2f;
                var off = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * 0.8f * s;
                float sc = (1.6f + (float)rnd.NextDouble()) * s;
                ProtoMaterials.Prim(PrimitiveType.Sphere, t, new Vector3(0, (5.5f + k * 0.9f) * s, 0) + off, new Vector3(sc, sc * 1.2f, sc), new Color(0.43f, 0.66f, 0.24f), "Crown");
            }
        }

        void BackgroundSpruceOrLeafy(Vector3 p, float s, bool spruce)
        {
            var t = new GameObject(spruce ? "BgSpruce" : "BgLeafy").transform; t.SetParent(transform, false); t.localPosition = p;
            ProtoMaterials.Prim(PrimitiveType.Cylinder, t, new Vector3(0, 2f * s, 0), new Vector3(0.4f * s, 2f * s, 0.4f * s), new Color(0.35f, 0.25f, 0.17f), "Trunk");
            if (spruce)
            {
                for (int k = 0; k < 4; k++)
                {
                    float w = (3.2f - k * 0.7f) * s;
                    ProtoMaterials.Prim(PrimitiveType.Sphere, t, new Vector3(0, (2.5f + k * 1.6f) * s, 0), new Vector3(w, 1.6f * s, w), new Color(0.16f, 0.36f, 0.20f), "Needles");
                }
            }
            else
            {
                ProtoMaterials.Prim(PrimitiveType.Sphere, t, new Vector3(0, 5.2f * s, 0), new Vector3(4.2f * s, 3.6f * s, 4.2f * s), new Color(0.27f, 0.50f, 0.18f), "Crown");
            }
        }
    }
}
