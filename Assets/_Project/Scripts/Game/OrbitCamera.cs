using UnityEngine;
using UnityEngine.InputSystem;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Camera moves on a circle AROUND THE TREE, following the side of the tree where the beaver is.
    /// It never sits on the beaver's back and does not turn with the beaver's facing.
    /// Mouse wheel zooms (up = closer, down = farther); the chosen zoom is kept while the beaver moves.
    /// At maximum zoom the beaver's face and the bite spot fill the frame.
    /// The camera never enters the beaver, the trunk or the ground.
    /// During the fall it smoothly pulls back on the same side to frame the whole tree.
    /// </summary>
    public class OrbitCamera : MonoBehaviour
    {
        public enum Mode { Menu, Play, Fall }

        public Transform beaver;
        public Mode mode = Mode.Menu;

        [Header("Tree (set by GameManager)")]
        public float trunkRadius = 0.34f;
        public float notchY = 0.5f;
        public float treeHeight = 10f;
        /// <summary>Radius around the tree's axis that is solid at a height (lower trunk, the model's trunk and
        /// thick branches) — the camera stays outside it so the tree never looks hollow. Set by GameManager.</summary>
        public System.Func<float, float> solidRadius;

        [Header("Zoom: 0 = closest, 1 = farthest")]
        public float defaultZoom = 0.55f;
        public float zoomStep = 0.08f;          // per wheel notch
        public float zoomSmoothTime = 0.18f;
        // closest / default / farthest framing
        public float nearDistance = 1.6f, defaultDistance = 4.9f, farDistance = 8.0f;      // camera radius around the tree (minimum)
        public float nearGap = 1.0f, defaultGap = 2.5f, farGap = 3.6f;                     // minimum radial gap beyond the beaver
        public float nearHeight = 0.85f, defaultHeight = 2.0f, farHeight = 3.3f;
        // sideways shift (m) around the tree so the beaver never hides the notch;
        // close up it is large, so the camera looks at the beaver's face in profile and at the bite spot
        public float nearLateral = 2.2f, defaultLateral = 2.05f, farLateral = 2.5f;

        [Header("Fall")]
        public float fallDistance = 13f;
        public float fallHeight = 5.5f;
        public float angleSmoothTime = 0.45f;

        [Header("Clearance")]
        public float groundClearance = 0.3f;
        public float trunkClearance = 0.6f;
        public float beaverClearance = 0.85f;

        const string ZoomPref = "omb_camera_zoom";

        float angle = 270f, angleVel;
        float distance, height;
        float zoomTarget, zoom, zoomVel;
        Vector3 look;
        float fallBlend, fallStartAngle, fallStartDistance, fallStartHeight;
        Vector3 fallDir;

        public float AngleDeg => angle;
        /// <summary>Current smoothed zoom (0 = closest, 1 = farthest).</summary>
        public float Zoom01 => zoom;
        public float ZoomTarget01 => zoomTarget;

        void Awake()
        {
            zoomTarget = zoom = Mathf.Clamp01(PlayerPrefs.GetFloat(ZoomPref, defaultZoom));
        }

        /// <summary>Zoom offset in degrees around the tree for the current framing.</summary>
        public float CurrentSideOffsetDeg(float cameraRadius) => Lateral(zoom) / Mathf.Max(cameraRadius, 1f) * Mathf.Rad2Deg;

        public void SnapTo(float angleDeg)
        {
            angle = angleDeg; angleVel = 0f;
            zoom = zoomTarget; zoomVel = 0f;
            if (mode == Mode.Fall) { distance = fallDistance; height = fallHeight; fallBlend = 1f; }
            else { distance = PlayRadius(); height = Height(zoom); fallBlend = 0f; }
            look = DesiredLook();
            Apply();
        }

        /// <summary>Angle the camera should sit at for a beaver at <paramref name="beaverAngleDeg"/>.</summary>
        public float PlayAngleFor(float beaverAngleDeg) => beaverAngleDeg + CurrentSideOffsetDeg(PlayRadius());

        public void StartFall(float fallAngleDeg)
        {
            mode = Mode.Fall;
            fallStartAngle = angle;
            fallStartDistance = distance;
            fallStartHeight = height;
            fallBlend = 0f;
            float a = fallAngleDeg * Mathf.Deg2Rad;
            fallDir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
        }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            if (Time.timeScale <= 0f) return; // frozen on pause

            switch (mode)
            {
                case Mode.Menu:
                    angle += dt * 6f;
                    distance = Mathf.Lerp(distance, 9.5f, dt * 2f);
                    height = Mathf.Lerp(height, 3.6f, dt * 2f);
                    break;
                case Mode.Play:
                    ReadWheel();
                    zoom = Mathf.SmoothDamp(zoom, zoomTarget, ref zoomVel, zoomSmoothTime, Mathf.Infinity, dt);
                    float radius = PlayRadius();
                    if (beaver != null)
                    {
                        var p = beaver.position;
                        if (new Vector2(p.x, p.z).sqrMagnitude > 0.0001f)
                        {
                            float target = Mathf.Atan2(p.z, p.x) * Mathf.Rad2Deg + CurrentSideOffsetDeg(radius);
                            angle = Mathf.SmoothDampAngle(angle, target, ref angleVel, angleSmoothTime, Mathf.Infinity, dt);
                        }
                    }
                    // distance follows quickly so zoom feels direct; the smoothing lives in `zoom`
                    distance = Mathf.Lerp(distance, radius, 1f - Mathf.Exp(-dt * 10f));
                    height = Mathf.Lerp(height, Height(zoom), 1f - Mathf.Exp(-dt * 10f));
                    break;
                case Mode.Fall:
                    fallBlend = Mathf.MoveTowards(fallBlend, 1f, dt / 1.6f);
                    float k = Mathf.SmoothStep(0f, 1f, fallBlend);
                    // smoothly orbit ~55° sideways so the fall (away from the beaver) is seen in profile
                    angle = fallStartAngle + 55f * k;
                    distance = Mathf.Lerp(fallStartDistance, fallDistance, k);
                    height = Mathf.Lerp(fallStartHeight, fallHeight, k);
                    break;
            }
            look = Vector3.Lerp(look, DesiredLook(), 1f - Mathf.Exp(-dt * 8f));
            Apply();
            PublishFocus();
        }

        /// <summary>Where the teeth meet the wood: in front of the beaver, at its mouth height (on the floor too).</summary>
        Vector3 BiteSpot(Vector3 dir, float r)
        {
            float y = (beaver != null ? beaver.position.y : 0f) + Mathf.Max(0.46f, notchY - BeaverY);
            return dir * Mathf.Max(0.05f, r - 0.55f) + Vector3.up * y;
        }

        static readonly int FocusId = Shader.PropertyToID("_OMB_Focus"), Focus2Id = Shader.PropertyToID("_OMB_Focus2");

        /// <summary>The central tree's leaves (and the willow's cattails) make way on the line camera → beaver / bite.</summary>
        void PublishFocus()
        {
            if (beaver == null || mode == Mode.Menu)
            {
                Shader.SetGlobalVector(FocusId, new Vector4(0, -100, 0, 0.01f));
                Shader.SetGlobalVector(Focus2Id, new Vector4(0, -100, 0, 0));
                return;
            }
            var head = beaver.position + Vector3.up * 0.5f;
            var bp = beaver.position; bp.y = 0; float r = bp.magnitude;
            var bite = BiteSpot(r > 1e-4f ? bp / r : Vector3.forward, r);
            Shader.SetGlobalVector(FocusId, new Vector4(head.x, head.y, head.z, mode == Mode.Fall ? 0.01f : 1.35f));
            Shader.SetGlobalVector(Focus2Id, new Vector4(bite.x, bite.y, bite.z, 0));
        }

        void ReadWheel()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;
            float wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) < 0.01f) return;
            // Windows reports ±120 per notch; some devices report ±1. Wheel up (positive) = closer.
            float notches = Mathf.Abs(wheel) >= 20f ? wheel / 120f : Mathf.Sign(wheel);
            SetZoom(zoomTarget - notches * zoomStep);
        }

        public void SetZoom(float z01)
        {
            zoomTarget = Mathf.Clamp01(z01);
            PlayerPrefs.SetFloat(ZoomPref, zoomTarget);
        }

        // ───────────── zoom profile ─────────────

        static float Curve(float z, float near, float mid, float far, float midAt = 0.55f) =>
            z <= midAt ? Mathf.Lerp(near, mid, z / midAt) : Mathf.Lerp(mid, far, (z - midAt) / (1f - midAt));

        /// <summary>Sideways shift: smaller while the beaver is inside a deep notch (its walls would hide it from the side).</summary>
        float Lateral(float z) => Curve(z, nearLateral, defaultLateral, farLateral, defaultZoom) * Mathf.Lerp(1f, 0.3f, InsideNotch01);
        /// <summary>Camera height: raised with the beaver when it stands on the notch floor.</summary>
        float Height(float z) => Curve(z, nearHeight, defaultHeight, farHeight, defaultZoom) + BeaverY * 0.9f;

        float BeaverY => beaver != null ? Mathf.Max(0f, beaver.position.y) : 0f;

        /// <summary>0 outside, 1 when the beaver stands well inside the trunk's outline (deep in the notch).</summary>
        float InsideNotch01
        {
            get
            {
                if (beaver == null) return 0f;
                return Mathf.Clamp01((trunkRadius + 0.35f - BeaverRadius) / 0.6f);
            }
        }

        float BeaverRadius
        {
            get
            {
                if (beaver == null) return 0f;
                var p = beaver.position; p.y = 0;
                return p.magnitude;
            }
        }

        /// <summary>Camera radius around the tree: the zoom distance, but always a fixed gap beyond the beaver.</summary>
        float PlayRadius()
        {
            float baseDist = Curve(zoom, nearDistance, defaultDistance, farDistance, defaultZoom);
            float gap = Curve(zoom, nearGap, defaultGap, farGap, defaultZoom);
            return Mathf.Max(baseDist, BeaverRadius + gap, trunkRadius + trunkClearance);
        }

        Vector3 DesiredLook()
        {
            var centre = new Vector3(0, 1.0f, 0);
            switch (mode)
            {
                case Mode.Play:
                {
                    if (beaver == null) return centre;
                    var normal = Vector3.Lerp(new Vector3(0, 0.7f, 0), beaver.position + Vector3.up * 0.5f, 0.4f);
                    // zoomed out: tilt up a little so the tree's own crown and hanging branches are in the picture
                    normal += Vector3.up * Mathf.Lerp(0f, Mathf.Clamp(treeHeight * 0.11f, 0.8f, 1.7f), Mathf.InverseLerp(0.3f, 1f, zoom));
                    float t = Mathf.Clamp01(zoom / defaultZoom);
                    if (t >= 1f) return normal;
                    // close-up: between the beaver's face and the bite spot on the trunk
                    var head = beaver.position + Vector3.up * 0.65f + beaver.forward * 0.12f;
                    var bp = beaver.position; bp.y = 0;
                    float r = bp.magnitude;
                    var dir = r > 1e-4f ? bp / r : Vector3.forward;
                    var bite = BiteSpot(dir, r);
                    float nearTrunk = Mathf.Clamp01(1f - (r - (trunkRadius + 0.3f)) / 0.8f) + InsideNotch01;
                    nearTrunk = Mathf.Clamp01(nearTrunk);
                    var close = Vector3.Lerp(head, bite, 0.45f * nearTrunk);
                    return Vector3.Lerp(close, normal, t * t);
                }
                case Mode.Fall:
                    return Vector3.Lerp(centre, new Vector3(0, treeHeight * 0.32f, 0) + fallDir * treeHeight * 0.35f, Mathf.SmoothStep(0, 1, fallBlend));
                default:
                    return new Vector3(0, 2.2f, 0);
            }
        }

        void Apply()
        {
            float a = angle * Mathf.Deg2Rad;
            var dirXZ = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            float h = Mathf.Max(height, groundClearance);
            float solid = solidRadius != null && mode != Mode.Menu ? Mathf.Max(solidRadius(h), solidRadius(h - 0.4f), solidRadius(h + 0.4f)) : trunkRadius;
            float d = Mathf.Max(distance, Mathf.Max(trunkRadius, solid) + trunkClearance);
            var pos = dirXZ * d + Vector3.up * h;

            // never inside the beaver: push the camera outward along its circle until clear
            if (beaver != null && mode != Mode.Menu)
            {
                var body = beaver.position + Vector3.up * 0.45f;
                for (int i = 0; i < 80 && (pos - body).magnitude < beaverClearance; i++)
                {
                    d += 0.05f;
                    pos = dirXZ * d + Vector3.up * h;
                }
            }
            transform.position = pos;
            var fwd = look - pos;
            if (fwd.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
        }

        // ───────────── diagnostics for automated checks ─────────────
        public float DistanceToBeaver => beaver == null ? -1f : (transform.position - (beaver.position + Vector3.up * 0.45f)).magnitude;
    }
}
