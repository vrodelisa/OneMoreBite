using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Lisa's woodpecker (Tripo model, lightened and rigged by Art/Source/Tripo/rig_woodpecker.py →
    /// Resources/Woodpecker/Woodpecker.fbx). Four clips mixed by weight with times set from outside, so the
    /// whole visit is a pure function of the effect's time (save / continue restores it exactly):
    ///   Fly (0.4 s flap loop) · Land (0.6 s) · Peck (1/3 s loop, beak strike at t = 0) · TakeOff (0.5 s).
    /// </summary>
    public class WoodpeckerRig : MonoBehaviour
    {
        public enum Clip { Fly, Land, Peck, TakeOff }

        Transform visual;
        Animator animator;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        readonly AnimationClipPlayable[] playables = new AnimationClipPlayable[4];
        readonly AnimationClip[] clips = new AnimationClip[4];

        /// <summary>Beak tip at the strike frame, in this object's local space (perch placement).</summary>
        public Vector3 StrikeTipLocal { get; private set; }
        /// <summary>Model scale in the game: 0.36 m × 1.4 ≈ 0.5 m — arrival, landing and pecking read clearly,
        /// still well smaller than the 0.8 m beaver. The perch is computed from the scaled beak tip.</summary>
        public const float Size = 1.4f;
        public float Length(Clip c) => clips[(int)c] != null ? clips[(int)c].length : 0.3f;
        public bool Ready => visual != null && graph.IsValid();

        public void Build()
        {
            var prefab = Resources.Load<GameObject>("Woodpecker/Woodpecker");
            if (prefab == null) { Debug.LogError("[OMB] Resources/Woodpecker/Woodpecker.fbx missing"); return; }
            visual = Instantiate(prefab, transform, false).transform;
            visual.name = "Visual";
            visual.localScale = Vector3.one * Size;

            var mat = CharacterMaterials.Get("Woodpecker", "woodpecker", Color.white);
            foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true; // flies far from its root bounds
            }

            animator = visual.GetComponent<Animator>();
            if (animator == null) animator = visual.gameObject.AddComponent<Animator>();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            foreach (var c in Resources.LoadAll<AnimationClip>("Woodpecker/Woodpecker"))
            {
                if (c.name.StartsWith("__preview")) continue;
                if (c.name.EndsWith("TakeOff")) clips[(int)Clip.TakeOff] = c;
                else if (c.name.EndsWith("Fly")) clips[(int)Clip.Fly] = c;
                else if (c.name.EndsWith("Land")) clips[(int)Clip.Land] = c;
                else if (c.name.EndsWith("Peck")) clips[(int)Clip.Peck] = c;
            }
            foreach (var c in clips)
                if (c == null) { Debug.LogError("[OMB] Woodpecker clips missing (Fly/Land/Peck/TakeOff)"); return; }

            graph = PlayableGraph.Create("Woodpecker_" + GetInstanceID());
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "Anim", animator);
            mixer = AnimationMixerPlayable.Create(graph, 4);
            for (int i = 0; i < 4; i++)
            {
                playables[i] = AnimationClipPlayable.Create(graph, clips[i]);
                playables[i].SetApplyFootIK(false);
                playables[i].Pause();
                graph.Connect(playables[i], 0, mixer, i);
            }
            output.SetSourcePlayable(mixer);
            graph.Play();

            // the FBX must face +Z; measure the beak at the strike frame (also tells us the facing)
            var tip = Find(visual, "beakTip");
            Pose(0f, 0f, 1f, 0f, 0f, 0f, 0f, 0f);
            if (tip != null && transform.InverseTransformPoint(tip.position).z < 0f)
            {
                visual.localRotation = Quaternion.Euler(0, 180f, 0);
                Pose(0f, 0f, 1f, 0f, 0f, 0f, 0f, 0f);
            }
            StrikeTipLocal = tip != null ? transform.InverseTransformPoint(tip.position) : new Vector3(0, 0.07f, 0.17f);
        }

        /// <summary>Weights (normalised here) and clip times in seconds.</summary>
        public void Pose(float wFly, float wLand, float wPeck, float wTake, float tFly, float tLand, float tPeck, float tTake)
        {
            if (!Ready) return;
            float sum = Mathf.Max(1e-4f, wFly + wLand + wPeck + wTake);
            mixer.SetInputWeight(0, wFly / sum); mixer.SetInputWeight(1, wLand / sum);
            mixer.SetInputWeight(2, wPeck / sum); mixer.SetInputWeight(3, wTake / sum);
            playables[0].SetTime(Mathf.Repeat(tFly, Length(Clip.Fly)));
            playables[1].SetTime(Mathf.Clamp(tLand, 0f, Length(Clip.Land)));
            playables[2].SetTime(Mathf.Repeat(tPeck, Length(Clip.Peck)));
            playables[3].SetTime(Mathf.Clamp(tTake, 0f, Length(Clip.TakeOff)));
            graph.Evaluate(0f);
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

        void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
