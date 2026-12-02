using System;
using System.Collections.Generic;

namespace OneMoreBite.Core
{
    /// <summary>One row of a leaderboard, keyed by the viewer's id (a nick change never splits a person in two).</summary>
    [Serializable]
    public class LeaderEntry
    {
        public string viewerId;
        public ContributorKind kind;
        /// <summary>Latest nick / avatar seen for this viewer — used only for display.</summary>
        public string nick;
        public string avatarUrl;
        /// <summary>Wins (wins board) or coins (donors board).</summary>
        public long value;
        /// <summary>Order of the latest change — ties: the more recent one is higher.</summary>
        public long lastSeq;
    }

    /// <summary>
    /// «Топ побед»: permanent number of felled trees per viewer (all trees, all streams).
    /// Order: wins desc, then the most recent win first. The controlled Beaver never enters it;
    /// Lisa enters it only through her manual damage commands (kind = Streamer).
    /// </summary>
    [Serializable]
    public class WinsBoard
    {
        public List<LeaderEntry> entries = new List<LeaderEntry>();
        public long seq;

        /// <returns>true if the win was recorded (false for the Beaver / missing id).</returns>
        public bool RecordWin(Contributor who)
        {
            if (who == null || !who.CountsInViewerTops || string.IsNullOrEmpty(who.viewerId)) return false;
            var e = Find(entries, who);
            if (e == null) { e = new LeaderEntry { viewerId = who.viewerId, kind = who.kind }; entries.Add(e); }
            e.nick = who.nick; e.avatarUrl = who.avatarUrl;
            e.value++;
            e.lastSeq = ++seq;
            return true;
        }

        public List<LeaderEntry> Top(int n) => Sorted(entries, n);

        internal static LeaderEntry Find(List<LeaderEntry> list, Contributor who)
        {
            foreach (var x in list) if (x.viewerId == who.viewerId && x.kind == who.kind) return x;
            return null;
        }

        internal static List<LeaderEntry> Sorted(List<LeaderEntry> list, int n)
        {
            var copy = new List<LeaderEntry>(list);
            copy.RemoveAll(x => x.value <= 0);
            copy.Sort((a, b) =>
            {
                int c = b.value.CompareTo(a.value);
                return c != 0 ? c : b.lastSeq.CompareTo(a.lastSeq);
            });
            if (copy.Count > n) copy.RemoveRange(n, copy.Count - n);
            return copy;
        }
    }

    /// <summary>
    /// «Топ дарителей»: coins of all gifts of the CURRENT stream (only gifts accepted during an active,
    /// unpaused round — including gifts with no game action and gifts whose queued action was later annulled).
    /// Reset only by the manual «Новый эфир» button. Order: coins desc, ties — the more recent gift higher.
    /// </summary>
    [Serializable]
    public class DonorsBoard
    {
        public List<LeaderEntry> entries = new List<LeaderEntry>();
        public long seq;
        /// <summary>When the current stream was started (ISO time, for display only).</summary>
        public string streamStarted;

        public bool AddCoins(Contributor who, long coins)
        {
            if (who == null || coins <= 0 || !who.CountsInViewerTops || string.IsNullOrEmpty(who.viewerId)) return false;
            var e = WinsBoard.Find(entries, who);
            if (e == null) { e = new LeaderEntry { viewerId = who.viewerId, kind = who.kind }; entries.Add(e); }
            e.nick = who.nick; e.avatarUrl = who.avatarUrl;
            e.value += coins;
            e.lastSeq = ++seq;
            return true;
        }

        public void NewStream(string startedIso)
        {
            entries.Clear();
            seq = 0;
            streamStarted = startedIso;
        }

        public List<LeaderEntry> Top(int n) => WinsBoard.Sorted(entries, n);
    }
}
