using NUnit.Framework;
using OneMoreBite.Core;

namespace OneMoreBite.Tests
{
    public class RollingCounterTests
    {
        const float Frame = 1f / 60f;

        static int Run(RollingCounter c, int target, float seconds)
        {
            int shown = 0;
            for (float t = 0; t < seconds; t += Frame) shown = c.Update(target, Frame);
            return shown;
        }

        [Test]
        public void FirstUpdateShowsValueImmediately()
        {
            var c = new RollingCounter();
            Assert.AreEqual(167, c.Update(167, Frame));
        }

        [Test]
        public void OneBiteRollsUpWithinAFewFramesAndLandsExactly()
        {
            var c = new RollingCounter();
            c.Update(100, Frame);
            int first = c.Update(101, Frame);
            Assert.That(first, Is.InRange(100, 101));
            Assert.AreEqual(101, Run(c, 101, 0.1f));
        }

        [Test]
        public void BigJumpAnimatesThroughIntermediateNumbers()
        {
            var c = new RollingCounter();
            c.Update(0, Frame);
            int afterOneFrame = c.Update(150, Frame);   // chainsaw-sized change
            Assert.Greater(afterOneFrame, 0);
            Assert.Less(afterOneFrame, 150);            // not an instant jump
            Assert.AreEqual(150, Run(c, 150, 1.0f));    // but settles on the exact value
        }

        [Test]
        public void DecreasesForHealsAndLandsExactly()
        {
            var c = new RollingCounter();
            c.Update(1000, Frame);
            int mid = c.Update(950, Frame);
            Assert.Less(mid, 1000);
            Assert.Greater(mid, 950);
            Assert.AreEqual(950, Run(c, 950, 1.0f));
        }

        [Test]
        public void RapidChangesAlwaysEndOnTheLatestRealValue()
        {
            var c = new RollingCounter();
            c.Update(0, Frame);
            var rng = new System.Random(4);
            int real = 0;
            for (int i = 0; i < 600; i++)              // 10 s of chaos: bites, saws, heals every frame
            {
                int d = rng.Next(-40, 61);
                real = System.Math.Max(0, real + d);
                c.Update(real, Frame);
            }
            Assert.AreEqual(real, Run(c, real, 1.5f));
        }

        [Test]
        public void ResetSnapsToNewRound()
        {
            var c = new RollingCounter();
            c.Update(900, Frame);
            c.Reset();
            Assert.AreEqual(0, c.Update(0, Frame));
        }

        [Test]
        public void SmallStepsTickAtLeast65PerSecond()
        {
            var c = new RollingCounter();
            c.Update(0, Frame);
            // a gap of 10: exponential part is tiny, the 65/s minimum dominates → done in ~0.15 s
            Assert.AreEqual(10, Run(c, 10, 0.17f));
        }
    }
}
