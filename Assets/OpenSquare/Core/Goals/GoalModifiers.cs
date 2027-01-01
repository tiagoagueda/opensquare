using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Core.Goals
{
    /// <summary>
    /// A rule the player takes on for a whole game (issue #654,
    /// docs/design/GOALS.md): it makes the city harder and the score higher.
    /// </summary>
    public sealed class GoalModifier
    {
        /// <summary>A built-in's own word ("car_free"), or "package/plugin:id" for a plugin's.</summary>
        public string Id = string.Empty;

        /// <summary>English, to translate.</summary>
        public string Name = string.Empty;

        /// <summary>The Lucide icon of its button.</summary>
        public string Picture = "flag";

        /// <summary>One sentence on what changes, English, to translate.</summary>
        public string Detail = string.Empty;

        /// <summary>What it adds to the score, in percent.</summary>
        public int BonusPercent;

        /// <summary>Features that stay locked for the whole game (<c>Core.Rules.Features</c>).</summary>
        public IReadOnlyList<string> Locks = Array.Empty<string>();

        /// <summary>The package whose translations its texts take; empty for the game's own.</summary>
        public string Origin = string.Empty;
    }

    /// <summary>The modifiers a new game can take (issue #654): the built-in five and those of the installed plugins (issue #811).</summary>
    public static class GoalModifiers
    {
        public const string CarFree = "car_free", Island = "island", TightBudget = "tight_budget", NoMotorways = "no_motorways", FrequentDisasters = "frequent_disasters";

        // The ids of Core.Rules.Features, which is not Unity-free (GoalModifierGameTests holds them together).
        public const string ParkingFeature = "transport.parking", BridgeFeature = "tool.bridge", MotorwayFeature = "tool.motorway";

        /// <summary>The most one modifier may add to the score, and the most a game may take.</summary>
        public const int MaxBonusPercent = 100, MaxModifiers = 16, MaxLocks = 32;

        /// <summary>The longest id a modifier may have.</summary>
        public const int MaxIdLength = 160;

        /// <summary>Under <see cref="TightBudget"/>: the starting money in percent of the ruleset's.</summary>
        public const int TightStartMoneyPercent = Difficulty.MinStartMoney;

        /// <summary>Under <see cref="FrequentDisasters"/>: disasters come at least this many times as often as in reality.</summary>
        public const float DisasterFrequency = 3f;

        /// <summary>The built-in modifiers, in the order shown.</summary>
        public static readonly IReadOnlyList<GoalModifier> BuiltIn = new[]
        {
            new GoalModifier
            {
                // TRANSLATORS: A name of a challenge rule chosen for a new game (#654), shown on mouse-over. Short text: keep the translation short too
                Id = CarFree, Name = Translations.Mark("Car-free"), Picture = "car", BonusPercent = 40, Locks = new[] { ParkingFeature },
                Detail = Translations.Mark("No resident owns a car and there are no car parks. Buses, lorries, taxis, services and visitors still drive."),
            },
            new GoalModifier
            {
                // TRANSLATORS: A name of a challenge rule chosen for a new game (#654), shown on mouse-over. Short text: keep the translation short too
                Id = Island, Name = Translations.Mark("Island without bridges"), Picture = "palmtree", BonusPercent = 20, Locks = new[] { BridgeFeature },
                Detail = Translations.Mark("The generated map is land with sea on every side, and no road or track may cross water."),
            },
            new GoalModifier
            {
                // TRANSLATORS: A name of a challenge rule chosen for a new game (#654), shown on mouse-over. Short text: keep the translation short too
                Id = TightBudget, Name = Translations.Mark("Tight budget"), Picture = "coins", BonusPercent = 30,
                Detail = Translations.Mark("The city starts with a quarter of the usual money and no bank lends to it."),
            },
            new GoalModifier
            {
                // TRANSLATORS: A name of a challenge rule chosen for a new game (#654), shown on mouse-over. Short text: keep the translation short too
                Id = NoMotorways, Name = Translations.Mark("No motorways"), Picture = "route", BonusPercent = 15, Locks = new[] { MotorwayFeature },
                Detail = Translations.Mark("No motorway may be built, by the city or for it."),
            },
            new GoalModifier
            {
                // TRANSLATORS: A name of a challenge rule chosen for a new game (#654), shown on mouse-over. Short text: keep the translation short too
                Id = FrequentDisasters, Name = Translations.Mark("Frequent disasters"), Picture = "wind", BonusPercent = 30,
                Detail = Translations.Mark("Every kind of natural disaster comes at least three times as often as in reality, and none can be turned off."),
            },
        };

        static readonly SortedDictionary<string, Func<IReadOnlyList<GoalModifier>>> s_Sources =
            new SortedDictionary<string, Func<IReadOnlyList<GoalModifier>>>(StringComparer.Ordinal);

        /// <summary>Adds modifiers from elsewhere (the plugins); the same name again replaces them.</summary>
        public static void Register(string source, Func<IReadOnlyList<GoalModifier>> read) =>
            s_Sources[source ?? throw new ArgumentNullException(nameof(source))] = read ?? throw new ArgumentNullException(nameof(read));

        public static void Unregister(string source) => s_Sources.Remove(source ?? string.Empty);

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Clear() => s_Sources.Clear();

        /// <summary>Every modifier now offered: the built-in ones, then the sources' by source name; a doubled or damaged id is left out.</summary>
        public static List<GoalModifier> All()
        {
            var all = new List<GoalModifier>(BuiltIn);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (GoalModifier m in all) seen.Add(m.Id);
            foreach (Func<IReadOnlyList<GoalModifier>> read in s_Sources.Values)
            {
                foreach (GoalModifier m in read() ?? Array.Empty<GoalModifier>())
                {
                    if (m != null && !string.IsNullOrEmpty(m.Id) && m.Id.Length <= MaxIdLength && seen.Add(m.Id)) all.Add(m);
                }
            }

            return all;
        }

        /// <summary>A modifier's name in the player's language, or its id when nothing offers it any more (a plugin that is gone).</summary>
        public static string NameOf(string id)
        {
            foreach (GoalModifier m in All())
            {
                if (m.Id == id) return NameOf(m);
            }

            return id;
        }

        public static string NameOf(GoalModifier m) => string.IsNullOrEmpty(m.Origin) ? Translations.T(m.Name) : Translations.TP(m.Origin, m.Name);

        public static string DetailOf(GoalModifier m) =>
            string.IsNullOrEmpty(m.Detail) ? string.Empty : string.IsNullOrEmpty(m.Origin) ? Translations.T(m.Detail) : Translations.TP(m.Origin, m.Detail);

        /// <summary>The modifiers of some ids, in the order of <paramref name="offered"/>; those not offered go to <paramref name="missing"/>.</summary>
        public static List<GoalModifier> Of(IEnumerable<string> ids, IReadOnlyList<GoalModifier> offered, List<string> missing = null)
        {
            var wanted = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string id in ids ?? Array.Empty<string>())
            {
                if (!string.IsNullOrEmpty(id)) wanted.Add(id);
            }

            var found = new List<GoalModifier>();
            foreach (GoalModifier m in offered)
            {
                if (wanted.Remove(m.Id) && found.Count < MaxModifiers) found.Add(m);
            }

            missing?.AddRange(wanted);
            return found;
        }

        /// <summary>
        /// Puts what the built-in modifiers change of a new game into its setup:
        /// the starting money (a scenario's own sum too) and the disasters.
        /// Locked features, loans and cars are asked of the running game
        /// (<see cref="GoalRun"/>).
        /// </summary>
        public static void Apply(GameSetup setup)
        {
            if (Has(setup.Modifiers, TightBudget))
            {
                setup.StartMoneyPercent = TightStartMoneyPercent;
                if (setup.StartMoneyCents > 0) setup.StartMoneyCents = Difficulty.Scale(setup.StartMoneyCents, TightStartMoneyPercent);
            }

            if (Has(setup.Modifiers, FrequentDisasters))
            {
                setup.Disasters = DisasterSetting.On;
                // Not a number, or below the least, takes the least.
                if (!(setup.DisasterFrequency >= DisasterFrequency)) setup.DisasterFrequency = DisasterFrequency;
                setup.DisasterKinds = Array.Empty<string>();
            }
        }

        /// <summary>A sum of money the game starts with, cut to <see cref="TightStartMoneyPercent"/> while <see cref="TightBudget"/> is in force; a debt stays whole.</summary>
        public static long TightStart(long cents) =>
            cents > 0 && GoalRunSession.Has(TightBudget) ? Difficulty.Scale(cents, TightStartMoneyPercent) : cents;

        /// <summary>The ground of a generated map under <see cref="Island"/>: land in the middle and sea on every side; hills, climate and the rest stay as chosen.</summary>
        public static void ApplyIsland(ref ProceduralSettings ground)
        {
            ground.Layout = MapLayout.Sides;
            ground.North = ground.East = ground.South = ground.West = SideKind.Sea;
            if (ground.Middle != MiddleKind.Lake) ground.Middle = MiddleKind.Land;
        }

        /// <summary>Whether <paramref name="ground"/> is already as <see cref="ApplyIsland"/> makes it.</summary>
        public static bool IsIsland(in ProceduralSettings ground) =>
            ground.Layout == MapLayout.Sides && ground.North == SideKind.Sea && ground.East == SideKind.Sea && ground.South == SideKind.Sea && ground.West == SideKind.Sea;

        public static bool Has(string[] ids, string id) => ids != null && Array.IndexOf(ids, id) >= 0;
    }
}
