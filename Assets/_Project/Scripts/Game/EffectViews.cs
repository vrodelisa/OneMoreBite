using System.Collections.Generic;
using OneMoreBite.Core;
using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// Draws every running viewer effect from <see cref="EngineState.active"/>.
    /// Woodpecker and helper beavers are Lisa's rigged models; axe, chainsaw, rain and reconstruct are still
    /// TEMPORARY primitive visuals.
    /// Visuals are a pure function of the saved effect state + its time, so "Продолжить" restores them.
    /// Also publishes nick labels: each effect shows the nick of the viewer who sent THAT event.
    /// </summary>
    public class EffectViews : MonoBehaviour
    {
        public struct Label
        {
            public Vector3 world;
            public string nick;
            public ActionKind kind;
            public float alpha;
        }

        public readonly List<Label> Labels = new List<Label>();
        readonly Dictionary<long, EffectVisual> visuals = new Dictionary<long, EffectVisual>();
        readonly HashSet<long> alive = new HashSet<long>();
        GameManager gm;

        void Awake() { gm = GetComponent<GameManager>(); }

        public void Clear()
        {
            foreach (var v in visuals.Values) v.Destroy();
            visuals.Clear();
            Labels.Clear();
        }

        void LateUpdate()
        {
            Labels.Clear();
            var engine = gm != null ? gm.Engine : null;
            if (engine == null || gm.Tree == null) { if (visuals.Count > 0) Clear(); return; }

            alive.Clear();
            var cam = Camera.main;
            foreach (var e in engine.State.active)
            {
                alive.Add(e.uid);
                if (!visuals.TryGetValue(e.uid, out var v))
                {
                    v = EffectVisual.Create(e, gm.Tree, transform);
                    if (v == null) continue;
                    visuals[e.uid] = v;
                }
                v.Sync(e, gm.Tree);
                // a nick is only drawn when its effect is on the camera's side of the trunk (not hidden behind it)
                if (v.HasLabel && cam != null)
                {
                    var toCam = cam.transform.position - gm.Tree.transform.position; toCam.y = 0;
                    var side = v.LabelPos - gm.Tree.transform.position; side.y = 0;
                    bool behindTrunk = side.magnitude < gm.Tree.TrunkRadius + 1.2f && Vector3.Dot(toCam.normalized, side.normalized) < 0.1f;
                    if (!behindTrunk)
                        Labels.Add(new Label { world = v.LabelPos, nick = e.ev?.sender?.nick ?? "", kind = e.kind, alpha = v.LabelAlpha });
                }
            }
            if (visuals.Count != alive.Count)
            {
                var dead = new List<long>();
                foreach (var kv in visuals) if (!alive.Contains(kv.Key)) dead.Add(kv.Key);
                foreach (var id in dead) { visuals[id].Destroy(); visuals.Remove(id); }
            }
        }
    }

    // ───────────────────────────── visuals ─────────────────────────────

    abstract class EffectVisual
    {
        protected GameObject root;
        public virtual bool HasLabel => true;
        public Vector3 LabelPos { get; protected set; }
        public float LabelAlpha { get; protected set; } = 1f;

        public static EffectVisual Create(ActiveEffect e, TreeView tree, Transform parent)
        {
            EffectVisual v;
            switch (e.kind)
            {
                case ActionKind.Axe: v = new AxeVisual(); break;
                case ActionKind.Woodpecker: v = new WoodpeckerVisual(); break;
                case ActionKind.Chainsaw: v = new ChainsawVisual(); break;
                case ActionKind.Helper: v = new HelperVisual(); break;
                case ActionKind.Rain: v = new RainVisual(); break;
                case ActionKind.Reconstruct: v = new ReconstructVisual(); break;
                default: return null; // commands: shown through chips / the counter only
            }
            v.root = new GameObject("Effect_" + e.kind + "_" + e.uid);
            v.root.transform.SetParent(parent, false);
            v.Build(e, tree);
            return v;
        }

        protected abstract void Build(ActiveEffect e, TreeView tree);
        public abstract void Sync(ActiveEffect e, TreeView tree);
        public virtual void Destroy() { if (root != null) Object.Destroy(root); }

        protected static Vector3 Dir(float angleDeg)
        {
            float a = angleDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
        }
        protected static Vector3 Tangent(float angleDeg)
        {
            float a = angleDeg * Mathf.Deg2Rad;
            return new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a));
        }
        protected static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
    }

    class AxeVisual : EffectVisual
    {
        Transform axe;
        protected override void Build(ActiveEffect e, TreeView tree)
        {
            axe = new GameObject("Axe").transform; axe.SetParent(root.transform, false);
            // handle along local +Z (pointing away from the trunk), head at the trunk end
            var handle = ProtoMaterials.Prim(PrimitiveType.Cylinder, axe, new Vector3(0, 0, 0.38f), new Vector3(0.05f, 0.34f, 0.05f), new Color(0.55f, 0.36f, 0.18f), "Handle");
            handle.transform.localRotation = Quaternion.Euler(90, 0, 0);
            ProtoMaterials.Prim(PrimitiveType.Cube, axe, new Vector3(0, 0.07f, 0.03f), new Vector3(0.05f, 0.24f, 0.16f), new Color(0.62f, 0.64f, 0.68f), "Head");
            ProtoMaterials.Prim(PrimitiveType.Cube, axe, new Vector3(0, 0.07f, -0.06f), new Vector3(0.02f, 0.26f, 0.03f), new Color(0.85f, 0.87f, 0.9f), "Edge");
        }

        public override void Sync(ActiveEffect e, TreeView tree)
        {
            var dir = Dir(e.angle);
            var tan = Tangent(e.angle);
            var impact = tree.SurfacePoint(e.angle, tree.NotchY + 0.05f) + dir * 0.02f;
            float sideSign = EffectEngine.DeltaAngle(e.angle, GameManager.Instance.Beaver.AngleDeg) > 0 ? -1f : 1f;
            var start = impact + dir * 2.0f + tan * 1.4f * sideSign + Vector3.up * 1.3f;
            float k = Mathf.Clamp01(e.t / EffectEngine.AxeHitAt);
            // flies in on an arc, spinning, then sticks in the trunk and fades
            var pos = Vector3.Lerp(start, impact, k * k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.5f;
            float spin = (1f - k) * 720f;
            axe.position = pos;
            axe.rotation = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(spin, 0, 0);
            float fade = e.t > 1.0f ? 1f - (e.t - 1.0f) / (EffectEngine.AxeEnd - 1.0f) : 1f;
            axe.localScale = Vector3.one * Mathf.Max(0.01f, fade);
            LabelPos = pos + Vector3.up * 0.45f;
            LabelAlpha = Mathf.Clamp01(fade);
        }
    }

    /// <summary>
    /// The woodpecker's visit, all from the effect's own time (so save / continue resumes mid-flight):
    /// flies into view on the camera side next to the beaver → lands on the trunk → pecks the light wood of the
    /// notch 3×/s (each strike = one engine tick of 1 bite) → takes off and flies away.
    /// Its place on the trunk stays reserved for the whole visit (engine), so nothing else lands there.
    /// </summary>
    class WoodpeckerVisual : EffectVisual
    {
        const float LandDur = 0.6f, TakeOffDur = 0.5f;
        WoodpeckerRig rig;
        Transform tf;
        float side = 1f;

        protected override void Build(ActiveEffect e, TreeView tree)
        {
            tf = root.transform;
            rig = root.AddComponent<WoodpeckerRig>();
            rig.Build();
            // come in from the side away from the beaver, never across it
            var beaver = GameManager.Instance != null ? GameManager.Instance.Beaver : null;
            if (beaver != null) side = EffectEngine.DeltaAngle(beaver.AngleDeg, e.angle) >= 0f ? 1f : -1f;
        }

        static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, float s)
        {
            float u = 1f - s;
            return u * u * a + 2f * u * s * b + s * s * c;
        }
        static Vector3 BezierDir(Vector3 a, Vector3 b, Vector3 c, float s) => 2f * (1f - s) * (b - a) + 2f * s * (c - b);

        static Quaternion Heading(Vector3 v, Quaternion fallback)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(v.normalized, Vector3.up) : fallback;
        }

        public override void Sync(ActiveEffect e, TreeView tree)
        {
            float t = e.t;
            float arrive = EffectEngine.WoodpeckerArrive;
            float flyIn = arrive - LandDur;
            int strikes = EffectEngine.Ticks(e.duration) * GiftSettings.WoodpeckerPerSecond;
            float workEnd = arrive + strikes / (float)GiftSettings.WoodpeckerPerSecond;
            float leave = EffectEngine.WoodpeckerLeave;

            var dir = Dir(e.angle);
            var tan = Tangent(e.angle) * side;
            var up = Vector3.up;
            // perch: facing the trunk, beak tip on the light wood in the middle of the notch at the strike frame
            var q0 = Quaternion.LookRotation(-dir, up);
            var strikePoint = tree.SurfacePoint(e.angle, tree.NotchY + 0.02f) - dir * 0.004f;
            var p0 = strikePoint - q0 * rig.StrikeTipLocal;

            Vector3 pos; Quaternion rot; float scale = 1f;
            if (t < arrive)
            {
                // decelerating curve from up-and-aside into the perch, the last part heading at the trunk
                var a = p0 + dir * 1.7f + tan * 2.2f + up * 1.3f;
                var b = p0 + dir * 0.9f + tan * 0.45f + up * 0.55f;
                float k = Mathf.Clamp01(t / arrive);
                float s = 1f - (1f - k) * (1f - k);
                pos = Bezier(a, b, p0, s);
                var fly = Heading(BezierDir(a, b, p0, Mathf.Min(s, 0.97f)), q0);
                rot = Quaternion.Slerp(fly, q0, Ease((t - flyIn) / LandDur));
                scale = Mathf.Clamp01(t / 0.2f);      // appears with a quick pop at the edge of the view
            }
            else if (t < workEnd)
            {
                pos = p0; rot = q0;
            }
            else
            {
                // push off the bark, then an accelerating climb away, still on the visible side
                var b = p0 + dir * 0.9f + up * 0.5f;
                var c = p0 + dir * 2.2f + tan * 1.2f + up * 2.2f;
                float k = Mathf.Clamp01((t - workEnd) / leave);
                float s = k * k;
                pos = Bezier(p0, b, c, s);
                rot = Quaternion.Slerp(q0, Heading(BezierDir(p0, b, c, Mathf.Max(s, 0.05f)), q0), Ease(k * 2.2f));
                scale = 1f - Mathf.Clamp01((t - (workEnd + leave - 0.25f)) / 0.25f);
            }
            tf.position = pos;
            tf.rotation = rot;
            tf.localScale = Vector3.one * Mathf.Max(0.01f, scale);

            // clip weights: Fly → Land → Peck → TakeOff → Fly, each switch cross-faded
            float wFly = 0, wLand = 0, wPeck = 0, wTake = 0;
            if (t < flyIn) wFly = 1f;
            else if (t < arrive) { wLand = Ease((t - flyIn) / 0.12f); wFly = 1f - wLand; }
            else if (t < workEnd) { wPeck = Ease((t - arrive) / 0.15f); wLand = 1f - wPeck; }
            else if (t < workEnd + TakeOffDur) { wTake = Ease((t - workEnd) / 0.1f); wPeck = 1f - wTake; }
            else { wFly = Ease((t - workEnd - TakeOffDur) / 0.15f); wTake = 1f - wFly; }
            // the peck loop's frame 0 is the strike, so strike k lands exactly on engine tick k (arrive + k/3 s)
            rig.Pose(wFly, wLand, wPeck, wTake, t, t - flyIn, t - arrive, t - workEnd);

            LabelPos = pos + up * 0.42f + dir * 0.1f;
            LabelAlpha = scale;
        }
    }

    class ChainsawVisual : EffectVisual
    {
        Transform saw;
        protected override void Build(ActiveEffect e, TreeView tree)
        {
            saw = new GameObject("Chainsaw").transform; saw.SetParent(root.transform, false);
            ProtoMaterials.Prim(PrimitiveType.Cube, saw, new Vector3(0, 0, 0.32f), new Vector3(0.18f, 0.2f, 0.32f), new Color(0.95f, 0.45f, 0.08f), "Engine");
            ProtoMaterials.Prim(PrimitiveType.Cylinder, saw, new Vector3(0, 0.15f, 0.36f), new Vector3(0.04f, 0.09f, 0.04f), new Color(0.15f, 0.15f, 0.15f), "Handle").transform.localRotation = Quaternion.Euler(0, 0, 90);
            ProtoMaterials.Prim(PrimitiveType.Cube, saw, new Vector3(0, 0, -0.05f), new Vector3(0.03f, 0.09f, 0.48f), new Color(0.7f, 0.72f, 0.75f), "Bar");
            ProtoMaterials.Prim(PrimitiveType.Cube, saw, new Vector3(0, 0, -0.05f), new Vector3(0.035f, 0.105f, 0.46f), new Color(0.25f, 0.25f, 0.27f), "Chain");
        }

        public override void Sync(ActiveEffect e, TreeView tree)
        {
            var dir = Dir(e.angle);
            var cut = tree.SurfacePoint(e.angle, tree.NotchY) + dir * 0.12f;
            int n = EffectEngine.Ticks(e.duration);
            float workEnd = EffectEngine.ChainsawArrive + n;
            float arrive = Ease(e.t / EffectEngine.ChainsawArrive);
            float leave = Ease((e.t - workEnd) / EffectEngine.ChainsawLeave);
            var away = cut + dir * 1.4f + Vector3.up * 0.6f;
            var pos = Vector3.Lerp(Vector3.Lerp(away, cut, arrive), away, leave);
            bool working = e.t > EffectEngine.ChainsawArrive && e.t < workEnd;
            if (working) pos += new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), Random.Range(-1f, 1f)) * 0.008f;
            saw.position = pos;
            saw.rotation = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(working ? Mathf.Sin(e.t * 9f) * 6f : 0f, 0, 0);
            LabelPos = pos + Vector3.up * 0.45f + dir * 0.3f;
            LabelAlpha = 1f - leave;
        }
    }

    class HelperVisual : EffectVisual
    {
        BeaverRig view;
        Transform tf;
        public static readonly Color HelperFur = BeaverRig.HelperFur; // darker, close to the main beaver's tail

        protected override void Build(ActiveEffect e, TreeView tree)
        {
            tf = root.transform;
            view = root.AddComponent<BeaverRig>();
            view.FullSpeed = 1.6f;
            view.Build(0.68f, HelperFur, tuft: true);
        }

        public override void Sync(ActiveEffect e, TreeView tree)
        {
            float trunkR = tree.TrunkRadius;
            float targetR = trunkR + 0.3f; // a little further out so 15 helpers fit around the trunk
            var spawn = new Vector3(e.spawnX, 0, e.spawnZ);
            float spawnR = Mathf.Max(spawn.magnitude, trunkR + 0.3f);
            float spawnA = Mathf.Atan2(e.spawnZ, e.spawnX) * Mathf.Rad2Deg;
            // appear right next to the main beaver (a little outward), then walk around the trunk to its own spot
            spawnR += 0.35f;
            int n = EffectEngine.Ticks(e.duration);
            float walk = EffectEngine.HelperWalk;
            float lastBite = walk + EffectEngine.HelperFirstBite + (n - 1);
            float leaveStart = lastBite + 0.5f;
            float leaveDur = EffectEngine.HelperLeave + 0.5f - 0.5f;

            Vector3 pos; Vector3 face; float speed = 0f; float bite = -1f; float scale = 1f;
            if (e.t < walk)
            {
                float k = Ease(e.t / walk);
                float a = Mathf.LerpAngle(spawnA, e.angle, k);
                float r = Mathf.Lerp(spawnR, targetR, k);
                pos = Dir(a) * r;
                face = (Dir(Mathf.LerpAngle(spawnA, e.angle, Ease((e.t + 0.05f) / walk))) * Mathf.Lerp(spawnR, targetR, Ease((e.t + 0.05f) / walk))) - pos;
                speed = 0.6f;
                scale = Mathf.Clamp01(e.t / 0.25f); // pops in
            }
            else if (e.t < leaveStart)
            {
                pos = Dir(e.angle) * targetR;
                face = -Dir(e.angle);
                float sinceFirst = e.t - (walk + EffectEngine.HelperFirstBite - 0.5f);
                if (sinceFirst >= 0f) bite = Mathf.Repeat(sinceFirst, 1f);
            }
            else
            {
                float k = Mathf.Clamp01((e.t - leaveStart) / Mathf.Max(0.1f, leaveDur));
                pos = Dir(e.angle) * Mathf.Lerp(targetR, targetR + 1.2f, k);
                face = Dir(e.angle);
                speed = 0.6f;
                scale = 1f - k;
            }
            tf.position = pos;
            if (face.sqrMagnitude > 1e-5f) tf.rotation = Quaternion.LookRotation(new Vector3(face.x, 0, face.z), Vector3.up);
            tf.localScale = Vector3.one * Mathf.Max(0.01f, scale);
            view.Speed01 = speed;
            view.BitePhase = bite;
            LabelPos = pos + Vector3.up * 0.82f;
            LabelAlpha = scale;
        }
    }

    class RainVisual : EffectVisual
    {
        ParticleSystem ps;
        public override bool HasLabel => false; // nick is shown on the event plaque
        protected override void Build(ActiveEffect e, TreeView tree)
        {
            root.transform.position = new Vector3(0, 7f, 0);
            ps = root.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false;
            main.startLifetime = 1.1f; main.startSpeed = 7f; main.startSize = 0.03f;
            main.startColor = new Color(0.75f, 0.85f, 1f, 0.7f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 3000;
            var em = ps.emission; em.rateOverTime = 1400;
            // flat box above the glade; Euler(90,0,0) turns the emit direction (+Z) straight down
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(12f, 12f, 0.1f); sh.rotation = new Vector3(90, 0, 0);
            var r = root.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.06f; r.lengthScale = 1f;
            r.sharedMaterial = ProtoMaterials.Transparent(new Color(0.75f, 0.85f, 1f, 0.55f));
            ps.Play();
        }

        public override void Sync(ActiveEffect e, TreeView tree)
        {
            var em = ps.emission;
            em.enabled = e.t < e.duration - 0.6f;
            LabelPos = Vector3.zero;
        }
    }

    class ReconstructVisual : EffectVisual
    {
        ParticleSystem ps;
        public override bool HasLabel => false;
        protected override void Build(ActiveEffect e, TreeView tree)
        {
            root.transform.position = new Vector3(0, 0.1f, 0);
            ps = root.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = false;
            main.startLifetime = 1.6f; main.startSpeed = 0.9f; main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.45f, 0.9f), new Color(0.55f, 1f, 0.55f, 0.9f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.15f;
            var em = ps.emission; em.rateOverTime = 90;
            // ring of sparkles rising around the trunk: Euler(-90,0,0) turns the emit direction (+Z) up
            float d = (tree.TrunkRadius + 0.25f) * 2f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(d, d, 0.05f); sh.rotation = new Vector3(-90, 0, 0);
            var r = root.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = ProtoMaterials.Transparent(new Color(1f, 0.95f, 0.6f, 0.8f));
            ps.Play();
        }

        public override void Sync(ActiveEffect e, TreeView tree)
        {
            var em = ps.emission;
            em.enabled = e.t < e.duration - 0.4f;
            LabelPos = Vector3.zero;
        }
    }
}
