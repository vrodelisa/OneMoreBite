using OneMoreBite.Core;
using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>
    /// How each of the seven trees looks and how big it is (game metres; the beaver is 0.8 m tall).
    /// Every tree is clearly bigger than the one before, above all in trunk thickness:
    /// birch 0.34 → maple 0.46 → spruce 0.62 → sakura 0.80 → oak 1.00 → willow 1.22 → baobab 1.60 m radius.
    /// Lisa's Meshy models (Art/Source/Meshy, built by build_tree.py into Resources/Trees/&lt;Folder&gt;) start at
    /// <see cref="LowerTop"/>; below it the game builds a straight trunk the beaver can walk around, with the
    /// bite notch and the bark baked from the model's own trunk.
    /// </summary>
    public sealed class TreeLook
    {
        public TreeId Id;
        /// <summary>Resources/Trees/&lt;Folder&gt;; null = the birch (procedural bark + clay crown).</summary>
        public string Folder;
        public float Height;
        public float TrunkRadius;
        /// <summary>Top of the game's own lower trunk = where Lisa's model starts.</summary>
        public float LowerTop;
        /// <summary>Height of the bark strip baked from the model (the lower trunk repeats it mirrored).</summary>
        public float BarkBand = 1.4f;
        /// <summary>Thick trees: the notch has a flat floor (the surviving lower trunk) the beaver can jump on.</summary>
        public bool Ledge;
        /// <summary>Height of that floor above the ground (must suit the beaver's jump, 0.45 m).</summary>
        public float FloorY = 0.24f;
        /// <summary>Where the trunk breaks when the tree falls.</summary>
        public float NotchY = 0.5f;
        /// <summary>How far from the trunk axis the beaver may walk.</summary>
        public float ArenaRadius = 5.2f;
        /// <summary>Camera during the fall.</summary>
        public float FallDistance = 13f, FallHeight = 5.5f;
        /// <summary>Wind on the crown (0..1).</summary>
        public float Wind = 0.35f;
        /// <summary>Crisp bark relief (OMB_Bark.hlsl): ridges per metre around, how long they are, depth, strength.</summary>
        public Vector4 BarkDetail = new Vector4(6f, 4f, 0.3f, 1f);

        static TreeLook[] all;

        public static TreeLook Get(TreeId id)
        {
            if (all == null) all = Build();
            return all[(int)id];
        }

        static TreeLook Make(TreeId id, string folder, float h, float r, float lowerTop, bool ledge, float fallD, float fallH, float wind)
        {
            var t = new TreeLook
            {
                Id = id, Folder = folder, Height = h, TrunkRadius = r, LowerTop = lowerTop, Ledge = ledge,
                ArenaRadius = r + 4.86f, FallDistance = fallD, FallHeight = fallH, Wind = wind,
            };
            // ledge trees break a little above the floor (the stump keeps the step); others in the middle of the bowl
            t.NotchY = ledge ? t.FloorY + 0.32f : 0.5f;
            return t;
        }

        static TreeLook[] Build()
        {
            var a = Table();
            a[1].BarkDetail = new Vector4(6.5f, 3.5f, 0.28f, 1f);    // maple: fine shallow fissures
            a[2].BarkDetail = new Vector4(5.5f, 2.0f, 0.55f, 1f);    // spruce: scaly plates
            a[3].BarkDetail = new Vector4(4.5f, 1.6f, 0.45f, 1f);    // sakura: twisted ridges, ring-like bands
            a[4].BarkDetail = new Vector4(4.5f, 3.5f, 0.45f, 1f);    // oak: deep furrows
            a[5].BarkDetail = new Vector4(3.5f, 5.0f, 0.45f, 1f);    // willow: long twisted ridges
            a[6].BarkDetail = new Vector4(3.0f, 1.4f, 0.12f, 0.8f);  // baobab: smooth, faint wrinkles
            return a;
        }

        static TreeLook[] Table() => new[]
        {
            Make(TreeId.Birch,  null,     10.0f, 0.34f, 1.15f, false, 13f, 5.5f, 0.40f),
            Make(TreeId.Maple,  "Maple",  11.5f, 0.46f, 1.45f, false, 14.5f, 6.0f, 0.35f),
            Make(TreeId.Spruce, "Spruce", 13.0f, 0.62f, 1.55f, true,  16f, 7.0f, 0.18f),
            Make(TreeId.Sakura, "Sakura", 13.5f, 0.80f, 1.65f, true,  17f, 7.0f, 0.30f),
            Make(TreeId.Oak,    "Oak",    15.0f, 1.00f, 1.75f, true,  19f, 8.0f, 0.25f),
            Make(TreeId.Willow, "Willow", 16.0f, 1.22f, 1.85f, true,  20f, 8.5f, 0.45f),
            Make(TreeId.Baobab, "Baobab", 17.0f, 1.60f, 2.05f, true,  21f, 9.0f, 0.15f),
        };
    }
}
