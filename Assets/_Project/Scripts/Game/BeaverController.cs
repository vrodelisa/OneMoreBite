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

        public bool InputEnabled { get; set; }
        /// <summary>Fired at the chomp moment of each bite, with the side angle (deg) of the trunk being bitten.</summary>
        public event Action<float> BiteLanded;

        BeaverView view;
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
                return p.magnitude <= trunkRadius + bodyRadius + biteReach;
            }
        }

        public bool IsBiting => biteT >= 0f;

        void Awake() { view = GetComponent<BeaverView>(); }

        public void Place(Vector3 pos, float yaw)
        {
            transform.position = pos;
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            velocity = Vector3.zero;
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
            bool run = false, pressed = false, held = false;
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
                }
                var mouse = Mouse.current;
                if (mouse != null)
                {
                    pressed = mouse.leftButton.wasPressedThisFrame;
                    held = mouse.leftButton.isPressed;
                }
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
            velocity = Vector3.MoveTowards(velocity, wish, acceleration * dt);

            // sub-stepped so a long frame can never tunnel the beaver through the trunk
            var pos = transform.position; pos.y = 0;
            var delta = velocity * dt;
            int steps = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / 0.04f));
            float minR = trunkRadius + bodyRadius;
            for (int i = 0; i < steps; i++)
            {
                pos += delta / steps;
                float r = pos.magnitude;
                if (r < minR) pos = (r < 1e-4f ? -fwd : pos / r) * minR;
                else if (r > arenaRadius) pos = pos / r * arenaRadius;
            }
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
            if (!IsBiting && (pressed || pendingBite) && AtTrunk) StartBite();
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
                    if ((held || pendingBite) && AtTrunk && InputEnabled) StartBite();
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
