using System;
using System.Collections.Generic;

namespace OneMoreBite.Core
{
    [Serializable]
    public class ContributionEntry
    {
        public string viewerId;
        public string nick;
        public string avatarUrl;
        public ContributorKind kind;
        /// <summary>Wood damage actually dealt in this round. Not reduced by heals; ice hits excluded.</summary>
        public int amount;
        /// <summary>Order of the latest contribution — ties are broken by "later is higher".</summary>
        public long lastSeq;
    }

    /// <summary>Everything about one tree round that must survive save / "Продолжить".</summary>
    [Serializable]
    public class RoundData
    {
        public const int SideBins = 120; // 3° per bin around the trunk: the bite mark sits right at the beaver's mouth

        public TreeId tree;
        /// <summary>Net progress in bite equivalents (shown on the top counter). Never below 0.</summary>
        public int progress;
        /// <summary>Remaining ice shield strength.</summary>
        public int ice;
        /// <summary>Progress at which the warning appears (hidden).</summary>
        public int warnAt;
        public bool warned;
        /// <summary>Progress at which the tree falls (hidden; valid only while warned).</summary>
        public int fallAt;
        public bool fallen;
        /// <summary>Raw wood damage per side of the trunk (bins of 10°). Visual only; heals scale it via progress.</summary>
        public float[] sideDamage = new float[SideBins];
        public List<ContributionEntry> contributions = new List<ContributionEntry>();
        public long seq;
        public Contributor winner;
        /// <summary>Direction of the fall in degrees around the trunk (fixed at the moment of the winning action).</summary>
        public float fallAngleDeg;
    }

    public struct HitResult
    {
        public int iceDamage;
        public int woodDamage;
        public bool iceBroken;
        public bool warnedNow;
        public bool fell;
        public bool ignored;
    }

    public struct HealResult
    {
        public int healed;
        public bool warningReset;
    }

    /// <summary>
    /// Single progress handler for every source of damage / healing. Pure C#, no scene objects,
    /// so it can be unit tested. Game code must route ALL damage and heals through here.
    /// </summary>
    public class RoundLogic
    {
        readonly Random rng;
        public RoundData Data { get; private set; }
        public TreeSpecies Species => TreeCatalog.Get(Data.tree);

        public RoundLogic(RoundData data, Random rng)
        {
            Data = data ?? throw new ArgumentNullException(nameof(data));
            if (Data.sideDamage == null || Data.sideDamage.Length != RoundData.SideBins) Data.sideDamage = Resample(Data.sideDamage);
            if (Data.contributions == null) Data.contributions = new List<ContributionEntry>();
            this.rng = rng ?? new Random();
        }

        /// <summary>Older saves kept 36 bins of 10°: spread each one evenly over the finer bins it covers.</summary>
        static float[] Resample(float[] old)
        {
            var bins = new float[RoundData.SideBins];
            if (old == null || old.Length == 0) return bins;
            for (int i = 0; i < old.Length; i++)
            {
                float a0 = i * 360f / old.Length, a1 = (i + 1) * 360f / old.Length;
                int b0 = (int)(a0 / (360f / RoundData.SideBins)), b1 = Math.Max(b0 + 1, (int)Math.Ceiling(a1 / (360f / RoundData.SideBins)));
                for (int b = b0; b < b1 && b < RoundData.SideBins; b++) bins[b] += old[i] / (b1 - b0);
            }
            return bins;
        }

        public static RoundData NewRound(TreeId tree, Random rng)
        {
            var sp = TreeCatalog.Get(tree);
            return new RoundData
            {
                tree = tree,
                progress = 0,
                ice = 0,
                warnAt = NextInclusive(rng, sp.WarnMin, sp.WarnMax),
                warned = false,
                fallAt = 0,
                fallen = false,
            };
        }

        static int NextInclusive(Random r, int min, int max) => r.Next(min, max + 1);

        public static int AngleToBin(float angleDeg)
        {
            float a = angleDeg % 360f;
            if (a < 0) a += 360f;
            int b = (int)(a / (360f / RoundData.SideBins));
            return Math.Min(Math.Max(b, 0), RoundData.SideBins - 1);
        }

        /// <summary>
        /// Apply damage of <paramref name="amount"/> bite equivalents from <paramref name="who"/> at the given side.
        /// Ice is broken first, the excess goes into the wood (concept: "Заморозка как ледяной щит").
        /// <paramref name="beaverAngleDeg"/> is where the main beaver stands: the tree falls AWAY from him.
        /// </summary>
        public HitResult ApplyDamage(int amount, Contributor who, float sideAngleDeg, float beaverAngleDeg)
        {
            var res = new HitResult();
            if (Data.fallen || amount <= 0) { res.ignored = true; return res; }

            int onIce = Math.Min(Data.ice, amount);
            if (onIce > 0)
            {
                Data.ice -= onIce;
                res.iceDamage = onIce;
                res.iceBroken = Data.ice == 0;
            }
            int wood = amount - onIce;
            if (wood > 0) ApplyWood(wood, who, sideAngleDeg, ref res);
            CheckThresholds(who, beaverAngleDeg, ref res);
            return res;
        }

        /// <summary>
        /// "Сгрызть 100%": visibly breaks ALL ice, sets progress to the species maximum (does not add it),
        /// and fells the tree immediately. Only the wood gain is credited to the sender.
        /// </summary>
        public HitResult ApplyFullDamage(Contributor who, float sideAngleDeg, float beaverAngleDeg)
        {
            var res = new HitResult();
            if (Data.fallen) { res.ignored = true; return res; }
            if (Data.ice > 0) { res.iceDamage = Data.ice; res.iceBroken = true; Data.ice = 0; }
            int gain = Math.Max(0, Species.FullAmount - Data.progress);
            if (gain > 0) ApplyWood(gain, who, sideAngleDeg, ref res);
            if (!Data.warned) { Data.warned = true; res.warnedNow = true; }
            Fell(who, beaverAngleDeg, ref res);
            return res;
        }

        void ApplyWood(int wood, Contributor who, float sideAngleDeg, ref HitResult res)
        {
            Data.progress += wood;
            res.woodDamage = wood;
            Data.sideDamage[AngleToBin(sideAngleDeg)] += wood;
            Data.seq++;
            if (who != null && who.CountsInViewerTops) AddContribution(who, wood);
        }

        void CheckThresholds(Contributor who, float beaverAngleDeg, ref HitResult res)
        {
            if (!Data.warned && Data.progress >= Data.warnAt)
            {
                Data.warned = true;
                Data.fallAt = Data.warnAt + NextInclusive(rng, TreeCatalog.FallWindowMin, TreeCatalog.FallWindowMax);
                res.warnedNow = true;
            }
            if (Data.warned && Data.progress >= Data.fallAt && res.woodDamage > 0)
                Fell(who, beaverAngleDeg, ref res);
        }

        void Fell(Contributor who, float beaverAngleDeg, ref HitResult res)
        {
            Data.fallen = true;
            Data.winner = who?.Clone() ?? Contributor.Beaver();
            Data.fallAngleDeg = Normalize(beaverAngleDeg + 180f);
            res.fell = true;
        }

        static float Normalize(float a) { a %= 360f; return a < 0 ? a + 360f : a; }

        void AddContribution(Contributor who, int wood)
        {
            ContributionEntry e = null;
            foreach (var c in Data.contributions)
                if (c.viewerId == who.viewerId && c.kind == who.kind) { e = c; break; }
            if (e == null)
            {
                e = new ContributionEntry { viewerId = who.viewerId, kind = who.kind };
                Data.contributions.Add(e);
            }
            e.nick = who.nick;            // current nick / avatar are used for display
            e.avatarUrl = who.avatarUrl;
            e.amount += wood;
            e.lastSeq = Data.seq;
        }

        /// <summary>
        /// Restore wood (rain, reconstruction, heal commands). Works under ice, does not touch ice.
        /// Viewers' personal contributions are NOT reduced. If progress drops below the point where the
        /// warning appeared, the warning is cancelled and a new warning point is chosen above current progress.
        /// </summary>
        public HealResult ApplyHeal(int amount)
        {
            var res = new HealResult();
            if (Data.fallen || amount <= 0) return res;
            int healed = Math.Min(amount, Data.progress);
            Data.progress -= healed;
            res.healed = healed;
            if (Data.warned && Data.progress < Data.warnAt)
            {
                var sp = Species;
                int lo = Math.Max(sp.WarnMin, Data.progress + 1);
                int hi = Math.Max(sp.WarnMax, lo);
                Data.warned = false;
                Data.fallAt = 0;
                Data.warnAt = NextInclusive(rng, lo, hi);
                res.warningReset = true;
            }
            return res;
        }

        public void AddIce(int amount)
        {
            if (Data.fallen || amount <= 0) return;
            Data.ice += amount;
        }

        /// <summary>Top N contributors of this round: by amount desc, ties — later contribution higher.</summary>
        public List<ContributionEntry> TopContributors(int n)
        {
            var list = new List<ContributionEntry>(Data.contributions);
            list.RemoveAll(c => c.amount <= 0);
            list.Sort((a, b) =>
            {
                int c = b.amount.CompareTo(a.amount);
                return c != 0 ? c : b.lastSeq.CompareTo(a.lastSeq);
            });
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
            return list;
        }
    }
}
