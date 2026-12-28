using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Underground
{
    /// <summary>How the overhead line is fixed to a tunnel's roof (#1757). Part of the save format: append only.</summary>
    public enum TunnelOverhead : byte
    {
        /// <summary>
        /// No choice was kept: a tunnel from before there was one, a line without overhead wires, or works that have
        /// none. Asked of a new tunnel, it leaves the choice to the game. A wired line through such a tunnel is drawn
        /// with what fits its bore, and its trains keep their speed.
        /// </summary>
        Unchosen,

        /// <summary>An overhead conductor rail: a rigid bar on short supports under the roof, holding the contact wire.</summary>
        ConductorRail,

        /// <summary>Tunnel catenary: a carrying wire close above the contact wire, on brackets that drop from the roof. Needs a taller bore.</summary>
        Catenary,

        /// <summary>A single contact wire on hangers from the roof: trams, light rail and trolleybuses.</summary>
        SingleWire,
    }

    /// <summary>What decides how a line's overhead wires are fixed in a tunnel.</summary>
    public struct OverheadLine
    {
        /// <summary>It has overhead wires at all.</summary>
        public bool Wired;

        /// <summary>A street's tram or trolleybus wires, not a railway's: the tunnel is sized as a road's.</summary>
        public bool Street;

        /// <summary>Tram or light-rail track of its own.</summary>
        public bool Light;

        /// <summary>The line's voltage; 0 when not known, counted as the highest.</summary>
        public int Volts;

        /// <summary>What the line's trains are signed at, km/h; of a street its fastest tram track, 0 for a street without one (trolleybus wires only).</summary>
        public float Kmh;

        /// <summary>A railway's own heights above the rails, metres: its trains, its bore with wires in the open, and its contact wire in the open.</summary>
        public float Clearance, OverheadClearance, ContactWire;

        /// <summary>
        /// The tallest train the tunnel's bores are for, metres above the rails (<see cref="TunnelOverheads.TallestTrain(RailKind, int, float, RailRules)"/>):
        /// the contact wire hangs clear of it, however low the kind's own wire runs. 0 where none is counted: a line
        /// whose trains are its own (a tram's, a metro's), track without a loading gauge, and bores dug before the
        /// wire followed it. There the wire hangs as the kind's rule has it.
        /// </summary>
        public float Tallest;
    }

    /// <summary>One segment with overhead wires of a standing tunnel, as fitting it with another design sees it (<see cref="TunnelOverheads.Refit"/>).</summary>
    public struct OverheadPart
    {
        /// <summary>The segment's own line: its wires, voltage and speed.</summary>
        public OverheadLine Line;

        /// <summary>The design it has (<see cref="TunnelOverhead.Unchosen"/>: none kept) and the one its bores were dug for.</summary>
        public TunnelOverhead Fitted, Bore;

        /// <summary>An older save's tunnel in one piece with its approaches: it stays as it is.</summary>
        public bool OnePiece;

        /// <summary>Its length, and its tracks under wires (1 at least is counted).</summary>
        public double Metres;
        public int Tracks;
    }

    /// <summary>
    /// The numbers of the overhead line in tunnels (#1757, docs/TUNNELS.md "The overhead line"), each by its key in
    /// the ruleset's <c>tunnels.overhead</c>. The electrical clearances are the game's own defaults, near what
    /// railways use, not figures quoted from a standard; the room between the tallest train and the contact wire
    /// (<c>body_clearance</c>) is what two real railways leave.
    /// </summary>
    public sealed class TunnelOverheadRules
    {
        /// <summary>The keys of the table, in the order of the values.</summary>
        public static readonly string[] Keys =
        {
            "volts_1", "volts_2", "volts_3",
            "rail_room_1", "rail_room_2", "rail_room_3", "rail_room_4",
            "rail_bar_height", "rail_spacing", "rail_spacing_fast", "rail_fast_from", "rail_speed_limit",
            "catenary_height", "catenary_clearance_1", "catenary_clearance_2", "catenary_clearance_3", "catenary_clearance_4",
            "catenary_spacing", "catenary_speed_limit",
            "wire_room", "wire_spacing", "wire_speed_limit", "wire_max_volts",
            "rail_price", "catenary_price", "wire_price", "metres_per_day",
            "transition",
            "body_clearance_1", "body_clearance_2", "body_clearance_3", "body_clearance_4",
        };

        readonly double[] m_Values =
        {
            1_500.0, 3_000.0, 15_000.0,   // the highest voltage of the first three groups; anything above is the fourth
            0.30, 0.35, 0.42, 0.50,       // conductor rail: metres from the contact wire to the roof, by group (bar, insulators and air)
            0.11,                         // the bar's height
            10.0, 8.0, 160.0,             // metres between its supports; closer from this speed up, km/h
            250.0,                        // trains under it run at most this fast, km/h; 0: no limit
            0.75,                         // tunnel catenary: metres from the contact wire up to the carrying wire at a support
            0.25, 0.30, 0.35, 0.45,       // and from the carrying wire to the roof, by group
            40.0,                         // metres between its brackets
            0.0,                          // no speed limit
            0.25,                         // a single wire: metres from it to the roof, on its hangers
            12.0,                         // metres between hangers
            100.0,                        // km/h
            1_500.0,                      // a railway's line up to this voltage can have a single wire; a tram's always can
            500.0, 400.0, 200.0,          // fitting a standing tunnel with another design, euros a metre of track (estimates)
            150.0,                        // metres of track fitted a day; 0: at once
            30.0,                         // metres before a mouth over which the open line's wires come down to the tunnel's
            // Metres from the top of the tallest train the bore is for up to the contact wire, by group. Up to 3 kV what
            // Russia's rules leave in a structure under 3 kV DC (the wire no lower than 5.55 m, over trains of 5.3 m);
            // above, what the Channel Tunnel leaves at 25 kV (the wire at 5.87 m, over shuttles of 5.6 m). No figure of
            // their own was found for 1.5 kV and 15 kV: each has its neighbour's.
            0.25, 0.25, 0.27, 0.27,
        };

        public static int IndexOf(string key) => Array.IndexOf(Keys, key);

        /// <summary>Sets a number by its ruleset key; false when there is no such key, or the number is not one it can be.</summary>
        public bool Set(string key, double value)
        {
            int i = IndexOf(key);
            if (i < 0 || double.IsNaN(value) || double.IsInfinity(value) || value < 0.0) return false;
            m_Values[i] = value;
            return true;
        }

        public double Get(string key) => m_Values[IndexOf(key)];

        /// <summary>Which of the four voltage groups a line is in, 0 to 3: by the rules' three steps; an unknown voltage is in the highest.</summary>
        public int Group(int volts)
        {
            if (volts <= 0) return 3;
            for (int g = 0; g < 3; g++)
            {
                if (volts <= m_Values[g]) return g;
            }

            return 3;
        }

        public float RailRoom(int volts) => (float)m_Values[3 + Group(volts)];
        public float RailBarHeight => (float)m_Values[7];
        public float RailSpacing => (float)m_Values[8];
        public float RailSpacingFast => (float)m_Values[9];
        public float RailFastFromKmh => (float)m_Values[10];
        public float RailSpeedLimitKmh => (float)m_Values[11];
        public float CatenaryHeight => (float)m_Values[12];
        public float CatenaryClearance(int volts) => (float)m_Values[13 + Group(volts)];
        public float CatenarySpacing => (float)m_Values[17];
        public float CatenarySpeedLimitKmh => (float)m_Values[18];
        public float WireRoom => (float)m_Values[19];
        public float WireSpacing => (float)m_Values[20];
        public float WireSpeedLimitKmh => (float)m_Values[21];
        public int WireMaxVolts => (int)m_Values[22];
        public double RailPrice => m_Values[23];
        public double CatenaryPrice => m_Values[24];
        public double WirePrice => m_Values[25];
        public double MetresPerDay => m_Values[26];
        public float Transition => (float)m_Values[27];
        public float BodyClearance(int volts) => (float)m_Values[28 + Group(volts)];

        public TunnelOverheadRules Clone()
        {
            var copy = new TunnelOverheadRules();
            Array.Copy(m_Values, copy.m_Values, m_Values.Length);
            return copy;
        }
    }

    /// <summary>
    /// The overhead line in tunnels (#1757): which design a line gets, the room each needs above the contact wire, how
    /// tall that makes the bore, how far apart its supports are, what it holds trains to, and whether a bore already
    /// dug is tall enough for another. Unity-free.
    /// </summary>
    public static class TunnelOverheads
    {
        /// <summary>The designs a player can ask for, in the order they are shown.</summary>
        public static readonly TunnelOverhead[] All = { TunnelOverhead.ConductorRail, TunnelOverhead.Catenary, TunnelOverhead.SingleWire };

        /// <summary>A height that is no taller than another by less than this is the same, metres: sums of the rules' figures round differently.</summary>
        const float Same = 1e-3f;

        /// <summary>What decides the design for a railway preset signed at a speed (0: its own).</summary>
        public static OverheadLine Line(RailCrossSection rail, float kmh = 0f, RailRules railRules = null)
        {
            if (rail == null) return default;
            RailKindRules k = (railRules ?? RailRules.Current).Kind(rail.Kind);
            return new OverheadLine
            {
                Wired = rail.Electrification == Electrification.Overhead, Light = rail.Kind == RailKind.LightRail, Volts = rail.Power.Volts,
                Kmh = kmh > 0f ? kmh : rail.SpeedLimit * 3.6f, Clearance = k.Clearance, OverheadClearance = k.OverheadClearance, ContactWire = k.ContactWireHeight,
            };
        }

        /// <summary>
        /// What decides the design for a road's or a railway's section: a railway by its preset (track that is not one, a
        /// gauge changer, as a main line of unknown voltage), a street by its tram and trolleybus wires.
        /// </summary>
        public static OverheadLine Line(CrossSection section, RailRules railRules = null)
        {
            if (section == null) return default;
            if (section.Network != TrackNetwork.Rail)
            {
                float fastest = 0f;
                for (int i = 0; i < section.Lanes.Count; i++)
                {
                    if (section.Lanes[i].Type == LaneType.LightRail) fastest = Math.Max(fastest, section.LaneSpeedLimit(i) * 3.6f);
                }

                return new OverheadLine
                {
                    Wired = (section.Overhead & (OverheadWires.TramCatenary | OverheadWires.Trolleybus)) != 0, Street = true,
                    Kmh = fastest,   // only what runs on track is held back by its wire: a road with trolleybus wires alone has no such speed
                };
            }

            RailCrossSection rail = RailSections.RailOf(section);
            if (rail != null) return Line(rail, section.SpeedLimit * 3.6f, railRules);
            RailKindRules k = (railRules ?? RailRules.Current).Kind(RailKind.Heavy);
            return new OverheadLine
            {
                Wired = (section.Overhead & OverheadWires.RailCatenary) != 0, Kmh = section.SpeedLimit * 3.6f,
                Clearance = k.Clearance, OverheadClearance = k.OverheadClearance, ContactWire = k.ContactWireHeight,
            };
        }

        /// <summary>
        /// The design the game picks: none for a line without wires, a single wire for a street's wires and for tram
        /// or light-rail track, a conductor rail for a railway up to the speed it allows, tunnel catenary for a faster one.
        /// </summary>
        public static TunnelOverhead Pick(in OverheadLine line, TunnelRules rules = null)
        {
            if (!line.Wired) return TunnelOverhead.Unchosen;
            if (line.Street || line.Light) return TunnelOverhead.SingleWire;
            float limit = (rules ?? TunnelRules.Current).Overhead.RailSpeedLimitKmh;
            return limit > 0f && line.Kmh > limit + 0.5f ? TunnelOverhead.Catenary : TunnelOverhead.ConductorRail;
        }

        /// <summary>Why a line cannot have a design, in English (translated when shown), or null.</summary>
        public static string Problem(TunnelOverhead design, in OverheadLine line, TunnelRules rules = null)
        {
            if (design == TunnelOverhead.Unchosen) return null;
            if (!line.Wired)
            {
                // TRANSLATORS: Why a tunnel's overhead line cannot be chosen: the railway or street has no wires above it
                return Translations.Mark("This line has no overhead wires.");
            }

            if (line.Street)
            {
                // TRANSLATORS: Why a tunnel's overhead line cannot be changed: tram and trolleybus wires over a street
                return design == TunnelOverhead.SingleWire ? null : Translations.Mark("A street's wires hang from the roof as single wires.");
            }

            if (design == TunnelOverhead.SingleWire && !line.Light && (line.Volts <= 0 || line.Volts > (rules ?? TunnelRules.Current).Overhead.WireMaxVolts))
            {
                // TRANSLATORS: Why a tunnel's overhead line cannot be a single wire: the railway's voltage is too high for it
                return Translations.Mark("A single wire is only for low voltages, as on tram lines.");
            }

            return null;
        }

        public static bool Allowed(TunnelOverhead design, in OverheadLine line, TunnelRules rules = null) => Problem(design, line, rules) == null;

        /// <summary>How a new tunnel is built: as asked where the line can have that, else as the game picks.</summary>
        public static TunnelOverhead Built(TunnelOverhead asked, in OverheadLine line, TunnelRules rules = null) =>
            line.Wired && asked != TunnelOverhead.Unchosen && Allowed(asked, line, rules) ? asked : Pick(line, rules);

        /// <summary>
        /// What is drawn in a tunnel fitted with a design: that design; in a tunnel without a choice (an older save's)
        /// what the game would pick, but never tunnel catenary, which its bore was not dug for.
        /// </summary>
        public static TunnelOverhead Drawn(TunnelOverhead fitted, in OverheadLine line, TunnelRules rules = null)
        {
            if (!line.Wired) return TunnelOverhead.Unchosen;
            if (fitted != TunnelOverhead.Unchosen) return fitted;
            TunnelOverhead pick = Pick(line, rules);
            return pick == TunnelOverhead.Catenary ? TunnelOverhead.ConductorRail : pick;
        }

        /// <summary>
        /// A railway's contact wire above the rails in a tunnel, metres: lower than in the open by the rules'
        /// reduction, and never closer to the tallest train the bores are for (<see cref="OverheadLine.Tallest"/>)
        /// than the rules' clearance at the line's voltage. So it follows what runs there: a main line's wire hangs
        /// higher over broad-gauge trains, stacked containers and car shuttles than over a region's usual trains.
        /// </summary>
        public static float WireHeight(in OverheadLine line, TunnelRules rules = null)
        {
            rules ??= TunnelRules.Current;
            float usual = Math.Max(0f, line.ContactWire - rules.OverheadReductionInTunnel);
            return line.Tallest > 0f ? Math.Max(usual, line.Tallest + rules.Overhead.BodyClearance(line.Volts)) : usual;
        }

        /// <summary>Whether a kind of railway runs trains of its gauge's loading gauge: the lines whose trains come from the national network. A tram's, a metro's and a guideway's trains are the line's own.</summary>
        public static bool RunsLoadingGauge(RailKind kind) =>
            kind == RailKind.Commuter || kind == RailKind.Heavy || kind == RailKind.HighSpeed || kind == RailKind.Rack;

        /// <summary>
        /// The tallest train a railway's tunnel is for, metres above the rails: the tallest body of its gauge's loading
        /// gauge (<see cref="RailRules.LoadingGaugeOf"/>) on a line that runs those, and where the bores are dug for car
        /// shuttles and rolling roads their height (<paramref name="shuttle"/>, 0 for none), on a main line. 0 where
        /// neither counts: the wire then hangs as the kind's rule has it.
        /// </summary>
        public static float TallestTrain(RailKind kind, int gaugeMm, float shuttle = 0f, RailRules railRules = null)
        {
            railRules ??= RailRules.Current;
            float tallest = 0f;
            if (RunsLoadingGauge(kind))
            {
                LoadingGauge limit = railRules.LoadingGaugeOf(gaugeMm > 0 ? gaugeMm : railRules.Kind(kind).GaugeMm);
                if (limit != null) tallest = (float)limit.Height;
            }

            if (shuttle > 0f && kind != RailKind.Rack && RunsLoadingGauge(kind)) tallest = Math.Max(tallest, shuttle);
            return tallest;
        }

        /// <summary>The same for a section: a railway preset's kind and gauges (the taller of dual-gauge track's two), track that is no preset as a main line of its gauge; 0 for a street.</summary>
        public static float TallestTrain(CrossSection section, float shuttle = 0f, RailRules railRules = null)
        {
            if (section == null || section.Network != TrackNetwork.Rail) return 0f;
            RailCrossSection rail = RailSections.RailOf(section);
            if (rail == null) return TallestTrain(RailKind.Heavy, section.TrackGaugeMm, shuttle, railRules);
            float tallest = TallestTrain(rail.Kind, rail.GaugeMm, shuttle, railRules);
            return rail.SecondGaugeMm > 0 ? Math.Max(tallest, TallestTrain(rail.Kind, rail.SecondGaugeMm, shuttle, railRules)) : tallest;
        }

        /// <summary>
        /// How high the contact wire hangs in a standing tunnel, metres above the rails. <paramref name="dug"/> is the
        /// line as the bores were dug for it (its <see cref="OverheadLine.Tallest"/> the tallest train they were dug
        /// for, 0 before that counted), <paramref name="tallest"/> the tallest train the line is for now. A tunnel
        /// keeps its bore: the wire hangs where that train needs it wherever the bore, dug for <paramref name="bore"/>,
        /// has the room for it under the design fitted. One that has not keeps the wire where it hung, and
        /// <paramref name="tooLow"/> says so for the tunnel's card (<see cref="WireTooLow"/>).
        /// </summary>
        public static float Hung(TunnelOverhead fitted, TunnelOverhead bore, in OverheadLine dug, float tallest, out bool tooLow, TunnelRules rules = null)
        {
            rules ??= TunnelRules.Current;
            tooLow = false;
            float kept = WireHeight(dug, rules);
            if (!dug.Wired || dug.Street || tallest <= dug.Tallest) return kept;
            OverheadLine now = dug;
            now.Tallest = tallest;
            float wanted = WireHeight(now, rules);
            if (wanted <= kept + Same) return kept;
            if (wanted + Room(Drawn(fitted, dug, rules), dug.Volts, rules) <= ClearHeight(bore, dug, rules) + Same) return wanted;
            tooLow = true;
            return kept;
        }

        /// <summary>Metres a design needs from the contact wire to the roof, at a voltage.</summary>
        public static float Room(TunnelOverhead design, int volts, TunnelRules rules = null)
        {
            TunnelOverheadRules o = (rules ?? TunnelRules.Current).Overhead;
            switch (design)
            {
                case TunnelOverhead.ConductorRail: return o.RailRoom(volts);
                case TunnelOverhead.Catenary: return o.CatenaryHeight + o.CatenaryClearance(volts);
                case TunnelOverhead.SingleWire: return o.WireRoom;
                default: return 0f;
            }
        }

        /// <summary>Metres from the contact wire up to the top of what holds it: the bar, the carrying wire at a support, nothing over a single wire.</summary>
        public static float Rise(TunnelOverhead design, TunnelRules rules = null)
        {
            TunnelOverheadRules o = (rules ?? TunnelRules.Current).Overhead;
            return design == TunnelOverhead.ConductorRail ? o.RailBarHeight : design == TunnelOverhead.Catenary ? o.CatenaryHeight : 0f;
        }

        /// <summary>Metres a railway's design needs above the rails: its contact wire in the tunnel and the design's room over it.</summary>
        public static float Need(TunnelOverhead design, in OverheadLine line, TunnelRules rules = null) =>
            design == TunnelOverhead.Unchosen || !line.Wired ? line.Clearance : WireHeight(line, rules) + Room(design, line.Volts, rules);

        /// <summary>
        /// How high above the rails a railway's bore is clear when dug for a design. Without wires, what its trains
        /// need. Without a choice (an older save's tunnel), as tunnels were dug before: the open line's height less
        /// the rules' reduction. For a design, that or what the design needs, whichever is taller: with the rules'
        /// own figures a conductor rail and a single wire fit the bore as it was, and tunnel catenary makes it taller.
        /// </summary>
        public static float ClearHeight(TunnelOverhead bore, in OverheadLine line, TunnelRules rules = null)
        {
            if (!line.Wired) return line.Clearance;
            rules ??= TunnelRules.Current;
            float before = Math.Max(line.Clearance, line.OverheadClearance - rules.OverheadReductionInTunnel);
            if (bore == TunnelOverhead.Unchosen) return before;
            float need = Need(bore, line, rules);
            return need > before + Same ? need : before;
        }

        /// <summary>Whether a railway's bore dug for one design is tall enough for another.</summary>
        public static bool Fits(TunnelOverhead design, TunnelOverhead bore, in OverheadLine line, TunnelRules rules = null) =>
            design == TunnelOverhead.Unchosen || line.Street || Need(design, line, rules) <= ClearHeight(bore, line, rules) + Same;

        /// <summary>Metres between a design's supports along the track, for a line signed at a speed.</summary>
        public static float Spacing(TunnelOverhead design, float kmh, TunnelRules rules = null)
        {
            TunnelOverheadRules o = (rules ?? TunnelRules.Current).Overhead;
            float metres = design switch
            {
                TunnelOverhead.Catenary => o.CatenarySpacing,
                TunnelOverhead.SingleWire => o.WireSpacing,
                _ => o.RailFastFromKmh > 0f && kmh > o.RailFastFromKmh + 0.5f ? o.RailSpacingFast : o.RailSpacing,
            };
            return Math.Max(2f, metres);
        }

        /// <summary>The fastest trains run under a design, km/h; 0 for no limit.</summary>
        public static float SpeedLimitKmh(TunnelOverhead design, TunnelRules rules = null)
        {
            TunnelOverheadRules o = (rules ?? TunnelRules.Current).Overhead;
            return design switch
            {
                TunnelOverhead.ConductorRail => o.RailSpeedLimitKmh,
                TunnelOverhead.Catenary => o.CatenarySpeedLimitKmh,
                TunnelOverhead.SingleWire => o.WireSpeedLimitKmh,
                _ => 0f,
            };
        }

        /// <summary>What a design holds a line's trains to, km/h; 0 where the line is no faster than the design allows, or it allows any speed.</summary>
        public static float Slows(TunnelOverhead design, float lineKmh, TunnelRules rules = null)
        {
            float limit = SpeedLimitKmh(design, rules);
            return limit > 0f && lineKmh > limit + 0.5f ? limit : 0f;
        }

        /// <summary>
        /// What fitting a standing tunnel with a design does to each of its wired segments, and what it costs
        /// (<see cref="TunnelOverhead.Unchosen"/>: what the game picks for each segment's own line). One tunnel can
        /// hold several lines joined below ground, each with its own bore, so each segment is judged by itself: one
        /// whose line cannot have the design, whose bore is too low for it, or that is one piece with its approaches
        /// (an older save's) stays as it is, and the others change. <paramref name="to"/> gets the design each
        /// segment has afterwards, in the order given. Keeping what an older save's segment is drawn with costs
        /// nothing and takes no works: it only records the choice. Returns why nothing changes, in English for the UI
        /// to translate, or null: the reason that keeps a segment back only when no segment has or takes the design.
        /// </summary>
        public static string Refit(IReadOnlyList<OverheadPart> parts, TunnelOverhead design, List<TunnelOverhead> to, out long cents, out double metres,
            TunnelRules rules = null)
        {
            cents = 0;
            metres = 0.0;
            to?.Clear();
            if (parts == null || parts.Count == 0) return NoWires;
            rules ??= TunnelRules.Current;
            bool changes = false, has = false;
            string why = null;
            foreach (OverheadPart part in parts)
            {
                TunnelOverhead asked = design == TunnelOverhead.Unchosen ? Pick(part.Line, rules) : design;
                string no = Problem(asked, part.Line, rules);
                if (no == null && asked != part.Fitted)
                {
                    if (part.OnePiece) no = OnePiece;
                    else if (!Fits(asked, part.Bore, part.Line, rules)) no = TooLow;
                }

                if (no != null)
                {
                    why ??= no;
                    to?.Add(part.Fitted);
                    continue;
                }

                to?.Add(asked);
                if (asked == part.Fitted)
                {
                    has = true;
                    continue;
                }

                changes = true;
                // What an older save's segment is drawn with is there already.
                if (part.Fitted == TunnelOverhead.Unchosen && Drawn(part.Fitted, part.Line, rules) == asked) continue;
                cents += RefitCents(asked, part.Metres * Math.Max(1, part.Tracks), rules);
                metres += part.Metres;
            }

            if (changes) return null;
            cents = 0;
            metres = 0.0;
            return has || why == null ? Already : why;
        }

        /// <summary>
        /// How high a contact wire fixed to a tunnel's roof runs at a place: the height (y) of the wire, drawn
        /// straight from support to support through <paramref name="wire"/>, at its point nearest
        /// <paramref name="at"/> as seen from above. What hangs in the wire (a section insulator, a crossing piece)
        /// is put there. NaN without a wire.
        /// </summary>
        public static float HeightOnWire(IReadOnlyList<System.Numerics.Vector3> wire, System.Numerics.Vector3 at)
        {
            if (wire == null || wire.Count == 0) return float.NaN;
            float best = float.PositiveInfinity, height = wire[0].Y;
            for (int i = 0; i < wire.Count; i++)
            {
                System.Numerics.Vector3 a = wire[i], b = wire[Math.Min(i + 1, wire.Count - 1)];
                float dx = b.X - a.X, dz = b.Z - a.Z, span = dx * dx + dz * dz;
                float f = span > 1e-6f ? Math.Max(0f, Math.Min(1f, ((at.X - a.X) * dx + (at.Z - a.Z) * dz) / span)) : 0f;
                float px = a.X + dx * f - at.X, pz = a.Z + dz * f - at.Z, apart = px * px + pz * pz;
                if (apart >= best) continue;
                best = apart;
                height = a.Y + (b.Y - a.Y) * f;
            }

            return height;
        }

        /// <summary>What fitting a standing tunnel with a design costs for a metre of track, cents (an estimate).</summary>
        public static long PricePerMetreCents(TunnelOverhead design, TunnelRules rules = null)
        {
            TunnelOverheadRules o = (rules ?? TunnelRules.Current).Overhead;
            double euros = design switch
            {
                TunnelOverhead.ConductorRail => o.RailPrice,
                TunnelOverhead.Catenary => o.CatenaryPrice,
                TunnelOverhead.SingleWire => o.WirePrice,
                _ => 0.0,
            };
            return (long)Math.Round(euros * 100.0);
        }

        /// <summary>What fitting metres of track in a standing tunnel with a design costs, cents.</summary>
        public static long RefitCents(TunnelOverhead design, double trackMetres, TunnelRules rules = null) =>
            (long)Math.Round(Math.Max(0.0, trackMetres) * PricePerMetreCents(design, rules));

        /// <summary>Days the tunnel is closed for it: the longest track at the rules' pace, a day at least; 0 when the rules have it done at once.</summary>
        public static int RefitDays(double tunnelMetres, TunnelRules rules = null)
        {
            double pace = (rules ?? TunnelRules.Current).Overhead.MetresPerDay;
            return pace <= 0.0 || tunnelMetres <= 0.0 ? 0 : Math.Max(1, (int)Math.Ceiling(tunnelMetres / pace - 1e-6));
        }

        /// <summary>
        /// Where the supports of a line stand once its tunnels are counted (#1757): those the open line would have,
        /// without any in a tunnel or within <paramref name="transition"/> of a mouth; one that far before each mouth,
        /// one at the mouth, and inside evenly at the tunnel's own spacing. <paramref name="tunnels"/> in metres along
        /// the line, in order and apart. An open line keeps its two ends.
        /// </summary>
        public static List<float> Stations(IReadOnlyList<float> stations, IReadOnlyList<(float from, float to, float spacing)> tunnels, float length, bool closed, float transition)
        {
            var result = new List<float>(stations);
            if (tunnels == null || tunnels.Count == 0 || !(length > 0f)) return result;
            const float Least = 5f;
            var keep = new List<float>();
            var added = new List<float>();
            foreach ((float from, float to, float spacing) in tunnels)
            {
                float a = Math.Max(0f, from), b = Math.Min(length, to);
                if (!(b > a)) continue;
                int spans = Math.Max(1, (int)Math.Round((b - a) / Math.Max(2f, spacing)));
                for (int i = 0; i <= spans; i++) added.Add(a + (b - a) * i / spans);
                if (transition > 0f)
                {
                    if (a - transition > Least) added.Add(a - transition);
                    if (b + transition < length - Least) added.Add(b + transition);
                }
            }

            foreach (float s in result)
            {
                bool end = !closed && (s <= 0f || s >= length);
                bool near = false;
                foreach ((float from, float to, float _) in tunnels)
                {
                    if (s > from - transition - Least && s < to + transition + Least)
                    {
                        near = true;
                        break;
                    }
                }

                if (end || !near) keep.Add(s);
            }

            keep.AddRange(added);
            keep.Sort();
            result.Clear();
            foreach (float s in keep)
            {
                if (closed && s >= length - 0.5f && result.Count > 0 && result[0] <= 0.5f) continue;   // a loop's last is its first
                if (result.Count > 0 && s - result[result.Count - 1] < 0.5f) continue;
                result.Add(s);
            }

            return result;
        }

        /// <summary>The name of a design, in English (translated when shown).</summary>
        public static string Name(TunnelOverhead design) => design switch
        {
            // TRANSLATORS: How the overhead line is fixed in a railway tunnel: a rigid metal bar under the roof that holds the contact wire. Short text: keep the translation short too
            TunnelOverhead.ConductorRail => Translations.Mark("Overhead conductor rail"),
            // TRANSLATORS: How the overhead line is fixed in a railway tunnel: a low version of the open line's wires, a carrying wire close above the contact wire. Short text: keep the translation short too
            TunnelOverhead.Catenary => Translations.Mark("Tunnel catenary"),
            // TRANSLATORS: How the overhead line is fixed in a tunnel: one wire hanging from the roof, as for trams and trolleybuses. Short text: keep the translation short too
            TunnelOverhead.SingleWire => Translations.Mark("Single wire on hangers"),
            // TRANSLATORS: How the overhead line is fixed in a tunnel is left to the game. Short text: keep the translation short too
            _ => Translations.Mark("Overhead line as the rules suggest"),
        };

        /// <summary>Said when a standing tunnel has no line with overhead wires.</summary>
        // TRANSLATORS: Why a tunnel's overhead line cannot be chosen: the railway or street has no wires above it
        public static readonly string NoWires = Translations.Mark("This line has no overhead wires.");

        /// <summary>Said when a standing tunnel's overhead line is fixed as asked already.</summary>
        // TRANSLATORS: Why a tunnel's overhead line cannot be changed: it is fixed that way already
        public static readonly string Already = Translations.Mark("The tunnel is like that already.");

        /// <summary>Said of an older save's tunnel, whose bores cannot be told from its approaches.</summary>
        // TRANSLATORS: Why a tunnel's overhead line cannot be changed: it comes from an old saved city, where a tunnel and the roads leading to it were one piece
        public static readonly string OnePiece = Translations.Mark("This old tunnel is one piece with its approaches: build it again for that.");

        /// <summary>Said when a standing tunnel's bore is too low for a design.</summary>
        // TRANSLATORS: Why a tunnel's overhead line cannot be changed: the design needs more height than the tunnel was dug with
        public static readonly string TooLow = Translations.Mark("The bore is too low for that. Build the tunnel again for it.");

        /// <summary>Said on a standing tunnel's card when its bore keeps the contact wire lower than the line's tallest trains need (<see cref="Hung"/>).</summary>
        // TRANSLATORS: A warning on a railway tunnel's card. {0} is how high the contact wire (the wire electric trains take power from) hangs above the rails; {1} the height of the tallest trains of this line (heights with their units)
        public static readonly string WireTooLow = Translations.Mark("The contact wire hangs at {0}: too low for this line's tallest trains ({1}). The tunnel stays as it was dug.");

        /// <summary>Said in the tool when the line is faster than its tunnel's overhead line allows.</summary>
        // TRANSLATORS: A warning about a railway tunnel. {0} is the kind of overhead line (for example "Overhead conductor rail"), {1} a speed with its unit
        public static readonly string SlowsText = Translations.Mark("{0}: trains run at most {1} inside.");
    }
}
