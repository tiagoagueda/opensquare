using System;
using System.Collections.Generic;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// The engineering standard of one kind of railway: gauge, speed, track
    /// spacing, formation width, grade and curve limits, clearances, power
    /// systems and costs. Lengths in metres, speeds in metres per second.
    /// </summary>
    public sealed class RailKindRules
    {
        /// <summary>The gauge this kind is built to unless a preset says otherwise, in millimetres: 1435 standard, 1668 Iberian, 1000 metre gauge.</summary>
        public int GaugeMm = RailRules.StandardGaugeMm;

        /// <summary>Line speed the presets are built for, in m/s.</summary>
        public float DesignSpeed;

        /// <summary>Distance between the centres of two adjacent tracks.</summary>
        public float TrackSpacing;

        /// <summary>Ballast shoulder and walkway beyond half a track spacing, from the outer track to the formation edge.</summary>
        public float CessWidth;

        /// <summary>Extra cess for catenary masts on the outside of the formation.</summary>
        public float MastWidth = 0.6f;

        /// <summary>Extra space between the two pairs of a four-track line for masts there.</summary>
        public float Interspace = 1.5f;

        /// <summary>Steepest ruling grade (0.025 = 2.5 %).</summary>
        public float MaxGrade;

        /// <summary>Tightest curve whatever the speed (switches, depots, slow sections).</summary>
        public float AbsoluteMinRadius;

        /// <summary>
        /// Tightest curve on station, yard and siding tracks, taken slowly (#1116), metres; 0 for
        /// <see cref="AbsoluteMinRadius"/>. Lower than the open line's: real stations and yards curve tighter.
        /// </summary>
        public float ServiceMinRadius;

        /// <summary>Most cant (superelevation) in millimetres, and the most cant deficiency allowed; together they set the curve radius for a speed.</summary>
        public int MaxCantMm = 150;
        public int MaxCantDeficiencyMm = 100;

        /// <summary>Height above the rails a bridge or tunnel must leave without electrification (the structure gauge).</summary>
        public float Clearance;

        /// <summary>Height above the rails with overhead wire (contact wire, its support and electrical clearance).</summary>
        public float OverheadClearance;

        /// <summary>Nominal contact wire height above the rails.</summary>
        public float ContactWireHeight = 5.5f;

        /// <summary>
        /// The power systems this kind's presets come in, for overhead wire and
        /// for third rail; the first of each is the kind's own (what the
        /// ruleset's country uses). Every network differs, so the presets
        /// offer each one.
        /// </summary>
        public PowerSystem[] OverheadSystems = { PowerSystem.Ac25kV50Hz };
        public PowerSystem[] ThirdRailSystems = { PowerSystem.Dc750V };

        /// <summary>The other gauges this kind's presets come in besides its own, or null for every gauge the rules name.</summary>
        public int[] OtherGauges;

        public PowerSystem OverheadSystem => OverheadSystems.Length > 0 ? OverheadSystems[0] : default;
        public PowerSystem ThirdRailSystem => ThirdRailSystems.Length > 0 ? ThirdRailSystems[0] : default;

        /// <summary>The systems offered for an electrification (none for <see cref="Electrification.None"/>).</summary>
        public PowerSystem[] SystemsFor(Electrification e) => e switch
        {
            Electrification.Overhead => OverheadSystems,
            Electrification.ThirdRail => ThirdRailSystems,
            _ => new[] { default(PowerSystem) },
        };

        /// <summary>Building cost of one metre of one track (formation, ballast, sleepers, rails), and of electrifying it, in cents.</summary>
        public long CostPerTrackMetreCents;
        public long OverheadPerTrackMetreCents;
        public long ThirdRailPerTrackMetreCents;

        /// <summary>Running cost of one kilometre of one track a year, in cents; electrified track costs this much more again in basis points.</summary>
        public long UpkeepPerTrackKmCents;
        public int ElectrifiedUpkeepPremiumBp = 2_000;

        /// <summary>
        /// How much dearer a glass-topped tube is than a closed one (issue #1179), basis points of its
        /// track's cost and upkeep (5 000 = half as much again); only for a kind drawn as a tube
        /// (<see cref="TrackLook.Tube"/>, <see cref="RailPresets.OffersGlazed"/>).
        /// </summary>
        public int GlazedPremiumBp;

        /// <summary>
        /// The electrifications this kind's presets come in, or null for all
        /// three (third rail still only up to <see cref="RailRules.ThirdRailMaxSpeed"/>).
        /// A maglev guideway or a vacuum tube is offered unelectrified only:
        /// it powers its trains itself (<see cref="PoweredGuideway"/>).
        /// </summary>
        public Electrification[] Electrifications;

        /// <summary>The guideway itself drives the trains (a maglev's long stator, a tube's linear motors): no wire or third rail is needed or checked.</summary>
        public bool PoweredGuideway;

        /// <summary>Whether its track may cross a road on the level (never with third rail; never on metro, high-speed, maglev or tube lines).</summary>
        public bool LevelCrossings = true;

        /// <summary>
        /// Whether its third-rail presets come with a fourth rail between the running rails, the return rail
        /// (#1150), as on the London Underground. Off by default; a region's ruleset turns it on (<c>return_rail</c>).
        /// </summary>
        public bool ReturnRail;

        /// <summary>
        /// Which side of a double track its third rail lies (#1177): outer by default; a region's ruleset
        /// chooses another (<c>third_rail_side</c>: outer, inner, left, right or away-from-platform).
        /// Where the tracks are too close for the inner side, it is drawn outer.
        /// </summary>
        public ThirdRailPlacement ThirdRailSide;

        /// <summary>
        /// How the shoes of its trains touch the conductor rail (#1177): top contact by default; a region's
        /// ruleset chooses side or bottom (<c>third_rail_contact</c>). The player can change it per stretch.
        /// </summary>
        public ThirdRailContact ThirdRailContact;

        /// <summary>
        /// The family of catenary masts its overhead wires hang from (#967), or null for the family the
        /// wire's power system gives (<see cref="CatenaryFamilies.Of"/>). A region's ruleset chooses one
        /// (<c>catenary</c>), the only way to the US corridor's bridges.
        /// </summary>
        public CatenaryFamily? Catenary;

        /// <summary>
        /// Whether a footpath may cross its third-rail track on the level (#1150), the conductor rail gapped
        /// where the path crosses, as on many of Britain's third-rail lines. Roads never may. Off by default;
        /// a region's ruleset turns it on (<c>foot_crossings</c>). Track of a kind that allows no level
        /// crossings at all (<see cref="LevelCrossings"/>) has none either way.
        /// </summary>
        public bool ThirdRailFootCrossings;

        /// <summary>Most tracks side by side its presets come with (1 to 4).</summary>
        public int MaxTracks = 4;

        /// <summary>
        /// Other kinds of track this kind's trains also run on when gauge and
        /// power fit, or null: rack trains run on the adhesion track of light
        /// rail and commuter lines between their rack sections (a mixed line,
        /// issue #427). The main-line kinds' rules (high speed on main lines)
        /// are <see cref="OpenSquare.Core.Transit.TrainRoutes.KindRunsOn"/>'s.
        /// </summary>
        public RailKind[] AlsoRunsOn;

        /// <summary>
        /// Other kinds of track this kind's track may join at a junction although
        /// no train runs from one onto the other, or null (issue #433): an explicit
        /// interchange the ruleset allows, such as a link track between a metro and
        /// a main line for delivering trains. Without it, or a train that runs on
        /// both (<see cref="AlsoRunsOn"/>, <see cref="OpenSquare.Core.Transit.TrainRoutes.KindRunsOn"/>),
        /// the rail editor refuses the junction (<see cref="OpenSquare.Core.Transit.TrainRoutes.TracksJoin"/>).
        /// </summary>
        public RailKind[] JoinsWith;

        public RailKindRules Clone()
        {
            var copy = (RailKindRules)MemberwiseClone();
            copy.OverheadSystems = (PowerSystem[])OverheadSystems.Clone();
            copy.ThirdRailSystems = (PowerSystem[])ThirdRailSystems.Clone();
            copy.OtherGauges = (int[])OtherGauges?.Clone();
            copy.Electrifications = (Electrification[])Electrifications?.Clone();
            copy.AlsoRunsOn = (RailKind[])AlsoRunsOn?.Clone();
            copy.JoinsWith = (RailKind[])JoinsWith?.Clone();
            return copy;
        }

        /// <summary>The first year its track is built anywhere (0: always): the track menu offers its presets from then (rack 1871, maglev 2004, vacuum tube 2045).</summary>
        public int AvailableYear;

        /// <summary>Its trains call only at stations with airlocks (a vacuum tube: the pods stay at low pressure).</summary>
        public bool Airlocks;

        /// <summary>How its track is drawn: ballast, sleepers and rails; a raised concrete guideway (maglev); or a tube on its supports.</summary>
        public TrackLook Look;

        /// <summary>Whether its presets come with this electrification (see <see cref="Electrifications"/>).</summary>
        public bool Offers(Electrification e) => Electrifications == null || Array.IndexOf(Electrifications, e) >= 0;
    }

    /// <summary>How a kind of track looks (issue #420). Part of the rules, not of a save.</summary>
    public enum TrackLook : byte
    {
        /// <summary>Ballast, sleepers and two rails.</summary>
        Ballasted,
        /// <summary>A raised concrete beam the trains wrap round, its stators along the top edges (a maglev).</summary>
        Guideway,
        /// <summary>A closed tube, the pods inside (a vacuum tube).</summary>
        Tube,
    }

    /// <summary>
    /// One rack system (issue #427): how the rack between the rails is made,
    /// which decides how steep it climbs, how fast trains go on it and what it
    /// costs. Riggenbach's ladder, Abt's two offset bars, Strub's single bar
    /// and Locher's horizontal cogs (the only one for Pilatus's 48 %).
    /// </summary>
    public sealed class RackSystemRules
    {
        /// <summary>Its word in preset ids and the ruleset: "abt", "strub", "riggenbach", "locher".</summary>
        public string Key;

        /// <summary>English, translated when shown (a preset's name).</summary>
        public string Name;

        /// <summary>Steepest grade (0.25 = 25 %).</summary>
        public float MaxGrade;

        /// <summary>Fastest a train climbs or descends on it, m/s: rack track's line speed.</summary>
        public float RackSpeed;

        /// <summary>How much dearer than plain rack track it is, basis points of the track (8 000 = 80 % more).</summary>
        public int CostPremiumBp;

        /// <summary>The year it was first built (Riggenbach 1871, Abt 1885, Locher 1889, Strub 1898): its preset is offered from then.</summary>
        public int AvailableYear;

        public RackSystemRules Clone() => (RackSystemRules)MemberwiseClone();
    }

    /// <summary>
    /// The heaviest axle a region's lines take (#919): North America's
    /// heavy-haul lines 32.5 t, Europe's main lines 25 t. A region names the
    /// countries in it by ISO 3166 code.
    /// </summary>
    public sealed class AxleLoadRegion
    {
        /// <summary>Its word in the ruleset and in a package's <c>country</c>: "north_america", "europe".</summary>
        public string Key;

        /// <summary>Heaviest axle, tonnes.</summary>
        public double Tonnes;

        /// <summary>The countries in it, ISO 3166 codes ("US").</summary>
        public string[] Countries = Array.Empty<string>();

        public AxleLoadRegion Clone() => new AxleLoadRegion { Key = Key, Tonnes = Tonnes, Countries = (string[])Countries.Clone() };
    }

    /// <summary>
    /// How a freight yard loads and unloads one kind of cargo (#919): a time
    /// for each wagon whatever it carries (doors, hoses, ramps, chains) and a
    /// time for each tonne in it (the crane, the forklifts, the pump). Both
    /// real times, on the movement clock as they are, like a ship's crane
    /// moves and a lorry's at a dock; for a yard worked at the base rate
    /// (<c>RailFreight.SecondsPerWagon</c>), a slower yard scales them.
    /// </summary>
    public sealed class FreightHandling
    {
        /// <summary>The cargo kind, as vehicles name it (<c>cargo_kind</c>): "container", "bulk", "timber".</summary>
        public string Kind;

        /// <summary>Seconds each wagon takes whatever its load.</summary>
        public int WagonSeconds;

        /// <summary>Milliseconds each tonne in a wagon takes.</summary>
        public int MillisecondsPerTonne;

        public FreightHandling Clone() => new FreightHandling { Kind = Kind, WagonSeconds = WagonSeconds, MillisecondsPerTonne = MillisecondsPerTonne };
    }

    /// <summary>
    /// The railway gauges of one part of the world (#1151): the countries in it (ISO 3166 codes), the
    /// gauge each kind of line it names is built to there, the other gauges those kinds are offered in
    /// and the dual-gauge pairs it has. A game picks one by its country (the ruleset's, else the map's)
    /// when it starts (<see cref="RailRules.ForCountry"/>). From the ruleset's <c>rail.regions</c>
    /// table: no country's convention is written in code.
    /// </summary>
    public sealed class GaugeRegion
    {
        /// <summary>Its word in the ruleset: "russian", "indian".</summary>
        public string Key;

        /// <summary>The countries in it, ISO 3166 codes ("RU"), upper case.</summary>
        public string[] Countries = Array.Empty<string>();

        /// <summary>The gauge each kind it names is built to there, millimetres.</summary>
        public List<(RailKind kind, int mm)> KindGauges = new List<(RailKind, int)>();

        /// <summary>Gauges the kinds it names are also offered in there.</summary>
        public int[] Offered = Array.Empty<int>();

        /// <summary>Dual-gauge pairs offered there besides the rules' own, the main gauge first.</summary>
        public (int first, int second)[] DualGauges = Array.Empty<(int, int)>();

        public GaugeRegion Clone() => new GaugeRegion
        {
            Key = Key, Countries = (string[])Countries.Clone(), KindGauges = new List<(RailKind, int)>(KindGauges),
            Offered = (int[])Offered.Clone(), DualGauges = ((int, int)[])DualGauges.Clone(),
        };
    }

    /// <summary>
    /// The loading gauge of a family of track gauges (#1151): the widest and tallest a train's body
    /// may be on it, metres. Russian and Indian lines carry wider and taller trains than Europe's.
    /// </summary>
    public sealed class LoadingGauge
    {
        /// <summary>A gauge of the family it is for, millimetres (its mates share it, <see cref="RailRules.GaugesWork"/>).</summary>
        public int GaugeMm;

        /// <summary>Widest body, metres.</summary>
        public double Width;

        /// <summary>Tallest body above the rails, metres; with a raised pantograph where the family's trains have one, as the models' heights count it.</summary>
        public double Height;

        /// <summary>
        /// Tallest train with its pantograph down, metres (#1763), where <see cref="Height"/> counts a raised one; 0 where it does
        /// not. The wire of a tunnel hangs clear of this and its bore is sized for it: a raised pantograph is at the wire, not under it.
        /// </summary>
        public double BodyHeight;

        /// <summary>The tallest train with its pantograph down, metres: <see cref="BodyHeight"/>, or <see cref="Height"/> where that is all there is.</summary>
        public double Body => BodyHeight > 0.0 ? BodyHeight : Height;

        /// <summary>
        /// The region (<see cref="GaugeRegion.Key"/>) whose lines it is for, or empty for every region (#966): Britain's
        /// standard-gauge lines take narrower trains than North America's. A region's own entry wins over an
        /// entry for every region.
        /// </summary>
        public string Region = string.Empty;

        public LoadingGauge Clone() => (LoadingGauge)MemberwiseClone();
    }

    /// <summary>
    /// Ownership and engineering rules of railways. Read from the ruleset's
    /// <c>rail</c> table and the <c>rail</c> part of its <c>networks</c> table
    /// when a ruleset is activated (see docs/RULESETS.md); <see cref="Default"/>
    /// applies until then.
    /// </summary>
    public sealed class RailRules
    {
        static RailRules s_Current;
        static RailRules s_RegionalFrom;
        static RailRules s_Regional;
        static string s_RegionalCountry;

        /// <summary>
        /// The rules of the game in progress; <see cref="Default"/> until a ruleset sets them. With a
        /// country in the game's setup (<see cref="GameSetup.RailCountry"/>, #1151) and a region of
        /// the rules for it, the rules as that region builds (<see cref="ForCountry"/>); worked out
        /// again only when the rules or the country change.
        /// </summary>
        public static RailRules Current
        {
            get
            {
                RailRules rules = s_Current ??= Default();
                string country = GameSetup.Current?.RailCountry ?? string.Empty;
                if (country.Length == 0 || rules.m_Regions.Count == 0) return rules;
                if (!ReferenceEquals(s_RegionalFrom, rules) || !string.Equals(s_RegionalCountry, country, StringComparison.Ordinal))
                {
                    s_Regional = rules.ForCountry(country);
                    s_RegionalFrom = rules;
                    s_RegionalCountry = country;
                }

                return s_Regional;
            }
            set => s_Current = value;
        }

        readonly Dictionary<RailKind, RailKindRules> m_Kinds = new Dictionary<RailKind, RailKindRules>();
        readonly Dictionary<RailKind, TransportOwner> m_Owners = new Dictionary<RailKind, TransportOwner>();

        /// <summary>Above this speed third rail is not allowed (shoe gear and gaps limit it), in m/s.</summary>
        public float ThirdRailMaxSpeed = 160f / 3.6f;

        public const int StandardGaugeMm = 1435;
        public const int IberianGaugeMm = 1668;
        public const int MetreGaugeMm = 1000;

        /// <summary>Cape gauge (#568): Japan's, southern Africa's and Indonesia's narrow main lines.</summary>
        public const int CapeGaugeMm = 1067;

        /// <summary>Lisbon's tramways (#568): narrower than metre gauge, for steep and tight streets; light rail only.</summary>
        public const int LisbonGaugeMm = 900;

        /// <summary>The narrowest gauge offered (#966): 600 mm, Decauville's field railways, estate and slate lines.</summary>
        public const int NarrowestGaugeMm = 600;

        /// <summary>762 mm (2 ft 6 in, #966): forest, estate and hill lines, India's narrow gauge and Bosnia's.</summary>
        public const int NarrowGauge762Mm = 762;

        /// <summary>Broad gauges (#1151): Russian 1520 mm, Finnish 1524 mm (the two interwork), Irish 1600 mm, older Iberian 1672 mm (works with 1668 mm) and Indian 1676 mm.</summary>
        public const int RussianGaugeMm = 1520;
        public const int FinnishGaugeMm = 1524;
        public const int IrishGaugeMm = 1600;
        public const int OldIberianGaugeMm = 1672;
        public const int IndianGaugeMm = 1676;

        /// <summary>Narrow-gauge track (below standard): slower and with tighter curves, in m/s and metres.</summary>
        public float NarrowGaugeMaxSpeed = 100f / 3.6f;
        public float NarrowGaugeMinRadius = 60f;

        /// <summary>Speed on station, yard, siding and crossover tracks (OSM <c>service</c>), m/s (#1116): shunting pace.</summary>
        public float ServiceTrackSpeed = 30f / 3.6f;

        /// <summary>The gauges a kind's presets come in: its own first, then the others it allows.</summary>
        public List<int> GaugesOf(RailKind kind)
        {
            RailKindRules k = Kind(kind);
            var list = new List<int> { k.GaugeMm };
            if (k.OtherGauges != null)
            {
                foreach (int g in k.OtherGauges)
                {
                    if (!list.Contains(g))
                    {
                        list.Add(g);
                    }
                }
            }
            else
            {
                foreach (int g in OfferedGauges())
                {
                    if (!list.Contains(g))
                    {
                        list.Add(g);
                    }
                }
            }

            return list;
        }

        List<int> m_Offered;

        /// <summary>
        /// The gauges a kind with no <see cref="RailKindRules.OtherGauges"/> of its own is offered in
        /// (#1151, the ruleset's <c>offered_gauges</c>): every gauge the rules name when none are set.
        /// Named gauges outside it still parse, name ids and are built where the map import finds them.
        /// </summary>
        public List<int> OfferedGauges()
        {
            if (m_Offered != null) return new List<int>(m_Offered);
            var all = new List<int>();
            foreach ((_, int g) in m_Gauges)
            {
                if (!all.Contains(g)) all.Add(g);
            }

            return all;
        }

        /// <summary>Sets <see cref="OfferedGauges"/>; null for every named gauge.</summary>
        public void SetOfferedGauges(IEnumerable<int> gauges) => m_Offered = gauges == null ? null : new List<int>(gauges);

        readonly List<(string name, int mm)> m_Gauges = new List<(string, int)>();
        readonly List<(int first, int second)> m_DualGauges = new List<(int, int)>();

        /// <summary>The gauges presets are offered in, by name ("standard", "iberian"), in order.</summary>
        public IReadOnlyList<(string name, int mm)> Gauges => m_Gauges;

        /// <summary>Pairs of gauges that can share a track (three rails), first the main one.</summary>
        public IReadOnlyList<(int first, int second)> DualGauges => m_DualGauges;

        /// <summary>How much more a dual-gauge track costs to build and keep, in basis points of the track (15 000 = 150 % more): a third rail, special sleepers, and switches and crossings that are made one by one.</summary>
        public int DualGaugePremiumBp = 15_000;

        /// <summary>Dual-gauge track is slower: its switches and the offset rail limit speed, in m/s.</summary>
        public float DualGaugeMaxSpeed = 160f / 3.6f;

        public void SetGauges(IEnumerable<(string name, int mm)> gauges)
        {
            m_Gauges.Clear();
            m_Gauges.AddRange(gauges);
        }

        public void SetDualGauges(IEnumerable<(int first, int second)> pairs)
        {
            m_DualGauges.Clear();
            m_DualGauges.AddRange(pairs);
        }

        /// <summary>A gauge's name in ids and the console ("standard", "iberian"), or its width ("1000mm") when the rules do not name it.</summary>
        public string GaugeName(int mm)
        {
            if (CentralRail.Is(mm)) return CentralRail.Word; // no gauge: a central guide rail (#1283)
            foreach ((string name, int g) in m_Gauges)
            {
                if (g == mm)
                {
                    return name;
                }
            }

            return mm.ToString(System.Globalization.CultureInfo.InvariantCulture) + "mm";
        }

        /// <summary>Reads a gauge by name or as millimetres ("iberian", "1668", "1668mm").</summary>
        public bool TryParseGauge(string word, out int mm)
        {
            string w = (word ?? string.Empty).Trim().ToLowerInvariant();
            foreach ((string name, int g) in m_Gauges)
            {
                if (name == w)
                {
                    mm = g;
                    return true;
                }
            }

            if (w.EndsWith("mm", StringComparison.Ordinal))
            {
                w = w.Substring(0, w.Length - 2);
            }

            return int.TryParse(w, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out mm) && mm >= 600 && mm <= 1700;
        }

        readonly List<int[]> m_Families = new List<int[]>();

        /// <summary>
        /// Families of gauges whose trains run on each other's track (#1151): 1520 and 1524 mm, 1668 and
        /// 1672 mm, standard gauge and the small variations of metros (1432, 1445 mm). Gauges match within
        /// a family, never by a tolerance in millimetres.
        /// </summary>
        public IReadOnlyList<int[]> GaugeFamilies => m_Families;

        public void SetGaugeFamilies(IEnumerable<int[]> families)
        {
            m_Families.Clear();
            foreach (int[] f in families)
            {
                if (f != null && f.Length > 1) m_Families.Add((int[])f.Clone());
            }
        }

        /// <summary>
        /// Whether a train of one gauge runs on track of another (#1151): the same gauge, or two gauges of
        /// one family (<see cref="GaugeFamilies"/>). Millimetres; the central guide rail (0) matches
        /// only itself, and no gauge given matches nothing.
        /// </summary>
        public bool GaugesWork(int vehicleMm, int trackMm)
        {
            if (!TrackGauges.IsSet(vehicleMm) || !TrackGauges.IsSet(trackMm)) return false;
            if (vehicleMm == trackMm) return true;
            foreach (int[] f in m_Families)
            {
                if (Array.IndexOf(f, vehicleMm) >= 0 && Array.IndexOf(f, trackMm) >= 0) return true;
            }

            return false;
        }

        readonly List<LoadingGauge> m_LoadingGauges = new List<LoadingGauge>();

        /// <summary>The loading gauges of the families that have one of their own (#1151): the Russian and Indian ones, wider than Europe's.</summary>
        public IReadOnlyList<LoadingGauge> LoadingGauges => m_LoadingGauges;

        public void SetLoadingGauges(IEnumerable<LoadingGauge> gauges)
        {
            m_LoadingGauges.Clear();
            m_LoadingGauges.AddRange(gauges);
        }

        /// <summary>The loading gauge of a gauge's family, or null when the rules give it none.</summary>
        public LoadingGauge LoadingGaugeOf(int gaugeMm)
        {
            LoadingGauge any = null;
            foreach (LoadingGauge l in m_LoadingGauges)
            {
                if (!GaugesWork(l.GaugeMm, gaugeMm)) continue;
                if (!string.IsNullOrEmpty(l.Region))
                {
                    if (string.Equals(l.Region, Region, StringComparison.OrdinalIgnoreCase)) return l;
                }
                else any ??= l;
            }

            return any;
        }

        /// <summary>
        /// Whether a body of <paramref name="width"/> by <paramref name="height"/> metres (0 when not known) fits the
        /// loading gauge of track of <paramref name="gaugeMm"/> (#966, #1151). Track with no loading gauge in the
        /// rules takes any body. <paramref name="limit"/> is the loading gauge that applies, or null.
        /// </summary>
        public bool FitsLoadingGauge(int gaugeMm, double width, double height, out LoadingGauge limit)
        {
            limit = LoadingGaugeOf(gaugeMm);
            return limit == null || (width <= limit.Width + 1e-6 && height <= limit.Height + 1e-6);
        }

        /// <summary>
        /// Whether a train of <paramref name="fromMm"/> can be built to <paramref name="toMm"/> instead
        /// by a change of bogies (#1151, the maintainer's decision of 16 Dec 2026): standard-gauge or
        /// broad-gauge stock, to a gauge of another family that has a loading gauge of its own (the
        /// Russian and Indian ones), when its body fits it (<paramref name="width"/>, <paramref name="height"/>
        /// in metres; 0 when not known). Narrow-gauge stock stays on its own gauge.
        /// </summary>
        public bool Regauges(int fromMm, int toMm, double width, double height)
        {
            if (fromMm < MinStandardFamilyMm || toMm < MinStandardFamilyMm || GaugesWork(fromMm, toMm)) return false;
            if (GaugesWork(toMm, StandardGaugeMm)) return false;   // the regional loading gauges of standard gauge limit stock; they do not rebuild it
            LoadingGauge l = LoadingGaugeOf(toMm);
            return l != null && width <= l.Width + 1e-6 && height <= l.Height + 1e-6;
        }

        /// <summary>The narrowest gauge counted with standard gauge (a metro's 1432 mm): below it is narrow gauge, which is never regauged.</summary>
        public const int MinStandardFamilyMm = 1432;

        readonly List<GaugeRegion> m_Regions = new List<GaugeRegion>();

        /// <summary>The regions with gauges of their own (#1151), from the ruleset's <c>rail.regions</c>.</summary>
        public IReadOnlyList<GaugeRegion> Regions => m_Regions;

        public void SetRegions(IEnumerable<GaugeRegion> regions)
        {
            m_Regions.Clear();
            m_Regions.AddRange(regions);
        }

        /// <summary>The region these rules were made for by <see cref="ForCountry"/>, or null.</summary>
        public string Region { get; private set; }

        /// <summary>The region that lists a country (ISO 3166, any case), or null.</summary>
        public GaugeRegion RegionOf(string country)
        {
            string c = CleanCountry(country);
            if (c.Length == 0) return null;
            foreach (GaugeRegion r in m_Regions)
            {
                foreach (string listed in r.Countries)
                {
                    if (string.Equals(listed, c, StringComparison.OrdinalIgnoreCase)) return r;
                }
            }

            return null;
        }

        /// <summary>
        /// The rules as a country's region builds (#1151): each kind the region names built to its gauge,
        /// still offered in the gauge it had and in the region's other gauges, and the region's dual
        /// pairs offered. These rules themselves for a country of no region.
        /// </summary>
        public RailRules ForCountry(string country)
        {
            GaugeRegion region = RegionOf(country);
            if (region == null) return this;
            RailRules r = Clone();
            r.Region = region.Key;
            List<int> offered = OfferedGauges();
            foreach ((RailKind kind, int mm) in region.KindGauges)
            {
                if (!r.m_Kinds.TryGetValue(kind, out RailKindRules k)) continue;
                var others = new List<int>();
                if (k.GaugeMm != mm) others.Add(k.GaugeMm);
                foreach (int g in k.OtherGauges ?? offered.ToArray())
                {
                    if (g != mm && !others.Contains(g)) others.Add(g);
                }

                foreach (int g in region.Offered)
                {
                    if (g != mm && !others.Contains(g)) others.Add(g);
                }

                k.GaugeMm = mm;
                k.OtherGauges = others.ToArray();
            }

            foreach ((int first, int second) pair in region.DualGauges)
            {
                if (!r.m_DualGauges.Contains(pair)) r.m_DualGauges.Add(pair);
            }

            return r;
        }

        /// <summary>Every dual-gauge pair the rules or any of their regions know (the map import keeps a pair in this order).</summary>
        public List<(int first, int second)> AllDualGauges()
        {
            var all = new List<(int, int)>(m_DualGauges);
            foreach (GaugeRegion region in m_Regions)
            {
                foreach ((int, int) pair in region.DualGauges)
                {
                    if (!all.Contains(pair)) all.Add(pair);
                }
            }

            return all;
        }

        /// <summary>
        /// The country a new game's railways are built for (#1151, <see cref="GameSetup.RailCountry"/>):
        /// the ruleset's own when it has one, else the map's; cleaned (<see cref="CleanCountry"/>).
        /// </summary>
        public static string RegionCountry(string rulesetCountry, string mapCountry)
        {
            string ruleset = CleanCountry(rulesetCountry);
            return ruleset.Length > 0 ? ruleset : CleanCountry(mapCountry);
        }

        /// <summary>A country code as saved: trimmed, upper case, ASCII letters, digits and '-' only, at most 8; empty for anything else.</summary>
        public static string CleanCountry(string country)
        {
            string c = (country ?? string.Empty).Trim().ToUpperInvariant();
            if (c.Length > 8) return string.Empty;
            foreach (char ch in c)
            {
                if (!((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == '-')) return string.Empty;
            }

            return c;
        }

        /// <summary>
        /// The gauge a way of a kind is laid to when the map import reads <paramref name="mm"/> (#1151):
        /// a gauge the kind is offered in or the rules name, as it is; else a gauge of its family that
        /// the kind is offered in or the rules name (Madrid's 1445 mm metro as standard gauge); else as
        /// it is.
        /// </summary>
        public int ImportGauge(RailKind kind, int mm)
        {
            if (mm <= 0) return mm;   // none given, or a central guide rail: no gauge to match
            List<int> offered = GaugesOf(kind);
            if (offered.Contains(mm) || IsNamed(mm)) return mm;
            foreach (int g in offered)
            {
                if (GaugesWork(g, mm)) return g;
            }

            foreach ((_, int g) in m_Gauges)
            {
                if (GaugesWork(g, mm)) return g;
            }

            return mm;
        }

        /// <summary>Whether the rules name a gauge (<see cref="Gauges"/>).</summary>
        public bool IsNamed(int mm)
        {
            foreach ((_, int g) in m_Gauges)
            {
                if (g == mm) return true;
            }

            return false;
        }

        public RailKindRules Kind(RailKind kind) => m_Kinds.TryGetValue(kind, out RailKindRules r) ? r : throw new ArgumentOutOfRangeException(nameof(kind));

        public void SetKind(RailKind kind, RailKindRules rules) => m_Kinds[kind] = rules ?? throw new ArgumentNullException(nameof(rules));

        /// <summary>Who builds and owns a kind of line: main lines are the state's in the default rules, the rest the municipality's.</summary>
        public TransportOwner OwnerOf(RailKind kind) =>
            Politics.NationalAssets.TryRail(kind, out TransportOwner traded) ? traded // god mode bought or sold it (issue #330)
            : m_Owners.TryGetValue(kind, out TransportOwner o) ? o : TransportOwner.Municipal;

        public void SetOwner(RailKind kind, TransportOwner owner) => m_Owners[kind] = owner;

        /// <summary>Whether trains of one kind also run on another's track by the kind's <see cref="RailKindRules.AlsoRunsOn"/> (rack trains on adhesion track).</summary>
        public bool AlsoRunsOn(RailKind train, RailKind track) =>
            m_Kinds.TryGetValue(train, out RailKindRules k) && k.AlsoRunsOn != null && Array.IndexOf(k.AlsoRunsOn, track) >= 0;

        /// <summary>Whether either kind's <see cref="RailKindRules.JoinsWith"/> names the other: an interchange the rules allow (#433).</summary>
        public bool Interchange(RailKind a, RailKind b) => Lists(a, b) || Lists(b, a);

        bool Lists(RailKind kind, RailKind other) =>
            m_Kinds.TryGetValue(kind, out RailKindRules k) && k.JoinsWith != null && Array.IndexOf(k.JoinsWith, other) >= 0;

        /// <summary>Whether a kind's guideway drives its trains itself, so no wire or third rail is checked (<see cref="RailKindRules.PoweredGuideway"/>).</summary>
        public bool PoweredGuideway(RailKind kind) => m_Kinds.TryGetValue(kind, out RailKindRules k) && k.PoweredGuideway;

        /// <summary>Whether a kind's track may cross roads on the level (<see cref="RailKindRules.LevelCrossings"/>); a kind the rules do not know may.</summary>
        public bool LevelCrossings(RailKind kind) => !m_Kinds.TryGetValue(kind, out RailKindRules k) || k.LevelCrossings;

        /// <summary>Whether a footpath may cross a kind's third-rail track on the level (<see cref="RailKindRules.ThirdRailFootCrossings"/>, #1150).</summary>
        public bool ThirdRailFootCrossings(RailKind kind) => m_Kinds.TryGetValue(kind, out RailKindRules k) && k.LevelCrossings && k.ThirdRailFootCrossings;

        /// <summary>Whether a kind's trains call only at stations with airlocks (<see cref="RailKindRules.Airlocks"/>).</summary>
        public bool NeedsAirlocks(RailKind kind) => m_Kinds.TryGetValue(kind, out RailKindRules k) && k.Airlocks;

        /// <summary>How a kind's track is drawn (<see cref="RailKindRules.Look"/>).</summary>
        public TrackLook LookOf(RailKind kind) => m_Kinds.TryGetValue(kind, out RailKindRules k) ? k.Look : TrackLook.Ballasted;

        /// <summary>Heaviest axle where no region says otherwise (#919), tonnes: Europe's line class E.</summary>
        public double DefaultAxleTonnes = 25;

        readonly List<AxleLoadRegion> m_AxleLoads = new List<AxleLoadRegion>();

        /// <summary>The regions with their own axle limit (#919).</summary>
        public IReadOnlyList<AxleLoadRegion> AxleLoads => m_AxleLoads;

        public void SetAxleLoads(IEnumerable<AxleLoadRegion> regions)
        {
            m_AxleLoads.Clear();
            m_AxleLoads.AddRange(regions);
        }

        readonly List<GuidedLine> m_GuidedLines = new List<GuidedLine>();

        /// <summary>The real guided tram lines the city import lays with a central guide rail though their tags do not say so (#1282).</summary>
        public IReadOnlyList<GuidedLine> KnownGuidedLines => m_GuidedLines;

        public void SetGuidedLines(IEnumerable<GuidedLine> lines)
        {
            m_GuidedLines.Clear();
            m_GuidedLines.AddRange(lines);
        }

        /// <summary>
        /// The heaviest axle rolling stock made for <paramref name="countryOrRegion"/> may carry, tonnes:
        /// the region with that key, else the region that lists that country (ISO 3166, any case),
        /// else <see cref="DefaultAxleTonnes"/>.
        /// </summary>
        public double MaxAxleTonnes(string countryOrRegion)
        {
            if (string.IsNullOrWhiteSpace(countryOrRegion))
            {
                return DefaultAxleTonnes;
            }

            string place = countryOrRegion.Trim();
            foreach (AxleLoadRegion r in m_AxleLoads)
            {
                if (string.Equals(r.Key, place, StringComparison.OrdinalIgnoreCase)) return r.Tonnes;
            }

            foreach (AxleLoadRegion r in m_AxleLoads)
            {
                foreach (string c in r.Countries)
                {
                    if (string.Equals(c, place, StringComparison.OrdinalIgnoreCase)) return r.Tonnes;
                }
            }

            return DefaultAxleTonnes;
        }

        /// <summary>The cargo kind a kind with no handling of its own is worked as (#919).</summary>
        public const string FallbackCargoKind = "general";

        readonly List<FreightHandling> m_Handling = new List<FreightHandling>();

        /// <summary>How freight yards work each kind of cargo (#919).</summary>
        public IReadOnlyList<FreightHandling> Handling => m_Handling;

        public void SetHandling(IEnumerable<FreightHandling> handling)
        {
            m_Handling.Clear();
            m_Handling.AddRange(handling);
        }

        /// <summary>
        /// How a yard works <paramref name="cargoKind"/>: its own handling, else
        /// <see cref="FallbackCargoKind"/>'s, else a container's at the base rate
        /// (half a second a tonne: a 60 t wagon in 30 s).
        /// </summary>
        public FreightHandling HandlingOf(string cargoKind)
        {
            FreightHandling fallback = null;
            foreach (FreightHandling h in m_Handling)
            {
                if (string.Equals(h.Kind, cargoKind, StringComparison.Ordinal)) return h;
                if (h.Kind == FallbackCargoKind) fallback = h;
            }

            return fallback ?? new FreightHandling { Kind = "container", WagonSeconds = 0, MillisecondsPerTonne = 6000 };
        }

        readonly List<RackSystemRules> m_RackSystems = new List<RackSystemRules>();

        /// <summary>The rack systems rack track's presets come in (issue #427), the usual one first.</summary>
        public IReadOnlyList<RackSystemRules> RackSystems => m_RackSystems;

        public void SetRackSystems(IEnumerable<RackSystemRules> systems)
        {
            m_RackSystems.Clear();
            m_RackSystems.AddRange(systems);
        }

        /// <summary>The rack system with this key, or null.</summary>
        public RackSystemRules RackSystem(string key)
        {
            foreach (RackSystemRules r in m_RackSystems)
            {
                if (r.Key == key) return r;
            }

            return null;
        }

        /// <summary>The first year a section's track is built anywhere: its kind's, or its rack system's when later; 0 for always.</summary>
        public int AvailableYear(RailCrossSection section)
        {
            if (section == null || !m_Kinds.TryGetValue(section.Kind, out RailKindRules k)) return 0;
            int year = k.AvailableYear;
            if (section.Kind == RailKind.Rack && RackSystem(section.RackSystem) is RackSystemRules r) year = Math.Max(year, r.AvailableYear);
            return year;
        }

        /// <summary>Whether a section's track is built in this year (<see cref="AvailableYear(RailCrossSection)"/>).</summary>
        public bool InEra(RailCrossSection section, int year) => year >= AvailableYear(section);

        /// <summary>The steepest a section may climb: its rack system's on rack track, else its kind's.</summary>
        public float MaxGradeOf(RailCrossSection section) =>
            section.Kind == RailKind.Rack && RackSystem(section.RackSystem) is RackSystemRules r ? r.MaxGrade
            : section.Kind == RailKind.LightRail ? TramGaugeRules.MaxGrade(Kind(section.Kind).MaxGrade, section.GaugeMm)   // narrow tram track climbs steeper (#1260)
            : Kind(section.Kind).MaxGrade;

        /// <summary>The ruleset's network and part for a kind, as in its <c>networks</c> table: ("rail", "heavy").</summary>
        public static (string network, string part) RulesetPart(RailKind kind) => ("rail", kind.Key());

        /// <summary>The running side trains of a kind keep to in a game set up with these sides.</summary>
        public static TrafficSide SideOf(RailKind kind, TrafficSides sides) => kind switch
        {
            RailKind.LightRail => sides.LightRail,
            RailKind.Metro => sides.Metro,
            _ => sides.HeavyRail,
        };

        /// <summary>
        /// Tightest curve for a speed: R = 11.8 V² / (cant + cant deficiency),
        /// V in km/h and cant in mm (the usual railway formula), and never less
        /// than the kind's absolute minimum.
        /// </summary>
        public float MinCurveRadius(RailKind kind, float speed, int gaugeMm = TrackGauges.Unset)
        {
            RailKindRules k = Kind(kind);
            float kmh = speed * 3.6f;
            int allowance = Math.Max(1, k.MaxCantMm + k.MaxCantDeficiencyMm);
            float floor = gaugeMm > 0 && gaugeMm < StandardGaugeMm ? Math.Min(k.AbsoluteMinRadius, NarrowGaugeMinRadius) : k.AbsoluteMinRadius;
            if (kind == RailKind.LightRail) floor = Math.Min(floor, TramGaugeRules.MinRadius(k.AbsoluteMinRadius, gaugeMm));   // narrow tram track curves tighter (#1260)
            return Math.Max(floor, 11.8f * kmh * kmh / allowance);
        }

        /// <summary>
        /// Whether an OSM <c>service</c> value marks track that is not the open line (#1116): a yard, a
        /// siding, a spur or a crossover. Such track is taken at <see cref="ServiceTrackSpeed"/> and may
        /// curve down to <see cref="ServiceMinRadius"/>.
        /// </summary>
        public static bool IsServiceTrack(string service) =>
            service == "yard" || service == "siding" || service == "spur" || service == "crossover";

        /// <summary>Tightest curve on a station, yard or siding track of this kind (#1116), metres; never above the open line's.</summary>
        public float ServiceMinRadius(RailKind kind, int gaugeMm = TrackGauges.Unset)
        {
            RailKindRules k = Kind(kind);
            float open = MinCurveRadius(kind, 0f, gaugeMm);
            return k.ServiceMinRadius > 0f ? Math.Min(open, k.ServiceMinRadius) : open;
        }

        /// <summary>
        /// The speed of a piece of track (#1116), m/s: the OSM <c>maxspeed</c> where it has one
        /// (<paramref name="maxspeedKmh"/> above 0), else <see cref="ServiceTrackSpeed"/> on service
        /// track, else the line's; never above the line's.
        /// </summary>
        public float TrackSpeed(float lineSpeed, bool serviceTrack, float maxspeedKmh = 0f)
        {
            if (maxspeedKmh > 0f)
            {
                return Math.Min(lineSpeed, maxspeedKmh / 3.6f);
            }

            return serviceTrack ? Math.Min(lineSpeed, ServiceTrackSpeed) : lineSpeed;
        }

        /// <summary>
        /// Fastest speed through a curve of this radius laid level, with no cant, in m/s (#1147): only
        /// the cant deficiency counts, as through a switch's diverging road.
        /// </summary>
        public float LevelCurveSpeed(RailKind kind, float radius)
        {
            RailKindRules k = Kind(kind);
            float kmh = (float)Math.Sqrt(Math.Max(0f, radius) * Math.Max(1, k.MaxCantDeficiencyMm) / 11.8f);
            return kmh / 3.6f;
        }

        /// <summary>Fastest speed through a curve of this radius, in m/s, before the kind's design speed caps it.</summary>
        public float CurveSpeed(RailKind kind, float radius)
        {
            RailKindRules k = Kind(kind);
            int allowance = Math.Max(1, k.MaxCantMm + k.MaxCantDeficiencyMm);
            float kmh = (float)Math.Sqrt(Math.Max(0f, radius) * allowance / 11.8f);
            return kmh / 3.6f;
        }

        /// <summary>The power system a kind uses by default with an electrification, or none.</summary>
        public PowerSystem PowerOf(RailKind kind, Electrification e) => e switch
        {
            Electrification.Overhead => Kind(kind).OverheadSystem,
            Electrification.ThirdRail => Kind(kind).ThirdRailSystem,
            _ => default,
        };

        /// <summary>
        /// True when a train can run on a track: its gauge is the track's (or
        /// the second gauge of dual-gauge track), or of the same family in the
        /// rules in force (<see cref="GaugesWork"/>), and an electric train needs
        /// the power system it was built for (dual-system trains pass each
        /// they carry). Trains without <paramref name="trainSystems"/> (diesel,
        /// battery, hydrogen) run on any track of their gauge.
        /// </summary>
        public static bool CanRun(int trainGaugeMm, IReadOnlyCollection<PowerSystem> trainSystems, int trackGaugeMm, int trackSecondGaugeMm, PowerSystem trackSystem)
        {
            // Gauges of one family interwork (#1151): a 1524 mm train on 1520 mm track.
            RailRules rules = Current;
            if (!TrackGauges.IsSet(trainGaugeMm) || (!rules.GaugesWork(trainGaugeMm, trackGaugeMm) && !(trackSecondGaugeMm > 0 && rules.GaugesWork(trainGaugeMm, trackSecondGaugeMm))))
            {
                return false;
            }

            if (trainSystems == null || trainSystems.Count == 0)
            {
                return true;
            }

            if (trackSystem.IsNone)
            {
                return false;
            }

            foreach (PowerSystem s in trainSystems)
            {
                if (s == trackSystem)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Building cost of a section per metre of route, in cents: each track
        /// (dual gauge at its premium), plus its electrification.
        /// </summary>
        public long CostPerMetreCents(RailCrossSection section)
        {
            RailKindRules k = Kind(section.Kind);
            long track = k.CostPerTrackMetreCents;
            if (section.IsDualGauge)
            {
                track += track * DualGaugePremiumBp / 10_000;
            }

            if (section.Kind == RailKind.Rack && RackSystem(section.RackSystem) is RackSystemRules rack)
            {
                track += track * rack.CostPremiumBp / 10_000;
            }

            if (section.Glazed)
            {
                track += track * k.GlazedPremiumBp / 10_000;   // the glass upper half (#1179)
            }

            long perTrack = track + section.Electrification switch
            {
                Electrification.Overhead => k.OverheadPerTrackMetreCents,
                Electrification.ThirdRail => k.ThirdRailPerTrackMetreCents,
                _ => 0,
            };
            return perTrack * section.TrackCount;
        }

        /// <summary>Running cost of a section per kilometre of route and year, in cents.</summary>
        public long UpkeepPerKmCents(RailCrossSection section)
        {
            RailKindRules k = Kind(section.Kind);
            long perTrack = k.UpkeepPerTrackKmCents;
            if (section.IsDualGauge)
            {
                perTrack += perTrack * DualGaugePremiumBp / 10_000;
            }

            if (section.Electrification != Electrification.None)
            {
                perTrack += k.UpkeepPerTrackKmCents * k.ElectrifiedUpkeepPremiumBp / 10_000;
            }

            if (section.Glazed)
            {
                perTrack += k.UpkeepPerTrackKmCents * k.GlazedPremiumBp / 10_000;   // the glass upper half (#1179)
            }

            return perTrack * section.TrackCount;
        }

        public RailRules Clone()
        {
            var copy = new RailRules { ThirdRailMaxSpeed = ThirdRailMaxSpeed, DualGaugePremiumBp = DualGaugePremiumBp, DualGaugeMaxSpeed = DualGaugeMaxSpeed, NarrowGaugeMaxSpeed = NarrowGaugeMaxSpeed, NarrowGaugeMinRadius = NarrowGaugeMinRadius, ServiceTrackSpeed = ServiceTrackSpeed, DefaultAxleTonnes = DefaultAxleTonnes };
            copy.m_Gauges.AddRange(m_Gauges);
            foreach (AxleLoadRegion a in m_AxleLoads) copy.m_AxleLoads.Add(a.Clone());
            foreach (FreightHandling h in m_Handling) copy.m_Handling.Add(h.Clone());
            foreach (GuidedLine g in m_GuidedLines) copy.m_GuidedLines.Add(g.Clone());
            copy.m_DualGauges.AddRange(m_DualGauges);
            copy.m_Offered = m_Offered == null ? null : new List<int>(m_Offered);
            foreach (int[] f in m_Families) copy.m_Families.Add((int[])f.Clone());
            foreach (LoadingGauge l in m_LoadingGauges) copy.m_LoadingGauges.Add(l.Clone());
            foreach (GaugeRegion g in m_Regions) copy.m_Regions.Add(g.Clone());
            copy.Region = Region;
            foreach (RackSystemRules r in m_RackSystems) copy.m_RackSystems.Add(r.Clone());
            foreach (KeyValuePair<RailKind, RailKindRules> pair in m_Kinds)
            {
                copy.m_Kinds[pair.Key] = pair.Value.Clone();
            }

            foreach (KeyValuePair<RailKind, TransportOwner> pair in m_Owners)
            {
                copy.m_Owners[pair.Key] = pair.Value;
            }

            return copy;
        }

        const float Kmh = 1f / 3.6f;

        /// <summary>The countries of the "europe" axle-load region, ISO 3166 codes.</summary>
        static readonly string[] EuropeanCountries =
        {
            "AL", "AT", "BA", "BE", "BG", "CH", "CY", "CZ", "DE", "DK", "EE", "ES", "FI", "FR", "GB", "GR", "HR", "HU",
            "IE", "IS", "IT", "LI", "LT", "LU", "LV", "ME", "MK", "MT", "NL", "NO", "PL", "PT", "RO", "RS", "SE", "SI", "SK",
        };

        /// <summary>
        /// European standards (EN 15273 gauges, TSI infrastructure). Every kind
        /// is built to standard gauge by default; Iberian gauge, dual
        /// standard/Iberian gauge and metre gauge (light rail, commuter and
        /// main lines only: narrow-gauge lines, mostly unelectrified, such as
        /// Portugal's Linha do Vouga) are offered as presets (country rulesets
        /// change the defaults: core.rules-portugal builds main lines Iberian); main lines are the state's and light rail
        /// and metro the municipality's. Prices are typical of Western Europe
        /// in 2024, per metre of one track: €3 500 light rail, €3 000 metro on
        /// the surface (tunnels cost extra), €2 500 commuter, €3 000 main line,
        /// €6 000 high speed (earthworks and structures for gentle curves).
        /// </summary>
        public static RailRules Default()
        {
            var r = new RailRules();
            // Every gauge by name, narrowest first (#1151): the narrow gauges by their width; as core.rules names them.
            r.SetGauges(new[]
            {
                ("600mm", 600), ("610mm", 610), ("750mm", 750), ("760mm", 760), ("762mm", 762), ("891mm", 891), ("914mm", 914), ("950mm", TramGaugeRules.ItalianGaugeMm),
                ("metre", MetreGaugeMm), ("cape", CapeGaugeMm), ("standard", StandardGaugeMm), ("russian", RussianGaugeMm), ("finnish", FinnishGaugeMm),
                ("irish", IrishGaugeMm), ("iberian", IberianGaugeMm), ("iberian-old", OldIberianGaugeMm), ("indian", IndianGaugeMm),
            });
            // Offered everywhere to kinds with no gauges of their own; a region's rules add its own (#1151). The narrowest
            // two of the generic narrow-gauge stock, 600 and 762 mm (#966: estate, forest and tourist lines), so it has track.
            r.SetOfferedGauges(new[] { NarrowestGaugeMm, NarrowGauge762Mm, MetreGaugeMm, CapeGaugeMm, StandardGaugeMm, IberianGaugeMm });
            r.SetDualGauges(new[] { (IberianGaugeMm, StandardGaugeMm) });
            // Gauges whose trains run on each other's track (#1151). 1676 mm is its own: no train runs both on it and on 1668 mm.
            r.SetGaugeFamilies(new[]
            {
                new[] { RussianGaugeMm, FinnishGaugeMm },
                new[] { IberianGaugeMm, OldIberianGaugeMm },
                new[] { 1432, StandardGaugeMm, 1445 },
                // Bosnian 760 mm and 2 ft 6 in (762 mm), #966: Austria's 760 mm stock runs on Wales' Welshpool and Llanfair (762 mm).
                new[] { 760, NarrowGauge762Mm },
            });
            // Loading gauges of the broad-gauge families (#1151): Russia's T profile (GOST 9238), 3.75 m wide and 5.3 m
            // tall; India's broad-gauge moving dimensions, 3.66 m (12 ft) wide and 4.27 m (14 ft) tall. Stock of
            // standard gauge that fits is built to them too.
            r.SetLoadingGauges(new[]
            {
                new LoadingGauge { GaugeMm = RussianGaugeMm, Width = 3.75, Height = 5.3 },
                new LoadingGauge { GaugeMm = IndianGaugeMm, Width = 3.66, Height = 4.27 },
                // Ireland's, wider than Britain's (an estimate: Irish Rail's Mark 4 coaches are 2.9 m wide, its freight about 3.2 m).
                new LoadingGauge { GaugeMm = IrishGaugeMm, Width = 3.2, Height = 4.3 },
                // Iberian gauge's (#966): Spain's and Portugal's bodies are 3.0 to 3.1 m wide. Heights count a raised pantograph, as the models' do.
                // The trains themselves are 4.7 m tall at most (#1763): Spain's GEC16 (Instruccion Ferroviaria de Galibos, Orden FOM/1630/2015,
                // figure 2.32; GHE16 is 4.33 m) and Portugal's PTc.
                new LoadingGauge { GaugeMm = IberianGaugeMm, Width = 3.2, Height = 5.2, BodyHeight = 4.7 },
                // Britain's smaller one (GB W6 to W12 stock is 2.8 m wide), North America's larger (AAR Plate H and above; a double-stack
                // car is 6.1 m), and Japan's, narrower on cape gauge (3.0 m) than on its standard-gauge Shinkansen (3.4 m). Japan's cape-gauge
                // trains are 4.3 m tall with the pantograph down (#1763: its technical standards for railways, figure 4). No figure was found
                // for Britain's without a pantograph; its 4.7 m is under any wire as it is.
                new LoadingGauge { GaugeMm = StandardGaugeMm, Region = "british", Width = 2.9, Height = 4.7 },
                new LoadingGauge { GaugeMm = StandardGaugeMm, Region = "north_american", Width = 3.4, Height = 6.1 },
                new LoadingGauge { GaugeMm = CapeGaugeMm, Region = "japanese", Width = 3.0, Height = 4.9, BodyHeight = 4.3 },
                // The narrow gauges offered everywhere (#966), estimates: 600 mm stock is about 2 m wide (the Ffestiniog's
                // coaches, Decauville wagons), 762 mm stock up to 2.5 m (India's and Austria's 760 mm coaches, 2.3 to 2.5 m).
                new LoadingGauge { GaugeMm = NarrowestGaugeMm, Width = 2.1, Height = 2.9 },
                new LoadingGauge { GaugeMm = NarrowGauge762Mm, Width = 2.5, Height = 3.3 },
                new LoadingGauge { GaugeMm = StandardGaugeMm, Region = "japanese", Width = 3.4, Height = 4.5 },
            });
            r.SetKind(RailKind.LightRail, new RailKindRules
            {
                DesignSpeed = 80f * Kmh, TrackSpacing = 3.4f, CessWidth = 0.8f, MastWidth = 0.4f, Interspace = 1.0f,
                MaxGrade = 0.06f, AbsoluteMinRadius = 25f, ServiceMinRadius = 18f, MaxCantMm = 100, MaxCantDeficiencyMm = 100,
                Clearance = 4.0f, OverheadClearance = 5.6f, ContactWireHeight = 5.0f,
                // 600 V DC for older tram networks' wire, as Lisbon's, Milan's and Basel's (#932).
                OverheadSystems = new[] { PowerSystem.Dc750V, PowerSystem.Dc1500V, PowerSystem.Dc600V }, ThirdRailSystems = new[] { PowerSystem.Dc750V },
                CostPerTrackMetreCents = 350_000, OverheadPerTrackMetreCents = 60_000, ThirdRailPerTrackMetreCents = 50_000,
                UpkeepPerTrackKmCents = 4_000_000,
                // Every main gauge, and Lisbon's 900 mm tram gauge (#568), which no main line is built to.
                // Tram gauges worldwide (#1260, TramGaugeRules): Milan 1445, Toronto 1495, Russia 1520 and 1524, Philadelphia 1581, Pittsburgh 1588 mm;
                // and Italy's 950, Dresden's 1450 and Leipzig's 1458 mm (#1277).
                OtherGauges = new[] { LisbonGaugeMm, MetreGaugeMm, CapeGaugeMm, IberianGaugeMm, TramGaugeRules.MilanGaugeMm, TramGaugeRules.TorontoGaugeMm, RussianGaugeMm, FinnishGaugeMm, TramGaugeRules.PhiladelphiaGaugeMm, TramGaugeRules.PittsburghGaugeMm,
                    TramGaugeRules.ItalianGaugeMm, TramGaugeRules.DresdenGaugeMm, TramGaugeRules.LeipzigGaugeMm },
            });
            r.SetKind(RailKind.Metro, new RailKindRules
            {
                DesignSpeed = 90f * Kmh, TrackSpacing = 3.5f, CessWidth = 0.75f, MastWidth = 0.4f, Interspace = 1.0f,
                MaxGrade = 0.04f, AbsoluteMinRadius = 120f, ServiceMinRadius = 60f, MaxCantMm = 120, MaxCantDeficiencyMm = 100,
                Clearance = 3.9f, OverheadClearance = 4.6f, ContactWireHeight = 4.3f,
                OverheadSystems = new[] { PowerSystem.Dc1500V, PowerSystem.Dc750V }, ThirdRailSystems = new[] { PowerSystem.Dc750V, PowerSystem.Dc1500V },
                CostPerTrackMetreCents = 300_000, OverheadPerTrackMetreCents = 50_000, ThirdRailPerTrackMetreCents = 40_000,
                UpkeepPerTrackKmCents = 5_000_000,
                OtherGauges = new[] { IberianGaugeMm },
                LevelCrossings = false,
            });
            r.SetKind(RailKind.Commuter, new RailKindRules
            {
                DesignSpeed = 120f * Kmh, TrackSpacing = 4.0f, CessWidth = 1.5f, Interspace = 1.5f,
                MaxGrade = 0.025f, AbsoluteMinRadius = 190f, ServiceMinRadius = 100f, MaxCantMm = 160, MaxCantDeficiencyMm = 130,
                Clearance = 4.8f, OverheadClearance = 6.0f, ContactWireHeight = 5.5f,
                OverheadSystems = new[] { PowerSystem.Ac25kV50Hz, PowerSystem.Ac15kV16Hz7, PowerSystem.Dc3kV, PowerSystem.Dc1500V }, ThirdRailSystems = new[] { PowerSystem.Dc750V },
                CostPerTrackMetreCents = 250_000, OverheadPerTrackMetreCents = 70_000, ThirdRailPerTrackMetreCents = 50_000,
                UpkeepPerTrackKmCents = 3_000_000,
            });
            r.SetKind(RailKind.Heavy, new RailKindRules
            {
                DesignSpeed = 160f * Kmh, TrackSpacing = 4.0f, CessWidth = 1.75f, Interspace = 1.5f,
                MaxGrade = 0.0125f, AbsoluteMinRadius = 190f, ServiceMinRadius = 100f, MaxCantMm = 160, MaxCantDeficiencyMm = 130,
                Clearance = 4.8f, OverheadClearance = 6.0f, ContactWireHeight = 5.5f,
                OverheadSystems = new[] { PowerSystem.Ac25kV50Hz, PowerSystem.Ac15kV16Hz7, PowerSystem.Dc3kV, PowerSystem.Dc1500V }, ThirdRailSystems = new[] { PowerSystem.Dc750V },
                CostPerTrackMetreCents = 300_000, OverheadPerTrackMetreCents = 70_000, ThirdRailPerTrackMetreCents = 50_000,
                UpkeepPerTrackKmCents = 3_500_000,
            });
            r.SetKind(RailKind.HighSpeed, new RailKindRules
            {
                DesignSpeed = 300f * Kmh, TrackSpacing = 4.5f, CessWidth = 2.25f, Interspace = 1.5f,
                MaxGrade = 0.035f, AbsoluteMinRadius = 1500f, ServiceMinRadius = 150f, MaxCantMm = 180, MaxCantDeficiencyMm = 100,
                Clearance = 4.8f, OverheadClearance = 6.2f, ContactWireHeight = 5.3f,
                OverheadSystems = new[] { PowerSystem.Ac25kV50Hz, PowerSystem.Ac15kV16Hz7 }, ThirdRailSystems = new[] { PowerSystem.Dc750V },
                CostPerTrackMetreCents = 600_000, OverheadPerTrackMetreCents = 90_000, ThirdRailPerTrackMetreCents = 50_000,
                UpkeepPerTrackKmCents = 6_000_000,
                OtherGauges = new[] { IberianGaugeMm },
                LevelCrossings = false,
            });
            // Rack railways (#427): metre gauge (standard offered), Swiss practice: 25 % on Abt, Strub or Riggenbach rack
            // (Locher's 48 % takes a ruleset's max_grade), 30 km/h on the rack, 1.5 kV DC or 15 kV wire.
            // Their trains run on light-rail and commuter track too, so a line can climb on rack only where it is steep.
            r.SetKind(RailKind.Rack, new RailKindRules
            {
                GaugeMm = MetreGaugeMm, OtherGauges = new[] { StandardGaugeMm },
                DesignSpeed = 30f * Kmh, TrackSpacing = 3.6f, CessWidth = 0.8f, MastWidth = 0.4f, Interspace = 1.0f,
                MaxGrade = 0.25f, AbsoluteMinRadius = 60f, ServiceMinRadius = 40f, MaxCantMm = 60, MaxCantDeficiencyMm = 60,
                Clearance = 4.0f, OverheadClearance = 5.3f, ContactWireHeight = 4.8f,
                OverheadSystems = new[] { PowerSystem.Dc1500V, PowerSystem.Ac15kV16Hz7 }, ThirdRailSystems = new[] { PowerSystem.Dc750V },
                Electrifications = new[] { Electrification.None, Electrification.Overhead },
                CostPerTrackMetreCents = 500_000, OverheadPerTrackMetreCents = 70_000, ThirdRailPerTrackMetreCents = 0,
                UpkeepPerTrackKmCents = 6_000_000,
                MaxTracks = 2, AvailableYear = 1871,
                AlsoRunsOn = new[] { RailKind.LightRail, RailKind.Commuter },
            });
            // Maglev (#420): a Transrapid-style guideway for 500 km/h, banked up to 12 degrees (cant 250 + 200 mm deficiency
            // on the nominal 1435 mm: 6.6 km curves at full speed), climbing 10 %; it drives the trains itself.
            // €15 000 a metre of guideway, on its beams.
            r.SetKind(RailKind.Maglev, new RailKindRules
            {
                OtherGauges = Array.Empty<int>(),
                DesignSpeed = 500f * Kmh, TrackSpacing = 5.1f, CessWidth = 1.5f, MastWidth = 0f, Interspace = 1.0f,
                MaxGrade = 0.10f, AbsoluteMinRadius = 350f, MaxCantMm = 250, MaxCantDeficiencyMm = 200,
                Clearance = 4.6f, OverheadClearance = 4.6f, ContactWireHeight = 4.6f,
                Electrifications = new[] { Electrification.None }, PoweredGuideway = true, LevelCrossings = false, MaxTracks = 2, Look = TrackLook.Guideway, AvailableYear = 2004,
                CostPerTrackMetreCents = 1_500_000, OverheadPerTrackMetreCents = 0, ThirdRailPerTrackMetreCents = 0,
                UpkeepPerTrackKmCents = 8_000_000,
            });
            // Vacuum tube (#420): twin low-pressure tubes for pods at 1000 km/h; curves of 21 km at full speed, 6 % at most.
            // €35 000 a metre of tube (pylons, vacuum pumps, airlocks' share); the glass-topped tube half as much again (#1179).
            r.SetKind(RailKind.VacuumTube, new RailKindRules
            {
                OtherGauges = Array.Empty<int>(),
                DesignSpeed = 1000f * Kmh, TrackSpacing = 6.0f, CessWidth = 1.0f, MastWidth = 0f, Interspace = 1.0f,
                MaxGrade = 0.06f, AbsoluteMinRadius = 1500f, MaxCantMm = 250, MaxCantDeficiencyMm = 300,
                Clearance = 4.5f, OverheadClearance = 4.5f, ContactWireHeight = 4.5f,
                Electrifications = new[] { Electrification.None }, PoweredGuideway = true, LevelCrossings = false, MaxTracks = 2, Look = TrackLook.Tube, Airlocks = true, AvailableYear = 2045,
                CostPerTrackMetreCents = 3_500_000, OverheadPerTrackMetreCents = 0, ThirdRailPerTrackMetreCents = 0,
                UpkeepPerTrackKmCents = 12_000_000, GlazedPremiumBp = 5_000,
            });

            // Rack systems (#427), Swiss practice: Abt's two offset bars the commonest (Brünig, Brienz Rothorn),
            // Strub's single flat bar (Jungfraubahn), Riggenbach's ladder (Vitznau-Rigi), Locher's horizontal cogs (Pilatus, 48 %).
            r.SetRackSystems(new[]
            {
                new RackSystemRules { Key = "abt", Name = Localization.Translations.Mark("Rack railway, Abt rack"), MaxGrade = 0.25f, RackSpeed = 30f * Kmh, CostPremiumBp = 0, AvailableYear = 1885 },
                new RackSystemRules { Key = "strub", Name = Localization.Translations.Mark("Rack railway, Strub rack"), MaxGrade = 0.25f, RackSpeed = 30f * Kmh, CostPremiumBp = -500, AvailableYear = 1898 },
                new RackSystemRules { Key = "riggenbach", Name = Localization.Translations.Mark("Rack railway, Riggenbach ladder rack"), MaxGrade = 0.25f, RackSpeed = 20f * Kmh, CostPremiumBp = 1_000, AvailableYear = 1871 },
                new RackSystemRules { Key = "locher", Name = Localization.Translations.Mark("Rack railway, Locher rack"), MaxGrade = 0.48f, RackSpeed = 12f * Kmh, CostPremiumBp = 8_000, AvailableYear = 1889 },
            });

            // Axle loads (#919), as core.rules sets them: North American heavy haul takes 286 000 lb cars,
            // 32.5 t an axle (AAR); Europe's main lines line class E, 25 t (EN 15528). Elsewhere 25 t.
            r.SetGuidedLines(GuidedLines.Default()); // #1282, as core.rules lists them
            r.SetAxleLoads(new[]
            {
                new AxleLoadRegion { Key = "north_america", Tonnes = 32.5, Countries = new[] { "US", "CA", "MX" } },
                new AxleLoadRegion { Key = "europe", Tonnes = 25, Countries = (string[])EuropeanCountries.Clone() },
            });

            // Freight handling (#919), as core.rules sets it. Estimates, scaled to the game's quick
            // yards (a 60 t container wagon in 30 s, as before): containers by crane or reach stacker,
            // by the box; bulk by gravity or grab, quicker a tonne; liquids by pump, with hoses to
            // couple; covered goods by forklift, pallet by pallet; road vehicles driven on, with ramps
            // to lower and each one chained down; logs and sawn timber by grapple loader, a grab of
            // logs at a time, with the stanchions checked and the load strapped (#939).
            r.SetHandling(new[]
            {
                // Real rates, sources in default.lua and docs/TRANSIT.md; "estimate" there where none was found.
                new FreightHandling { Kind = "container", WagonSeconds = 0, MillisecondsPerTonne = 6000 },
                new FreightHandling { Kind = "bulk", WagonSeconds = 0, MillisecondsPerTonne = 7200 },
                new FreightHandling { Kind = "liquid", WagonSeconds = 900, MillisecondsPerTonne = 54300 },
                new FreightHandling { Kind = "general", WagonSeconds = 300, MillisecondsPerTonne = 115000 },
                new FreightHandling { Kind = "vehicles", WagonSeconds = 900, MillisecondsPerTonne = 80000 },
                new FreightHandling { Kind = "timber", WagonSeconds = 600, MillisecondsPerTonne = 30000 },
            });

            r.SetOwner(RailKind.Rack, TransportOwner.Municipal);
            r.SetOwner(RailKind.Maglev, TransportOwner.State);
            r.SetOwner(RailKind.VacuumTube, TransportOwner.State);
            r.SetOwner(RailKind.LightRail, TransportOwner.Municipal);
            r.SetOwner(RailKind.Metro, TransportOwner.Municipal);
            r.SetOwner(RailKind.Commuter, TransportOwner.State);
            r.SetOwner(RailKind.Heavy, TransportOwner.State);
            r.SetOwner(RailKind.HighSpeed, TransportOwner.State);
            return r;
        }
    }
}
