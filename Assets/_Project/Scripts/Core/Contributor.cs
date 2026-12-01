using System;

namespace OneMoreBite.Core
{
    public enum ContributorKind
    {
        /// <summary>The player-controlled main beaver. Shown as "Бобёр", never enters viewer tops.</summary>
        Beaver = 0,
        /// <summary>A TikTok viewer (gift / follow).</summary>
        Viewer = 1,
        /// <summary>Lisa herself manually running damage_amount / damage_percent. Counts in tops.</summary>
        Streamer = 2,
    }

    /// <summary>
    /// Identity of whoever caused one concrete action. Always travels WITH the event
    /// (never cached per gift type) — see "Обязательная защита от перепутанных ников".
    /// </summary>
    [Serializable]
    public class Contributor
    {
        public ContributorKind kind;
        public string viewerId;
        public string nick;
        public string avatarUrl;

        public static Contributor Beaver() => new Contributor { kind = ContributorKind.Beaver, viewerId = "", nick = "", avatarUrl = "" };

        public static Contributor Viewer(string id, string nick, string avatar) =>
            new Contributor { kind = ContributorKind.Viewer, viewerId = id ?? "", nick = nick ?? "", avatarUrl = avatar ?? "" };

        public bool CountsInViewerTops => kind != ContributorKind.Beaver;

        public Contributor Clone() => new Contributor { kind = kind, viewerId = viewerId, nick = nick, avatarUrl = avatarUrl };
    }
}
