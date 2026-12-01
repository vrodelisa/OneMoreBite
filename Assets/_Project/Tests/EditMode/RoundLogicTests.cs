using NUnit.Framework;
using OneMoreBite.Core;

namespace OneMoreBite.Tests
{
    public class RoundLogicTests
    {
        static RoundLogic NewBirch(int seed = 1) => new RoundLogic(RoundLogic.NewRound(TreeId.Birch, new System.Random(seed)), new System.Random(seed));
        static Contributor V(string id, string nick) => Contributor.Viewer(id, nick, "");

        [Test]
        public void WarningPointIsInsideSpeciesRange()
        {
            for (int seed = 0; seed < 200; seed++)
            {
                var r = NewBirch(seed);
                Assert.That(r.Data.warnAt, Is.InRange(800, 850));
            }
        }

        [Test]
        public void BitesWarnThenFallWithin150AfterWarning()
        {
            for (int seed = 0; seed < 100; seed++)
            {
                var r = NewBirch(seed);
                int warnedAt = -1, fellAt = -1;
                for (int i = 0; i < 2000 && !r.Data.fallen; i++)
                {
                    var h = r.ApplyDamage(1, Contributor.Beaver(), 0f, 0f);
                    if (h.warnedNow) warnedAt = r.Data.progress;
                    if (h.fell) fellAt = r.Data.progress;
                }
                Assert.That(warnedAt, Is.InRange(800, 850));
                Assert.That(fellAt - warnedAt, Is.InRange(1, 150));
                Assert.That(fellAt, Is.LessThanOrEqualTo(1000));
                Assert.AreEqual(ContributorKind.Beaver, r.Data.winner.kind);
            }
        }

        [Test]
        public void TreeFallsAwayFromBeaver()
        {
            var r = NewBirch();
            r.Data.warned = true; r.Data.fallAt = 1;
            r.ApplyDamage(1, Contributor.Beaver(), 10f, 30f);
            Assert.IsTrue(r.Data.fallen);
            Assert.AreEqual(210f, r.Data.fallAngleDeg, 0.001f);
        }

        [Test]
        public void IceAbsorbsFirstAndExcessGoesToWood()
        {
            var r = NewBirch();
            r.AddIce(10);
            var h = r.ApplyDamage(30, V("a", "chainsaw_guy"), 0, 0);
            Assert.AreEqual(10, h.iceDamage);
            Assert.AreEqual(20, h.woodDamage);
            Assert.AreEqual(0, r.Data.ice);
            Assert.AreEqual(20, r.Data.progress);
            Assert.AreEqual(20, r.TopContributors(5)[0].amount); // ice part not credited
        }

        [Test]
        public void NewFreezeAddsToRemainingIce()
        {
            var r = NewBirch();
            r.AddIce(50);
            r.ApplyDamage(30, V("a", "x"), 0, 0);
            r.AddIce(50);
            Assert.AreEqual(70, r.Data.ice);
        }

        [Test]
        public void HealReducesProgressButNotViewerContribution()
        {
            var r = NewBirch();
            r.ApplyDamage(20, V("a", "zayka"), 0, 0);
            r.ApplyHeal(50);
            Assert.AreEqual(0, r.Data.progress);
            Assert.AreEqual(20, r.TopContributors(5)[0].amount);
        }

        [Test]
        public void HealBelowWarningPointCancelsWarningAndPicksNewPointAboveProgress()
        {
            var r = NewBirch(7);
            while (!r.Data.warned) r.ApplyDamage(1, Contributor.Beaver(), 0, 0);
            int warnAt = r.Data.warnAt;
            var h = r.ApplyHeal(5);
            Assert.IsTrue(h.warningReset);
            Assert.IsFalse(r.Data.warned);
            Assert.Greater(r.Data.warnAt, r.Data.progress);
            Assert.That(r.Data.warnAt, Is.InRange(800, 850));
            _ = warnAt;
        }

        [Test]
        public void HealThatStaysAboveWarningPointKeepsWarning()
        {
            var r = NewBirch(3);
            while (!r.Data.warned) r.ApplyDamage(1, Contributor.Beaver(), 0, 0);
            // push a bit further without felling
            r.Data.fallAt = 2000;
            r.ApplyDamage(20, Contributor.Beaver(), 0, 0);
            var h = r.ApplyHeal(10);
            Assert.IsFalse(h.warningReset);
            Assert.IsTrue(r.Data.warned);
        }

        [Test]
        public void WinnerIsTheActionThatCrossesThreshold()
        {
            var r = NewBirch();
            r.Data.warned = true; r.Data.fallAt = 25; r.Data.progress = 0;
            r.ApplyDamage(10, V("w", "woodpecker_fan"), 0, 0);
            r.ApplyDamage(30, V("c", "chainsaw_fan"), 0, 0);
            Assert.IsTrue(r.Data.fallen);
            Assert.AreEqual("c", r.Data.winner.viewerId);
            Assert.AreEqual("chainsaw_fan", r.Data.winner.nick);
        }

        [Test]
        public void FullDamageSetsToMaxBreaksIceAndCreditsOnlyGain()
        {
            var r = NewBirch();
            r.Data.progress = 900;
            r.AddIce(120);
            var h = r.ApplyFullDamage(V("z", "zritel"), 0, 0);
            Assert.IsTrue(h.fell);
            Assert.AreEqual(1000, r.Data.progress);
            Assert.AreEqual(0, r.Data.ice);
            Assert.AreEqual(100, r.TopContributors(5)[0].amount);
            Assert.AreEqual("zritel", r.Data.winner.nick);
        }

        [Test]
        public void BeaverNeverEntersViewerTop_TiesLaterHigher()
        {
            var r = NewBirch();
            r.ApplyDamage(5, Contributor.Beaver(), 0, 0);
            r.ApplyDamage(5, V("a", "first"), 0, 0);
            r.ApplyDamage(5, V("b", "second"), 0, 0);
            var top = r.TopContributors(5);
            Assert.AreEqual(2, top.Count);
            Assert.AreEqual("second", top[0].nick);
        }

        [Test]
        public void JsonRoundTripKeepsState()
        {
            var r = NewBirch();
            r.ApplyDamage(7, V("a", "ёжик_🦔"), 123f, 0);
            r.AddIce(50);
            string json = UnityEngine.JsonUtility.ToJson(r.Data);
            var back = UnityEngine.JsonUtility.FromJson<RoundData>(json);
            Assert.AreEqual(7, back.progress);
            Assert.AreEqual(50, back.ice);
            Assert.AreEqual(r.Data.warnAt, back.warnAt);
            Assert.AreEqual(7f, back.sideDamage[RoundLogic.AngleToBin(123f)]);
            Assert.AreEqual("ёжик_🦔", back.contributions[0].nick);
        }
    }
}
