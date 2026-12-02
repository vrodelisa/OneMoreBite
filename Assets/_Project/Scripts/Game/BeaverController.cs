using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Main beaver: WASD relative to the camera, Shift = run, Space = jump, LMB click = one bite,
    /// LMB hold = one bite per second. Bites only land when the teeth really reach the wood.
    ///
    /// Thick trees (notch with a floor, <see cref="NotchShape.Ledge"/>): once the notch is too deep to reach from
    /// the ground, a bite request makes the beaver jump onto the floor of the notch — the surviving lower trunk —
    /// step up to the cut and go on chewing there. Standing height comes from rays against the real collider of the
    /// stump (TreeView.StumpCollider): the beaver lands on the floor, walks along it, drops off its edge with
    /// gravity, and is eased out (never stuck, never teleported) when rain or reconstruction grows the trunk back.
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

        /// <summary>A bite from the ground lands only if the teeth come this close to the wood (m).</summary>
        public const float ReachTolerance = 0.18f;
        /// <summary>Toes and heel relative to the pivot (m forward): the feet the beaver stands on.</summary>
        const float ToeFwd = 0.26f, HeelFwd = -0.08f;

        public bool InputEnabled { get; set; }
        public bool Grounded { get; private set; } = true;
        /// <summary>Standing on the notch floor (not on the ground).</summary>
        public bool OnLedge => Grounded && transform.position.y > 0.05f;
        /// <summary>Set by the HUD while the mouse is over an on-screen panel, so clicks on it do not bite.</summary>
        public static bool UiBlocksMouse;
        float verticalVelocity;
        /// <summary>Diagnostics: highest point of the last jump and number of jumps.</summary>
        public float LastJumpPeak { get; private set; }
        public int JumpCount { get; private set; }
        /// <summary>Diagnostics: hops onto the notch floor, and the gap teeth→wood of the last bite attempt.</summary>
        public int LedgeHops { get; private set; }
        public float LastToothGap { get; private set; }
        bool jumpRequested;
        /// <summary>Same jump as pressing Space (used by scripted checks / recordings).</summary>
        public void RequestJump() => jumpRequested = true;
        /// <summary>Same as a click (scripted checks / recordings): one bite, or the hop onto the floor first.</summary>
        public void RequestBite() => pendingBite = true;
        /// <summary>Scripted checks / recordings: walk input (x = right, y = forward, camera-relative).</summary>
        public Vector2 ScriptedMove;
        /// <summary>Fired at the chomp moment of each bite, with the side angle (deg) of the trunk being bitten.</summary>
        public event Action<float> BiteLanded;

        BeaverRig view;
        Vector3 velocity;
        float biteT = -1f;
        bool chompDone, pendingBite;

        // scripted hop onto the notch floor (smooth arc, no teleport)
        bool hopping;
        float hopT, hopDur;
        Vector3 hopFrom, hopTo;
        float hopApex;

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
                var p = transform.position; float y = p.y; p.y = 0;
                return p.magnitude <= StandRadius(AngleDeg, y) + 0.15f;
            }
        }

        /// <summary>Trunk surface radius at a side angle and height (the notch makes it smaller). Set by GameManager.</summary>
        public Func<float, float, float> SurfaceRadius;
        /// <summary>The tree's notch floor (thick trees), set by GameManager: (has floor, floor height).</summary>
        public Func<(bool ledge, float floorY)> LedgeInfo;
        /// <summary>Stump collider for the standing rays (set by GameManager).</summary>
        public Func<Collider> StumpCollider;

        // How far Lisa's beaver reaches forward of its feet at the chomp of the bite, per height (metres, measured on
        // the rigged model in Blender: Art/Source/Tripo/rig_beaver.py, Bite frames 10–22) and how much of that may
        // touch the wood: the teeth bite in 1.5 cm, the paws just touch, the belly and legs stay outside.
        static readonly float[] ReachH = { 0.14f, 0.26f, 0.37f, 0.46f, 0.53f, 0.60f, 0.70f };
        static readonly float[] ReachD = { 0.424f, 0.426f, 0.561f, 0.567f, 0.563f, 0.545f, 0.501f };
        static readonly float[] ReachIn = { 0f, 0f, 0.005f, 0.015f, 0.015f, 0f, 0f };
        const int Teeth = 3;   // ReachH[3]: the incisors at the chomp

        /// <summary>Distance from the trunk axis at which the beaver stands so that, leaning in to bite, its teeth meet
        /// the wood (or the bottom of the notch) and nothing sinks into the trunk. scale = model scale (helpers 0.68),
        /// baseY = height the beaver stands at (0 = ground, the notch floor when on the ledge).</summary>
        public static float StandRadiusFor(float angleDeg, float scale, float trunkR, Func<float, float, float> surface, float baseY = 0f)
        {
            float r = 0f;
            for (int i = 0; i < ReachH.Length; i++)
            {
                float s = surface != null ? surface(angleDeg, baseY + ReachH[i] * scale) : trunkR;
                r = Mathf.Max(r, s + (ReachD[i] - ReachIn[i]) * scale);
            }
            return r;
        }

        public float StandRadius(float angleDeg, float baseY = 0f) => StandRadiusFor(angleDeg, 1f, trunkRadius, SurfaceRadius, baseY);

        /// <summary>How far the teeth stay from the wood at the chomp, standing at the stand radius (0 = they bite).</summary>
        public float ToothGap(float angleDeg, float baseY)
        {
            if (SurfaceRadius == null) return 0f;
            float stand = StandRadius(angleDeg, baseY);
            float teeth = stand - ReachD[Teeth];
            return Mathf.Max(0f, teeth - SurfaceRadius(angleDeg, baseY + ReachH[Teeth]));
        }

        public bool IsBiting => biteT >= 0f;
        public bool IsHopping => hopping;

        void Awake() { view = GetComponent<BeaverRig>(); }

        /// <summary>Puts the beaver on the ground at a free spot (a saved position on the notch floor goes back to the ground).</summary>
        public void Place(Vector3 pos, float yaw)
        {
            pos.y = 0f;
            float a = Mathf.Atan2(pos.z, pos.x) * Mathf.Rad2Deg;
            float r = new Vector2(pos.x, pos.z).magnitude, minR = StandRadius(a < 0 ? a + 360f : a, 0f);
            if (r < minR) pos = r > 1e-4f ? new Vector3(pos.x / r * minR, 0, pos.z / r * minR) : new Vector3(0, 0, -minR);
            transform.position = pos;
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            velocity = Vector3.zero;
            verticalVelocity = 0f; Grounded = true; hopping = false;
            biteT = -1f; pendingBite = false;
            if (view != null) { view.BitePhase = -1f; view.Speed01 = 0f; }
        }

        public void StopAll()
        {
            velocity = Vector3.zero;
            biteT = -1f; pendingBite = false;
            ScriptedMove = Vector2.zero;
            if (view != null) { view.BitePhase = -1f; view.Speed01 = 0f; }
        }

        /// <summary>Height of what is under a point: the stump's floor if a ray finds it, else the ground (y = 0).</summary>
        float SupportAt(Vector3 p, float fromY)
        {
            var col = StumpCollider != null ? StumpCollider() : null;
            if (col == null) return 0f;
            // from just above the feet: finds what they stand on, never a surface higher up (no climbing walls)
            var origin = new Vector3(p.x, fromY + 0.06f, p.z);
            if (col.Raycast(new Ray(origin, Vector3.down), out var hit, fromY + 0.12f) && hit.normal.y > 0.6f)
                return Mathf.Max(0f, hit.point.y);
            return 0f;
        }

        /// <summary>Highest support under the feet (toes or heel) for a pivot at <paramref name="p"/> facing <paramref name="fwd"/>.</summary>
        float FeetSupport(Vector3 p, Vector3 fwd, float fromY) =>
            Mathf.Max(SupportAt(p + fwd * ToeFwd, fromY), SupportAt(p + fwd * HeelFwd, fromY), SupportAt(p, fromY));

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
                move += ScriptedMove;
            }

            if (hopping) { UpdateHop(dt); UpdateView(); return; }

            if (jumpRequested) { jump = true; jumpRequested = false; }
            // jump (Space): from the ground or the notch floor, not in the middle of a bite
            if (jump && Grounded && !IsBiting)
            {
                verticalVelocity = Mathf.Sqrt(2f * gravity * jumpHeight);
                Grounded = false;
                LastJumpPeak = transform.position.y;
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
            if (OnLedge) wish *= 0.6f;   // careful steps on the stump
            velocity = Vector3.MoveTowards(velocity, wish, acceleration * (Grounded ? 1f : 0.45f) * dt);

            var facing = transform.forward; facing.y = 0; facing = facing.sqrMagnitude > 1e-4f ? facing.normalized : Vector3.forward;
            float y = transform.position.y;

            // sub-stepped so a long frame can never tunnel the beaver through the trunk
            var pos = transform.position; pos.y = 0;
            var delta = velocity * dt;
            int steps = Mathf.Max(1, Mathf.CeilToInt(delta.magnitude / 0.04f));
            float minR = StandRadius(AngleDeg, y);
            for (int i = 0; i < steps; i++)
            {
                pos += delta / steps;
                float r = pos.magnitude;
                if (r < minR)
                {
                    // the wall pushes back; if the trunk grew back under / in front of the beaver (rain,
                    // reconstruction), it is eased out instead of snapped
                    float outward = Mathf.Min(minR - r, 2.4f * dt / steps + Mathf.Max(0f, Vector3.Dot(delta / steps, -pos / Mathf.Max(r, 1e-4f))));
                    pos = (r < 1e-4f ? -fwd : pos / r) * (r + outward);
                }
                else if (r > arenaRadius) pos = pos / r * arenaRadius;
            }
            // chewing: settle to the exact bite distance (steps in as the notch gets deeper, never into the bark)
            if (IsBiting)
            {
                float r = pos.magnitude;
                if (r > 1e-4f) pos = pos / r * Mathf.MoveTowards(r, Mathf.Max(minR, r > minR ? minR : r), 0.6f * dt);
            }

            // vertical: stand on the highest support under the feet (stump floor or ground), fall with gravity off it
            float support = FeetSupport(pos, facing, y);
            if (Grounded)
            {
                if (support < y - 0.02f)
                {
                    // walked off the edge of the floor
                    Grounded = false; verticalVelocity = 0f;
                    if (view != null) view.OnJump();
                }
                else y = Mathf.MoveTowards(y, support, 1.2f * dt);   // tiny unevenness: follow smoothly
            }
            if (!Grounded)
            {
                verticalVelocity -= gravity * dt;
                y += verticalVelocity * dt;
                if (y > LastJumpPeak) LastJumpPeak = y;
                if (y <= support && verticalVelocity <= 0f)
                {
                    y = support; verticalVelocity = 0f; Grounded = true;
                    if (view != null) view.OnLand();
                }
            }
            pos.y = y;
            transform.position = pos;

            // facing: toward the trunk while biting, otherwise toward movement
            Vector3 faceDir = Vector3.zero;
            var flat = new Vector3(pos.x, 0, pos.z);
            if (IsBiting) faceDir = -flat.normalized;
            else if (velocity.sqrMagnitude > 0.01f) faceDir = velocity.normalized;
            if (faceDir.sqrMagnitude > 0.01f)
            {
                var target = Quaternion.LookRotation(faceDir, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * dt);
            }

            // bites
            if (pressed && IsBiting) pendingBite = true;
            if (!IsBiting && (pressed || pendingBite) && Grounded && AtTrunk)
            {
                if (CanReach()) StartBite();
                else if (!TryHopOntoLedge()) pendingBite = false;
            }
            if (IsBiting)
            {
                biteT += dt / BiteDuration;
                if (!chompDone && biteT >= ChompAt)
                {
                    chompDone = true;
                    if (AtTrunk && CanReach()) BiteLanded?.Invoke(AngleDeg);
                }
                if (biteT >= 1f)
                {
                    biteT = -1f;
                    if ((held || pendingBite) && AtTrunk && Grounded && InputEnabled)
                    {
                        if (CanReach()) StartBite();
                        else if (!TryHopOntoLedge()) pendingBite = false;
                    }
                    else pendingBite = false;
                }
            }
            UpdateView();
        }

        void UpdateView()
        {
            if (view == null) return;
            view.Speed01 = hopping ? 0f : Mathf.Clamp01(velocity.magnitude / runSpeed);
            view.BitePhase = biteT;
        }

        /// <summary>The teeth reach the wood from where the beaver stands now.</summary>
        bool CanReach()
        {
            LastToothGap = ToothGap(AngleDeg, transform.position.y);
            return LastToothGap <= ReachTolerance;
        }

        /// <summary>The notch here is too deep to reach from the ground, but its floor can hold the beaver: jump on it.</summary>
        bool TryHopOntoLedge()
        {
            if (LedgeInfo == null || OnLedge) return false;
            var (ledge, floorY) = LedgeInfo();
            if (!ledge) return false;
            float a = AngleDeg;
            float r = StandRadius(a, floorY);
            var dir = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), 0, Mathf.Sin(a * Mathf.Deg2Rad));
            var target = dir * r;
            // the toes must land on the floor (a real hit on the stump collider)
            if (SupportAt(target - dir * ToeFwd, floorY) < floorY - 0.02f) return false;
            hopping = true; hopT = 0f; hopDur = 0.46f;
            hopFrom = transform.position; hopTo = target + Vector3.up * floorY;
            hopApex = floorY + 0.22f;
            velocity = Vector3.zero;
            Grounded = false;
            LedgeHops++; JumpCount++;
            pendingBite = true;
            if (view != null) view.OnJump();
            return true;
        }

        void UpdateHop(float dt)
        {
            hopT += dt / hopDur;
            float k = Mathf.Clamp01(hopT);
            // up first, then in over the floor (the body clears the step face), landing exactly on the floor
            var p = Vector3.Lerp(hopFrom, hopTo, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.22f, 1f, k)));
            float y0 = hopFrom.y, y1 = hopTo.y;
            float h = hopApex - (y0 + y1) * 0.5f;
            p.y = Mathf.Lerp(y0, y1, k) + 4f * h * k * (1f - k);
            LastJumpPeak = Mathf.Max(LastJumpPeak, p.y);
            transform.position = p;
            var face = -new Vector3(p.x, 0, p.z).normalized;
            if (face.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(face, Vector3.up), turnSpeed * dt);
            if (k >= 1f)
            {
                hopping = false; Grounded = true; verticalVelocity = 0f;
                transform.position = hopTo;
                if (view != null) view.OnLand();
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
