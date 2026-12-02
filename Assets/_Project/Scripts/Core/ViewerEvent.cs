using System;

namespace OneMoreBite.Core
{
    /// <summary>Every action a link / gift / follow can trigger. Names match the future TikFinity link segments.</summary>
    public enum ActionKind
    {
        Axe = 0,            // axe — free follow, one axe per follow
        Woodpecker = 1,     // woodpecker
        Chainsaw = 2,       // chainsaw
        Helper = 3,         // helper — one helper beaver
        Freeze = 4,         // freeze — ice shield +50
        Rain = 5,           // rain — heal over 5 s (amount from link, default 50)
        Reconstruct = 6,    // reconstruct — heal over 5 s (amount from link, default 250)
        FullRestart = 7,    // full_restart
        DamageAmount = 8,   // damage_amount
        DamagePercent = 9,  // damage_percent (of the species' full amount)
        HealAmount = 10,    // heal_amount
        HealPercent = 11,   // heal_percent (of the species' full amount)
        GiftOnly = 12,      // any gift without a game action — counts only for the donors top
    }

    /// <summary>
    /// One concrete incoming event. Identity (event id, viewer id, nick, avatar) travels with THIS event
    /// through the queue, the effect, the damage and the winner plaque — never cached per gift type.
    /// </summary>
    [Serializable]
    public class ViewerEvent
    {
        public string eventId;
        public ActionKind action;
        public Contributor sender;
        /// <summary>Amount for rain/reconstruct/damage_amount/heal_amount; percent for *_percent. 0 = default.</summary>
        public int value;
        /// <summary>Coins of the gift (for the stage-4 donor top). 0 for follows and manual commands.</summary>
        public int coins;
        /// <summary>Test events never touch the save, tops or wins.</summary>
        public bool isTest;

        public ViewerEvent Clone() => new ViewerEvent
        {
            eventId = eventId, action = action, sender = sender?.Clone(), value = value, coins = coins, isTest = isTest
        };

        public static string Segment(ActionKind k)
        {
            switch (k)
            {
                case ActionKind.Axe: return "axe";
                case ActionKind.Woodpecker: return "woodpecker";
                case ActionKind.Chainsaw: return "chainsaw";
                case ActionKind.Helper: return "helper";
                case ActionKind.Freeze: return "freeze";
                case ActionKind.Rain: return "rain";
                case ActionKind.Reconstruct: return "reconstruct";
                case ActionKind.FullRestart: return "full_restart";
                case ActionKind.DamageAmount: return "damage_amount";
                case ActionKind.DamagePercent: return "damage_percent";
                case ActionKind.HealAmount: return "heal_amount";
                case ActionKind.HealPercent: return "heal_percent";
                case ActionKind.GiftOnly: return "gift";
            }
            return k.ToString();
        }
    }

    /// <summary>Gift durations etc. Durations are Lisa's settings ("Время работы подарков").</summary>
    [Serializable]
    public class GiftSettings
    {
        public float woodpeckerSeconds = 10f;
        public float helperSeconds = 10f;
        public float chainsawSeconds = 5f;

        public const int AxeMin = 3, AxeMax = 5;
        public const int WoodpeckerPerSecond = 3;
        public const int HelperPerBite = 2;
        public const int ChainsawPerSecond = 30;
        public const int FreezeAmount = 50;
        public const int RainDefault = 50;
        public const int ReconstructDefault = 250;
        public const float HealSeconds = 5f;           // rain & reconstruct
        public const float CommandSeconds = 1.5f;      // damage_* / heal_* commands (1–2 s)
        public const int MaxHelpers = 15;

        public GiftSettings Clone() => (GiftSettings)MemberwiseClone();
    }
}
