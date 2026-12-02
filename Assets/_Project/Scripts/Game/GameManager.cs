using System.Collections;
using OneMoreBite.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OneMoreBite.Game
{
    public enum GameState { Menu, TreeSelect, Playing, Paused, Falling, Winner, Stats }

    /// <summary>
    /// Bootstraps the scene and runs the round flow:
    /// menu → playing ⇄ pause → falling → winner plaque → stats → repeat / choose tree.
    /// All damage goes through <see cref="RoundLogic"/>.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        public GameState State { get; private set; } = GameState.Menu;
        public RoundLogic Round { get; private set; }
        public TreeView Tree { get; private set; }
        public BeaverController Beaver { get; private set; }
        public OrbitCamera Cam { get; private set; }
        public GameHud Hud { get; private set; }

        const float AutosaveInterval = 5f;
        float autosaveTimer;
        ParticleSystem chips;
        readonly System.Random rng = new System.Random();

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            Application.targetFrameRate = 60;

            var env = new GameObject("Environment").AddComponent<BirchEnvironment>();
            env.Build();

            Tree = new GameObject("Tree").AddComponent<TreeView>();
            Tree.Build(TreeId.Birch);

            var camGo = Camera.main != null ? Camera.main.gameObject : new GameObject("Main Camera", typeof(Camera));
            camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>();
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            Cam = camGo.GetComponent<OrbitCamera>();
            if (Cam == null) Cam = camGo.AddComponent<OrbitCamera>();

            var beaverGo = new GameObject("Beaver");
            beaverGo.AddComponent<BeaverView>().Build();
            Beaver = beaverGo.AddComponent<BeaverController>();
            Beaver.cameraTransform = camGo.transform;
            Beaver.trunkRadius = Tree.TrunkRadius;
            Beaver.arenaRadius = env.arenaRadius;
            Beaver.BiteLanded += OnBeaverBite;
            Cam.beaver = beaverGo.transform;

            chips = CreateChips();
            Hud = gameObject.AddComponent<GameHud>();

            Beaver.Place(new Vector3(0, 0, -2.2f), 0f);
            EnterMenu();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ───────────────────────── flow ─────────────────────────

        public void EnterMenu()
        {
            if (State == GameState.Playing || State == GameState.Paused) SaveNow();
            Time.timeScale = 1f;
            State = GameState.Menu;
            Beaver.InputEnabled = false;
            Beaver.StopAll();
            Cam.mode = OrbitCamera.Mode.Menu;
            Hud.ResetRoundUi();
        }

        public void OpenTreeSelect() => State = GameState.TreeSelect;

        public void StartNewRound(TreeId tree)
        {
            StopAllCoroutines();
            Time.timeScale = 1f;
            Round = new RoundLogic(RoundLogic.NewRound(tree, rng), rng);
            Tree.Build(tree);
            Tree.UpdateDamage(Round.Data);
            Beaver.Place(new Vector3(0, 0, -1.6f), 0f);
            Hud.ResetRoundUi();
            EnterPlaying(snapCamera: true);
            SaveNow();
        }

        public bool ContinueSaved()
        {
            var s = SaveSystem.Load();
            if (s == null || s.round == null || s.round.fallen) return false;
            StopAllCoroutines();
            Time.timeScale = 1f;
            Round = new RoundLogic(s.round, rng);
            Tree.Build(s.round.tree);
            Tree.UpdateDamage(Round.Data);
            Beaver.Place(s.beaverPos, s.beaverYaw);
            Hud.ResetRoundUi();
            if (Round.Data.warned) Hud.ShowWarning(pinnedImmediately: true);
            EnterPlaying(snapCamera: false);
            Cam.SnapTo(s.cameraAngle);
            return true;
        }

        void EnterPlaying(bool snapCamera)
        {
            State = GameState.Playing;
            Beaver.InputEnabled = true;
            Cam.mode = OrbitCamera.Mode.Play;
            Cam.trunkRadius = Tree.TrunkRadius;
            Cam.notchY = Tree.NotchY;
            if (snapCamera) Cam.SnapTo(Cam.PlayAngleFor(Beaver.AngleDeg));
            autosaveTimer = AutosaveInterval;
        }

        public void Pause()
        {
            if (State != GameState.Playing) return;
            State = GameState.Paused;
            Beaver.InputEnabled = false;
            Time.timeScale = 0f;
            SaveNow();
        }

        public void Resume()
        {
            if (State != GameState.Paused) return;
            Time.timeScale = 1f;
            State = GameState.Playing;
            Beaver.InputEnabled = true;
        }

        public void RestartCurrentTree() => StartNewRound(Round != null ? Round.Data.tree : TreeId.Birch);

        public void WinnerContinue()
        {
            if (State == GameState.Winner) State = GameState.Stats;
        }

        // ───────────────────────── gameplay ─────────────────────────

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.f11Key.wasPressedThisFrame) ToggleFullscreen();
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    if (State == GameState.Playing) Pause();
                    else if (State == GameState.Paused) Resume();
                }
            }

            if (State == GameState.Playing)
            {
                autosaveTimer -= Time.deltaTime;
                if (autosaveTimer <= 0f) { autosaveTimer = AutosaveInterval; SaveNow(); }
            }
        }

        void OnBeaverBite(float sideAngle)
        {
            if (State != GameState.Playing || Round == null) return;
            ApplyDamage(1, Contributor.Beaver(), sideAngle);
        }

        /// <summary>The single entry point for damage in the scene (bites now, viewer effects in stage 3).</summary>
        public HitResult ApplyDamage(int amount, Contributor who, float sideAngle)
        {
            var res = Round.ApplyDamage(amount, who, sideAngle, Beaver.AngleDeg);
            if (res.ignored) return res;
            if (res.woodDamage > 0)
            {
                Tree.UpdateDamage(Round.Data);
                EmitChips(sideAngle, Mathf.Clamp(res.woodDamage * 6, 6, 40));
            }
            if (res.warnedNow) Hud.ShowWarning(pinnedImmediately: false);
            if (res.fell) BeginFall();
            return res;
        }

        public HealResult ApplyHeal(int amount)
        {
            var res = Round.ApplyHeal(amount);
            if (res.healed > 0) Tree.UpdateDamage(Round.Data);
            if (res.warningReset) Hud.HideWarning();
            return res;
        }

        void BeginFall()
        {
            State = GameState.Falling;
            Beaver.InputEnabled = false;
            Beaver.StopAll();
            SaveSystem.Clear(); // finished tree: the unfinished-round slot is cleared
            Cam.StartFall(Round.Data.fallAngleDeg);
            StartCoroutine(FallSequence());
        }

        IEnumerator FallSequence()
        {
            yield return new WaitForSeconds(0.3f);
            yield return Tree.FallRoutine(Round.Data.fallAngleDeg, () => EmitChips(Round.Data.fallAngleDeg, 30));
            Hud.HideWarning();
            yield return new WaitForSeconds(0.6f);
            State = GameState.Winner;
            Hud.StartConfetti();
        }

        // ───────────────────────── save ─────────────────────────

        public void SaveNow()
        {
            if (Round == null || Round.Data.fallen) return;
            if (State != GameState.Playing && State != GameState.Paused) return;
            SaveSystem.Write(new SaveData
            {
                round = Round.Data,
                beaverPos = Beaver.transform.position,
                beaverYaw = Beaver.transform.eulerAngles.y,
                cameraAngle = Cam.AngleDeg,
                warningPinned = Round.Data.warned,
            });
        }

        void OnApplicationQuit() => SaveNow();

        // ───────────────────────── misc ─────────────────────────

        public static void ToggleFullscreen()
        {
            if (Screen.fullScreenMode == FullScreenMode.Windowed)
            {
                var r = Screen.currentResolution;
                Screen.SetResolution(r.width, r.height, FullScreenMode.FullScreenWindow);
            }
            else
            {
                Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
            }
        }

        ParticleSystem CreateChips()
        {
            var go = new GameObject("WoodChips");
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.06f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.startColor = new ParticleSystem.MinMaxGradient(TrunkMesh.WoodLight, TrunkMesh.WoodDeep);
            main.gravityModifier = 1.4f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 500;
            var em = ps.emission; em.rateOverTime = 0;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 35f; shape.radius = 0.04f;
            var col = ps.collision; col.enabled = true; col.type = ParticleSystemCollisionType.Planes;
            col.AddPlane(new GameObject("ChipsGround").transform); col.dampen = 0.6f; col.bounce = 0.2f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            r.mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
            r.sharedMaterial = ProtoMaterials.VertexColored;
            return ps;
        }

        void EmitChips(float sideAngle, int count)
        {
            if (chips == null) return;
            var p = Tree.SurfacePoint(sideAngle, Tree.NotchY);
            var outward = new Vector3(p.x, 0, p.z).normalized;
            chips.transform.position = p + outward * 0.03f;
            chips.transform.rotation = Quaternion.LookRotation(outward + Vector3.up * 0.6f);
            chips.Emit(count);
        }

        // ───────────────────────── debug (used for automated checks, not shown to players) ─────────────────────────

        /// <summary>Apply N beaver bites instantly at the beaver's current side. For verification only.</summary>
        public string DebugCameraInfo()
        {
            var b = Beaver.transform.position; b.y = 0;
            var c = Cam.transform.position;
            return $"zoom={Cam.Zoom01:F2} target={Cam.ZoomTarget01:F2} camR={new Vector2(c.x, c.z).magnitude:F2} camH={c.y:F2} camToBeaver={Cam.DistanceToBeaver:F2} beaverR={b.magnitude:F2} beaverAngle={Beaver.AngleDeg:F0} camAngle={Mathf.Repeat(Cam.AngleDeg, 360f):F0}";
        }

        public void DebugBites(int n)
        {
            for (int i = 0; i < n && State == GameState.Playing; i++) ApplyDamage(1, Contributor.Beaver(), Beaver.AngleDeg);
        }
    }
}
