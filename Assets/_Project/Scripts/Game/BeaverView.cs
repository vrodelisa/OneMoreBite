using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// TEMPORARY beaver made of primitives with procedural animation (upright walk, waddle, idle
    /// breathing, blinking, bite lean + chomp). The real modelled + rigged beaver comes in stage 5.
    /// </summary>
    public class BeaverView : MonoBehaviour
    {
        public static readonly Color Fur = new Color(0.55f, 0.35f, 0.19f);
        public static readonly Color Belly = new Color(0.78f, 0.60f, 0.40f);
        public static readonly Color TailCol = new Color(0.27f, 0.20f, 0.16f);

        Transform body, chest, head, jaw, tail, footL, footR, armL, armR;
        Transform eyeL, eyeR;
        float walkPhase, blinkTimer = 2f, blinkT = -1f, breathT;
        float lean, roll;

        /// <summary>0..1 movement speed (1 = run).</summary>
        public float Speed01 { get; set; }
        /// <summary>-1 when not biting, else 0..1 progress through the 1-second bite.</summary>
        public float BitePhase { get; set; } = -1f;

        Transform root;
        float baseScale = 1f;
        float squash;          // >0 stretched (take-off), <0 squashed (landing)
        bool airborne;

        public void OnJump() { airborne = true; squash = 0.18f; }
        public void OnLand() { airborne = false; squash = -0.22f; }

        public void Build(float scale = 1f, Color? furOverride = null, bool tuft = false)
        {
            var fur = furOverride ?? Fur;
            root = new GameObject("Visual").transform;
            root.SetParent(transform, false);
            baseScale = scale;
            root.localScale = Vector3.one * scale;

            body = new GameObject("Body").transform; body.SetParent(root, false);
            ProtoMaterials.Prim(PrimitiveType.Capsule, body, new Vector3(0, 0.40f, 0), new Vector3(0.44f, 0.30f, 0.40f), fur, "Torso");
            chest = ProtoMaterials.Prim(PrimitiveType.Sphere, body, new Vector3(0, 0.38f, 0.12f), new Vector3(0.34f, 0.40f, 0.22f), Belly, "Belly").transform;

            head = new GameObject("Head").transform; head.SetParent(body, false); head.localPosition = new Vector3(0, 0.70f, 0.04f);
            ProtoMaterials.Prim(PrimitiveType.Sphere, head, Vector3.zero, new Vector3(0.34f, 0.30f, 0.32f), fur, "Skull");
            ProtoMaterials.Prim(PrimitiveType.Sphere, head, new Vector3(0, -0.04f, 0.14f), new Vector3(0.20f, 0.15f, 0.16f), Belly, "Muzzle");
            ProtoMaterials.Prim(PrimitiveType.Sphere, head, new Vector3(0, 0.0f, 0.22f), new Vector3(0.07f, 0.05f, 0.05f), new Color(0.12f, 0.08f, 0.07f), "Nose");
            jaw = new GameObject("Jaw").transform; jaw.SetParent(head, false); jaw.localPosition = new Vector3(0, -0.09f, 0.18f);
            ProtoMaterials.Prim(PrimitiveType.Cube, jaw, new Vector3(0, -0.02f, 0.01f), new Vector3(0.07f, 0.06f, 0.025f), new Color(0.98f, 0.93f, 0.78f), "Teeth");
            eyeL = ProtoMaterials.Prim(PrimitiveType.Sphere, head, new Vector3(-0.09f, 0.06f, 0.13f), Vector3.one * 0.05f, Color.black, "EyeL").transform;
            eyeR = ProtoMaterials.Prim(PrimitiveType.Sphere, head, new Vector3(0.09f, 0.06f, 0.13f), Vector3.one * 0.05f, Color.black, "EyeR").transform;
            ProtoMaterials.Prim(PrimitiveType.Sphere, head, new Vector3(-0.13f, 0.13f, -0.02f), new Vector3(0.07f, 0.07f, 0.04f), fur * 0.85f, "EarL");
            ProtoMaterials.Prim(PrimitiveType.Sphere, head, new Vector3(0.13f, 0.13f, -0.02f), new Vector3(0.07f, 0.07f, 0.04f), fur * 0.85f, "EarR");
            if (tuft)
                ProtoMaterials.Prim(PrimitiveType.Sphere, head, new Vector3(0, 0.16f, 0.0f), new Vector3(0.08f, 0.12f, 0.08f), fur * 0.7f, "Tuft");

            armL = new GameObject("ArmL").transform; armL.SetParent(body, false); armL.localPosition = new Vector3(-0.17f, 0.50f, 0.12f);
            ProtoMaterials.Prim(PrimitiveType.Capsule, armL, new Vector3(0, -0.07f, 0.03f), new Vector3(0.07f, 0.09f, 0.07f), fur, "Arm");
            armR = new GameObject("ArmR").transform; armR.SetParent(body, false); armR.localPosition = new Vector3(0.17f, 0.50f, 0.12f);
            ProtoMaterials.Prim(PrimitiveType.Capsule, armR, new Vector3(0, -0.07f, 0.03f), new Vector3(0.07f, 0.09f, 0.07f), fur, "Arm");

            footL = ProtoMaterials.Prim(PrimitiveType.Sphere, root, new Vector3(-0.11f, 0.04f, 0.06f), new Vector3(0.12f, 0.07f, 0.2f), TailCol, "FootL").transform;
            footR = ProtoMaterials.Prim(PrimitiveType.Sphere, root, new Vector3(0.11f, 0.04f, 0.06f), new Vector3(0.12f, 0.07f, 0.2f), TailCol, "FootR").transform;

            tail = new GameObject("Tail").transform; tail.SetParent(root, false); tail.localPosition = new Vector3(0, 0.12f, -0.2f);
            var t = ProtoMaterials.Prim(PrimitiveType.Sphere, tail, new Vector3(0, -0.03f, -0.18f), new Vector3(0.24f, 0.05f, 0.42f), TailCol, "TailPaddle");
            t.transform.localRotation = Quaternion.Euler(-12f, 0, 0);
        }

        void Update()
        {
            if (body == null) return;
            float dt = Time.deltaTime;

            // walk cycle
            walkPhase += dt * Mathf.Lerp(0f, 13f, Speed01) + dt * (Speed01 > 0.02f ? 4f : 0f);
            float walkAmt = Mathf.Clamp01(Speed01 * 2f);
            float bob = Mathf.Abs(Mathf.Sin(walkPhase)) * 0.045f * walkAmt;
            roll = Mathf.Lerp(roll, Mathf.Sin(walkPhase) * 7f * walkAmt, dt * 12f);

            // bite: lean toward trunk, chomp at mid-cycle
            float targetLean = 0f, jawOpen = 0f;
            if (BitePhase >= 0f)
            {
                float p = BitePhase;
                targetLean = Mathf.Sin(Mathf.Clamp01(p / 0.55f) * Mathf.PI * 0.5f) * 24f * (p < 0.75f ? 1f : 1f - (p - 0.75f) / 0.25f);
                jawOpen = p < 0.4f ? p / 0.4f : (p < 0.5f ? 1f - (p - 0.4f) / 0.1f : 0f);
            }
            lean = Mathf.Lerp(lean, targetLean + Speed01 * 8f, dt * 14f);

            body.localPosition = new Vector3(0, bob, 0);
            body.localRotation = Quaternion.Euler(lean, 0, roll);
            head.localRotation = Quaternion.Euler(BitePhase >= 0f ? 18f * jawOpen : -lean * 0.3f, Mathf.Sin(Time.time * 0.7f) * 6f * (1f - walkAmt), 0);
            jaw.localRotation = Quaternion.Euler(jawOpen * 25f, 0, 0);

            // feet and arms
            footL.localPosition = new Vector3(-0.11f, 0.04f + Mathf.Max(0, Mathf.Sin(walkPhase)) * 0.08f * walkAmt, 0.06f + Mathf.Sin(walkPhase) * 0.1f * walkAmt);
            footR.localPosition = new Vector3(0.11f, 0.04f + Mathf.Max(0, -Mathf.Sin(walkPhase)) * 0.08f * walkAmt, 0.06f - Mathf.Sin(walkPhase) * 0.1f * walkAmt);
            float armSwing = BitePhase >= 0f ? -55f : Mathf.Sin(walkPhase) * 25f * walkAmt;
            if (airborne) armSwing = -70f;
            armL.localRotation = Quaternion.Euler(armSwing, 0, airborne ? -25f : 0f);
            armR.localRotation = Quaternion.Euler(BitePhase >= 0f || airborne ? armSwing : -armSwing, 0, airborne ? 25f : 0f);
            if (airborne)
            {
                footL.localPosition = new Vector3(-0.11f, 0.10f, 0.12f);
                footR.localPosition = new Vector3(0.11f, 0.10f, 0.12f);
            }

            // jump squash & stretch (volume-preserving), relaxes back smoothly
            squash = Mathf.Lerp(squash, 0f, dt * 9f);
            float sy = 1f + squash, sxz = 1f / Mathf.Sqrt(Mathf.Max(0.5f, sy));
            root.localScale = new Vector3(sxz, sy, sxz) * baseScale;

            // tail inertia
            tail.localRotation = Quaternion.Slerp(tail.localRotation, Quaternion.Euler(0, -roll * 1.5f, 0), dt * 6f);

            // idle breathing
            breathT += dt;
            float breath = 1f + Mathf.Sin(breathT * 2f * Mathf.PI * 0.28f) * 0.035f * (1f - walkAmt);
            chest.localScale = new Vector3(0.34f * breath, 0.40f, 0.22f * breath);

            // blinking
            blinkTimer -= dt;
            if (blinkTimer <= 0f) { blinkT = 0f; blinkTimer = Random.Range(2.2f, 5.5f); }
            float eyeY = 1f;
            if (blinkT >= 0f)
            {
                blinkT += dt;
                eyeY = Mathf.Abs(blinkT / 0.14f * 2f - 1f);
                if (blinkT > 0.14f) { blinkT = -1f; eyeY = 1f; }
            }
            eyeL.localScale = new Vector3(0.05f, 0.05f * Mathf.Max(0.1f, eyeY), 0.05f);
            eyeR.localScale = eyeL.localScale;
        }
    }
}
