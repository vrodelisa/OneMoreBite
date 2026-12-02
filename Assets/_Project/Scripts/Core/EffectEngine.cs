using System;
using System.Collections.Generic;

namespace OneMoreBite.Core
{
    /// <summary>One running effect. Fully serializable so "Продолжить" resumes it with the remaining time.</summary>
    [Serializable]
    public class ActiveEffect
    {
        public long uid;
        public ViewerEvent ev;
        public ActionKind kind;
        /// <summary>Seconds since the effect started (only advances while the game runs).</summary>
        public float t;
        /// <summary>Working time in seconds (woodpecker / helper / chainsaw), from settings at start.</summary>
        public float duration;
        /// <summary>Side of the trunk (degrees) where the effect works.</summary>
        public float angle;
        /// <summary>Where a helper appeared (next to the main beaver).</summary>
        public float spawnX, spawnZ;
        /// <summary>Planned total (heal amount, command amount, axe damage).</summary>
        public int total;
        /// <summary>Already applied part of <see cref="total"/> / number of ticks already done.</summary>
        public int applied;
        public int ticks;
    }

    [Serializable]
    public class EngineState
    {
        public List<ActiveEffect> active = new List<ActiveEffect>();
        /// <summary>Axe / woodpecker / chainsaw waiting for a free visible place (FIFO).</summary>
        public List<ViewerEvent> spatialQueue = new List<ViewerEvent>();
        /// <summary>Helpers waiting because 15 are already working (FIFO).</summary>
        public List<ViewerEvent> helperQueue = new List<ViewerEvent>();
        /// <summary>Rain / reconstruct waiting for the previous heal to finish (FIFO).</summary>
        public List<ViewerEvent> healQueue = new List<ViewerEvent>();
        public long nextUid = 1;

        public int QueuedCount => spatialQueue.Count + helperQueue.Count + healQueue.Count;
    }

    /// <summary>Where the beaver and the camera are right now (decides visible places and fall direction).</summary>
    public struct EngineContext
    {
        public float cameraAngleDeg;
        public float beaverAngleDeg;
        public float beaverX, beaverZ;
    }

    public enum NoteKind
    {
        EffectStarted, Hit, IceHit, IceBroken, Warned, Fell, Healed, WarningReset,
        Freeze, Restart, QueueCancelled, EffectEnded, FullDamage, Queued
    }

    public struct EngineNote
    {
        public NoteKind kind;
        public long uid;
        public ActionKind action;
        public ViewerEvent ev;
        public int amount;
        public float angle;
    }

    /// <summary>
    /// Runs every viewer effect through the single progress handler (<see cref="RoundLogic"/>):
    /// queues, free visible places, helper cap, sequential heals, ice, commands and percentages.
    /// Pure C#; the scene only draws what the notes and <see cref="EngineState.active"/> say.
    /// </summary>
    public class EffectEngine
    {
        // timings (seconds since start)
        public const float AxeHitAt = 0.7f, AxeEnd = 1.9f;     // the axe stays stuck in the trunk ~0.8 s, then drops out
        /// <summary>Woodpecker: flies in + lands (arrive), pecks 3×/s for the set seconds, takes off + flies away (leave).
        /// The visible place stays occupied for the whole flight, so nothing else lands on it.</summary>
        public const float WoodpeckerArrive = 1.7f, WoodpeckerLeave = 1.5f;
        public const float ChainsawArrive = 0.7f, ChainsawLeave = 0.6f;
        public const float HelperWalk = 1.2f, HelperFirstBite = 0.5f, HelperLeave = 0.9f;

        public const float VisibleHalfArc = 62f;   // degrees either side of the camera that count as "in view"
        public const float MinSeparation = 24f;    // between axe / woodpecker / chainsaw
        public const float BeaverClearance = 26f;  // keep effects off the main beaver
        /// <summary>The woodpecker sits at the beaver's head height: it needs a wider gap so the beaver never hides it.</summary>
        public const float WoodpeckerBeaverClearance = 55f;   // the bigger woodpecker (0.5 m) stays clear of the bite spot
        /// <summary>The chainsaw is long (0.85 m) and sticks out of the trunk towards the camera side: keep it clear too.</summary>
        public const float ChainsawBeaverClearance = 48f;
        public const float HelperSeparation = 19f;     // candidate spots are 20° apart → 16 spots, enough for 15 helpers

        public EngineState State { get; private set; }
        public GiftSettings Settings { get; set; }
        RoundLogic round;
        readonly Random rng;
        readonly List<EngineNote> notes = new List<EngineNote>();
        bool stopped;

        public EffectEngine(EngineState state, RoundLogic round, GiftSettings settings, Random rng)
        {
            State = state ?? new EngineState();
            if (State.active == null) State.active = new List<ActiveEffect>();
            if (State.spatialQueue == null) State.spatialQueue = new List<ViewerEvent>();
            if (State.helperQueue == null) State.helperQueue = new List<ViewerEvent>();
            if (State.healQueue == null) State.healQueue = new List<ViewerEvent>();
            this.round = round;
            Settings = settings ?? new GiftSettings();
            this.rng = rng ?? new Random();
        }

        public RoundLogic Round { get => round; set => round = value; }
        public IReadOnlyList<EngineNote> Notes => notes;
        public void ClearNotes() => notes.Clear();

        public int ActiveCount(ActionKind k)
        {
            int n = 0;
            foreach (var e in State.active) if (e.kind == k) n++;
            return n;
        }

        static bool IsSpatial(ActionKind k) => k == ActionKind.Axe || k == ActionKind.Woodpecker || k == ActionKind.Chainsaw;
        static bool IsHeal(ActionKind k) => k == ActionKind.Rain || k == ActionKind.Reconstruct;

        // ─────────────────────────── intake ───────────────────────────

        /// <summary>Accept an event that already passed de-duplication and the "active round, not paused" check.</summary>
        public void Accept(ViewerEvent ev, EngineContext ctx)
        {
            if (round == null || round.Data.fallen) return;
            stopped = false;
            switch (ev.action)
            {
                case ActionKind.GiftOnly:
                    return; // coins only (donors top), no game effect
                case ActionKind.Axe:
                case ActionKind.Woodpecker:
                case ActionKind.Chainsaw:
                    State.spatialQueue.Add(ev);
                    break;
                case ActionKind.Helper:
                    State.helperQueue.Add(ev);
                    break;
                case ActionKind.Rain:
                case ActionKind.Reconstruct:
                    State.healQueue.Add(ev);
                    break;
                case ActionKind.Freeze:
                    round.AddIce(GiftSettings.FreezeAmount);
                    Note(NoteKind.Freeze, null, ev, GiftSettings.FreezeAmount, 0);
                    return;
                case ActionKind.FullRestart:
                    CancelAll();
                    Note(NoteKind.Restart, null, ev, 0, 0);
                    return;
                case ActionKind.DamagePercent when ev.value >= 100:
                {
                    var res = round.ApplyFullDamage(ev.sender, ctx.cameraAngleDeg, ctx.beaverAngleDeg);
                    if (res.iceDamage > 0) Note(NoteKind.IceBroken, null, ev, res.iceDamage, ctx.cameraAngleDeg);
                    Note(NoteKind.FullDamage, null, ev, res.woodDamage, ctx.cameraAngleDeg);
                    if (res.fell) { Note(NoteKind.Fell, null, ev, res.woodDamage, ctx.cameraAngleDeg); CancelAll(); }
                    return;
                }
                case ActionKind.DamageAmount:
                case ActionKind.DamagePercent:
                case ActionKind.HealAmount:
                case ActionKind.HealPercent:
                    StartEffect(ev, ctx.cameraAngleDeg, ctx);
                    return;
            }
            Note(NoteKind.Queued, null, ev, 0, 0);
            StartQueued(ctx);
        }

        public int CommandTotal(ViewerEvent ev)
        {
            int full = round.Species.FullAmount;
            switch (ev.action)
            {
                case ActionKind.DamageAmount:
                case ActionKind.HealAmount:
                    return Math.Max(1, ev.value > 0 ? ev.value : 10);
                case ActionKind.DamagePercent:
                case ActionKind.HealPercent:
                {
                    int pct = ev.value > 0 ? ev.value : 10;
                    return Math.Max(1, (int)Math.Round(full * pct / 100.0));
                }
                case ActionKind.Rain: return ev.value > 0 ? ev.value : GiftSettings.RainDefault;
                case ActionKind.Reconstruct: return ev.value > 0 ? ev.value : GiftSettings.ReconstructDefault;
            }
            return 0;
        }

        // ─────────────────────────── queues ───────────────────────────

        void StartQueued(EngineContext ctx)
        {
            if (round == null || round.Data.fallen) return;

            // axe / woodpecker / chainsaw: strictly in order; the head waits for a free visible place
            while (State.spatialQueue.Count > 0)
            {
                var ev = State.spatialQueue[0];
                if (!TryFindSpatialAngle(ev.action, ctx, out float a)) break;
                State.spatialQueue.RemoveAt(0);
                StartEffect(ev, a, ctx);
            }

            // helpers: at most 15 at once
            while (State.helperQueue.Count > 0 && ActiveCount(ActionKind.Helper) < GiftSettings.MaxHelpers)
            {
                if (!TryFindHelperAngle(ctx, out float a)) break;
                var ev = State.helperQueue[0];
                State.helperQueue.RemoveAt(0);
                StartEffect(ev, a, ctx);
            }

            // rain / reconstruct: one after another
            if (State.healQueue.Count > 0 && ActiveCount(ActionKind.Rain) + ActiveCount(ActionKind.Reconstruct) == 0)
            {
                var ev = State.healQueue[0];
                State.healQueue.RemoveAt(0);
                StartEffect(ev, ctx.cameraAngleDeg, ctx);
            }
        }

        void StartEffect(ViewerEvent ev, float angle, EngineContext ctx)
        {
            var e = new ActiveEffect
            {
                uid = State.nextUid++,
                ev = ev,
                kind = ev.action,
                t = 0f,
                angle = Normalize(angle),
                spawnX = ctx.beaverX,
                spawnZ = ctx.beaverZ,
            };
            switch (ev.action)
            {
                case ActionKind.Woodpecker: e.duration = Settings.woodpeckerSeconds; break;
                case ActionKind.Helper: e.duration = Settings.helperSeconds; break;
                case ActionKind.Chainsaw: e.duration = Settings.chainsawSeconds; break;
                case ActionKind.Rain:
                case ActionKind.Reconstruct: e.duration = GiftSettings.HealSeconds; e.total = CommandTotal(ev); break;
                case ActionKind.DamageAmount:
                case ActionKind.DamagePercent:
                case ActionKind.HealAmount:
                case ActionKind.HealPercent: e.duration = GiftSettings.CommandSeconds; e.total = CommandTotal(ev); break;
                case ActionKind.Axe: e.total = rng.Next(GiftSettings.AxeMin, GiftSettings.AxeMax + 1); break;
            }
            State.active.Add(e);
            Note(NoteKind.EffectStarted, e, ev, e.total, e.angle);
        }

        public static int Ticks(float seconds) => Math.Max(1, (int)Math.Round(seconds));

        // ─────────────────────────── visible places ───────────────────────────

        // left or right of the bite, far enough that the beaver's head never hides the axe
        static readonly float[] AxeOffsets = { 48f, -48f, 66f, -66f, 84f, -84f };
        static readonly float[] ToolOffsets = { 0f, -25f, 25f, -50f, 50f, -12f, 12f };

        public bool TryFindSpatialAngle(ActionKind kind, EngineContext ctx, out float angle)
        {
            // the axe flies in left or right of the part of the trunk the beaver is chewing;
            // woodpecker / chainsaw work on the side facing the camera
            var offsets = kind == ActionKind.Axe ? AxeOffsets : ToolOffsets;
            float baseAngle = kind == ActionKind.Axe ? ctx.beaverAngleDeg : ctx.cameraAngleDeg;
            foreach (var off in offsets)
            {
                float a = Normalize(baseAngle + off);
                if (Math.Abs(DeltaAngle(a, ctx.cameraAngleDeg)) > VisibleHalfArc) continue;          // must be in view
                float clearance = kind == ActionKind.Woodpecker ? WoodpeckerBeaverClearance
                                : kind == ActionKind.Chainsaw ? ChainsawBeaverClearance : BeaverClearance;
                if (Math.Abs(DeltaAngle(a, ctx.beaverAngleDeg)) < clearance) continue;                // not on / behind the beaver
                bool free = true;
                foreach (var e in State.active)
                {
                    if (!IsSpatial(e.kind)) continue;
                    if (Math.Abs(DeltaAngle(a, e.angle)) < MinSeparation) { free = false; break; }
                }
                if (free) { angle = a; return true; }
            }
            angle = 0f;
            return false;
        }

        bool TryFindHelperAngle(EngineContext ctx, out float angle)
        {
            // helpers appear next to the main beaver, then go to a free spot around the trunk (any side)
            for (int k = 0; k < 18; k++)
            {
                float step = 30f + 20f * (k / 2);
                float a = Normalize(ctx.beaverAngleDeg + (k % 2 == 0 ? step : -step));
                if (Math.Abs(DeltaAngle(a, ctx.beaverAngleDeg)) < BeaverClearance) continue;
                bool free = true;
                foreach (var e in State.active)
                    if (e.kind == ActionKind.Helper && Math.Abs(DeltaAngle(a, e.angle)) < HelperSeparation) { free = false; break; }
                if (free) { angle = a; return true; }
            }
            angle = 0f;
            return false;
        }

        // ─────────────────────────── time ───────────────────────────

        public void Tick(float dt, EngineContext ctx)
        {
            if (round == null || round.Data.fallen || dt <= 0f) return;
            stopped = false;
            StartQueued(ctx);

            for (int i = 0; i < State.active.Count && !stopped; i++)
            {
                var e = State.active[i];
                e.t += dt;
                bool done = Advance(e, ctx);
                if (stopped) break;
                if (done)
                {
                    State.active.RemoveAt(i); i--;
                    Note(NoteKind.EffectEnded, e, e.ev, e.applied, e.angle);
                }
            }
            if (!stopped) StartQueued(ctx);
        }

        /// <returns>true when the effect has finished.</returns>
        bool Advance(ActiveEffect e, EngineContext ctx)
        {
            switch (e.kind)
            {
                case ActionKind.Axe:
                    if (e.ticks == 0 && e.t >= AxeHitAt) { e.ticks = 1; Hit(e, e.total, ctx); }
                    return e.t >= AxeEnd;

                case ActionKind.Woodpecker:
                    // one bite equivalent per beak strike, WoodpeckerPerSecond strikes per second
                    return Periodic(e, ctx, WoodpeckerArrive, 1f / GiftSettings.WoodpeckerPerSecond, 1, WoodpeckerLeave,
                                    Ticks(e.duration) * GiftSettings.WoodpeckerPerSecond);

                case ActionKind.Chainsaw:
                    return Periodic(e, ctx, ChainsawArrive, 1f, GiftSettings.ChainsawPerSecond, ChainsawLeave);

                case ActionKind.Helper:
                    // first visible bite after walking to the trunk, then one bite per second
                    return Periodic(e, ctx, HelperWalk + HelperFirstBite - 1f, 1f, GiftSettings.HelperPerBite, HelperLeave + 0.5f);

                case ActionKind.Rain:
                case ActionKind.Reconstruct:
                case ActionKind.HealAmount:
                case ActionKind.HealPercent:
                {
                    int target = (int)Math.Floor(e.total * Math.Min(1.0, e.t / e.duration));
                    int delta = target - e.applied;
                    if (delta > 0)
                    {
                        var h = round.ApplyHeal(delta);
                        e.applied = target;
                        if (h.healed > 0) Note(NoteKind.Healed, e, e.ev, h.healed, e.angle);
                        if (h.warningReset) Note(NoteKind.WarningReset, e, e.ev, 0, e.angle);
                    }
                    return e.t >= e.duration;
                }

                case ActionKind.DamageAmount:
                case ActionKind.DamagePercent:
                {
                    int target = (int)Math.Floor(e.total * Math.Min(1.0, e.t / e.duration));
                    int delta = target - e.applied;
                    if (delta > 0) { e.applied = target; Hit(e, delta, ctx); }
                    return e.t >= e.duration;
                }
            }
            return true;
        }

        bool Periodic(ActiveEffect e, EngineContext ctx, float firstAt, float period, int perTick, float leave, int count = -1)
        {
            int n = count > 0 ? count : Ticks(e.duration);
            while (e.ticks < n && e.t >= firstAt + period * (e.ticks + 1))
            {
                e.ticks++;
                Hit(e, perTick, ctx);
                if (stopped) return true;
            }
            return e.ticks >= n && e.t >= firstAt + period * n + leave;
        }

        void Hit(ActiveEffect e, int amount, EngineContext ctx)
        {
            var res = round.ApplyDamage(amount, e.ev.sender, e.angle, ctx.beaverAngleDeg);
            if (res.ignored) return;
            if (res.iceDamage > 0) Note(NoteKind.IceHit, e, e.ev, res.iceDamage, e.angle);
            if (res.iceBroken) Note(NoteKind.IceBroken, e, e.ev, 0, e.angle);
            if (res.woodDamage > 0) Note(NoteKind.Hit, e, e.ev, res.woodDamage, e.angle);
            if (res.warnedNow) Note(NoteKind.Warned, e, e.ev, 0, e.angle);
            if (res.fell)
            {
                Note(NoteKind.Fell, e, e.ev, res.woodDamage, e.angle);
                CancelAll();
            }
        }

        /// <summary>Tree fell or full restart: queued actions are annulled, running effects stop.</summary>
        public void CancelAll()
        {
            int queued = State.QueuedCount;
            State.spatialQueue.Clear();
            State.helperQueue.Clear();
            State.healQueue.Clear();
            State.active.Clear();
            stopped = true;
            if (queued > 0) Note(NoteKind.QueueCancelled, null, null, queued, 0);
        }

        void Note(NoteKind k, ActiveEffect e, ViewerEvent ev, int amount, float angle)
        {
            notes.Add(new EngineNote { kind = k, uid = e?.uid ?? 0, action = ev?.action ?? default, ev = ev, amount = amount, angle = angle });
        }

        public static float Normalize(float a) { a %= 360f; return a < 0 ? a + 360f : a; }
        public static float DeltaAngle(float a, float b)
        {
            float d = (b - a) % 360f;
            if (d > 180f) d -= 360f;
            if (d < -180f) d += 360f;
            return d;
        }
    }

    /// <summary>Remembers processed event ids so a re-delivered copy never runs twice.</summary>
    [Serializable]
    public class EventDeduper
    {
        public const int Capacity = 5000;
        public List<string> ids = new List<string>();
        [NonSerialized] HashSet<string> set;

        HashSet<string> Set
        {
            get
            {
                if (set == null) set = new HashSet<string>(ids ?? (ids = new List<string>()));
                return set;
            }
        }

        /// <returns>false if this id was already seen.</returns>
        public bool TryAdd(string id)
        {
            if (string.IsNullOrEmpty(id)) return true; // no id → cannot dedupe (treated as unique)
            if (!Set.Add(id)) return false;
            ids.Add(id);
            if (ids.Count > Capacity)
            {
                set.Remove(ids[0]);
                ids.RemoveAt(0);
            }
            return true;
        }

        public bool Contains(string id) => !string.IsNullOrEmpty(id) && Set.Contains(id);
    }
}
