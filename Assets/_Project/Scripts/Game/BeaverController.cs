using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Main beaver: WASD relative to the camera, Shift = run, LMB click = one bite,
    /// LMB hold = one bite per second. Bites only land when the beaver stands at the trunk.
    /// </summary>
    public class BeaverController : MonoBehaviour
    {
        public const float BiteDuration = 1.0f;   // concept: one full bite ≈ 1 second
        const float ChompAt = 0.5f;

        public float walkSpeed = 1.5f;
        public float runSpeed = 3.0f;
        public float acceleration = 9f;
        public float turnSpeed = 540f;

        public Transform cameraTransform;
        public float trunkRadius = 0.34f;
        public float arenaRadius = 5.2f;
        public float bodyRadius = 0.26f;
        public float biteReach = 0.32f;

        [Header("Jump (Space)")]
        public float jumpHeight = 0.45f;
        public float gravity = 16f;

        public bool InputEnabled { get; set; }
        public bool Grounded { get; private set; } = true;
        /// <summary>Set by the HUD while the mouse is over an on-screen panel, so clicks on it do not bite.</summary>
        public static bool UiBlocksMouse;
        float verticalVelocity;
        /// <summary>Diagnostics: highest point of the last jump and number of jumps.</summary>
        public float LastJumpPeak { get; private set; }
        public int JumpCount { get; private set; }
        bool jumpRequested;
        /// <summary>Same jump as pressing Space (used by scripted checks / recordings).</summary>
        public void RequestJump() => jumpRequested = true;
        /// <summary>Fired at the chomp moment of each bite, with the side angle (deg) of the trunk being bitten.</summary>
        public event Action<float> BiteLanded;

        BeaverRig view;
        Vector3 velocity;
        float biteT = -1f;
        bool chompDone, pendingBite;

        public float AngleDeg
        {
            get
            {
                var p = transform.position;
                float a = Mathf.Atan2(p.z, p.x) * Mathf.Rad2Deg;
                return a < 0 ? a + 360f : a;
            }
        }

        public bool AtTrunk
        {
            get
            {
                var p = transform.position; p.y = 0;
                return p.magnitude <= StandRadius(AngleDeg) + 0.15f;
            }
        }

        /// <summary>Trunk surface radius at a side angle and height (the notch makes it smaller). Set by GameManager.</summary>
        public System.Func<float, float, float> SurfaceRadius;

        // How far Lisa's beaver reaches forward of its feet at the chomp of the bite, per height (metres, measured on
        // the rigged model in Blender: Art/Source/Tripo/rig_beaver.py, Bite frames 10–22) and how much of that may
        // touch the wood: the teeth bite in 1.5 cm, the paws just touch, the belly and legs stay outside.
        static readonly float[] ReachH = { 0.14f, 0.26f, 0.37f, 0.46f, 0.53f, 0.60f, 0.70f };
        static readonly float[] ReachD = { 0.424f, 0.426f, 0.561f, 0.567f, 0.563f, 0.545f, 0.501f };
        static readonly float[] ReachIn = { 0f, 0f, 0.005f, 0.015f, 0.015f, 0f, 0f };

        /// <summary>Distance from the trunk axis at which the beaver stands so that, leaning in to bite, its teeth meet
        /// the wood (or the bottom of the notch) and nothing sinks into the trunk. scale = model scale (helpers 0.68).</summary>
        public static float StandRadiusFor(float angleDeg, float scale, float trunkR, System.Func<float, float, float> surface)
        {
            float r = 0f;
            for (int i = 0; i < ReachH.Length; i++)
            {
                float s = surface != null ? surface(angleDeg, ReachH[i] * scale) : trunkR;
                r = Mathf.Max(r, s + (ReachD[i] - ReachIn[i]) * scale);
            }
            return r;
        }

        public float StandRadius(float angleDeg) => StandRadiusFor(angleDeg, 1f, trunkRadius, SurfaceRadius);

        public bool IsBiting => biteT >= 0f;

        void Awake() { view = GetComponent<BeaverRig>(); }

        public void Place(Vector3 pos, float yaw)
        {
            pos.y = 0f;
            transform.position = pos;
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            velocity = Vector3.zero;
            verticalVelocity = 0f; Grounded = true;
            biteT = -1f; pendingBite = false;
            if (view != null) { view.BitePhase = -1f; view.Speed01 = 0f; }
        }

        public void StopAll()
        {
            velocity = Vector3.zero;
            biteT = -1f; pendingBite = false;
            if (view != null) { view.BitePhase = -1f; view.Speed01 = 0f; }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector2 move = Vector2.zero;
            bool run = false, pressed = false, held = false, jump = false;
            if (InputEnabled)
            {
                var kb = Keyboard.current;
                if (kb != null)
                {
                    if (kb.wKey.isPressed) move.y += 1;
                    if (kb.sKey.isPressed) move.y -= 1;
                    if (kb.dKey.isPressed) move.x += 1;
                    if (kb.aKey.isPressed) move.x -= 1;
                    run = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                    jump = kb.spaceKey.wasPressedThisFrame;
                }
                var mouse = Mouse.current;
                if (mouse != null && !UiBlocksMouse)
                {
                    pressed = mouse.leftButton.wasPressedThisFrame;
                    held = mouse.leftButton.isPressed;
                }
            }

            if (jumpRequested) { jump = true; jumpRequested = false; }
            // jump (Space): only from the ground and not in the middle of a bite
            if (jump && Grounded && !IsBiting)
            {
                verticalVelocity = Mathf.Sqrt(2f * gravity * jumpHeight);
                Grounded = false;
                LastJumpPeak = 0f;
                JumpCount++;
                if (view != null) view.OnJump();
            }
            if (move.sqrMagnitude > 1f) move.Normalize();

            // camera-relative direction (camera orbits the tree, it is not behind the beaver)
            Vector3 fwd = Vector3.forward, right = Vector3.right;
            if (cameraTransform != null)
            {
                fwd = cameraTransform.forward; fwd.y = 0; fwd.Normalize();
                right = cameraTransform.right; right.y = 0; right.Normalize();
            }
            Vector3 wish = (fwd * move.y + right * move.x) * (run ? runSpeed : walkSpeed);
            if (IsBiting) wish *= 0.35f; // may shuffle along the trunk while chewing
            velocity = Vector3.MoveTowards(velocity, wish, acceleration * (Grounded ? 1f : 0.45f) * dt);

            // vertical
            float y = transform.position.y;
            if (!Grounded)
            {
                verticalVelocity -= gravity * dt;
                y += verticalVelocity * dt;
                if (y > LastJumpPeak) LastJumpPeak = y;
                if (y <= 0f)
                {
                    y = 0f; verticalVelocity = 0f; Grounded = true;
                    if (view != null) view.OnLand();
                }
            }

            // sub-stepped so a long frame can never tunnel the beaver through the trunk
            var pos = transform.position; pos.y = 0;
            var delta = velocity * dt;
            int steps = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / 0.04f));
            float minR = StandRadius(AngleDeg);
            for (int i = 0; i < steps; i++)
            {
                pos += delta / steps;
                float r = pos.magnitude;
                if (r < minR) pos = (r < 1e-4f ? -fwd : pos / r) * minR;
                else if (r > arenaRadius) pos = pos / r * arenaRadius;
            }
            // chewing: settle to the exact bite distance (steps in as the notch gets deeper, never into the bark)
            if (IsBiting)
            {
                float r = pos.magnitude;
                if (r > 1e-4f) pos = pos / r * Mathf.MoveTowards(r, minR, 0.6f * dt);
            }
            pos.y = y;
            transform.position = pos;

            // facing: toward the trunk while biting, otherwise toward movement
            Vector3 faceDir = Vector3.zero;
            if (IsBiting) faceDir = -pos.normalized;
            else if (velocity.sqrMagnitude > 0.01f) faceDir = velocity.normalized;
            if (faceDir.sqrMagnitude > 0.01f)
            {
                var target = Quaternion.LookRotation(faceDir, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * dt);
            }

            // bites
            if (pressed && IsBiting) pendingBite = true;
            if (!IsBiting && (pressed || pendingBite) && AtTrunk && Grounded) StartBite();
            if (IsBiting)
            {
                biteT += dt / BiteDuration;
                if (!chompDone && biteT >= ChompAt)
                {
                    chompDone = true;
                    if (AtTrunk) BiteLanded?.Invoke(AngleDeg);
                }
                if (biteT >= 1f)
                {
                    biteT = -1f;
                    if ((held || pendingBite) && AtTrunk && Grounded && InputEnabled) StartBite();
                    else pendingBite = false;
                }
            }

            if (view != null)
            {
                view.Speed01 = Mathf.Clamp01(velocity.magnitude / runSpeed);
                view.BitePhase = biteT;
            }
        }

        void StartBite()
        {
            biteT = 0f;
            chompDone = false;
            pendingBite = false;
        }
    }
}
