using System;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Whether a road has street lamps (issue #1146): always (<see cref="Lit"/>), never
    /// (<see cref="Dark"/>), or where it needs them (<see cref="Auto"/>: through built or zoned
    /// land, near a junction and in a tunnel, dark across open country; <see cref="LampCoverage"/>).
    /// Part of the save format (core.junctions): append only. Lit and Dark keep the byte the older
    /// "lamps off" flag had (0 and 1), so every road of an older save loads as it was.
    /// </summary>
    public enum LampChoice : byte
    {
        /// <summary>Lamps the whole way.</summary>
        Lit,

        /// <summary>No lamps (the player turned them off).</summary>
        Dark,

        /// <summary>Lamps where the road passes built or zoned land, a junction or a tunnel.</summary>
        Auto,
    }

    /// <summary>The lamp choices as the road tool and a piece's card offer them, their pictures and names. Pure.</summary>
    public static class LampChoices
    {
        /// <summary>The choices, in the order the road tool shows them.</summary>
        public static readonly LampChoice[] All = { LampChoice.Auto, LampChoice.Lit, LampChoice.Dark };

        /// <summary>A value read from a save or sent by a peer, or <see cref="LampChoice.Lit"/> for one this game does not know.</summary>
        public static LampChoice Known(byte value) => value <= (byte)LampChoice.Auto ? (LampChoice)value : LampChoice.Lit;

        /// <summary>The next choice a click on a piece's lamp button gives: Auto, then Lit, then Dark, then Auto again.</summary>
        public static LampChoice Next(LampChoice choice) => choice switch
        {
            LampChoice.Auto => LampChoice.Lit,
            LampChoice.Lit => LampChoice.Dark,
            _ => LampChoice.Auto,
        };

        /// <summary>Pictogram of a choice: a lamp, a lamp marked "A" (<see cref="Badge"/>), or the moon for a dark road.</summary>
        public static string Icon(LampChoice choice) => choice == LampChoice.Dark ? "moon" : "lamp-floor";

        /// <summary>The letter shown on a choice's picture: "A" for Auto, none for the others.</summary>
        public static string Badge(LampChoice choice) => choice == LampChoice.Auto ? "A" : null;

        /// <summary>English name of a choice, shown on mouse-over (translated by the UI).</summary>
        public static string Name(LampChoice choice) => choice switch
        {
            LampChoice.Lit => Translations.Mark("Street lamps: the whole way"),
            LampChoice.Dark => Translations.Mark("Street lamps: none"),
            _ => Translations.Mark("Street lamps: automatic, through towns, at junctions and in tunnels"),
        };

        /// <summary>Parses a console or ruleset word: lit, dark (or unlit, off, none), auto; false when unknown.</summary>
        public static bool TryParse(string text, out LampChoice choice)
        {
            switch ((text ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "lit": case "on": case "yes": choice = LampChoice.Lit; return true;
                case "dark": case "unlit": case "off": case "none": case "no": choice = LampChoice.Dark; return true;
                case "auto": case "automatic": choice = LampChoice.Auto; return true;
                default: choice = LampChoice.Lit; return false;
            }
        }
    }

    /// <summary>
    /// The lamps a new road gets by its kind (issue #1146), and how far from a junction an
    /// automatic road is lit. The ruleset's road classes say it (<c>lamps = "lit" | "auto" | "dark"</c>,
    /// and the traffic table's <c>lamp_junction_reach</c>); kinds no class names keep the game's
    /// default (<see cref="BuiltIn"/>): automatic for rural roads, trunk roads and motorways, lit for
    /// streets, avenues and paths. Pure data, read when roads are built, so the same on every machine.
    /// </summary>
    public sealed class LampRules
    {
        const int ClassCount = 8;

        /// <summary>How far from a junction an automatic road is lit, metres, when the ruleset does not say.</summary>
        public const float DefaultJunctionReach = 60f;

        /// <summary>The shortest and longest junction reach a ruleset may give, metres.</summary>
        public const float MinJunctionReach = 0f, MaxJunctionReach = 500f;

        readonly LampChoice[] m_ByClass = new LampChoice[ClassCount];

        /// <summary>How far from a junction (three arms or more) an automatic road is lit, metres.</summary>
        public float JunctionReach { get; private set; } = DefaultJunctionReach;

        /// <summary>The rules of the ruleset in force; null when none is (tests, before a game starts): the game's defaults.</summary>
        public static LampRules Current { get; set; }

        static readonly LampRules s_Default = From(null);

        /// <summary>The game's own rules: <see cref="BuiltIn"/> for every kind, <see cref="DefaultJunctionReach"/>.</summary>
        public static LampRules Default => s_Default;

        /// <summary>The rules in force: <see cref="Current"/>, or the game's defaults.</summary>
        public static LampRules InForce => Current ?? s_Default;

        /// <summary>The game's default for a kind of road: automatic between towns (rural, trunk, motorway), lit in town.</summary>
        public static LampChoice BuiltIn(RoadClass roadClass) => roadClass switch
        {
            RoadClass.Rural or RoadClass.Trunk or RoadClass.Motorway => LampChoice.Auto,
            _ => LampChoice.Lit,
        };

        /// <summary>
        /// Rules from a ruleset: <paramref name="classes"/> gives the choice for a kind of road, or
        /// null when no class names it (the kind keeps <see cref="BuiltIn"/>); <paramref name="junctionReach"/>
        /// in metres, clamped to <see cref="MinJunctionReach"/>..<see cref="MaxJunctionReach"/>.
        /// </summary>
        public static LampRules From(Func<RoadClass, LampChoice?> classes, float junctionReach = DefaultJunctionReach)
        {
            var rules = new LampRules();
            for (int i = 0; i < ClassCount; i++)
            {
                var roadClass = (RoadClass)i;
                rules.m_ByClass[i] = classes?.Invoke(roadClass) ?? BuiltIn(roadClass);
            }

            rules.JunctionReach = float.IsNaN(junctionReach) ? DefaultJunctionReach : Math.Max(MinJunctionReach, Math.Min(MaxJunctionReach, junctionReach));
            return rules;
        }

        /// <summary>The lamps a new road of this kind gets.</summary>
        public LampChoice For(RoadClass roadClass)
        {
            int i = (int)roadClass;
            return i >= 0 && i < ClassCount ? m_ByClass[i] : LampChoice.Lit;
        }

        /// <summary>The lamps a new road of this kind gets under the rules in force.</summary>
        public static LampChoice DefaultFor(RoadClass roadClass) => InForce.For(roadClass);
    }
}
