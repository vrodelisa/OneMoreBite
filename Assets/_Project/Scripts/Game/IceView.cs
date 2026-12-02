using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// TEMPORARY ice shield: a smooth translucent shell around the trunk from the roots to the first branches.
    /// It does not follow the notches. It shakes on hits, thins as its strength drops and bursts into shards when broken.
    /// Proper cracks / shatter come with the final art (stage 5).
    /// </summary>
    public class IceView : MonoBehaviour
    {
        Transform shell;
        Material mat;
        ParticleSystem shards;
        float shownIce;
        float hitPulse;
        float trunkR = 0.34f, height = 3.8f;

        public void Build(float trunkRadius, float shieldHeight)
        {
            trunkR = trunkRadius; height = shieldHeight;
            if (shell == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(go.GetComponent<Collider>());
                go.name = "IceShell";
                go.transform.SetParent(transform, false);
                mat = ProtoMaterials.NewTransparent(new Color(0.72f, 0.88f, 1f, 0.45f));
                go.GetComponent<MeshRenderer>().sharedMaterial = mat;
                go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                shell = go.transform;
                shards = CreateShards();
            }
            shell.localPosition = new Vector3(0, height / 2f, 0);
            SetIce(0, instant: true);
        }

        public void SetIce(int ice, bool instant = false)
        {
            if (instant) shownIce = ice;
            target = ice;
        }

        int target;

        public void Hit() { hitPulse = 1f; }

        public void Shatter()
        {
            if (shards == null) return;
            shards.transform.position = new Vector3(0, 0.2f, 0);
            for (int i = 0; i < 6; i++)
            {
                shards.transform.position = new Vector3(0, height * (i + 0.5f) / 6f, 0);
                shards.Emit(25);
            }
        }

        void Update()
        {
            if (shell == null) return;
            shownIce = Mathf.MoveTowards(shownIce, target, Time.deltaTime * 120f);
            hitPulse = Mathf.MoveTowards(hitPulse, 0f, Time.deltaTime * 4f);
            bool visible = shownIce > 0.01f || target > 0;
            shell.gameObject.SetActive(visible);
            if (!visible) return;
            // thicker shell for more ice (capped), wobble on hits
            float thickness = Mathf.Lerp(0.05f, 0.12f, Mathf.Clamp01(shownIce / 150f));
            float r = (trunkR + thickness) * 2f * (1f + hitPulse * 0.03f * Mathf.Sin(Time.time * 60f));
            shell.localScale = new Vector3(r, height / 2f, r);
            float a = Mathf.Lerp(0.25f, 0.55f, Mathf.Clamp01(shownIce / 50f));
            mat.SetColor("_BaseColor", new Color(0.72f, 0.88f, 1f, a));
        }

        ParticleSystem CreateShards()
        {
            var go = new GameObject("IceShards");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false; main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
            main.startColor = new Color(0.8f, 0.92f, 1f, 0.9f);
            main.gravityModifier = 1.5f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = trunkR + 0.1f; sh.rotation = new Vector3(90, 0, 0);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            r.mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
            r.sharedMaterial = ProtoMaterials.Transparent(new Color(0.8f, 0.92f, 1f, 0.8f));
            return ps;
        }
    }
}
