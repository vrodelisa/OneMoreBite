using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OneMoreBite.Core;
using UnityEngine;

namespace OneMoreBite.Tests
{
    public class EffectEngineTests
    {
        static EngineContext Ctx(float beaver = 270f, float cam = 294f) => new EngineContext
        {
            beaverAngleDeg = beaver, cameraAngleDeg = cam,
            beaverX = Mathf.Cos(beaver * Mathf.Deg2Rad) * 0.62f, beaverZ = Mathf.Sin(beaver * Mathf.Deg2Rad) * 0.62f
        };

        static (RoundLogic round, EffectEngine eng) Make(int seed = 1, TreeId tree = TreeId.Birch)
        {
            var rng = new System.Random(seed);
            var round = new RoundLogic(RoundLogic.NewRound(tree, rng), rng);
            round.Data.warnAt = 100000; // keep the tree standing unless a test wants otherwise
            var eng = new EffectEngine(new EngineState(), round, new GiftSettings(), new System.Random(seed));
            return (round, eng);
        }

        static int evCounter;
        static ViewerEvent Ev(ActionKind k, string viewerId, string nick, int value = 0, string id = null) => new ViewerEvent
        {
            eventId = id ?? ("e" + (++evCounter)), action = k, sender = Contributor.Viewer(viewerId, nick, "https://a/" + viewerId), value = value
        };

        static void Run(EffectEngine eng, float seconds, EngineContext ctx, float step = 0.05f)
        {
            for (float t = 0; t < seconds; t += step) eng.Tick(step, ctx);
        }

        [Test]
        public void WoodpeckerStrikesOneBiteThreeTimesPerSecondAfterLanding()
        {
            var (round, eng) = Make();
            eng.Accept(Ev(ActionKind.Woodpecker, "w", "дятел"), Ctx());
            Run(eng, EffectEngine.WoodpeckerArrive + 0.02f, Ctx(), 0.01f);
            Assert.AreEqual(0, round.Data.progress, "no damage while flying in and landing");
            Run(eng, 1f / 3f, Ctx(), 0.01f);
            Assert.AreEqual(1, round.Data.progress, "first beak strike = 1 bite");
            Run(eng, 1f, Ctx(), 0.01f);
            Assert.AreEqual(4, round.Data.progress, "3 strikes per second");
            Run(eng, 10f, Ctx(), 0.01f);
            Assert.AreEqual(30, round.Data.progress, "10 s default = 30 bites");
            Assert.AreEqual(1, eng.State.active.Count, "still flying away: its place stays taken");
            Run(eng, EffectEngine.WoodpeckerLeave, Ctx(), 0.01f);
            Assert.AreEqual(0, eng.State.active.Count);
            Assert.AreEqual(30, round.Data.progress);
        }

        [Test]
        public void TwoFollowsGiveTwoAxesEachWithOwnNick()
        {
            var (round, eng) = Make();
            eng.Accept(Ev(ActionKind.Axe, "a", "ёжик"), Ctx());
            eng.Accept(Ev(ActionKind.Axe, "b", "зайчик"), Ctx());
            var started = eng.Notes.Where(n => n.kind == NoteKind.EffectStarted).Select(n => n.ev.sender.nick).ToList();
            CollectionAssert.AreEquivalent(new[] { "ёжик", "зайчик" }, started);
            Run(eng, 2f, Ctx());
            var hits = eng.Notes.Where(n => n.kind == NoteKind.Hit).ToList();
            Assert.AreEqual(2, hits.Count);
            foreach (var h in hits) Assert.That(h.amount, Is.InRange(3, 5));
            Assert.AreEqual(2, round.TopContributors(5).Count);
            Assert.AreEqual(hits.Sum(h => h.amount), round.Data.progress);
        }

        [Test]
        public void SameGiftFromTwoViewersKeepsSeparateNicksInQueueAndAfterSave()
        {
            var (round, eng) = Make();
            // fill every visible place so the next woodpecker has to wait
            for (int i = 0; i < 8; i++) eng.Accept(Ev(ActionKind.Woodpecker, "v" + i, "viewer" + i), Ctx());
            eng.Accept(Ev(ActionKind.Woodpecker, "A", "Алиса"), Ctx());
            eng.Accept(Ev(ActionKind.Woodpecker, "B", "Боб"), Ctx());
            Assert.Greater(eng.State.spatialQueue.Count, 1);
            var queuedNicks = eng.State.spatialQueue.Select(e => e.sender.nick).ToList();
            Assert.Contains("Алиса", queuedNicks);
            Assert.Contains("Боб", queuedNicks);

            // save / load round-trip of the whole engine state
            string json = JsonUtility.ToJson(eng.State);
            var restored = JsonUtility.FromJson<EngineState>(json);
            var eng2 = new EffectEngine(restored, round, new GiftSettings(), new System.Random(5));
            eng2.ClearNotes();
            Run(eng2, 150f, Ctx());   // 10 woodpeckers × (fly in + 10 s + fly away), only a few visible places
            var startedNicks = eng2.Notes.Where(n => n.kind == NoteKind.EffectStarted).Select(n => n.ev.sender.nick).ToList();
            Assert.Contains("Алиса", startedNicks);
            Assert.Contains("Боб", startedNicks);
            // each woodpecker's damage is credited to its own sender
            var top = round.TopContributors(20);
            Assert.AreEqual(30, top.First(c => c.viewerId == "A").amount);
            Assert.AreEqual(30, top.First(c => c.viewerId == "B").amount);
            Assert.AreEqual("Алиса", top.First(c => c.viewerId == "A").nick);
        }

        [Test]
        public void DuplicateDeliveryIsIgnoredButTwoEventsOfSameViewerAreNot()
        {
            var d = new EventDeduper();
            Assert.IsTrue(d.TryAdd("follow-1"));
            Assert.IsFalse(d.TryAdd("follow-1"));   // same event delivered again
            Assert.IsTrue(d.TryAdd("follow-2"));    // second follow of the same viewer is a separate event
            var restored = JsonUtility.FromJson<EventDeduper>(JsonUtility.ToJson(d));
            Assert.IsFalse(restored.TryAdd("follow-1"));
        }

        [Test]
        public void AtMostFifteenHelpersRestWait()
        {
            var (round, eng) = Make();
            for (int i = 0; i < 20; i++) eng.Accept(Ev(ActionKind.Helper, "h" + i, "helper" + i), Ctx());
            Assert.AreEqual(15, eng.ActiveCount(ActionKind.Helper));
            Assert.AreEqual(5, eng.State.helperQueue.Count);
            // helpers keep distinct sides of the trunk
            var angles = eng.State.active.Where(e => e.kind == ActionKind.Helper).Select(e => e.angle).ToList();
            for (int i = 0; i < angles.Count; i++)
                for (int j = i + 1; j < angles.Count; j++)
                    Assert.GreaterOrEqual(Mathf.Abs(EffectEngine.DeltaAngle(angles[i], angles[j])), EffectEngine.HelperSeparation - 0.01f);
            Run(eng, 13f, Ctx());
            // first wave finished; waiting helpers started with full time
            Assert.AreEqual(5, eng.ActiveCount(ActionKind.Helper));
            Assert.AreEqual(0, eng.State.helperQueue.Count);
            Run(eng, 13f, Ctx());
            Assert.AreEqual(20 * 10 * 2, round.Data.progress); // 20 helpers × 10 bites × 2
        }

        [Test]
        public void ToolsNeverShareAPlaceAndStayInView()
        {
            var (round, eng) = Make();
            var ctx = Ctx();
            for (int i = 0; i < 12; i++) eng.Accept(Ev(i % 2 == 0 ? ActionKind.Chainsaw : ActionKind.Woodpecker, "x" + i, "x" + i), ctx);
            var spatial = eng.State.active.Where(e => e.kind == ActionKind.Chainsaw || e.kind == ActionKind.Woodpecker).ToList();
            Assert.Greater(spatial.Count, 1);
            Assert.Greater(eng.State.spatialQueue.Count, 0);
            for (int i = 0; i < spatial.Count; i++)
            {
                Assert.LessOrEqual(Mathf.Abs(EffectEngine.DeltaAngle(spatial[i].angle, ctx.cameraAngleDeg)), EffectEngine.VisibleHalfArc + 0.01f);
                Assert.GreaterOrEqual(Mathf.Abs(EffectEngine.DeltaAngle(spatial[i].angle, ctx.beaverAngleDeg)), EffectEngine.BeaverClearance - 0.01f);
                for (int j = i + 1; j < spatial.Count; j++)
                    Assert.GreaterOrEqual(Mathf.Abs(EffectEngine.DeltaAngle(spatial[i].angle, spatial[j].angle)), EffectEngine.MinSeparation - 0.01f);
            }
        }

        [Test]
        public void ChainsawResumesRemainingSecondsAfterSave()
        {
            var (round, eng) = Make();
            eng.Accept(Ev(ActionKind.Chainsaw, "c", "пила"), Ctx());
            Run(eng, EffectEngine.ChainsawArrive + 2.02f, Ctx(), 0.01f); // worked 2 of 5 seconds
            Assert.AreEqual(60, round.Data.progress);
            var json = JsonUtility.ToJson(eng.State);
            var roundJson = JsonUtility.ToJson(round.Data);

            var round2 = new RoundLogic(JsonUtility.FromJson<RoundData>(roundJson), new System.Random(2));
            round2.Data.warnAt = 100000;
            var eng2 = new EffectEngine(JsonUtility.FromJson<EngineState>(json), round2, new GiftSettings(), new System.Random(2));
            Run(eng2, 10f, Ctx(), 0.01f);
            Assert.AreEqual(150, round2.Data.progress);   // 3 remaining seconds, nothing repeated
            Assert.AreEqual(0, eng2.State.active.Count);
        }

        [Test]
        public void QueuedAxeStrikesOnceAfterSave()
        {
            var (round, eng) = Make();
            for (int i = 0; i < 6; i++) eng.Accept(Ev(ActionKind.Chainsaw, "c" + i, "c" + i), Ctx());
            eng.Accept(Ev(ActionKind.Axe, "late", "опоздавший"), Ctx());
            Assert.IsTrue(eng.State.spatialQueue.Any(e => e.sender.viewerId == "late"));
            var eng2 = new EffectEngine(JsonUtility.FromJson<EngineState>(JsonUtility.ToJson(eng.State)), round, new GiftSettings(), new System.Random(3));
            Run(eng2, 30f, Ctx());
            Assert.AreEqual(1, eng2.Notes.Count(n => n.kind == NoteKind.Hit && n.ev.sender.viewerId == "late"));
        }

        [Test]
        public void RainAndReconstructRunOneAfterAnother()
        {
            var (round, eng) = Make();
            round.Data.progress = 900;
            eng.Accept(Ev(ActionKind.Rain, "r", "дождик"), Ctx());
            eng.Accept(Ev(ActionKind.Reconstruct, "k", "строитель"), Ctx());
            Assert.AreEqual(1, eng.ActiveCount(ActionKind.Rain));
            Assert.AreEqual(0, eng.ActiveCount(ActionKind.Reconstruct));
            Run(eng, 4.9f, Ctx());
            Assert.AreEqual(0, eng.ActiveCount(ActionKind.Reconstruct)); // still waiting while rain runs
            Run(eng, 0.3f, Ctx());
            Assert.AreEqual(1, eng.ActiveCount(ActionKind.Reconstruct));
            // reconstruct started only after rain ended
            var notes = eng.Notes.ToList();
            int rainEnd = notes.FindIndex(n => n.kind == NoteKind.EffectEnded && n.action == ActionKind.Rain);
            int recStart = notes.FindIndex(n => n.kind == NoteKind.EffectStarted && n.action == ActionKind.Reconstruct);
            Assert.GreaterOrEqual(rainEnd, 0);
            Assert.Greater(recStart, rainEnd);
            Run(eng, 5.2f, Ctx());
            Assert.AreEqual(600, round.Data.progress);   // 900 − 50 − 250
        }

        [Test]
        public void RainAmountComesFromLinkValue()
        {
            var (round, eng) = Make();
            round.Data.progress = 500;
            eng.Accept(Ev(ActionKind.Rain, "r", "r", value: 120), Ctx());
            Run(eng, 5.2f, Ctx());
            Assert.AreEqual(380, round.Data.progress);
        }

        [Test]
        public void FreezeStacksAndChainsawBreaksIceThenWood()
        {
            var (round, eng) = Make();
            eng.Accept(Ev(ActionKind.Freeze, "f", "f"), Ctx());
            Assert.AreEqual(50, round.Data.ice);
            eng.Accept(Ev(ActionKind.Freeze, "f2", "f2"), Ctx());
            Assert.AreEqual(100, round.Data.ice);
            round.Data.ice = 10;
            eng.Accept(Ev(ActionKind.Chainsaw, "c", "пила"), Ctx());
            Run(eng, EffectEngine.ChainsawArrive + 1.02f, Ctx(), 0.01f);
            Assert.AreEqual(0, round.Data.ice);
            Assert.AreEqual(20, round.Data.progress);
            Assert.AreEqual(20, round.TopContributors(5)[0].amount);
        }

        [Test]
        public void PercentCommandsUseFullTreeAmount()
        {
            var (round, eng) = Make(1, TreeId.Maple);
            eng.Accept(Ev(ActionKind.DamagePercent, "p", "p", value: 10), Ctx());
            Run(eng, 2f, Ctx());
            Assert.AreEqual(150, round.Data.progress); // 10% of maple = 150
            eng.Accept(Ev(ActionKind.HealPercent, "h", "h", value: 4), Ctx());
            Run(eng, 2f, Ctx());
            Assert.AreEqual(90, round.Data.progress);  // −4% = −60
            eng.Accept(Ev(ActionKind.HealAmount, "h2", "h2", value: 1000), Ctx());
            Run(eng, 2f, Ctx());
            Assert.AreEqual(0, round.Data.progress);   // never below an intact tree
        }

        [Test]
        public void DamageCommandIsSmoothOverAboutOneAndHalfSeconds()
        {
            var (round, eng) = Make();
            eng.Accept(Ev(ActionKind.DamageAmount, "d", "d", value: 100), Ctx());
            Run(eng, 0.5f, Ctx());
            Assert.That(round.Data.progress, Is.InRange(20, 45));
            Run(eng, 1.2f, Ctx());
            Assert.AreEqual(100, round.Data.progress);
        }

        [Test]
        public void HundredPercentFellsImmediatelyBreakingIceAndSetsToMax()
        {
            var (round, eng) = Make();
            round.Data.progress = 900;
            round.Data.ice = 140;
            eng.Accept(Ev(ActionKind.Chainsaw, "c", "c"), Ctx());
            eng.Accept(Ev(ActionKind.Axe, "a", "a"), Ctx());
            eng.Accept(Ev(ActionKind.DamagePercent, "z", "зритель", value: 100), Ctx());
            Assert.IsTrue(round.Data.fallen);
            Assert.AreEqual(1000, round.Data.progress);
            Assert.AreEqual(0, round.Data.ice);
            Assert.AreEqual("зритель", round.Data.winner.nick);
            Assert.AreEqual(100, round.TopContributors(5).First(c => c.viewerId == "z").amount);
            Assert.AreEqual(0, eng.State.active.Count);
        }

        [Test]
        public void FallCancelsQueueAndRunningEffects()
        {
            var (round, eng) = Make();
            round.Data.warnAt = 5;
            for (int i = 0; i < 10; i++) eng.Accept(Ev(ActionKind.Chainsaw, "c" + i, "c" + i), Ctx());
            Assert.Greater(eng.State.spatialQueue.Count, 0);
            Run(eng, 10f, Ctx());
            Assert.IsTrue(round.Data.fallen);
            Assert.AreEqual(0, eng.State.QueuedCount);
            Assert.AreEqual(0, eng.State.active.Count);
            Assert.AreEqual(1, eng.Notes.Count(n => n.kind == NoteKind.Fell));
            Assert.IsTrue(eng.Notes.Any(n => n.kind == NoteKind.QueueCancelled));
        }

        [Test]
        public void ChainsawTickThatCrossesThresholdWins()
        {
            var (round, eng) = Make();
            round.Data.progress = 790; round.Data.warned = true; round.Data.fallAt = 815;
            eng.Accept(Ev(ActionKind.Woodpecker, "w", "дятел_фан"), Ctx());
            eng.Accept(Ev(ActionKind.Chainsaw, "c", "пила_фан"), Ctx());
            Run(eng, 5f, Ctx(), 0.01f);
            Assert.IsTrue(round.Data.fallen);
            Assert.AreEqual("пила_фан", round.Data.winner.nick);
        }

        [Test]
        public void FullRestartCancelsEverything()
        {
            var (round, eng) = Make();
            for (int i = 0; i < 20; i++) eng.Accept(Ev(ActionKind.Helper, "h" + i, "h" + i), Ctx());
            eng.Accept(Ev(ActionKind.FullRestart, "r", "r"), Ctx());
            Assert.AreEqual(0, eng.State.active.Count);
            Assert.AreEqual(0, eng.State.QueuedCount);
            Assert.IsTrue(eng.Notes.Any(n => n.kind == NoteKind.Restart));
        }

        [Test]
        public void HealUnderIceKeepsIceAndResetsWarning()
        {
            var (round, eng) = Make();
            round.Data.progress = 830; round.Data.warnAt = 820; round.Data.warned = true; round.Data.fallAt = 900;
            round.Data.ice = 30;
            eng.Accept(Ev(ActionKind.Rain, "r", "r"), Ctx());
            Run(eng, 5.2f, Ctx());
            Assert.AreEqual(780, round.Data.progress);
            Assert.AreEqual(30, round.Data.ice);
            Assert.IsFalse(round.Data.warned);
            Assert.Greater(round.Data.warnAt, 780);
            Assert.IsTrue(eng.Notes.Any(n => n.kind == NoteKind.WarningReset));
        }

        [Test]
        public void DurationsComeFromSettings()
        {
            var (round, eng) = Make();
            eng.Settings = new GiftSettings { woodpeckerSeconds = 4f, helperSeconds = 3f, chainsawSeconds = 2f };
            eng.Accept(Ev(ActionKind.Woodpecker, "w", "w"), Ctx());
            eng.Accept(Ev(ActionKind.Helper, "h", "h"), Ctx());
            eng.Accept(Ev(ActionKind.Chainsaw, "c", "c"), Ctx());
            Run(eng, 12f, Ctx());
            Assert.AreEqual(4 * 3 + 3 * 2 + 2 * 30, round.Data.progress);
        }
    }
}
