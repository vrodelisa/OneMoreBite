using System;

namespace OneMoreBite.Core
{
    /// <summary>
    /// Number roll-up for the top bite counter — a direct port of <c>makeSnowCounter</c>
    /// from Lisa's game «Снежный двор» (web/counter.js):
    /// <code>
    /// gap  = target − value
    /// step = max(65·dt, |gap|·(1 − e^(−13·dt)))
    /// value moves toward target by min(|gap|, step); within 0.51 it snaps to target
    /// printed = round(value)
    /// </code>
    /// Big jumps move fast (exponential part), small ones tick at ≥ 65 units per second, and the
    /// shown number always lands exactly on the real value. Only the DISPLAY animates —
    /// the real progress stays in <see cref="RoundLogic"/> and is never approximated.
    /// </summary>
    public class RollingCounter
    {
        double? value;
        public int Printed { get; private set; }
        public bool HasValue => value.HasValue;

        /// <summary>Forget the shown value; the next update shows the target immediately (new round / continue).</summary>
        public void Reset() { value = null; }

        /// <returns>The integer to display this frame.</returns>
        public int Update(int target, float dt)
        {
            if (!value.HasValue) value = target;
            double v = value.Value;
            double gap = target - v;
            double step = Math.Max(65.0 * dt, Math.Abs(gap) * (1.0 - Math.Exp(-dt * 13.0)));
            v += Math.Sign(gap) * Math.Min(Math.Abs(gap), step);
            if (Math.Abs(target - v) < 0.51) v = target;
            value = v;
            Printed = (int)Math.Round(v, MidpointRounding.AwayFromZero);
            return Printed;
        }
    }
}
