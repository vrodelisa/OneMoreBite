using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Camera moves on a circle AROUND THE TREE, following the side of the tree where the beaver is.
    /// It never sits on the beaver's back and does not turn with the beaver's facing.
    /// During the fall it smoothly pulls back on the same side to frame the whole tree.
    /// </summary>
    public class OrbitCamera : MonoBehaviour
    {
        public enum Mode { Menu, Play, Fall }

        public Transform beaver;
        public Mode mode = Mode.Menu;

        public float playDistance = 4.9f;
        public float playHeight = 2.0f;
        /// <summary>Camera stays this many degrees around the tree from the beaver, so the beaver never hides the notch.</summary>
        public float sideOffset = 24f;
        public float fallDistance = 14f;
        public float fallHeight = 5.5f;
        public float angleSmoothTime = 0.45f;

        float angle = 270f, angleVel;
        float distance, height;
        Vector3 look;
        float fallBlend, fallStartAngle;
        Vector3 fallDir;

        public float AngleDeg => angle;

        public void SnapTo(float angleDeg)
        {
            angle = angleDeg; angleVel = 0f;
            distance = mode == Mode.Fall ? fallDistance : playDistance;
            height = mode == Mode.Fall ? fallHeight : playHeight;
            fallBlend = mode == Mode.Fall ? 1f : 0f;
            look = DesiredLook();
            Apply();
        }

        public void StartFall(float fallAngleDeg)
        {
            mode = Mode.Fall;
            fallStartAngle = angle;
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
                    if (beaver != null)
                    {
                        var p = beaver.position;
                        if (new Vector2(p.x, p.z).sqrMagnitude > 0.0001f)
                        {
                            float target = Mathf.Atan2(p.z, p.x) * Mathf.Rad2Deg + sideOffset;
                            angle = Mathf.SmoothDampAngle(angle, target, ref angleVel, angleSmoothTime, Mathf.Infinity, dt);
                        }
                    }
                    distance = Mathf.Lerp(distance, playDistance, dt * 3f);
                    height = Mathf.Lerp(height, playHeight, dt * 3f);
                    break;
                case Mode.Fall:
                    fallBlend = Mathf.MoveTowards(fallBlend, 1f, dt / 1.6f);
                    float k = Mathf.SmoothStep(0f, 1f, fallBlend);
                    // smoothly orbit ~55° sideways so the fall (away from the beaver) is seen in profile
                    angle = fallStartAngle + 55f * k;
                    distance = Mathf.Lerp(playDistance, fallDistance, k);
                    height = Mathf.Lerp(playHeight, fallHeight, k);
                    break;
            }
            look = Vector3.Lerp(look, DesiredLook(), dt * 4f);
            Apply();
        }

        Vector3 DesiredLook()
        {
            var centre = new Vector3(0, 1.0f, 0);
            switch (mode)
            {
                case Mode.Play:
                    return beaver != null ? Vector3.Lerp(new Vector3(0, 0.7f, 0), beaver.position + Vector3.up * 0.5f, 0.4f) : centre;
                case Mode.Fall:
                    return Vector3.Lerp(centre, new Vector3(0, 3.2f, 0) + fallDir * 3.5f, Mathf.SmoothStep(0, 1, fallBlend));
                default:
                    return new Vector3(0, 2.2f, 0);
            }
        }

        void Apply()
        {
            float a = angle * Mathf.Deg2Rad;
            transform.position = new Vector3(Mathf.Cos(a) * distance, height, Mathf.Sin(a) * distance);
            transform.rotation = Quaternion.LookRotation(look - transform.position, Vector3.up);
        }
    }
}
