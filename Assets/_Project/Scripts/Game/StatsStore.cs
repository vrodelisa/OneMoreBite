using System;
using System.Collections.Generic;
using System.IO;
using OneMoreBite.Core;
using UnityEngine;

namespace OneMoreBite.Game
{
    [Serializable]
    public class OverlayRow
    {
        public int place;
        public string nick;
        public string avatar;
        public long value;
    }

    [Serializable]
    public class OverlayData
    {
        public string kind;     // "wins" | "donors"
        public string title;
        public string lang;     // "ru" | "en"
        public long version;
        public List<OverlayRow> rows = new List<OverlayRow>();
    }

    /// <summary>
    /// Persistent leaderboards, separate from the single round save slot:
    ///  • wins — permanent across trees and streams (onemorebite_wins.json);
    ///  • donors — current stream only, reset by «Новый эфир» (onemorebite_donors.json).
    /// Also keeps ready-made JSON for the overlay server (read from a background thread).
    /// Test events never reach this class.
    /// </summary>
    public static class StatsStore
    {
        public static WinsBoard Wins { get; private set; } = new WinsBoard();
        public static DonorsBoard Donors { get; private set; } = new DonorsBoard();

        static readonly object gate = new object();
        static string winsJson = "{}", donorsJson = "{}";
        static long version;

        static string Dir => Application.persistentDataPath;
        static string WinsPath => Path.Combine(Dir, "onemorebite_wins.json");
        static string DonorsPath => Path.Combine(Dir, "onemorebite_donors.json");

        public static void Load()
        {
            Wins = Read<WinsBoard>(WinsPath) ?? new WinsBoard();
            Donors = Read<DonorsBoard>(DonorsPath) ?? new DonorsBoard { streamStarted = DateTime.Now.ToString("s") };
            if (Wins.entries == null) Wins.entries = new List<LeaderEntry>();
            if (Donors.entries == null) Donors.entries = new List<LeaderEntry>();
            Publish();
        }

        public static void RecordWin(Contributor winner)
        {
            if (Wins.RecordWin(winner)) { Write(WinsPath, Wins); Publish(); }
        }

        public static void AddCoins(Contributor sender, long coins)
        {
            if (Donors.AddCoins(sender, coins)) { Write(DonorsPath, Donors); Publish(); }
        }

        public static void NewStream()
        {
            Donors.NewStream(DateTime.Now.ToString("s"));
            Write(DonorsPath, Donors);
            Publish();
        }

        /// <summary>Re-render the overlay JSON (also after a language change).</summary>
        public static void Publish()
        {
            var lang = Loc.Current == Lang.EN ? "en" : "ru";
            var w = Build("wins", Loc.Current == Lang.EN ? "TOP WINS" : "ТОП ПОБЕД", lang, Wins.Top(5));
            var d = Build("donors", Loc.Current == Lang.EN ? "TOP GIFTERS" : "ТОП ДАРИТЕЛЕЙ", lang, Donors.Top(5));
            lock (gate)
            {
                version++;
                w.version = version; d.version = version;
                winsJson = JsonUtility.ToJson(w);
                donorsJson = JsonUtility.ToJson(d);
            }
        }

        static OverlayData Build(string kind, string title, string lang, List<LeaderEntry> top)
        {
            var o = new OverlayData { kind = kind, title = title, lang = lang };
            for (int i = 0; i < top.Count; i++)
                o.rows.Add(new OverlayRow { place = i + 1, nick = top[i].nick ?? "", avatar = top[i].avatarUrl ?? "", value = top[i].value });
            return o;
        }

        /// <summary>Thread-safe: called by the local HTTP server.</summary>
        public static string Json(string kind)
        {
            lock (gate) return kind == "donors" ? donorsJson : winsJson;
        }

        static T Read<T>(string path) where T : class
        {
            try { return File.Exists(path) ? JsonUtility.FromJson<T>(File.ReadAllText(path)) : null; }
            catch (Exception e) { Debug.LogWarning("[OMB] Stats load failed: " + e.Message); return null; }
        }

        static void Write(string path, object data)
        {
            try
            {
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(data, true));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception e) { Debug.LogWarning("[OMB] Stats save failed: " + e.Message); }
        }
    }
}
