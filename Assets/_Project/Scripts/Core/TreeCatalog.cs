using System;

namespace OneMoreBite.Core
{
    /// <summary>Seven trees in order of difficulty (concept: "Деревья по возрастанию сложности").</summary>
    public enum TreeId
    {
        Birch = 0,
        Maple = 1,
        Spruce = 2,
        Sakura = 3,
        Oak = 4,
        Willow = 5,
        Baobab = 6
    }

    /// <summary>Approved numbers for one tree species. All values are in bite equivalents.</summary>
    public readonly struct TreeSpecies
    {
        public readonly TreeId Id;
        public readonly string NameRu;
        public readonly string NameEn;
        /// <summary>Inclusive range in which the "ДЕРЕВО ТРЕЩИТ!" warning appears.</summary>
        public readonly int WarnMin;
        public readonly int WarnMax;
        /// <summary>"100%" for link commands; constant per species.</summary>
        public readonly int FullAmount;

        public TreeSpecies(TreeId id, string ru, string en, int warnMin, int warnMax, int full)
        {
            Id = id; NameRu = ru; NameEn = en; WarnMin = warnMin; WarnMax = warnMax; FullAmount = full;
        }
    }

    public static class TreeCatalog
    {
        /// <summary>Hidden amount after the warning: random integer in [1, 150].</summary>
        public const int FallWindowMin = 1;
        public const int FallWindowMax = 150;

        static readonly TreeSpecies[] All =
        {
            new TreeSpecies(TreeId.Birch,  "Берёза",      "Birch",  800,  850,  1000),
            new TreeSpecies(TreeId.Maple,  "Клён",        "Maple",  1150, 1350, 1500),
            new TreeSpecies(TreeId.Spruce, "Толстая ель", "Spruce", 1650, 2050, 2200),
            new TreeSpecies(TreeId.Sakura, "Сакура",      "Sakura", 2650, 3050, 3200),
            new TreeSpecies(TreeId.Oak,    "Дуб",         "Oak",    3950, 4350, 4500),
            new TreeSpecies(TreeId.Willow, "Ива",         "Willow", 5450, 5850, 6000),
            new TreeSpecies(TreeId.Baobab, "Баобаб",      "Baobab", 7450, 7850, 8000),
        };

        public static TreeSpecies Get(TreeId id)
        {
            int i = (int)id;
            if (i < 0 || i >= All.Length) throw new ArgumentOutOfRangeException(nameof(id));
            return All[i];
        }

        public static int Count => All.Length;
    }
}
