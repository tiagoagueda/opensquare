using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// What the player chose for one deck of a placed asset (#823): its road
    /// or path preset, or its railway's tracks, gauge (dual gauge included),
    /// electrification and power system. A field left empty (or 0) keeps the
    /// deck's own, as its asset.toml writes it. It belongs to the placed asset,
    /// not to the file: saved with it, kept when it is moved, sent as text
    /// (<see cref="Format"/>) by the place and upgrade commands.
    /// </summary>
    public struct DeckChoice : IEquatable<DeckChoice>
    {
        /// <summary>Longest text a choice may be (it is kept in a fixed string of the placed asset).</summary>
        public const int MaxTextLength = 120;

        /// <summary>Road and path: the preset chosen; null or empty for the deck's own.</summary>
        public string Preset;

        /// <summary>Rail: the number of tracks; 0 for the deck's own.</summary>
        public int Tracks;

        /// <summary>Rail: the gauge, and the second gauge of dual-gauge track (0 for one gauge); a gauge not set (<see cref="TrackGauges.Unset"/>) keeps the deck's own (both).</summary>
        public int GaugeMm
        {
            readonly get => TrackGauges.Unpack(m_Gauge);
            set => m_Gauge = TrackGauges.Pack(value);
        }

        public int SecondGaugeMm;

        // Packed (TrackGauges.Pack), so a choice that starts empty has no gauge.
        ushort m_Gauge;

        /// <summary>Rail: "none", "overhead" or "third-rail"; null or empty for the deck's own.</summary>
        public string Electrification;

        /// <summary>Rail: the power system (25 kV 50 Hz AC); none for the deck's own, or the rules' for the electrification chosen.</summary>
        public PowerSystem Power;

        public bool IsEmpty => string.IsNullOrEmpty(Preset) && Tracks == 0 && !TrackGauges.IsSet(GaugeMm) && string.IsNullOrEmpty(Electrification) && Power.IsNone;

        /// <summary>
        /// The choice as text, the same on every machine:
        /// "tracks=2;gauge=1668+1435;electrification=overhead;power=25kV 50Hz AC",
        /// or "" for none. The power is written as <see cref="PowerSystem.ToString"/>;
        /// any text <see cref="PowerSystem.TryParse"/> reads is read back ("25kV 50Hz", as saves before voltages wrote it).
        /// </summary>
        public string Format()
        {
            var b = new StringBuilder();
            void Add(string key, string value)
            {
                if (b.Length > 0) b.Append(';');
                b.Append(key).Append('=').Append(value);
            }

            if (!string.IsNullOrEmpty(Preset)) Add("preset", Preset);
            if (Tracks > 0) Add("tracks", Tracks.ToString(CultureInfo.InvariantCulture));
            if (TrackGauges.IsSet(GaugeMm)) Add("gauge", StructureDeck.GaugeText(GaugeMm, SecondGaugeMm));
            if (!string.IsNullOrEmpty(Electrification)) Add("electrification", Electrification);
            if (!Power.IsNone) Add("power", Power.ToString());
            return b.ToString();
        }

        /// <summary>Reads <see cref="Format"/>'s text; "" or null is the empty choice. False for anything else: an unknown key, a value out of range, too long.</summary>
        public static bool TryParse(string text, out DeckChoice choice)
        {
            choice = default;
            if (string.IsNullOrEmpty(text)) return true;
            if (text.Length > MaxTextLength) return false;
            foreach (string part in text.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) return false;
                string key = part.Substring(0, eq), value = part.Substring(eq + 1);
                if (value.Length == 0) return false;
                switch (key)
                {
                    case "preset":
                        if (choice.Preset != null || !IsPresetId(value)) return false;
                        choice.Preset = value;
                        break;
                    case "tracks":
                        if (choice.Tracks != 0 || !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int tracks) || tracks < 1 || tracks > 4) return false;
                        choice.Tracks = tracks;
                        break;
                    case "gauge":
                        if (TrackGauges.IsSet(choice.GaugeMm) || !StructureDeck.TryParseGauges(value, out int gauge, out int second)) return false;
                        choice.GaugeMm = gauge;
                        choice.SecondGaugeMm = second;
                        break;
                    case "electrification":
                        if (choice.Electrification != null || !ElectrificationExtensions.TryParse(value, out _)) return false;
                        choice.Electrification = value;
                        break;
                    case "power":
                        if (!choice.Power.IsNone || !PowerSystem.TryParse(value, out choice.Power) || choice.Power.IsNone) return false;
                        break;
                    default:
                        return false;
                }
            }

            return true;
        }

        /// <summary>A preset id as packages write them: letters, digits, dots, dashes and underscores.</summary>
        static bool IsPresetId(string id)
        {
            if (id.Length == 0 || id.Length > MaxTextLength) return false;
            foreach (char c in id)
            {
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '.' || c == '-' || c == '_')) return false;
            }

            return true;
        }

        public bool Equals(DeckChoice other) => Format() == other.Format();

        public override bool Equals(object obj) => obj is DeckChoice other && Equals(other);

        public override int GetHashCode() => Format().GetHashCode();

        public override string ToString() => Format();
    }

    /// <summary>
    /// The rules of a placed asset's deck choices (#823), Unity-free: which a
    /// deck allows, what a save keeps of them when the asset has changed, the
    /// options the placement tool and the asset's card show, and the checks
    /// and the price of an upgrade.
    /// </summary>
    public static class DeckChoices
    {
        /// <summary>Why a deck does not take a choice (marked for translation), or null when it does: each field is the deck's own or one it offers.</summary>
        public static string Refusal(StructureDeck deck, DeckChoice choice)
        {
            if (deck == null) return Translations.Mark("The asset has no such deck.");
            if (choice.IsEmpty) return null;
            bool rail = deck.Network == DeckNetwork.Rail;
            bool road = deck.Network == DeckNetwork.Road || deck.Network == DeckNetwork.Path;
            if (!rail && (choice.Tracks > 0 || TrackGauges.IsSet(choice.GaugeMm) || !string.IsNullOrEmpty(choice.Electrification) || !choice.Power.IsNone))
            {
                return Translations.Mark("This deck carries no railway.");
            }

            if (!road && !string.IsNullOrEmpty(choice.Preset)) return Translations.Mark("This deck carries no road or path.");
            if (!AllowsPreset(deck, choice.Preset)) return Translations.Mark("The asset does not offer that road on this deck.");
            if (!AllowsTracks(deck, choice.Tracks)) return Translations.Mark("The asset does not offer that number of tracks on this deck.");
            if (!AllowsGauge(deck, choice.GaugeMm, choice.SecondGaugeMm)) return Translations.Mark("The asset does not offer that gauge on this deck.");
            if (!AllowsElectrification(deck, choice.Electrification)) return Translations.Mark("The asset does not offer that electrification on this deck.");
            if (!AllowsPower(deck, choice.Power)) return Translations.Mark("The asset does not offer that power system on this deck.");
            return null;
        }

        static bool AllowsPreset(StructureDeck deck, string preset) =>
            string.IsNullOrEmpty(preset) || preset == deck.Preset || deck.PresetChoices.Contains(preset);

        static bool AllowsTracks(StructureDeck deck, int tracks) =>
            tracks == 0 || tracks == deck.Tracks || deck.TrackChoices.Contains(tracks);

        static bool AllowsGauge(StructureDeck deck, int gauge, int second) =>
            !TrackGauges.IsSet(gauge) || (gauge == deck.GaugeMm && second == deck.SecondGaugeMm) || deck.GaugeChoices.Contains((gauge, second));

        static bool AllowsElectrification(StructureDeck deck, string e) =>
            string.IsNullOrEmpty(e) || e == deck.Electrification || deck.ElectrificationChoices.Contains(e);

        static bool AllowsPower(StructureDeck deck, PowerSystem power) =>
            power.IsNone || power == deck.Power || deck.PowerChoices.Contains(power);

        /// <summary>
        /// What a deck still allows of a choice made with another version of
        /// the asset (a save opened after the package changed): each field it no
        /// longer offers goes back to the deck's own, and is named in <paramref name="dropped"/>.
        /// </summary>
        public static DeckChoice Keep(StructureDeck deck, DeckChoice choice, List<string> dropped)
        {
            if (deck == null)
            {
                if (!choice.IsEmpty) dropped?.Add("deck");
                return default;
            }

            bool rail = deck.Network == DeckNetwork.Rail;
            bool road = deck.Network == DeckNetwork.Road || deck.Network == DeckNetwork.Path;
            DeckChoice kept = choice;
            if (!string.IsNullOrEmpty(kept.Preset) && (!road || !AllowsPreset(deck, kept.Preset)))
            {
                dropped?.Add("preset " + kept.Preset);
                kept.Preset = null;
            }

            if (kept.Tracks != 0 && (!rail || !AllowsTracks(deck, kept.Tracks)))
            {
                dropped?.Add("tracks " + kept.Tracks.ToString(CultureInfo.InvariantCulture));
                kept.Tracks = 0;
            }

            if (TrackGauges.IsSet(kept.GaugeMm) && (!rail || !AllowsGauge(deck, kept.GaugeMm, kept.SecondGaugeMm)))
            {
                dropped?.Add("gauge " + StructureDeck.GaugeText(kept.GaugeMm, kept.SecondGaugeMm));
                kept.GaugeMm = TrackGauges.Unset;
                kept.SecondGaugeMm = 0;
            }

            if (!string.IsNullOrEmpty(kept.Electrification) && (!rail || !AllowsElectrification(deck, kept.Electrification)))
            {
                dropped?.Add("electrification " + kept.Electrification);
                kept.Electrification = null;
            }

            if (!kept.Power.IsNone && (!rail || !AllowsPower(deck, kept.Power)))
            {
                dropped?.Add("power " + kept.Power);
                kept.Power = default;
            }

            return kept;
        }

        /// <summary>
        /// The limits of a list of choices sent by a command, one text per deck
        /// (<see cref="DeckChoice.Format"/>): at most <see cref="StructureDeck.MaxDecks"/>,
        /// each readable. Null when they keep to them, else what is wrong (for
        /// <c>CommandLimits</c>, issue #500).
        /// </summary>
        public static string Validate(string name, IReadOnlyList<string> texts)
        {
            if (texts == null) return null;
            if (texts.Count > StructureDeck.MaxDecks) return $"{name} has more than {StructureDeck.MaxDecks} decks";
            for (int i = 0; i < texts.Count; i++)
            {
                if (!DeckChoice.TryParse(texts[i], out _)) return $"{name}[{i}] is not a deck choice";
            }

            return null;
        }

        /// <summary>The choice for deck <paramref name="index"/> in a list of texts; empty when there is none or it cannot be read.</summary>
        public static DeckChoice At(IReadOnlyList<string> texts, int index) =>
            texts != null && index >= 0 && index < texts.Count && DeckChoice.TryParse(texts[index], out DeckChoice c) ? c : default;

        /// <summary>
        /// The deck as chosen: <paramref name="choice"/> in place of its own
        /// values when the deck allows it all, else the deck as written.
        /// </summary>
        public static StructureDeck Applied(StructureDeck deck, DeckChoice choice) =>
            deck == null || choice.IsEmpty || Refusal(deck, choice) != null ? deck : deck.With(choice);

        // ---------- The options the placement tool and the card show ----------

        /// <summary>The gauges a deck offers, its own first: (gauge, second gauge), the second 0 for one gauge.</summary>
        public static List<(int Gauge, int Second)> GaugeOptions(StructureDeck deck)
        {
            var list = new List<(int, int)>();
            if (deck == null || deck.GaugeChoices.Count == 0) return list;
            list.Add((deck.GaugeMm, deck.SecondGaugeMm));
            foreach ((int, int) g in deck.GaugeChoices)
            {
                if (!list.Contains(g)) list.Add(g);
            }

            return list;
        }

        /// <summary>The electrifications a deck offers, its own first; empty when it offers none.</summary>
        public static List<string> ElectrificationOptions(StructureDeck deck) => Options(deck?.Electrification, deck?.ElectrificationChoices);

        /// <summary>The power systems a deck offers, its own first (none for the rules' own); empty when it offers none.</summary>
        public static List<PowerSystem> PowerOptions(StructureDeck deck)
        {
            var list = new List<PowerSystem>();
            if (deck == null || deck.PowerChoices.Count == 0) return list;
            list.Add(deck.Power);
            foreach (PowerSystem p in deck.PowerChoices)
            {
                if (!list.Contains(p)) list.Add(p);
            }

            return list;
        }

        /// <summary>The road or path presets a deck offers, its own first; empty when it offers none.</summary>
        public static List<string> PresetOptions(StructureDeck deck) => Options(deck?.Preset, deck?.PresetChoices);

        /// <summary>The numbers of tracks a deck offers, its own first; empty when it offers none.</summary>
        public static List<int> TrackOptions(StructureDeck deck)
        {
            var list = new List<int>();
            if (deck == null || deck.TrackChoices.Count == 0) return list;
            list.Add(deck.Tracks);
            foreach (int n in deck.TrackChoices)
            {
                if (!list.Contains(n)) list.Add(n);
            }

            return list;
        }

        static List<string> Options(string own, List<string> choices)
        {
            var list = new List<string>();
            if (choices == null || choices.Count == 0) return list;
            list.Add(own ?? string.Empty);
            foreach (string c in choices)
            {
                if (!list.Contains(c)) list.Add(c);
            }

            return list;
        }

        /// <summary>
        /// <paramref name="choice"/> with one field set (the others kept), as a
        /// row of the tool or the card picks it; a value equal to the deck's own
        /// clears the field, so the choice stays the smallest that says it.
        /// </summary>
        public static DeckChoice WithGauge(StructureDeck deck, DeckChoice choice, int gauge, int second)
        {
            bool own = gauge == deck.GaugeMm && second == deck.SecondGaugeMm;
            choice.GaugeMm = own ? TrackGauges.Unset : gauge;
            choice.SecondGaugeMm = own ? 0 : second;
            return choice;
        }

        public static DeckChoice WithTracks(StructureDeck deck, DeckChoice choice, int tracks)
        {
            choice.Tracks = tracks == deck.Tracks ? 0 : tracks;
            return choice;
        }

        public static DeckChoice WithElectrification(StructureDeck deck, DeckChoice choice, string e)
        {
            choice.Electrification = e == deck.Electrification ? null : e;
            choice.Power = default; // the power systems differ by electrification: back to the deck's or the rules' own
            return choice;
        }

        public static DeckChoice WithPower(StructureDeck deck, DeckChoice choice, PowerSystem power)
        {
            choice.Power = power == deck.Power ? default : power;
            return choice;
        }

        public static DeckChoice WithPreset(StructureDeck deck, DeckChoice choice, string preset)
        {
            choice.Preset = preset == deck.Preset ? null : preset;
            return choice;
        }

        // ---------- A railway deck's track, its upgrade's checks and price ----------

        /// <summary>
        /// The track a rail deck (as chosen, <see cref="Applied"/>) is laid
        /// with, composed by the rules for its kind, tracks, electrification,
        /// power and gauges; null for a deck of another network or a kind the
        /// rules do not know. Laid out right-handed; the game mirrors it for
        /// left-hand running.
        /// </summary>
        public static RailCrossSection RailOf(StructureDeck deck, RailRules rules)
        {
            if (deck == null || deck.Network != DeckNetwork.Rail || rules == null) return null;
            if (!RailKindExtensions.TryParse(deck.RailKind, out RailKind kind) || !ElectrificationExtensions.TryParse(deck.Electrification, out Electrification e)) return null;
            PowerSystem power = e == Rail.Electrification.None ? default
                : !deck.Power.IsNone ? deck.Power
                : rules.PowerOf(kind, e);
            int gauge = TrackGauges.Or(deck.GaugeMm, rules.Kind(kind).GaugeMm);
            int second = TrackGauges.IsSet(deck.GaugeMm) ? deck.SecondGaugeMm : 0;
            return RailPresets.Compose(kind, Math.Max(1, Math.Min(4, deck.Tracks)), e, rules, gauge, second, power);
        }

        /// <summary>
        /// What changing a deck's railway costs, in cents, for
        /// <paramref name="metres"/> of deck: track relaid (another gauge, a
        /// third rail added or taken up, other tracks) is priced as new track of
        /// the kind, with its wiring; only the wiring changed (put up, changed to
        /// another system) is priced as the wiring; wires taken down cost a tenth
        /// of putting them up. Nothing changed costs nothing.
        /// </summary>
        public static long RailPriceCents(RailCrossSection from, RailCrossSection to, double metres, RailRules rules)
        {
            if (from == null || to == null || rules == null || metres <= 0) return 0;
            bool relaid = from.Kind != to.Kind || from.TrackCount != to.TrackCount || from.GaugeMm != to.GaugeMm || from.SecondGaugeMm != to.SecondGaugeMm;
            if (relaid) return (long)Math.Round(rules.CostPerMetreCents(to) * metres);
            bool rewired = from.Electrification != to.Electrification || from.Power != to.Power;
            if (!rewired) return 0;
            if (to.Electrification == Rail.Electrification.None)
            {
                return (long)Math.Round(WiringPerMetreCents(from, rules) * metres / 10.0);
            }

            return (long)Math.Round(WiringPerMetreCents(to, rules) * metres);
        }

        /// <summary>The wiring of a section per metre of route, in cents: each track's catenary or third rail.</summary>
        static long WiringPerMetreCents(RailCrossSection section, RailRules rules)
        {
            RailKindRules k = rules.Kind(section.Kind);
            long perTrack = section.Electrification switch
            {
                Rail.Electrification.Overhead => k.OverheadPerTrackMetreCents,
                Rail.Electrification.ThirdRail => k.ThirdRailPerTrackMetreCents,
                _ => 0,
            };
            return perTrack * section.TrackCount;
        }

        /// <summary>
        /// Why a deck's track may not become <paramref name="to"/> with these
        /// trains on it (marked for translation), or null: each must be able to
        /// run on the new track, on one of its gauges, by its wire or third rail
        /// at a power system it takes (the deck's new one), or by what it
        /// carries (<see cref="TrainRoutes.CanRun"/>).
        /// </summary>
        public static string TrainRefusal(IEnumerable<TransitVehicleType> trains, RailCrossSection to, RailRules rules) =>
            AllRun(trains, to, rules) ? null : Translations.Mark("A train on this deck could not run on the new track: it needs another gauge or power.");

        /// <summary>
        /// Why a deck's track may not become <paramref name="to"/> with transit
        /// lines routed over it (marked for translation), or null: the
        /// vehicles of each such line, its own type and those of its mixed
        /// fleet, must be able to run on the new track, as for
        /// <see cref="TrainRefusal"/>, though none is on the deck now.
        /// </summary>
        public static string LineRefusal(IEnumerable<TransitVehicleType> lineVehicles, RailCrossSection to, RailRules rules) =>
            AllRun(lineVehicles, to, rules) ? null : Translations.Mark("A line routed over this deck has vehicles that could not run on the new track: they need another gauge or power.");

        static bool AllRun(IEnumerable<TransitVehicleType> vehicles, RailCrossSection to, RailRules rules)
        {
            if (vehicles == null || to == null) return true;
            bool wired = to.Electrification == Rail.Electrification.Overhead, third = to.Electrification == Rail.Electrification.ThirdRail;
            byte kind = (byte)(to.Kind + 1);
            foreach (TransitVehicleType vehicle in vehicles)
            {
                if (vehicle == null) continue;
                int gauge = TrainRoutes.GaugeOf(vehicle, rules);
                bool runs = TrainRoutes.CanRun(vehicle, gauge, kind, to.GaugeMm, wired, third, false, to.Power, to.RubberTyred, to.Trough)
                            || (to.SecondGaugeMm > 0 && TrainRoutes.CanRun(vehicle, gauge, kind, to.SecondGaugeMm, wired, third, false, to.Power, to.RubberTyred, to.Trough));
                if (!runs) return false;
            }

            return true;
        }

        /// <summary>
        /// Why a deck's track may not become <paramref name="to"/> where other
        /// track is joined to its ends (marked for translation), or null. The
        /// track joined at either end must share a gauge with it; a gauge
        /// changer or the approach rebuilt to the new gauge first lets it.
        /// Where it is powered otherwise than the new track (another supply:
        /// overhead wire, third rail or none; or another power system: 25 kV
        /// 50 Hz AC against 3 kV DC), every vehicle in use (the trains on the
        /// deck and the vehicles of the lines routed over it) must run on both:
        /// by taking both systems (a dual- or multi-system train), or by its own
        /// power where one side has none. With no vehicle in use a change of
        /// power is let. Each joined track is (at the deck's start, its gauge,
        /// its second gauge or 0, its electrification, its power system).
        /// </summary>
        public static string JoinRefusal(IEnumerable<(bool AtStart, int Gauge, int Second, Rail.Electrification Electrification, PowerSystem Power)> joined, RailCrossSection to,
            IEnumerable<TransitVehicleType> inUse = null, RailRules rules = null)
        {
            if (joined == null || to == null) return null;
            List<TransitVehicleType> vehicles = inUse == null ? new List<TransitVehicleType>() : new List<TransitVehicleType>(inUse);
            rules ??= RailRules.Current;
            foreach ((bool atStart, int gauge, int second, Rail.Electrification e, PowerSystem power) in joined)
            {
                if (!TrackGauges.IsSet(gauge)) continue;
                bool shares = gauge == to.GaugeMm || gauge == to.SecondGaugeMm || (second > 0 && (second == to.GaugeMm || second == to.SecondGaugeMm));
                if (!shares)
                {
                    return atStart
                        ? Translations.Mark("The track joined at the deck's start is of another gauge: build a gauge changer there or rebuild that track first.")
                        : Translations.Mark("The track joined at the deck's end is of another gauge: build a gauge changer there or rebuild that track first.");
                }

                if (SamePower(e, power, to.Electrification, to.Power) || RunsOnBoth(vehicles, (e, power), (to.Electrification, to.Power), rules)) continue;
                return atStart
                    ? Translations.Mark("The track joined at the deck's start is powered otherwise, and a train in use could not run on both: it needs both systems or its own power.")
                    : Translations.Mark("The track joined at the deck's end is powered otherwise, and a train in use could not run on both: it needs both systems or its own power.");
            }

            return null;
        }

        /// <summary>Whether two tracks are powered alike: the same supply and, where it is wire or third rail, the same system (none: not known, taken as alike).</summary>
        public static bool SamePower(Rail.Electrification a, PowerSystem aSystem, Rail.Electrification b, PowerSystem bSystem) =>
            a == b && (a == Rail.Electrification.None || aSystem.IsNone || bSystem.IsNone || aSystem == bSystem);

        /// <summary>
        /// Whether every vehicle can move on track of either power (a supply
        /// and its system): <see cref="TrainRoutes.PowerFits(TransitVehicleType, bool, bool, PowerSystem, bool)"/> on each.
        /// </summary>
        public static bool RunsOnBoth(IEnumerable<TransitVehicleType> vehicles, (Rail.Electrification Supply, PowerSystem System) a, (Rail.Electrification Supply, PowerSystem System) b, RailRules rules = null)
        {
            if (vehicles == null) return true;
            rules ??= RailRules.Current;
            foreach (TransitVehicleType v in vehicles)
            {
                if (v == null) continue;
                if (!TrainRoutes.PowerFits(v, a.Supply == Rail.Electrification.Overhead, a.Supply == Rail.Electrification.ThirdRail, a.System, false)) return false;
                if (!TrainRoutes.PowerFits(v, b.Supply == Rail.Electrification.Overhead, b.Supply == Rail.Electrification.ThirdRail, b.System, false)) return false;
            }

            return true;
        }
    }
}
