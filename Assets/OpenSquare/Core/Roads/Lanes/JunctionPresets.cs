using System.Collections.Generic;
using OpenSquare.Core.Localization;
using SignalMode = OpenSquare.Core.Traffic.SignalMode;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>A ready junction design (issue #727). Append only: the page lists them in this order.</summary>
    public enum JunctionPresetKind : byte
    {
        /// <summary>Traffic lights that sense the traffic, with a crossing on every road.</summary>
        TrafficLights,

        /// <summary>A priority road through, give-way signs on the others, zebra crossings on every road.</summary>
        PriorityJunction,

        /// <summary>The junction rebuilt as a compact roundabout.</summary>
        MiniRoundabout,
    }

    /// <summary>One ready junction design: what it sets, its pictogram, and what it does for the traffic.</summary>
    public sealed class JunctionPreset
    {
        public JunctionPresetKind Kind;

        /// <summary>Its name, English (marked for translation).</summary>
        public string Name;

        /// <summary>What it does for the traffic, one short sentence, English (marked for translation): the tile's tooltip.</summary>
        public string Gain;

        /// <summary>A Lucide pictogram.</summary>
        public string Icon;

        /// <summary>Who goes first under it; <see cref="IntersectionControl.Roundabout"/> rebuilds the junction as a ring.</summary>
        public IntersectionControl Control;

        /// <summary>How the signals time their stages, under traffic lights.</summary>
        public SignalMode Mode;

        /// <summary>The crossing it puts on every road.</summary>
        public CrossingRule Crossing;

        /// <summary>The ring a roundabout preset builds.</summary>
        public RoundaboutSize Roundabout;

        /// <summary>Whether it rebuilds the junction (a roundabout) rather than setting its rules.</summary>
        public bool Rebuilds => Control == IntersectionControl.Roundabout;
    }

    /// <summary>
    /// Ready junction designs placed in one action (issue #727): traffic
    /// lights, a priority junction and a mini roundabout. A preset sets the
    /// junction's control and every road's crossing at once (the junction
    /// page sends a <c>SetJunctionCommand</c> and one <c>SetJunctionArmCommand</c>
    /// per road), or rebuilds the junction as a roundabout. The page lights the
    /// one in force (<see cref="InForce"/>). Unity-free.
    /// </summary>
    public static class JunctionPresets
    {
        public static readonly IReadOnlyList<JunctionPreset> All = new[]
        {
            new JunctionPreset
            {
                Kind = JunctionPresetKind.TrafficLights,
                // TRANSLATORS: A name or label in the junction presets. Short text: keep the translation short too
                Name = Translations.Mark("Traffic lights"),
                Gain = Translations.Mark("Traffic lights that sense the traffic, and a crossing on every road: best where busy roads cross."),
                Icon = "ellipsis-vertical",
                Control = IntersectionControl.Signal,
                Mode = SignalMode.Actuated,
                Crossing = CrossingRule.Marked,
            },
            new JunctionPreset
            {
                Kind = JunctionPresetKind.PriorityJunction,
                // TRANSLATORS: A name or label in the junction presets. Short text: keep the translation short too
                Name = Translations.Mark("Priority junction"),
                Gain = Translations.Mark("The main road goes on without stopping, the others give way; a zebra crossing on every road. Best where a quiet street meets a busy one."),
                Icon = "diamond",
                Control = IntersectionControl.Priority,
                Crossing = CrossingRule.Marked,
            },
            new JunctionPreset
            {
                Kind = JunctionPresetKind.MiniRoundabout,
                // TRANSLATORS: A name or label in the junction presets. Short text: keep the translation short too
                Name = Translations.Mark("Mini roundabout"),
                Gain = Translations.Mark("A compact roundabout: traffic keeps moving, slowly and safely. Best where roads of the same size meet."),
                Icon = "circle-dot",
                Control = IntersectionControl.Roundabout,
                Roundabout = RoundaboutSize.Compact,
            },
        };

        /// <summary>The preset of a kind.</summary>
        public static JunctionPreset Of(JunctionPresetKind kind)
        {
            foreach (JunctionPreset preset in All)
            {
                if (preset.Kind == kind) return preset;
            }

            return null;
        }

        /// <summary>Whether a preset can be used where this many roads with vehicle lanes meet: every one needs a real junction of three or more.</summary>
        public static bool Fits(JunctionPreset preset, int vehicleArms) =>
            preset != null && vehicleArms >= 3 && (preset.Rebuilds || JunctionSettings.Allowed(preset.Control, vehicleArms));

        /// <summary>
        /// The junction's settings under a preset that sets rules: its control
        /// and signal mode, the game's timings, and the transit priority kept
        /// from <paramref name="now"/>. Not for a preset that rebuilds.
        /// </summary>
        public static JunctionSettings Settings(JunctionPreset preset, JunctionSettings now)
        {
            JunctionSettings settings = JunctionSettings.Of(preset.Control);
            settings.Mode = preset.Control == IntersectionControl.Signal ? preset.Mode : SignalMode.FixedTime;
            settings.TransitPriority = now.TransitPriority;
            return settings;
        }

        /// <summary>
        /// A road's settings under a preset: the preset's crossing, the game
        /// choosing which road is the main one (so its signs follow the roads'
        /// classes), and the turn-on-red sign kept from <paramref name="now"/>.
        /// </summary>
        public static ArmSettings Arm(JunctionPreset preset, ArmSettings now) =>
            new ArmSettings { OverrideRule = false, Crossing = preset.Crossing, TurnOnRed = now.TurnOnRed, StopBack = now.StopBack };

        /// <summary>
        /// The preset the junction is set as now, or null: the player's control
        /// and signal mode, with every road's crossing as the preset sets it
        /// and no road's sign set by hand. A roundabout is a ring of its own
        /// (its nodes have no presets), so none is in force there.
        /// </summary>
        public static JunctionPreset InForce(IntersectionControl effective, JunctionSettings settings, IEnumerable<ArmSettings> arms)
        {
            if (effective == IntersectionControl.Roundabout || !settings.Override) return null;
            foreach (JunctionPreset preset in All)
            {
                if (preset.Rebuilds || preset.Control != settings.Control) continue;
                if (preset.Control == IntersectionControl.Signal && settings.Mode != preset.Mode) continue;
                bool every = true;
                foreach (ArmSettings arm in arms)
                {
                    if (arm.OverrideRule || arm.Crossing != preset.Crossing)
                    {
                        every = false;
                        break;
                    }
                }

                if (every) return preset;
            }

            return null;
        }
    }
}
