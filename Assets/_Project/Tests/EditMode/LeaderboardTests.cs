using System.Linq;
using NUnit.Framework;
using OneMoreBite.Core;
using UnityEngine;

namespace OneMoreBite.Tests
{
    public class LeaderboardTests
    {
        static Contributor V(string id, string nick) => Contributor.Viewer(id, nick, "https://cdn/" + id + ".jpg");

        [Test]
        public void ConceptExample_TiesBrokenByMostRecentWin()
        {
            // concept: ёжик 3, зайчик 2, бегемот 1, енот 1, лисичка 1 — бегемот's single win is the freshest
            var w = new WinsBoard();
            w.RecordWin(V("e", "ёжик")); w.RecordWin(V("e", "ёжик"));
            w.RecordWin(V("z", "зайчик"));
            w.RecordWin(V("l", "лисичка"));
            w.RecordWin(V("n", "енот"));
            w.RecordWin(V("z", "зайчик"));
            w.RecordWin(V("e", "ёжик"));
            w.RecordWin(V("b", "бегемот_из_леса"));
            var top = w.Top(5).Select(x => x.nick + ":" + x.value).ToArray();
            CollectionAssert.AreEqual(new[] { "ёжик:3", "зайчик:2", "бегемот_из_леса:1", "енот:1", "лисичка:1" }, top);
        }

        [Test]
        public void NewSingleWinnerGoesFirstAmongOneWinButNotAboveTwoWins()
        {
            var w = new WinsBoard();
            w.RecordWin(V("a", "a")); w.RecordWin(V("a", "a"));
            w.RecordWin(V("b", "b"));
            w.RecordWin(V("c", "c"));
            var top = w.Top(5).Select(x => x.viewerId).ToArray();
            CollectionAssert.AreEqual(new[] { "a", "c", "b" }, top);
        }

        [Test]
        public void RepeatWinMovesTheSameRowNoDuplicates_AndReturnsFromOutsideTop5()
        {
            var w = new WinsBoard();
            foreach (var id in new[] { "a", "b", "c", "d", "e", "f" }) w.RecordWin(V(id, id));
            Assert.IsFalse(w.Top(5).Any(x => x.viewerId == "a")); // oldest single win drops out of the five
            w.RecordWin(V("a", "a"));
            var top = w.Top(5);
            Assert.AreEqual("a", top[0].viewerId);
            Assert.AreEqual(2, top[0].value);
            Assert.AreEqual(6, w.entries.Count);
        }

        [Test]
        public void NickChangeKeepsOnePersonAndShowsCurrentNick()
        {
            var w = new WinsBoard();
            w.RecordWin(V("id1", "старый_ник"));
            w.RecordWin(V("id1", "новый_ник 🌟"));
            Assert.AreEqual(1, w.entries.Count);
            Assert.AreEqual("новый_ник 🌟", w.Top(5)[0].nick);
            Assert.AreEqual(2, w.Top(5)[0].value);
        }

        [Test]
        public void BeaverNeverEntersWins_StreamerManualCommandDoes()
        {
            var w = new WinsBoard();
            Assert.IsFalse(w.RecordWin(Contributor.Beaver()));
            var lisa = new Contributor { kind = ContributorKind.Streamer, viewerId = "streamer", nick = "Лиза" };
            Assert.IsTrue(w.RecordWin(lisa));
            Assert.AreEqual("Лиза", w.Top(5)[0].nick);
        }

        [Test]
        public void DonorsSumCoinsSortDescAndNewStreamResets()
        {
            var d = new DonorsBoard();
            d.AddCoins(V("sun", "sun"), 1000);
            d.AddCoins(V("ada", "ada"), 3200);
            d.AddCoins(V("sun", "sun"), 4000);
            d.AddCoins(V("leo", "leo"), 1500);
            var top = d.Top(5).Select(x => x.nick + ":" + x.value).ToArray();
            CollectionAssert.AreEqual(new[] { "sun:5000", "ada:3200", "leo:1500" }, top);
            Assert.IsFalse(d.AddCoins(V("x", "x"), 0));
            d.NewStream("2026-12-02T03:00:00");
            Assert.AreEqual(0, d.Top(5).Count);
        }

        [Test]
        public void LongUnicodeNicksSurviveJson()
        {
            var w = new WinsBoard();
            string nick = "очень_длинный_ник_зрителя_который_точно_не_помещается_в_одну_строку_2026 🌸✨ 李小龙 Ωmega";
            w.RecordWin(V("u", nick));
            var back = JsonUtility.FromJson<WinsBoard>(JsonUtility.ToJson(w));
            Assert.AreEqual(nick, back.Top(5)[0].nick);
            Assert.AreEqual(w.seq, back.seq);
        }

        [Test]
        public void GiftOnlyHasNoGameEffect()
        {
            var rng = new System.Random(1);
            var round = new RoundLogic(RoundLogic.NewRound(TreeId.Birch, rng), rng);
            var eng = new EffectEngine(new EngineState(), round, new GiftSettings(), rng);
            eng.Accept(new ViewerEvent { eventId = "g", action = ActionKind.GiftOnly, sender = V("r", "rose"), coins = 1 }, default);
            Assert.AreEqual(0, eng.State.active.Count);
            Assert.AreEqual(0, eng.State.QueuedCount);
            Assert.AreEqual(0, round.Data.progress);
        }
    }
}
