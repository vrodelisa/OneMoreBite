using System.Collections;
using System.Collections.Generic;
using OneMoreBite.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OneMoreBite.Game
{
    public enum GameState { Menu, TreeSelect, Playing, Paused, Falling, Winner, Stats }

    public enum ReceiveResult
    {
        Accepted,
        Duplicate,          // same event id delivered again → ignored
        NoActiveRound,      // menu / tree select / falling / winner / stats → annulled
        Paused,             // during pause → annulled
        TestModeMismatch,   // real event while testing, or test event outside the test mode
    }

    /// <summary>
    /// Bootstraps the scene and runs the round flow:
    /// menu → playing ⇄ pause → falling → winner plaque → stats → repeat / choose tree.
    /// All damage and healing go through <see cref="RoundLogic"/>; all viewer actions through
    /// <see cref="ReceiveEvent"/> → <see cref="EffectEngine"/>.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        public GameState State { get; private set; } = GameState.Menu;
        public RoundLogic Round { get; private set; }
        public EffectEngine Engine { get; private set; }
        public TreeView Tree { get; private set; }
        public BeaverController Beaver { get; private set; }
        public OrbitCamera Cam { get; private set; }
        public GameHud Hud { get; private set; }
        public EffectViews Effects { get; private set; }
        public IceView Ice { get; private set; }
        public MapEnvironment Env { get; private set; }
        public GiftSettings Settings { get; private set; }
        public EventDeduper Deduper { get; private set; } = new EventDeduper();

        /// <summary>Sandbox: test events only; nothing is saved; leaving restores the previous round.</summary>
        public bool TestMode { get; private set; }
        string testSnapshotJson;
        bool testStartedFromMenu;

        const float AutosaveInterval = 5f;
        float autosaveTimer;
        ParticleSystem chips;
        readonly System.Random rng = new System.Random();

        /// <summary>Last results of incoming events (newest first) — shown in the test panel.</summary>
        public readonly List<string> EventLog = new List<string>();
        /// <summary>Short-lived plaques for rain / reconstruct / freeze (nick of THAT event's sender).</summary>
        public readonly List<(ActionKind kind, string nick, float until)> EventPlaques = new List<(ActionKind, string, float)>();

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            Application.targetFrameRate = 60;
            Settings = GiftSettingsStore.Load();
            SoundSettings.Apply();
            StatsStore.Load();
            Server = new LocalServer();
            Server.Start(LocalServer.Port);

            Tree = new GameObject("Tree").AddComponent<TreeView>();
            Tree.Build(TreeId.Birch);
            Env = new GameObject("Environment").AddComponent<MapEnvironment>();
            Env.Build(TreeId.Birch, Tree);
            Tree.Landed += Env.OnTreeLanded;
            Ice = new GameObject("Ice").AddComponent<IceView>();
            Ice.Build(Tree.TrunkRadius, 3.9f);

            var camGo = Camera.main != null ? Camera.main.gameObject : new GameObject("Main Camera", typeof(Camera));
            camGo.tag = "MainCamera";
            var cam = camGo.GetComponent<Camera>();
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            Cam = camGo.GetComponent<OrbitCamera>();
            if (Cam == null) Cam = camGo.AddComponent<OrbitCamera>();
            VisualQuality.Apply(cam);

            var beaverGo = new GameObject("Beaver");
            beaverGo.AddComponent<BeaverRig>().Build();
            Beaver = beaverGo.AddComponent<BeaverController>();
            Beaver.cameraTransform = camGo.transform;
            Beaver.trunkRadius = Tree.TrunkRadius;
            Beaver.SurfaceRadius = (a, y) => Tree != null ? Tree.SurfaceRadius(a, y) : Beaver.trunkRadius;
            Beaver.LedgeInfo = () => Tree != null ? (Tree.Ledge, Tree.FloorY) : (false, 0f);
            Beaver.StumpCollider = () => Tree != null ? Tree.StumpCollider : null;
            Beaver.arenaRadius = Env.arenaRadius;
            Beaver.BiteLanded += OnBeaverBite;
            Cam.beaver = beaverGo.transform;

            chips = CreateChips();
            Effects = gameObject.AddComponent<EffectViews>();
            Hud = gameObject.AddComponent<GameHud>();

            Beaver.Place(new Vector3(0, 0, -2.2f), 0f);
            EnterMenu();
        }

        void OnDestroy()
        {
            Server?.Stop();
            if (Instance == this) Instance = null;
        }

        /// <summary>Local HTTP server for the overlays (and the TikFinity links in stage 6).</summary>
        public LocalServer Server { get; private set; }

        // ───────────────────────── flow ─────────────────────────

        public void EnterMenu()
        {
            if (TestMode) ExitTestMode(); // back to the real round first (or to the menu if the test began there)
            if (State == GameState.Menu) return;
            if (State == GameState.Playing || State == GameState.Paused) SaveNow();
            Time.timeScale = 1f;
            State = GameState.Menu;
            Beaver.InputEnabled = false;
            Beaver.StopAll();
            Cam.mode = OrbitCamera.Mode.Menu;
            Engine = null;           // events in the menu are annulled; the saved queue stays in the save file
            Effects.Clear();
            Hud.ResetRoundUi();
        }

        public void OpenTreeSelect() => State = GameState.TreeSelect;

        public void StartNewRound(TreeId tree)
        {
            StopAllCoroutines();
            Time.timeScale = 1f;
            Round = new RoundLogic(RoundLogic.NewRound(tree, rng), rng);
            Engine = new EffectEngine(new EngineState(), Round, Settings, rng);
            Effects.Clear();
            EventPlaques.Clear();
            SetupTree(tree);
            Tree.UpdateDamage(Round.Data);
            Ice.Build(Tree.TrunkRadius, 3.9f);
            Beaver.Place(new Vector3(0, 0, -(Tree.TrunkRadius + 1.3f)), 0f);
            Hud.ResetRoundUi();
            EnterPlaying(snapCamera: true);
            SaveNow();
        }

        public bool ContinueSaved() => RestoreFrom(SaveSystem.Load());

        bool RestoreFrom(SaveData s)
        {
            if (s == null || s.round == null || s.round.fallen) return false;
            StopAllCoroutines();
            Time.timeScale = 1f;
            Round = new RoundLogic(s.round, rng);
            Engine = new EffectEngine(s.engine ?? new EngineState(), Round, Settings, rng);
            if (s.dedupe != null) foreach (var id in s.dedupe.ids) Deduper.TryAdd(id);
            Effects.Clear();
            EventPlaques.Clear();
            SetupTree(s.round.tree);
            Tree.UpdateDamage(Round.Data);
            Ice.Build(Tree.TrunkRadius, 3.9f);
            Ice.SetIce(Round.Data.ice, instant: true);
            Beaver.Place(s.beaverPos, s.beaverYaw);
            Hud.ResetRoundUi();
            if (Round.Data.warned) Hud.ShowWarning(pinnedImmediately: true);
            EnterPlaying(snapCamera: false);
            Cam.SnapTo(s.cameraAngle);
            return true;
        }

        /// <summary>Builds the tree of this round and its location, and sizes the beaver's and the camera's world to it.</summary>
        void SetupTree(TreeId id)
        {
            Tree.Build(id);
            Env.Build(id, Tree);
            Beaver.trunkRadius = Tree.TrunkRadius;
            Beaver.arenaRadius = Env.arenaRadius;
            Cam.trunkRadius = Tree.TrunkRadius;
            Cam.notchY = Tree.NotchY;
            Cam.fallDistance = Tree.Look.FallDistance;
            Cam.fallHeight = Tree.Look.FallHeight;
            Cam.treeHeight = Tree.Height;
            Cam.solidRadius = Tree.SolidRadiusAt;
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
            if (State != GameState.Winner) return;
            if (TestMode) { ExitTestMode(); return; } // a test fall never reaches stats / tops
            State = GameState.Stats;
        }

        // ───────────────────────── test mode ─────────────────────────

        public void EnterTestMode()
        {
            if (TestMode) return;
            if (State == GameState.Paused) Resume();
            if (State == GameState.Playing)
            {
                testSnapshotJson = JsonUtility.ToJson(CreateSaveData());
                testStartedFromMenu = false;
                SaveNow();                       // make sure the real slot holds the state before the test
                SaveSystem.Suspended = true;
                TestMode = true;
            }
            else
            {
                testSnapshotJson = null;
                testStartedFromMenu = true;
                SaveSystem.Suspended = true;
                TestMode = true;
                StartNewRound(TreeId.Birch);     // sandbox tree, not saved
            }
            Log("ТЕСТ: начат (сохранение и рейтинги не меняются)");
        }

        public void ExitTestMode()
        {
            if (!TestMode) return;
            TestMode = false;
            StopAllCoroutines();
            Effects.Clear();
            EventPlaques.Clear();
            if (!testStartedFromMenu && testSnapshotJson != null)
            {
                var snap = JsonUtility.FromJson<SaveData>(testSnapshotJson);
                RestoreFrom(snap);
                SaveSystem.Suspended = false;
                Log("ТЕСТ: завершён, раунд восстановлен");
            }
            else
            {
                SaveSystem.Suspended = false;
                Round = null;
                EnterMenu();
                Log("ТЕСТ: завершён");
            }
            testSnapshotJson = null;
        }

        // ───────────────────────── viewer events ─────────────────────────

        EngineContext Ctx()
        {
            var p = Beaver.transform.position;
            return new EngineContext
            {
                cameraAngleDeg = EffectEngine.Normalize(Cam.AngleDeg),
                beaverAngleDeg = Beaver.AngleDeg,
                beaverX = p.x,
                beaverZ = p.z,
            };
        }

        /// <summary>
        /// The ONLY entry point for gifts / follows / link commands (TikFinity in stage 6, the simulator now).
        /// Each event keeps its own id, viewer id, nick and avatar all the way to the effect and the winner plaque.
        /// </summary>
        public ReceiveResult ReceiveEvent(ViewerEvent ev)
        {
            ReceiveResult r;
            if (!Deduper.TryAdd(ev.eventId)) r = ReceiveResult.Duplicate;
            else if (ev.isTest != TestMode) r = ReceiveResult.TestModeMismatch;
            else if (State == GameState.Paused) r = ReceiveResult.Paused;
            else if (State != GameState.Playing || Round == null || Engine == null || Round.Data.fallen) r = ReceiveResult.NoActiveRound;
            else
            {
                r = ReceiveResult.Accepted;
                // coins count for the current stream as soon as the gift is accepted in an active round —
                // even if its queued action is annulled later by the fall (concept). Test gifts never count.
                if (!ev.isTest && ev.coins > 0) StatsStore.AddCoins(ev.sender, ev.coins);
                Engine.Accept(ev, Ctx());
                ProcessNotes();
            }
            Log($"{ResultText(r)}: {ViewerEvent.Segment(ev.action)}{(ev.value != 0 ? " " + ev.value : "")}{(ev.coins != 0 ? " (" + ev.coins + " мон.)" : "")} от @{ev.sender?.nick} [{ev.eventId}]");
            return r;
        }

        static string ResultText(ReceiveResult r)
        {
            switch (r)
            {
                case ReceiveResult.Accepted: return Loc.Get("r_accepted");
                case ReceiveResult.Duplicate: return Loc.Get("r_duplicate");
                case ReceiveResult.NoActiveRound: return Loc.Get("r_noround");
                case ReceiveResult.Paused: return Loc.Get("r_paused");
                default: return Loc.Get("r_mode");
            }
        }

        public void Log(string s)
        {
            EventLog.Insert(0, s);
            if (EventLog.Count > 12) EventLog.RemoveAt(EventLog.Count - 1);
        }

        void ProcessNotes()
        {
            if (Engine == null) return;
            bool damageChanged = false, fell = false, restart = false;
            foreach (var n in Engine.Notes)
            {
                switch (n.kind)
                {
                    case NoteKind.Hit:
                        damageChanged = true;
                        EmitChips(n.angle, Mathf.Clamp(n.amount * 4, 6, 40));
                        break;
                    case NoteKind.FullDamage:
                        damageChanged = true;
                        EmitChips(n.angle, 40);
                        break;
                    case NoteKind.Healed:
                        damageChanged = true;
                        break;
                    case NoteKind.IceHit:
                        Ice.Hit();
                        break;
                    case NoteKind.IceBroken:
                        Ice.Shatter();
                        break;
                    case NoteKind.Freeze:
                        EventPlaques.Add((ActionKind.Freeze, n.ev.sender?.nick, Time.time + 3.5f));
                        break;
                    case NoteKind.Warned:
                        Hud.ShowWarning(pinnedImmediately: false);
                        break;
                    case NoteKind.WarningReset:
                        Hud.HideWarning();
                        break;
                    case NoteKind.QueueCancelled:
                        Log($"очередь аннулирована: {n.amount}");
                        break;
                    case NoteKind.Fell:
                        fell = true;
                        break;
                    case NoteKind.Restart:
                        restart = true;
                        break;
                }
            }
            Engine.ClearNotes();
            if (damageChanged) Tree.UpdateDamage(Round.Data);
            Ice.SetIce(Round.Data.ice);
            if (restart) { RestartCurrentTree(); return; }
            if (fell) BeginFall();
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
                if (Engine != null)
                {
                    Engine.Settings = Settings;
                    Engine.Tick(Time.deltaTime, Ctx());
                    ProcessNotes();
                }
                autosaveTimer -= Time.deltaTime;
                if (autosaveTimer <= 0f) { autosaveTimer = AutosaveInterval; SaveNow(); }
            }
            EventPlaques.RemoveAll(p => p.until < Time.time);
        }

        void OnBeaverBite(float sideAngle)
        {
            if (State != GameState.Playing || Round == null) return;
            lastBiteHeight = Beaver.transform.position.y + 0.46f;
            ApplyDamage(1, Contributor.Beaver(), sideAngle);
            lastBiteHeight = -1f;
        }

        float lastBiteHeight = -1f;

        /// <summary>Damage from the main beaver's own bite (viewer effects go through the engine).</summary>
        public HitResult ApplyDamage(int amount, Contributor who, float sideAngle)
        {
            var res = Round.ApplyDamage(amount, who, sideAngle, Beaver.AngleDeg);
            if (res.ignored) return res;
            if (res.iceDamage > 0) Ice.Hit();
            if (res.iceBroken) Ice.Shatter();
            Ice.SetIce(Round.Data.ice);
            if (res.woodDamage > 0)
            {
                Tree.UpdateDamage(Round.Data);
                EmitChips(sideAngle, Mathf.Clamp(res.woodDamage * 6, 6, 40));
            }
            if (res.warnedNow) Hud.ShowWarning(pinnedImmediately: false);
            if (res.fell)
            {
                Engine?.CancelAll();
                Engine?.ClearNotes();
                BeginFall();
            }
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
            if (State == GameState.Falling) return;
            State = GameState.Falling;
            Beaver.InputEnabled = false;
            Beaver.StopAll();
            SaveSystem.Clear(); // finished tree: the unfinished-round slot is cleared (no-op in test mode)
            if (!TestMode) StatsStore.RecordWin(Round.Data.winner); // Beaver is ignored inside; tests never count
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

        SaveData CreateSaveData() => new SaveData
        {
            round = Round.Data,
            engine = Engine?.State,
            dedupe = Deduper,
            beaverPos = Beaver.transform.position,
            beaverYaw = Beaver.transform.eulerAngles.y,
            cameraAngle = Cam.AngleDeg,
            warningPinned = Round.Data.warned,
        };

        public void SaveNow()
        {
            if (Round == null || Round.Data.fallen) return;
            if (State != GameState.Playing && State != GameState.Paused) return;
            SaveSystem.Write(CreateSaveData());
        }

        void OnApplicationQuit()
        {
            if (TestMode) return; // the test sandbox is never saved; the real slot already holds the pre-test state
            SaveNow();
        }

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

        public void SaveSettings() => GiftSettingsStore.Save(Settings);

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
            main.maxParticles = 800;
            var em = ps.emission; em.rateOverTime = 0;
            var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 35f; shape.radius = 0.04f;
            var col = ps.collision; col.enabled = true; col.type = ParticleSystemCollisionType.Planes;
            col.AddPlane(new GameObject("ChipsGround").transform); col.dampen = 0.6f; col.bounce = 0.2f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            r.mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
            // light fresh wood (per-particle colours do not reach this material on mesh particles)
            r.sharedMaterial = ProtoMaterials.Solid(Color.Lerp(TrunkMesh.WoodLight, TrunkMesh.WoodDeep, 0.35f));
            return ps;
        }

        void EmitChips(float sideAngle, int count)
        {
            if (chips == null) return;
            var p = Tree.SurfacePoint(sideAngle, lastBiteHeight > 0f ? lastBiteHeight : Tree.NotchY);
            var outward = new Vector3(p.x, 0, p.z).normalized;
            chips.transform.position = p + outward * 0.03f;
            chips.transform.rotation = Quaternion.LookRotation(outward + Vector3.up * 0.6f);
            chips.Emit(count);
        }

        // ───────────────────────── debug (used for automated checks, not shown to players) ─────────────────────────

        public string DebugCameraInfo()
        {
            var b = Beaver.transform.position; b.y = 0;
            var c = Cam.transform.position;
            return $"zoom={Cam.Zoom01:F2} target={Cam.ZoomTarget01:F2} camR={new Vector2(c.x, c.z).magnitude:F2} camH={c.y:F2} camToBeaver={Cam.DistanceToBeaver:F2} beaverR={b.magnitude:F2} beaverAngle={Beaver.AngleDeg:F0} camAngle={Mathf.Repeat(Cam.AngleDeg, 360f):F0}";
        }

        /// <summary>Apply N beaver bites instantly at the beaver's current side. For verification only.</summary>
        public void DebugBites(int n)
        {
            for (int i = 0; i < n && State == GameState.Playing; i++) ApplyDamage(1, Contributor.Beaver(), Beaver.AngleDeg);
        }
    }

    /// <summary>"Время работы подарков" — persisted between launches, independent of the round save.</summary>
    public static class GiftSettingsStore
    {
        public static GiftSettings Load() => new GiftSettings
        {
            woodpeckerSeconds = PlayerPrefs.GetFloat("omb_woodpecker_s", 10f),
            helperSeconds = PlayerPrefs.GetFloat("omb_helper_s", 10f),
            chainsawSeconds = PlayerPrefs.GetFloat("omb_chainsaw_s", 5f),
        };

        public static void Save(GiftSettings s)
        {
            PlayerPrefs.SetFloat("omb_woodpecker_s", s.woodpeckerSeconds);
            PlayerPrefs.SetFloat("omb_helper_s", s.helperSeconds);
            PlayerPrefs.SetFloat("omb_chainsaw_s", s.chainsawSeconds);
            PlayerPrefs.Save();
        }
    }
}
