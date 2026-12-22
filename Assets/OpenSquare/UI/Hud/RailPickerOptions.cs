using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Tools;

namespace OpenSquare.UI
{
    /// <summary>
    /// The rail picker's rows in the Tracks menu (issue #612): the number of
    /// tracks, the electrification, the power system, steel or rubber-tyred
    /// track (#1189), a closed or glass-topped vacuum tube (#1179) and the gauge of the
    /// railway in hand, and the tram track's gauge (also in the Roads menu,
    /// for a street with tram track in it). A row offers only what the
    /// ruleset gives the kind of line (<see cref="RailPicker"/>), each choice a
    /// built preset, and shows while track of that network is in hand. Below
    /// them, the presets packages add. Choosing changes the road tool's
    /// cross-section, as the preset buttons do; track is built through the
    /// command queue.
    /// </summary>
    static class RailPickerOptions
    {
        const string Group = "Tracks";

        static CrossSection s_For;
        static RailRules s_Rules;
        static RailCrossSection s_Rail;

        /// <summary>The railway preset in hand, or null (tram track, a road, the gauge changer). Read once per section chosen.</summary>
        static RailCrossSection InHand()
        {
            if (!ReferenceEquals(s_For, RoadTool.Section) || !ReferenceEquals(s_Rules, RailRules.Current))
            {
                s_For = RoadTool.Section;
                s_Rules = RailRules.Current;
                s_Rail = RailSections.RailOf(s_For);
            }

            return s_Rail;
        }

        static bool TramInHand() => RoadTool.Section != null && RoadTool.Section.Network == TrackNetwork.Tram;

        /// <summary>A street with tram track in it in hand: a road that trams share (<see cref="TrackNetwork.Road"/>).</summary>
        static bool StreetTramInHand() =>
            RoadTool.Section != null && RoadTool.Section.Network == TrackNetwork.Road && RoadTool.Section.Has(LaneType.LightRail);

        /// <param name="pick">Puts a preset in the road tool (the Tracks menu's own way).</param>
        /// <param name="era">Why a preset's track is not built yet in the game's year, or null.</param>
        public static void Register(Action<string> pick, Func<string, string> era)
        {
            RailRules rules = RailRules.Current;
            for (int n = 1; n <= 4; n++)
            {
                int tracks = n;
                (string _, string name, string _) = RailPresets.NameParts(RailKind.Commuter, tracks, Electrification.None);
                Axis("tracks." + tracks, "rail-tracks", 110 + tracks, name, tracks == 1 ? "minus" : tracks == 2 ? "equal" : tracks == 3 ? "menu" : "rows-3",
                    () => Translations.T(name), rail => RailPicker.With(rail, RailRules.Current, tracks: tracks), rail => rail.TrackCount == tracks, pick, era);
            }

            foreach (Electrification e in (Electrification[])Enum.GetValues(typeof(Electrification)))
            {
                Electrification electrification = e;
                (string _, string _, string name) = RailPresets.NameParts(RailKind.Commuter, 2, electrification);
                Axis("electrification." + (int)e, "rail-electrification", 120 + (int)e, name,
                    e == Electrification.None ? "fuel" : e == Electrification.Overhead ? "cable" : "zap",
                    () => Translations.T(name), rail => RailPicker.With(rail, RailRules.Current, electrification: electrification),
                    rail => rail.Electrification == electrification, pick, era);
            }

            List<PowerSystem> systems = RailPicker.PowerSystems(rules);
            for (int i = 0; i < systems.Count; i++)
            {
                PowerSystem system = systems[i];
                // TRANSLATORS: A name or label in the rail picker options. Short text: keep the translation short too
                Axis("power." + system.IdPart, "rail-power", 130 + i, Translations.Mark("Power system"), "plug",
                    () => system.ToString(), rail => RailPicker.With(rail, RailRules.Current, power: system), rail => rail.Power == system, pick, era);
            }

            // Steel or rubber-tyred (#1189): shown where the rules offer the kind both (third-rail metro).
            foreach (bool rubber in new[] { false, true })
            {
                bool rubberTyred = rubber;
                Axis(rubberTyred ? "running-gear.rubber" : "running-gear.steel", "rail-running-gear", rubberTyred ? 141 : 140,
                    rubberTyred
                        ? Translations.Mark("Rubber-tyred: rolling tracks and guide bars beside the rails, for rubber-tyred trains; steel-wheeled trains run here too")
                        : Translations.Mark("Steel rails only: rubber-tyred trains cannot run here"),
                    rubberTyred ? "circle-dot" : "train-front",
                    null, // a pictogram, named on mouse-over
                    rail => RailPresets.OffersRubberTyred(rail.Kind, rail.Electrification, RailRules.Current, rail.SecondGaugeMm)
                        ? RailPicker.With(rail, RailRules.Current, rubberTyred: rubberTyred)
                        : null,
                    rail => rail.RubberTyred == rubberTyred, pick, era);
            }

            // Third-rail track (#1177): which side of its tracks the conductor rail lies, and how the shoes touch it.
            // Each changes only the track in hand; a side that does not fit between its tracks is greyed with the reason.
            foreach (ThirdRailPlacement s in (ThirdRailPlacement[])Enum.GetValues(typeof(ThirdRailPlacement)))
            {
                ThirdRailPlacement side = s;
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "track.rail.third-rail-side." + ThirdRailLayout.SideWord(side), Group = Group, Row = "rail-third-rail-side", Order = 142 + (int)side,
                    Name = ThirdRailSideName(side), LucideIcon = ThirdRailSideIcon(side),
                    Shown = ThirdRailInHand,
                    IsSelected = () => ThirdRailInHand() && ThirdRailChoices.Side(RoadTool.Section) == side,
                    Refusal = () => ThirdRailInHand() ? ThirdRailChoices.Refusal(RoadTool.Section, side, ThirdRailChoices.Contact(RoadTool.Section)) : null,
                    Select = () =>
                    {
                        if (ThirdRailInHand()) RoadTool.Section = RoadTool.Section.WithThirdRailSide(side);
                    },
                });
            }

            foreach (ThirdRailContact c in new[] { ThirdRailContact.Top, ThirdRailContact.Side, ThirdRailContact.Bottom })
            {
                ThirdRailContact contact = c;
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "track.rail.third-rail-contact." + ThirdRailLayout.ContactWord(contact), Group = Group, Row = "rail-third-rail-contact", Order = 147 + (int)contact,
                    Name = ThirdRailContactName(contact), LucideIcon = ThirdRailContactIcon(contact),
                    Shown = ThirdRailInHand,
                    IsSelected = () => ThirdRailInHand() && ThirdRailChoices.Contact(RoadTool.Section) == contact,
                    Select = () =>
                    {
                        if (ThirdRailInHand()) RoadTool.Section = RoadTool.Section.WithThirdRailContact(contact);
                    },
                });
            }

            // A closed or glass-topped tube (#1179): shown where the rules offer the kind both (the vacuum tube).
            foreach (bool glass in new[] { false, true })
            {
                bool glazed = glass;
                Axis(glazed ? "tube.glazed" : "tube.closed", "rail-tube", glazed ? 146 : 145,
                    glazed
                        ? Translations.Mark("Glass-topped tube: its upper half glass, so its pods are seen running; it costs more")
                        : Translations.Mark("Closed steel tube: its pods are seen only at stations"),
                    glazed ? "eye" : "cylinder",
                    null, // a pictogram, named on mouse-over
                    rail => RailPresets.OffersGlazed(rail.Kind, RailRules.Current) ? RailPicker.With(rail, RailRules.Current, glazed: glazed) : null,
                    rail => rail.Glazed == glazed, pick, era);
            }

            // A maglev's T-shaped beam or trough (#1178): shown where the rules offer the kind both (maglev).
            foreach (bool laidAsTrough in new[] { false, true })
            {
                bool trough = laidAsTrough;
                Axis(trough ? "guideway.trough" : "guideway.beam", "rail-guideway", trough ? 146 : 145,
                    trough
                        // TRANSLATORS: Tracks menu, maglev guideway form (#1178): a U-shaped trough with coils in its side walls, as Japan's superconducting maglev.
                        ? Translations.Mark("Trough guideway: the train floats between two side walls, as Japan's superconducting maglev; only trough maglevs run here")
                        // TRANSLATORS: Tracks menu, maglev guideway form (#1178): a beam with a T-shaped top that the train wraps round, as the Transrapid.
                        : Translations.Mark("T-shaped beam: the train wraps round its top, as the Transrapid; only beam maglevs run here"),
                    trough ? "fold-horizontal" : "train-front",
                    null, // a pictogram, named on mouse-over
                    rail => RailPresets.OffersTrough(rail.Kind, RailRules.Current, rail.SecondGaugeMm)
                        ? RailPicker.With(rail, RailRules.Current, trough: trough)
                        : null,
                    rail => rail.Trough == trough, pick, era);
            }

            // Every region's gauges too (#1151): a button shows only where the rules in force offer it.
            List<(int gauge, int second)> gauges = RailPicker.GaugesAnywhere(rules);
            for (int i = 0; i < gauges.Count; i++)
            {
                (int gauge, int second) = gauges[i];
                Axis("gauge." + gauge + "." + second, "rail-gauge", 150 + i,
                    CentralRail.Is(gauge) ? CentralRailName // #1283: light rail for guided trams
                    // TRANSLATORS: A name or label in the rail picker options. Short text: keep the translation short too
                    : second > 0 ? Translations.Mark("Dual gauge: three or four rails, for trains of either") : Translations.Mark("Track gauge"), "ruler",
                    // TRANSLATORS: A text in the rail picker options. {0} is the millimetres; {1} is the millimetres
                    () => CentralRail.Is(gauge) ? Translations.T(CentralRailLabel) : second > 0 ? Translations.T("{0} + {1}", DisplayUnits.Millimetres(gauge), DisplayUnits.Millimetres(second)) : DisplayUnits.Millimetres(gauge),
                    rail => RailPicker.With(rail, RailRules.Current, gauge: (gauge, second)),
                    rail => rail.GaugeMm == gauge && rail.SecondGaugeMm == second, pick, era);
            }

            List<int> tramGauges = RailPicker.TramGauges(rules);
            for (int i = 0; i < tramGauges.Count; i++)
            {
                int gauge = tramGauges[i];
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "track.tram-gauge." + gauge, Group = Group, Row = "tram-gauge", Order = 170 + i,
                    Name = Translations.Mark("Tram track gauge: a tram only runs on track of its own gauge"), LucideIcon = "ruler",
                    Label = () => DisplayUnits.Millimetres(gauge),
                    Shown = TramInHand,
                    IsSelected = () => TramInHand() && Gauge(RoadTool.Section) == gauge,
                    Select = () =>
                    {
                        if (TramInHand()) RoadTool.Section = RoadTool.Section.WithTrackGauge(gauge);
                    },
                });
            }

            // The same gauges for a street's tram track, in the Roads menu (#829): a street with tram lines is a road.
            for (int i = 0; i < tramGauges.Count; i++)
            {
                int gauge = tramGauges[i];
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "road.tram-gauge." + gauge, Group = "Roads", Row = "tram-gauge", Order = 420 + i,
                    Name = Translations.Mark("Tram track gauge: a tram only runs on track of its own gauge"), LucideIcon = "ruler",
                    Label = () => DisplayUnits.Millimetres(gauge),
                    Shown = StreetTramInHand,
                    IsSelected = () => StreetTramInHand() && Gauge(RoadTool.Section) == gauge,
                    Select = () =>
                    {
                        if (StreetTramInHand()) RoadTool.Section = RoadTool.Section.WithTrackGauge(gauge);
                    },
                });
            }

            // Tram track with a central guide rail (#1261): no gauge, the last button of both gauge rows.
            HudRegistry.Register(new HudMenuOption
            {
                Id = "track.tram-gauge." + CentralRail.Word, Group = Group, Row = "tram-gauge", Order = 199,
                Name = CentralRailName, LucideIcon = "ruler",
                Label = () => Translations.T(CentralRailLabel),
                Shown = TramInHand,
                IsSelected = () => TramInHand() && CentralRail.Is(Gauge(RoadTool.Section)),
                Select = () =>
                {
                    if (TramInHand()) RoadTool.Section = RoadTool.Section.WithTrackGauge(CentralRail.GaugeMm);
                },
            });
            HudRegistry.Register(new HudMenuOption
            {
                Id = "road.tram-gauge." + CentralRail.Word, Group = "Roads", Row = "tram-gauge", Order = 449,
                Name = CentralRailName, LucideIcon = "ruler",
                Label = () => Translations.T(CentralRailLabel),
                Shown = StreetTramInHand,
                IsSelected = () => StreetTramInHand() && CentralRail.Is(Gauge(RoadTool.Section)),
                Select = () =>
                {
                    if (StreetTramInHand()) RoadTool.Section = RoadTool.Section.WithTrackGauge(CentralRail.GaugeMm);
                },
            });

            // The presets packages add (their own formations), by name, among the Tracks menu's own presets:
            // custom content keeps the normal row, with the custom mark (M13 w2 B3).
            int at = 0;
            foreach (string packaged in RailPresets.PackageIds)
            {
                string id = packaged;
                CrossSection preset = RoadPresets.Get(id);
                if (preset == null) continue;
                string name = preset.Name ?? id;
                HudRegistry.Register(new HudMenuOption
                {
                    Id = "track.package." + id, Group = Group, Row = "presets", Order = 180 + at++,
                    Name = name, LucideIcon = "train-front",
                    Label = () => Translations.T(name),
                    IsSelected = () => RoadTool.Section != null && RoadTool.Section.Id == id,
                    Permission = () => RoadCosts.PermissionFor(preset, null),
                    AsksState = () => era(id) == null && Presentation.Tools.RoadTool.AsksTheState(preset), // #608
                    Refusal = () => era(id),
                    Select = () => pick(id),
                });
            }
        }

        static int Gauge(CrossSection section) => TrackGauges.OrStandard(section.TrackGaugeMm);

        /// <summary>Third-rail track in hand, with a conductor rail to choose for (#1177).</summary>
        static bool ThirdRailInHand() => ThirdRailChoices.Offers(RoadTool.Section);

        /// <summary>A conductor rail side's name, on mouse-over (#1177); the lane editor shows the same.</summary>
        public static string ThirdRailSideName(ThirdRailPlacement side) => side switch
        {
            // TRANSLATORS: Tracks menu and lane editor, third-rail track: the buttons that choose which side of the running rails the conductor rail (the live third rail) lies.
            ThirdRailPlacement.Inner => Translations.Mark("Conductor rail between the tracks"),
            ThirdRailPlacement.Left => Translations.Mark("Conductor rail on the left of the way the track was drawn"),
            ThirdRailPlacement.Right => Translations.Mark("Conductor rail on the right of the way the track was drawn"),
            ThirdRailPlacement.AwayFromPlatform => Translations.Mark("Conductor rail on the side away from the platforms at stations, else outside"),
            _ => Translations.Mark("Conductor rail outside the tracks, away from the next one"),
        };

        /// <summary>A conductor rail side's pictogram (#1177).</summary>
        public static string ThirdRailSideIcon(ThirdRailPlacement side) => side switch
        {
            ThirdRailPlacement.Inner => "fold-horizontal",
            ThirdRailPlacement.Left => "os-turn-left",
            ThirdRailPlacement.Right => "os-turn-right",
            ThirdRailPlacement.AwayFromPlatform => "flip-horizontal-2",
            _ => "unfold-horizontal",
        };

        /// <summary>A conductor rail contact's name, on mouse-over (#1177).</summary>
        public static string ThirdRailContactName(ThirdRailContact contact) => contact switch
        {
            ThirdRailContact.Side => Translations.Mark("Side contact: the shoes press on the conductor rail's side, a board over its top"),
            ThirdRailContact.Bottom => Translations.Mark("Bottom contact: the shoes run under a conductor rail hooded all round"),
            _ => Translations.Mark("Top contact: the shoes slide on the conductor rail's top, a board held over it"),
        };

        /// <summary>A conductor rail contact's pictogram (#1177).</summary>
        public static string ThirdRailContactIcon(ThirdRailContact contact) => contact switch
        {
            ThirdRailContact.Side => "move-right",
            ThirdRailContact.Bottom => "arrow-up-from-line",
            _ => "arrow-down-to-line",
        };

        /// <summary>The central-rail button's label (#1261).</summary>
        // TRANSLATORS: Tracks and Roads menus, the gauge row of tram track: the button for track with one guide rail in the middle and no gauge (guided trams on rubber tyres, as Paris T5 and T6). Keep it short.
        public static readonly string CentralRailLabel = Translations.Mark("Central rail");

        /// <summary>The central-rail button's name, on mouse-over (#1261).</summary>
        public static readonly string CentralRailName =
            Translations.Mark("Central guide rail: one rail between two tyre paths, for guided trams on rubber tyres; trams on steel rails cannot run here");

        /// <summary>One choice of one axis: shown when the rules offer the railway in hand that, and picking the preset which has it.</summary>
        static void Axis(string id, string row, int order, [Localised] string name, string icon, Func<string> label, Func<RailCrossSection, string> target,
            Func<RailCrossSection, bool> chosen, Action<string> pick, Func<string, string> era)
        {
            // The preset the button picks, worked out again only when the track in hand changes.
            RailCrossSection from = null;
            string to = null;
            CrossSection built = null;
            string Target()
            {
                RailCrossSection rail = InHand();
                if (!ReferenceEquals(rail, from))
                {
                    from = rail;
                    to = rail == null ? null : target(rail);
                    built = to == null ? null : RoadPresets.Get(to);
                }

                return to;
            }

            HudRegistry.Register(new HudMenuOption
            {
                Id = "track.rail." + id, Group = Group, Row = row, Order = order,
                Name = name, LucideIcon = icon, Label = label,
                Shown = () => Target() != null,
                IsSelected = () => InHand() is RailCrossSection rail && chosen(rail),
                // Main lines are the state's in most rulesets, as with the preset buttons.
                Permission = () => Target() != null && built != null ? RoadCosts.PermissionFor(built, null) : null,
                AsksState = () => Target() is string preset && built != null && era(preset) == null && RoadTool.AsksTheState(built), // #608
                Refusal = () => Target() is string preset ? era(preset) : null,
                Select = () =>
                {
                    if (Target() is string preset) pick(preset);
                },
            });
        }
    }
}
