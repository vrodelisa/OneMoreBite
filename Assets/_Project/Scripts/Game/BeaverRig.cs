using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace OneMoreBite.Game
{
    /// <summary>
    /// The modelled, rigged beaver (Resources/Beaver/Beaver.fbx, built by Art/Source/build_beaver.py).
    /// Animation is a PlayableGraph:
    ///   locomotion = Idle ↔ Walk ↔ Run blended by speed, one shared step phase (no foot-sliding pops);
    ///   + Bite layer on the upper body (legs keep stepping while the beaver shuffles along the trunk),
    ///     its time is driven by the controller's bite phase so the chomp frame (0.5 s) = the damage moment;
    ///   + Jump layer while airborne.
    /// On top, in LateUpdate: blinking (eye bones), body lean into turns, squash &amp; stretch on jump/land.
    /// Same API as the old primitive BeaverView, so controller and helpers did not change.
    /// </summary>
    public class BeaverRig : MonoBehaviour
    {
        public static readonly Color Fur = new Color32(128, 56, 27, 255);
        public static readonly Color DarkCol = new Color32(62, 35, 23, 255);
        public static readonly Color HelperFur = new Color32(92, 46, 24, 255);   // darker, close to the main beaver's tail

        /// <summary>0..1 movement speed (1 = run).</summary>
        public float Speed01 { get; set; }
        /// <summary>-1 when not biting, else 0..1 progress through the 1-second bite.</summary>
        public float BitePhase { get; set; } = -1f;
        /// <summary>m/s that Speed01 = 1 stands for (main beaver: run speed).</summary>
        public float FullSpeed = 3.0f;

        Transform visual;
        Animator animator;
        PlayableGraph graph;
        AnimationMixerPlayable loco;
        AnimationLayerMixerPlayable layers;
        AnimationClipPlayable idle, walk, run, bite, jump;
        AnimationClip idleClip, walkClip, runClip, biteClip, jumpClip;

        float stepPhase, idleTime, biteWeight, jumpWeight, airTime = -1f;
        float baseScale = 1f, squash, lean, lastYaw;
        bool airborne;
        Transform eyeL, eyeR;
        Vector3 eyeLScale, eyeRScale, eyeLAxis, eyeRAxis;
        float blinkTimer = 2.5f, blinkT = -1f;

        public bool Ready => visual != null && graph.IsValid();

        public void OnJump() { airborne = true; airTime = 0f; squash = 0.16f; }
        public void OnLand() { airborne = false; squash = -0.2f; }

        public void Build(float scale = 1f, Color? furOverride = null, bool tuft = false)
        {
            var prefab = Resources.Load<GameObject>("Beaver/Beaver");
            if (prefab == null) { Debug.LogError("[OMB] Resources/Beaver/Beaver.fbx missing"); return; }
            visual = Instantiate(prefab, transform, false).transform;
            visual.name = "Visual";
            baseScale = scale;
            visual.localScale = Vector3.one * scale;

            // the FBX must face +Z (Unity forward); if the conversion flipped it, turn it around once
            var jaw = Find(visual, "jaw");
            if (jaw != null && transform.InverseTransformPoint(jaw.position).z < 0f) visual.localRotation = Quaternion.Euler(0, 180f, 0);

            // materials by name (clay colours of the reference)
            var fur = furOverride ?? Fur;
            foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                var names = MaterialNames(r);
                for (int i = 0; i < mats.Length; i++) mats[i] = MaterialFor(i < names.Count ? names[i] : "", fur);
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                if (r.name == "Tuft") r.enabled = tuft;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = false;
            }

            eyeL = Find(visual, "eye.L"); eyeR = Find(visual, "eye.R");
            if (eyeL != null) { eyeLScale = eyeL.localScale; eyeLAxis = UpAxis(eyeL); }
            if (eyeR != null) { eyeRScale = eyeR.localScale; eyeRAxis = UpAxis(eyeR); }

            BuildGraph();
            lastYaw = transform.eulerAngles.y;
        }

        // FBX material slots are named Fur / Dark / White / Black / Tuft (see BeaverImport).
        List<string> MaterialNames(Renderer r)
        {
            var list = new List<string>();
            foreach (var m in r.sharedMaterials) list.Add(m != null ? m.name.Replace(" (Instance)", "") : "");
            return list;
        }

        static Material MaterialFor(string name, Color fur)
        {
            if (name.StartsWith("Fur")) return ProtoMaterials.Solid(fur);
            if (name.StartsWith("Dark")) return ProtoMaterials.Solid(DarkCol);
            if (name.StartsWith("White")) return ProtoMaterials.Solid(new Color32(244, 240, 230, 255));
            if (name.StartsWith("Black")) return ProtoMaterials.Solid(new Color32(20, 16, 14, 255));
            if (name.StartsWith("Tuft")) return ProtoMaterials.Solid(fur * 0.82f);
            return ProtoMaterials.Solid(fur);
        }

        static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var r = Find(root.GetChild(i), name);
                if (r != null) return r;
            }
            return null;
        }

        /// <summary>Local axis of a bone that points closest to world up (for a vertical eye squash).</summary>
        static Vector3 UpAxis(Transform t)
        {
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
            Vector3 best = Vector3.up; float bestDot = 0f;
            foreach (var a in axes)
            {
                float d = Mathf.Abs(Vector3.Dot(t.TransformDirection(a), Vector3.up));
                if (d > bestDot) { bestDot = d; best = a; }
            }
            return best;
        }

        void BuildGraph()
        {
            animator = visual.GetComponent<Animator>();
            if (animator == null) animator = visual.gameObject.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            foreach (var c in Resources.LoadAll<AnimationClip>("Beaver/Beaver"))
            {
                if (c.name.StartsWith("__preview")) continue;
                if (c.name.EndsWith("Idle")) idleClip = c;
                else if (c.name.EndsWith("Walk")) walkClip = c;
                else if (c.name.EndsWith("Run")) runClip = c;
                else if (c.name.EndsWith("Bite")) biteClip = c;
                else if (c.name.EndsWith("Jump")) jumpClip = c;
            }
            if (idleClip == null || walkClip == null || runClip == null || biteClip == null || jumpClip == null)
            {
                Debug.LogError("[OMB] Beaver clips missing (Idle/Walk/Run/Bite/Jump)");
                return;
            }

            graph = PlayableGraph.Create("Beaver_" + GetInstanceID());
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "Anim", animator);

            idle = Clip(idleClip); walk = Clip(walkClip); run = Clip(runClip); bite = Clip(biteClip); jump = Clip(jumpClip);
            loco = AnimationMixerPlayable.Create(graph, 3);
            graph.Connect(idle, 0, loco, 0);
            graph.Connect(walk, 0, loco, 1);
            graph.Connect(run, 0, loco, 2);

            layers = AnimationLayerMixerPlayable.Create(graph, 3);
            graph.Connect(loco, 0, layers, 0);
            graph.Connect(bite, 0, layers, 1);
            graph.Connect(jump, 0, layers, 2);
            layers.SetInputWeight(0, 1f);
            layers.SetLayerMaskFromAvatarMask(1, UpperBodyMask(visual));
            output.SetSourcePlayable(layers);
            graph.Play();
        }

        AnimationClipPlayable Clip(AnimationClip c)
        {
            var p = AnimationClipPlayable.Create(graph, c);
            p.SetApplyFootIK(false);
            p.Pause(); // time is driven manually
            return p;
        }

        /// <summary>Bite affects everything except the legs, so stepping continues under a bite.</summary>
        static AvatarMask UpperBodyMask(Transform root)
        {
            var mask = new AvatarMask();
            var paths = new List<string>();
            Collect(root, root, paths);
            mask.transformCount = paths.Count;
            for (int i = 0; i < paths.Count; i++)
            {
                mask.SetTransformPath(i, paths[i]);
                bool leg = paths[i].Contains("thigh.") || paths[i].Contains("foot.");
                mask.SetTransformActive(i, !leg);
            }
            return mask;
        }

        static void Collect(Transform root, Transform t, List<string> paths)
        {
            paths.Add(AnimationUtilityPath(root, t));
            for (int i = 0; i < t.childCount; i++) Collect(root, t.GetChild(i), paths);
        }

        static string AnimationUtilityPath(Transform root, Transform t)
        {
            if (t == root) return "";
            var path = t.name;
            while (t.parent != null && t.parent != root) { t = t.parent; path = t.name + "/" + path; }
            return path;
        }

        void Update()
        {
            if (!Ready) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // ── locomotion: Idle → Walk (0..0.5) → Run (0.5..1), one shared normalized step phase
            float s = Mathf.Clamp01(Speed01);
            float wIdle = 1f - Mathf.Clamp01(s / 0.22f);
            float wRun = Mathf.Clamp01((s - 0.5f) / 0.4f);
            float wWalk = Mathf.Clamp01(1f - wIdle - wRun);
            loco.SetInputWeight(0, wIdle); loco.SetInputWeight(1, wWalk); loco.SetInputWeight(2, wRun);
            float metres = s * FullSpeed / Mathf.Max(0.3f, baseScale);
            float cyclesPerSecond = Mathf.Lerp(metres / 0.75f, metres / 2.4f * 1.6f, wRun); // short legs: quick waddling steps
            stepPhase = Mathf.Repeat(stepPhase + dt * Mathf.Max(cyclesPerSecond, s > 0.01f ? 0.8f : 0f), 1f);
            walk.SetTime(stepPhase * walkClip.length);
            run.SetTime(stepPhase * runClip.length);
            idleTime = Mathf.Repeat(idleTime + dt, idleClip.length);
            idle.SetTime(idleTime);

            // ── bite: exact time from the controller (chomp frame at 0.5 = damage moment)
            float targetBite = BitePhase >= 0f ? 1f : 0f;
            biteWeight = Mathf.MoveTowards(biteWeight, targetBite, dt / 0.12f);
            if (BitePhase >= 0f) bite.SetTime(Mathf.Clamp01(BitePhase) * biteClip.length);
            layers.SetInputWeight(1, biteWeight);

            // ── jump: plays once from take-off, fades out after landing
            if (airTime >= 0f) airTime += dt;
            jumpWeight = Mathf.MoveTowards(jumpWeight, airborne ? 1f : 0f, dt / (airborne ? 0.06f : 0.18f));
            if (airTime >= 0f) jump.SetTime(Mathf.Min(airTime, jumpClip.length));
            if (!airborne && jumpWeight <= 0f) airTime = -1f;
            layers.SetInputWeight(2, jumpWeight);

            graph.Evaluate(0f);
        }

        void LateUpdate()
        {
            if (!Ready) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            // weight shift: lean into turns a little (body inertia), never on the camera's account
            float yaw = transform.eulerAngles.y;
            float yawRate = Mathf.DeltaAngle(lastYaw, yaw) / dt;
            lastYaw = yaw;
            lean = Mathf.Lerp(lean, Mathf.Clamp(-yawRate * 0.025f, -9f, 9f) * Mathf.Clamp01(Speed01 * 3f), dt * 6f);

            // squash & stretch on jump / land (volume-preserving), relaxes back
            squash = Mathf.Lerp(squash, 0f, dt * 9f);
            float sy = 1f + squash, sxz = 1f / Mathf.Sqrt(Mathf.Max(0.5f, sy));
            visual.localScale = new Vector3(sxz, sy, sxz) * baseScale;
            var baseRot = visual.localRotation.eulerAngles.y > 90f ? 180f : 0f;
            visual.localRotation = Quaternion.Euler(0, baseRot, lean);

            // blink every 2.2–5.5 s
            blinkTimer -= dt;
            if (blinkTimer <= 0f) { blinkT = 0f; blinkTimer = Random.Range(2.2f, 5.5f); }
            float open = 1f;
            if (blinkT >= 0f)
            {
                blinkT += dt;
                open = Mathf.Abs(blinkT / 0.16f * 2f - 1f);
                if (blinkT > 0.16f) { blinkT = -1f; open = 1f; }
            }
            Blink(eyeL, eyeLScale, eyeLAxis, open);
            Blink(eyeR, eyeRScale, eyeRAxis, open);
        }

        static void Blink(Transform eye, Vector3 baseScale, Vector3 axis, float open)
        {
            if (eye == null) return;
            var sc = baseScale;
            float f = Mathf.Max(0.08f, open);
            if (axis == Vector3.right) sc.x *= f; else if (axis == Vector3.up) sc.y *= f; else sc.z *= f;
            eye.localScale = sc;
        }

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
