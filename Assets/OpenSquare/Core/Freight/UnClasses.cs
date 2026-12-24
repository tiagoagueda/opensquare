using System;
using System.Collections.Generic;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Freight
{
    /// <summary>The UN classes and divisions of dangerous goods (#1363). Saved: append only.</summary>
    public enum UnClass : byte
    {
        None = 0,
        /// <summary>Explosives, divisions 1.1 to 1.6.</summary>
        C11 = 1, C12 = 2, C13 = 3, C14 = 4, C15 = 5, C16 = 6,
        /// <summary>Gases: flammable, neither flammable nor toxic, toxic.</summary>
        C21 = 7, C22 = 8, C23 = 9,
        /// <summary>Flammable liquids.</summary>
        C3 = 10,
        /// <summary>Flammable solids; self-heating; dangerous when wet.</summary>
        C41 = 11, C42 = 12, C43 = 13,
        /// <summary>Oxidisers; organic peroxides.</summary>
        C51 = 14, C52 = 15,
        /// <summary>Toxic; infectious.</summary>
        C61 = 16, C62 = 17,
        /// <summary>Radioactive, corrosive, other.</summary>
        C7 = 18, C8 = 19, C9 = 20,
    }

    /// <summary>Sets of UN classes as bits: 1 &lt;&lt; class.</summary>
    public static class UnClassSet
    {
        public static uint Of(UnClass c) => c == UnClass.None ? 0u : 1u << (int)c;

        public static bool Has(uint set, UnClass c) => c != UnClass.None && (set & (1u << (int)c)) != 0;

        /// <summary>Explosives a train keeps apart from what burns: labels 1, 1.5 and 1.6, not 1.4 (RID 7.5.3).</summary>
        public static readonly uint Explosives = Of(UnClass.C11) | Of(UnClass.C12) | Of(UnClass.C13) | Of(UnClass.C15) | Of(UnClass.C16);

        /// <summary>What explosives keep apart from in a train: 2.1, 3, 4.1, 4.2, 4.3, 5.1 and 5.2 (RID 7.5.3).</summary>
        public static readonly uint Flammables = Of(UnClass.C21) | Of(UnClass.C3) | Of(UnClass.C41) | Of(UnClass.C42) | Of(UnClass.C43) | Of(UnClass.C51) | Of(UnClass.C52);

        /// <summary>Every division of class 1.</summary>
        public static readonly uint Class1 = Explosives | Of(UnClass.C14);

        /// <summary>Kept away from food: 6.1 and 6.2 (RID 7.5.4).</summary>
        public static readonly uint Toxic = Of(UnClass.C61) | Of(UnClass.C62);
    }

    /// <summary>
    /// How far dangerous goods of different classes stand apart (#1363): the segregation table of the IMDG code 7.2.4
    /// (as 49 CFR 176.83(b) prints it) used as distances on the ground, RID 7.5.3's gap between explosives and what
    /// burns in one train, and RID 7.5.4's distance between toxic goods and food.
    /// </summary>
    public static class Segregation
    {
        /// <summary>Metres toxic and infectious goods keep from food (RID 7.5.4).</summary>
        public const float FoodMetres = 0.8f;

        /// <summary>Metres between explosives and what burns in one train, or the axles of the wagons between (RID 7.5.3).</summary>
        public const float TrainGapMetres = 18f;
        public const int TrainGapAxles = 4;

        // Rows and columns: 1.1 1.2 1.5 | 1.3 | 1.4 1.6 | 2.1 | 2.2 | 2.3 | 3 | 4.1 | 4.2 | 4.3 | 5.1 | 5.2 | 6.1 | 6.2 | 7 | 8 | 9.
        // '*' (inside class 1, rules of its own) and 'X' (none in general) are 0 here.
        static readonly string[] s_Table =
        {
            "***4224444442424X",
            "***4224334442422X",
            "***211222222X422X",
            "442XXX212222X421X",
            "221XXX1X1XX1X21XX",
            "221XXX2X2XX2X21XX",
            "442212XX2222X32XX",
            "4321XXXX1X12X321X",
            "43221221X1221321X",
            "4422XX2X1X22X221X",
            "4422XX2122X21312X",
            "44221222222X1322X",
            "22XXXXXX1X11X1XXX",
            "4444223332331X33X",
            "222211222212X3X2X",
            "4221XXX11122X32XX",
            "XXXXXXXXXXXXXXXXX",
        };

        static readonly int[] s_Metres = { 0, 3, 6, 12, 24 };

        static int Row(UnClass c) => c switch
        {
            UnClass.C11 => 0,
            UnClass.C12 => 0,
            UnClass.C15 => 0,
            UnClass.C13 => 1,
            UnClass.C14 => 2,
            UnClass.C16 => 2,
            UnClass.C21 => 3,
            UnClass.C22 => 4,
            UnClass.C23 => 5,
            UnClass.C3 => 6,
            UnClass.C41 => 7,
            UnClass.C42 => 8,
            UnClass.C43 => 9,
            UnClass.C51 => 10,
            UnClass.C52 => 11,
            UnClass.C61 => 12,
            UnClass.C62 => 13,
            UnClass.C7 => 14,
            UnClass.C8 => 15,
            UnClass.C9 => 16,
            _ => -1,
        };

        /// <summary>The segregation code of two classes, 0 (none in general) to 4.</summary>
        public static int Code(UnClass a, UnClass b)
        {
            int r = Row(a), c = Row(b);
            if (r < 0 || c < 0) return 0;
            char code = s_Table[r][c];
            return code >= '1' && code <= '4' ? code - '0' : 0;
        }

        /// <summary>The code as metres on the ground: 0, 3, 6, 12 or 24.</summary>
        public static float Metres(UnClass a, UnClass b) => s_Metres[Code(a, b)];

        /// <summary>The farthest any class of one set keeps from any class of another, metres.</summary>
        public static float Metres(uint a, uint b)
        {
            float most = 0f;
            for (UnClass x = UnClass.C11; x <= UnClass.C9; x++)
            {
                if (!UnClassSet.Has(a, x)) continue;
                for (UnClass y = UnClass.C11; y <= UnClass.C9; y++)
                {
                    if (UnClassSet.Has(b, y)) most = Math.Max(most, Metres(x, y));
                }
            }

            return most;
        }

        /// <summary>
        /// Metres two sites keep apart: the danger zone of either (<paramref name="limit"/>: its limit, else the preferred
        /// one), the segregation distance of their classes and the food distance, whichever is most. A rack and a tank of
        /// one terminal for one product keep none [T4].
        /// </summary>
        public static float RequiredMetres(in HazardSite a, in HazardSite b, bool limit)
        {
            if ((a.Classes | b.Classes) == 0 || ExemptPair(a, b)) return 0f;
            Limit zone = FreightPlaceRules.Current.DangerousZone;
            float most = Math.Max(limit ? zone.Hard : zone.Preferred, Metres(a.Classes, b.Classes));
            bool food = (a.Food && (b.Classes & UnClassSet.Toxic) != 0) || (b.Food && (a.Classes & UnClassSet.Toxic) != 0);
            return food ? Math.Max(most, FoodMetres) : most;
        }

        static bool ExemptPair(in HazardSite a, in HazardSite b) =>
            a.Terminal != 0 && a.Terminal == b.Terminal && a.Product != TankProduct.None && a.Product == b.Product
            && ((a.Kind == HazardSiteKind.Rack && b.Kind == HazardSiteKind.Tank) || (a.Kind == HazardSiteKind.Tank && b.Kind == HazardSiteKind.Rack));

        /// <summary>
        /// Whether two loads may be in one train with that gap between them (RID 7.5.3): explosives keep 18 m, a wagon of
        /// four axles or more, or two of two, from flammable and oxidising goods.
        /// </summary>
        public static bool MayCouple(UnClass a, UnClass b, float metresBetween, int axlesBetween)
        {
            uint x = UnClassSet.Of(a), y = UnClassSet.Of(b);
            bool apart = ((x & UnClassSet.Explosives) != 0 && (y & UnClassSet.Flammables) != 0) || ((y & UnClassSet.Explosives) != 0 && (x & UnClassSet.Flammables) != 0);
            return !apart || metresBetween >= TrainGapMetres || axlesBetween >= TrainGapAxles;
        }

        static readonly (string text, UnClass c)[] s_Divisions =
        {
            ("1.1", UnClass.C11), ("1.2", UnClass.C12), ("1.3", UnClass.C13), ("1.4", UnClass.C14), ("1.5", UnClass.C15), ("1.6", UnClass.C16),
            ("2.1", UnClass.C21), ("2.2", UnClass.C22), ("2.3", UnClass.C23), ("3", UnClass.C3),
            ("4.1", UnClass.C41), ("4.2", UnClass.C42), ("4.3", UnClass.C43), ("5.1", UnClass.C51), ("5.2", UnClass.C52),
            ("6.1", UnClass.C61), ("6.2", UnClass.C62), ("7", UnClass.C7), ("8", UnClass.C8), ("9", UnClass.C9),
        };

        /// <summary>The class a content file writes ("3", "2.1"); None when there is no such class.</summary>
        public static UnClass Parse(string division)
        {
            foreach ((string text, UnClass c) in s_Divisions)
            {
                if (text == division) return c;
            }

            return UnClass.None;
        }

        /// <summary>The class as a placard writes it ("2.1"), empty for none.</summary>
        public static string Text(UnClass c)
        {
            foreach ((string text, UnClass d) in s_Divisions)
            {
                if (d == c) return text;
            }

            return string.Empty;
        }
    }
}
