using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// Railway presets: one for every kind (light rail, metro, commuter, main
    /// line, high speed), number of tracks (1 to 4), electrification (none,
    /// overhead wire, third rail), power system (each one the rules offer the
    /// kind: 25 kV 50 Hz, 15 kV 16.7 Hz, 3 kV DC...) and gauge (each gauge the rules name, and
    /// dual gauge where they allow it), composed from the engineering rules in
    /// force (<see cref="RailRules"/>), so spacings and clearances follow the
    /// ruleset. Ids read "core.rail.&lt;kind&gt;-&lt;tracks&gt;-&lt;electrification&gt;[-&lt;system&gt;]-&lt;gauge&gt;",
    /// such as "core.rail.heavy-double-overhead-25kv-50hz-iberian" or
    /// "core.rail.heavy-double-none-dual-iberian-standard". High speed has no
    /// third rail (it is limited to <see cref="RailRules.ThirdRailMaxSpeed"/>).
    /// Third-rail metro also comes equipped for rubber-tyred trains (#1189), its
    /// id ending "-rubber" (<see cref="RubberWord"/>), and the vacuum tube also
    /// glass-topped (#1179), its id ending "-glazed" (<see cref="GlazedWord"/>).
    /// Maglev track also comes laid as a trough (#1178), its id ending "-trough"
    /// (<see cref="TroughWord"/>).
    /// Packages may register more, like road presets. Written for right-hand
    /// running; <see cref="Get(string, TrafficSides)"/> mirrors for the kind's side.
    /// </summary>
    public static class RailPresets
    {
        public const string Prefix = "core.rail.";

        static readonly Dictionary<string, RailCrossSection> s_Registered = new Dictionary<string, RailCrossSection>();
        static readonly List<string> s_Order = new List<string>();
        static readonly HashSet<string> s_BuiltInIds = new HashSet<string>();
        static RailRules s_BuiltFrom;

        static RailPresets() => ResetToBuiltIn();

        /// <summary>The preset a rail tool starts with: double-track commuter line with overhead wire, in the commuter gauge of the rules in force.</summary>
        public static string Default => DefaultId(RailKind.Commuter, 2, Electrification.Overhead, RailRules.Current);

        /// <summary>The id of a kind's preset in the gauge the rules build that kind to.</summary>
        public static string DefaultId(RailKind kind, int tracks, Electrification e, RailRules rules) =>
            IdOf(kind, tracks, e, rules.PowerOf(kind, e), rules.GaugeName(rules.Kind(kind).GaugeMm),
                kind == RailKind.Rack && rules.RackSystems.Count > 0 ? rules.RackSystems[0].Key : null);

        /// <summary>Preset ids, built-in first (by kind, tracks, electrification, gauge), then packages in load order.</summary>
        public static IReadOnlyList<string> Ids
        {
            get
            {
                Refresh();
                return s_Order;
            }
        }

        /// <summary>The presets packages registered (their own, or replacing a built-in one), in load order.</summary>
        public static IEnumerable<string> PackageIds
        {
            get
            {
                Refresh();
                foreach (string id in s_Order)
                {
                    if (!s_BuiltInIds.Contains(id)) yield return id;
                }
            }
        }

        /// <summary>Whether a package registered the preset of this id.</summary>
        public static bool IsPackaged(string id)
        {
            Refresh();
            return id != null && s_Registered.ContainsKey(id) && !s_BuiltInIds.Contains(id);
        }

        /// <summary>
        /// A copy of a preset as composed (right-hand running), or null if no preset has that id. Besides
        /// the presets offered (<see cref="Ids"/>), the built-in formations of the lines the map import lays
        /// in a gauge the rules name but do not offer the kind (#1151: a 750 mm line, 1520 mm track on a
        /// map outside its region), so such track keeps its preset.
        /// </summary>
        public static RailCrossSection Get(string id)
        {
            Refresh();
            if (id == null) return null;
            if (s_Registered.TryGetValue(id, out RailCrossSection s)) return s.Clone();
            return id.StartsWith(Prefix, StringComparison.Ordinal) && Unoffered().TryGetValue(id, out s) ? s.Clone() : null;
        }

        static Dictionary<string, RailCrossSection> s_Unoffered;
        static RailRules s_UnofferedFrom;

        /// <summary>
        /// The built-in formations, for the rules in force, of the kinds the map import lays (light rail,
        /// metro, commuter, main line, high speed) in every named gauge and known dual pair they are not
        /// offered in; made on the first id looked for that is not offered, once for each set of rules.
        /// </summary>
        static Dictionary<string, RailCrossSection> Unoffered()
        {
            RailRules rules = RailRules.Current;
            if (s_Unoffered != null && ReferenceEquals(s_UnofferedFrom, rules)) return s_Unoffered;
            var made = new Dictionary<string, RailCrossSection>();
            var named = new List<int>();
            foreach ((_, int g) in rules.Gauges) named.Add(g);
            foreach (RailKind kind in new[] { RailKind.LightRail, RailKind.Metro, RailKind.Commuter, RailKind.Heavy, RailKind.HighSpeed })
            {
                RailKindRules k = rules.Kind(kind);
                if (k.OtherGauges != null && k.OtherGauges.Length == 0) continue;   // a kind built to its own gauge only
                List<(int gauge, int second)> offered = GaugeOptions(kind, rules);
                var options = new List<(int, int)>();
                foreach (int g in named)
                {
                    if (!offered.Contains((g, 0))) options.Add((g, 0));
                }

                foreach ((int first, int second) pair in rules.AllDualGauges())
                {
                    if (!offered.Contains(pair) && named.Contains(pair.first) && named.Contains(pair.second)) options.Add(pair);
                }

                int maxTracks = Math.Max(1, Math.Min(4, k.MaxTracks));
                for (int tracks = 1; tracks <= maxTracks; tracks++)
                {
                    foreach (Electrification e in (Electrification[])Enum.GetValues(typeof(Electrification)))
                    {
                        if (!Allowed(kind, e, rules)) continue;
                        foreach (PowerSystem power in k.SystemsFor(e))
                        {
                            foreach ((int gauge, int second) in options)
                            {
                                RailCrossSection section = Compose(kind, tracks, e, rules, gauge, second, power);
                                if (!s_Registered.ContainsKey(section.Id)) made[section.Id] = section;
                                if (OffersRubberTyred(kind, e, rules, second))
                                {
                                    section = Compose(kind, tracks, e, rules, gauge, second, power, rubberTyred: true);
                                    if (!s_Registered.ContainsKey(section.Id)) made[section.Id] = section;
                                }
                            }
                        }
                    }
                }
            }

            s_UnofferedFrom = rules;
            return s_Unoffered = made;
        }

        /// <summary>A copy of a preset laid out for the running side its kind keeps to in a game with these sides.</summary>
        public static RailCrossSection Get(string id, TrafficSides sides)
        {
            RailCrossSection s = Get(id);
            return s == null || RailRules.SideOf(s.Kind, sides) == TrafficSide.Right ? s : s.Mirrored();
        }

        /// <summary>Adds or replaces a preset (packages loaded later win). Returns the problems that stopped it, if any.</summary>
        public static List<string> Register(RailCrossSection section)
        {
            Refresh();
            List<string> problems = section.Validate(RailRules.Current);
            if (string.IsNullOrEmpty(section.Id))
            {
                problems.Add("a preset needs an id");
            }

            if (problems.Count > 0)
            {
                return problems;
            }

            if (!s_Registered.ContainsKey(section.Id))
            {
                s_Order.Add(section.Id);
            }

            s_BuiltInIds.Remove(section.Id);
            s_Registered[section.Id] = section.Clone();
            return problems;
        }

        /// <summary>Forgets presets from packages and composes the built-in ones again from the rules in force.</summary>
        public static void ResetToBuiltIn()
        {
            s_Registered.Clear();
            s_Order.Clear();
            s_BuiltInIds.Clear();
            s_BuiltFrom = null;
            s_Unoffered = null;
            Refresh();
        }

        /// <summary>When a new ruleset is in force, the built-in presets are composed again (package presets are kept, after them).</summary>
        static void Refresh()
        {
            if (s_BuiltFrom != null && ReferenceEquals(s_BuiltFrom, RailRules.Current))
            {
                return;
            }

            s_BuiltFrom = RailRules.Current;
            var packaged = new List<string>();
            foreach (string id in s_Order)
            {
                if (s_BuiltInIds.Contains(id))
                {
                    s_Registered.Remove(id);
                }
                else
                {
                    packaged.Add(id);
                }
            }

            s_Order.Clear();
            s_BuiltInIds.Clear();
            foreach (RailCrossSection section in BuiltIn(s_BuiltFrom))
            {
                if (s_Registered.ContainsKey(section.Id))
                {
                    continue;   // a package replaced it
                }

                s_Order.Add(section.Id);
                s_BuiltInIds.Add(section.Id);
                s_Registered[section.Id] = section;
            }

            s_Order.AddRange(packaged);
        }

        public static string TracksWord(int tracks) => tracks switch
        {
            1 => "single",
            2 => "double",
            3 => "triple",
            4 => "quad",
            _ => throw new ArgumentOutOfRangeException(nameof(tracks), "1 to 4 tracks"),
        };

        public static bool TryParseTracks(string word, out int tracks)
        {
            switch ((word ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "1": case "single": tracks = 1; return true;
                case "2": case "double": tracks = 2; return true;
                case "3": case "triple": tracks = 3; return true;
                case "4": case "quad": case "quadruple": case "four": tracks = 4; return true;
                default: tracks = 0; return false;
            }
        }

        /// <summary>
        /// Most UTF-8 bytes a preset id may have: what a segment keeps of its
        /// cross-section's id (a FixedString64Bytes holds 61), and so what a
        /// save keeps of it.
        /// </summary>
        public const int MaxIdBytes = 61;

        /// <summary>
        /// A preset id; <paramref name="gauge"/> is a gauge name, or
        /// "dual-iberian-standard" (see <see cref="GaugeWord"/>). One longer than
        /// <see cref="MaxIdBytes"/> (dual gauge with a long power system, a rack
        /// system's key) is cut and given "~" and eight hex digits of a hash of
        /// the whole (FNV-1a, the same on every machine) before its rack
        /// system's key, which it keeps at its end, so every id fits a
        /// segment and a save and the same choices always give the same id. Ids
        /// that fit are as they always were.
        /// </summary>
        public static string IdOf(RailKind kind, int tracks, Electrification e, PowerSystem power, string gauge, string rack = null, bool rubberTyred = false, bool glazed = false, bool trough = false) =>
            Fit(Prefix + kind.IdPart() + "-" + TracksWord(tracks) + "-" + e.IdPart() + (e == Electrification.None ? string.Empty : "-" + power.IdPart) + "-" + gauge,
                (string.IsNullOrEmpty(rack) ? string.Empty : "-" + rack) + (rubberTyred ? "-" + RubberWord : string.Empty) + (glazed ? "-" + GlazedWord : string.Empty)
                + (trough ? "-" + TroughWord : string.Empty));

        /// <summary>
        /// The word that ends the id of a glass-topped vacuum tube (#1179), and that picks it in
        /// the rail tool's words ("tube double glazed"); "closed" picks the ordinary steel tube.
        /// Kept at the id's end, so a cut id still says it.
        /// </summary>
        public const string GlazedWord = "glazed";

        /// <summary>
        /// Whether the rules offer a kind's track glass-topped (#1179): a kind drawn as a tube
        /// (<see cref="TrackLook.Tube"/>, the vacuum tube), its upper half glass so its pods are
        /// seen, at <see cref="RailKindRules.GlazedPremiumBp"/> more.
        /// </summary>
        public static bool OffersGlazed(RailKind kind, RailRules rules) =>
            rules.Kind(kind).Look == TrackLook.Tube && Allowed(kind, Electrification.None, rules);

        /// <summary>
        /// The word that ends the id of maglev track laid as a trough (#1178), and that picks it in
        /// the rail tool's words ("maglev double trough"); "beam" picks the T-shaped beam.
        /// </summary>
        public const string TroughWord = "trough";

        /// <summary>
        /// Whether the rules offer a kind's track laid as a trough (#1178): a kind drawn as a
        /// maglev's guideway (<see cref="TrackLook.Guideway"/>), in a single gauge.
        /// </summary>
        public static bool OffersTrough(RailKind kind, RailRules rules, int secondGaugeMm = 0) =>
            rules.LookOf(kind) == TrackLook.Guideway && secondGaugeMm == 0;

        /// <summary>
        /// The word that ends the id of track equipped for rubber-tyred trains (#1189), and that
        /// picks it in the rail tool's words ("metro double third rubber"); "steel" picks plain track.
        /// Kept at the id's end like a rack system's key, so a cut id still says it.
        /// </summary>
        public const string RubberWord = "rubber";

        /// <summary>
        /// Whether the rules offer a kind's track with this electrification equipped for
        /// rubber-tyred trains (#1189): third-rail metro, in a single gauge, as the guide bars
        /// carry the current and the tyres' rolling tracks sit outside one pair of rails.
        /// </summary>
        public static bool OffersRubberTyred(RailKind kind, Electrification e, RailRules rules, int secondGaugeMm = 0) =>
            kind == RailKind.Metro && e == Electrification.ThirdRail && secondGaugeMm == 0 && Allowed(kind, e, rules);

        /// <summary>
        /// Whether a kind's track comes with a central guide rail instead of rails (#1283), for guided trams
        /// off the street: light rail, with overhead wire or none (a conductor rail would be in the way of the tyres).
        /// </summary>
        public static bool CentralRailForm(RailKind kind, Electrification e, int secondGaugeMm = 0) =>
            kind == RailKind.LightRail && e != Electrification.ThirdRail && secondGaugeMm == 0;

        /// <summary>
        /// <paramref name="id"/> and <paramref name="tail"/> together when they fit
        /// <see cref="MaxIdBytes"/>; else the id cut, "~" and a hash of the whole,
        /// then the tail (see <see cref="IdOf"/>).
        /// </summary>
        public static string Fit(string id, string tail = "")
        {
            tail ??= string.Empty;
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(id + tail);
            if (bytes.Length <= MaxIdBytes) return id + tail;
            uint hash = 2166136261;
            foreach (byte b in bytes)
            {
                hash = unchecked((hash ^ b) * 16777619);
            }

            string suffix = "~" + hash.ToString("x8", System.Globalization.CultureInfo.InvariantCulture) + tail;
            string head = id;
            while (System.Text.Encoding.UTF8.GetByteCount(head) > MaxIdBytes - System.Text.Encoding.UTF8.GetByteCount(suffix) || (head.Length > 0 && char.IsHighSurrogate(head[head.Length - 1])))
            {
                head = head.Substring(0, head.Length - 1);
            }

            return head + suffix;
        }

        /// <summary>The gauge part of an id: "iberian", or "dual-iberian-standard" for dual gauge.</summary>
        public static string GaugeWord(int gaugeMm, int secondGaugeMm, RailRules rules) =>
            secondGaugeMm > 0 ? "dual-" + rules.GaugeName(gaugeMm) + "-" + rules.GaugeName(secondGaugeMm) : rules.GaugeName(gaugeMm);

        /// <summary>The gauges a kind's presets come in: its own first, then the others the rules name, then the dual pairs, then light rail's central guide rail (0, #1283).</summary>
        public static List<(int gauge, int second)> GaugeOptions(RailKind kind, RailRules rules)
        {
            List<int> gauges = rules.GaugesOf(kind);
            var options = new List<(int, int)>();
            foreach (int g in gauges)
            {
                options.Add((g, 0));
            }

            foreach ((int first, int second) in rules.DualGauges)
            {
                if (gauges.Contains(first) && gauges.Contains(second))
                {
                    options.Add((first, second));
                }
            }

            // The central guide rail, last (#1283): no gauge of the rules, a form of the track.
            if (CentralRailForm(kind, Electrification.Overhead)) options.Add((CentralRail.GaugeMm, 0));

            return options;
        }

        /// <summary>Whether the rules allow this combination as a preset.</summary>
        public static bool Allowed(RailKind kind, Electrification e, RailRules rules) =>
            rules.Kind(kind).Offers(e) && (e != Electrification.ThirdRail || rules.Kind(kind).DesignSpeed <= rules.ThirdRailMaxSpeed + 0.01f);

        /// <summary>Every built-in preset for the rules given.</summary>
        public static IEnumerable<RailCrossSection> BuiltIn(RailRules rules)
        {
            foreach (RailKind kind in (RailKind[])Enum.GetValues(typeof(RailKind)))
            {
                int maxTracks = Math.Max(1, Math.Min(4, rules.Kind(kind).MaxTracks));
                for (int tracks = 1; tracks <= maxTracks; tracks++)
                {
                    foreach (Electrification e in (Electrification[])Enum.GetValues(typeof(Electrification)))
                    {
                        if (!Allowed(kind, e, rules))
                        {
                            continue;
                        }

                        foreach (PowerSystem power in rules.Kind(kind).SystemsFor(e))
                        {
                            foreach ((int gauge, int second) in GaugeOptions(kind, rules))
                            {
                                if (CentralRail.Is(gauge) && !CentralRailForm(kind, e, second)) continue;   // #1283
                                if (kind == RailKind.Rack && rules.RackSystems.Count > 0)
                                {
                                    // One preset per rack system (#427): Abt, Strub, Riggenbach, Locher.
                                    foreach (RackSystemRules rack in rules.RackSystems)
                                    {
                                        yield return Compose(kind, tracks, e, rules, gauge, second, power, rack);
                                    }

                                    continue;
                                }

                                yield return Compose(kind, tracks, e, rules, gauge, second, power);
                                if (OffersRubberTyred(kind, e, rules, second))
                                {
                                    yield return Compose(kind, tracks, e, rules, gauge, second, power, rubberTyred: true);
                                }

                                if (e == Electrification.None && OffersGlazed(kind, rules))
                                {
                                    yield return Compose(kind, tracks, e, rules, gauge, second, power, glazed: true);   // #1179
                                }

                                if (OffersTrough(kind, rules, second))
                                {
                                    yield return Compose(kind, tracks, e, rules, gauge, second, power, trough: true);   // #1178
                                }
                            }
                        }
                    }
                }
            }
        }

        /// <summary>The name of a glass-topped tube's presets (#1179), translated when shown.</summary>
        public static readonly string GlazedName = Translations.Mark("Vacuum tube, glass-topped");

        static readonly string[] s_KindNames =
        {
            // TRANSLATORS: "Light rail": A name or label in the rail presets. Short text: keep the translation short too | "Metro": A name or label in the rail presets. Short text: keep the translation short too | "Commuter rail": A name or label in the rail presets. Short text: keep the translation short too
            Translations.Mark("Light rail"), Translations.Mark("Metro"), Translations.Mark("Commuter rail"),
            // TRANSLATORS: A name or label in the rail presets. Short text: keep the translation short too
            Translations.Mark("Main line"), Translations.Mark("High-speed line"),
            // TRANSLATORS: "Rack railway": A name or label in the rail presets. Short text: keep the translation short too | "Maglev guideway": A name or label in the rail presets. Short text: keep the translation short too | "Vacuum tube": A name or label in the rail presets. Short text: keep the translation short too
            Translations.Mark("Rack railway"), Translations.Mark("Maglev guideway"), Translations.Mark("Vacuum tube"),
        };

        static readonly string[] s_TrackNames =
        {
            // TRANSLATORS: "single track": A name or label in the rail presets. Short text: keep the translation short too | "double track": A name or label in the rail presets. Short text: keep the translation short too | "triple track": A name or label in the rail presets. Short text: keep the translation short too | "quadruple track": A name or label in the rail presets. Short text: keep the translation short too
            Translations.Mark("single track"), Translations.Mark("double track"), Translations.Mark("triple track"), Translations.Mark("quadruple track"),
        };

        static readonly string[] s_PowerNames =
        {
            // TRANSLATORS: "not electrified": A name or label in the rail presets. Short text: keep the translation short too | "overhead wire": A name or label in the rail presets. Short text: keep the translation short too | "third rail": A name or label in the rail presets. Short text: keep the translation short too
            Translations.Mark("not electrified"), Translations.Mark("overhead wire"), Translations.Mark("third rail"),
        };

        /// <summary>The untranslated parts of a preset's name: kind, tracks, power (the UI joins their translations).</summary>
        public static (string kind, string tracks, string power) NameParts(RailKind kind, int tracks, Electrification e) =>
            (s_KindNames[(int)kind], s_TrackNames[tracks - 1], s_PowerNames[(int)e]);

        /// <summary>
        /// Composes a formation, right-hand running, left to right: cess, the
        /// tracks a track spacing apart, cess. One track runs both ways; two
        /// run one each way; three put a reversible track between them; four
        /// are paired by direction, slow outside and fast inside, with an
        /// interspace for masts between the pairs when wired. Overhead wire
        /// widens the cess for masts. <paramref name="trough"/> lays a maglev's
        /// track as a trough (#1178) where the rules offer it. <paramref name="rubberTyred"/> equips the
        /// tracks for rubber-tyred trains (#1189) where the rules offer it
        /// (<see cref="OffersRubberTyred"/>); elsewhere it is ignored. A gauge of 0 lays light rail with a
        /// central guide rail (#1283), its tracks as close as the type's (<see cref="CentralRail.LaneMetres"/>);
        /// a kind with no such form keeps its own gauge. <paramref name="glazed"/>
        /// makes a vacuum tube glass-topped (#1179, <see cref="OffersGlazed"/>); elsewhere it is ignored.
        /// </summary>
        public static RailCrossSection Compose(RailKind kind, int tracks, Electrification e, RailRules rules, int gaugeMm = TrackGauges.Unset, int secondGaugeMm = 0, PowerSystem power = default,
            RackSystemRules rack = null, bool rubberTyred = false, bool glazed = false, bool trough = false)
        {
            rubberTyred = rubberTyred && OffersRubberTyred(kind, e, rules, secondGaugeMm);
            glazed = glazed && e == Electrification.None && OffersGlazed(kind, rules);
            trough = trough && OffersTrough(kind, rules, secondGaugeMm);   // #1178
            if (kind == RailKind.Rack && rack == null && rules.RackSystems.Count > 0)
            {
                rack = rules.RackSystems[0];
            }

            if (e == Electrification.None)
            {
                power = default;
            }
            else if (power.IsNone)
            {
                power = rules.PowerOf(kind, e);
            }

            if (tracks < 1 || tracks > 4)
            {
                throw new ArgumentOutOfRangeException(nameof(tracks), "1 to 4 tracks");
            }

            RailKindRules k = rules.Kind(kind);
            float cess = k.CessWidth + (e == Electrification.Overhead ? k.MastWidth : 0f);
            bool central = CentralRail.Is(gaugeMm) && CentralRailForm(kind, e, secondGaugeMm);
            int gauge = gaugeMm > 0 || central ? gaugeMm : k.GaugeMm;
            float spacing = central ? Math.Min(k.TrackSpacing, CentralRail.LaneMetres) : k.TrackSpacing;
            RailStrip Track(TrackDirection d, TrackRole r) => new RailStrip(RailStripType.Track, spacing, d, r, gauge, secondGaugeMm);

            var strips = new List<RailStrip> { new RailStrip(RailStripType.Cess, cess) };
            switch (tracks)
            {
                case 1:
                    strips.Add(Track(TrackDirection.Both, TrackRole.Main));
                    break;
                case 2:
                    strips.Add(Track(TrackDirection.Backward, TrackRole.Main));
                    strips.Add(Track(TrackDirection.Forward, TrackRole.Main));
                    break;
                case 3:
                    strips.Add(Track(TrackDirection.Backward, TrackRole.Main));
                    strips.Add(Track(TrackDirection.Both, TrackRole.Reversible));
                    strips.Add(Track(TrackDirection.Forward, TrackRole.Main));
                    break;
                default:
                    strips.Add(Track(TrackDirection.Backward, TrackRole.Slow));
                    strips.Add(Track(TrackDirection.Backward, TrackRole.Fast));
                    if (e == Electrification.Overhead)
                    {
                        strips.Add(new RailStrip(RailStripType.Interspace, k.Interspace));
                    }

                    strips.Add(Track(TrackDirection.Forward, TrackRole.Fast));
                    strips.Add(Track(TrackDirection.Forward, TrackRole.Slow));
                    break;
            }

            strips.Add(new RailStrip(RailStripType.Cess, cess));

            float speed = k.DesignSpeed;
            if (e == Electrification.ThirdRail)
            {
                speed = Math.Min(speed, rules.ThirdRailMaxSpeed);
            }

            if (secondGaugeMm > 0)
            {
                speed = Math.Min(speed, rules.DualGaugeMaxSpeed);
            }
            else if (!central && gauge < RailRules.StandardGaugeMm)
            {
                speed = Math.Min(speed, rules.NarrowGaugeMaxSpeed);
            }

            if (rack != null)
            {
                speed = Math.Min(speed, rack.RackSpeed);   // trains climb slowly on the rack (#427)
            }

            float clearance = e == Electrification.Overhead ? k.OverheadClearance : k.Clearance;
            (string kindName, _, _) = NameParts(kind, tracks, e);
            return new RailCrossSection(IdOf(kind, tracks, e, power, GaugeWord(gauge, secondGaugeMm, rules), rack?.Key, rubberTyred, glazed, trough),
                rack?.Name ?? (glazed ? GlazedName : kindName), kind, e, power, speed, clearance, strips)
            {
                RackSystem = rack?.Key,
                // #1150: the region's rules say; rubber-tyred track returns the current through its rails (#1189).
                ReturnRail = e == Electrification.ThirdRail && k.ReturnRail && !rubberTyred,
                RubberTyred = rubberTyred, // #1189
                Trough = trough, // #1178
                ThirdRailSide = k.ThirdRailSide, // #1177
                ThirdRailContact = k.ThirdRailContact, // #1177
                Catenary = k.Catenary, // #967
                Glazed = glazed, // #1179
            };
        }
    }
}
