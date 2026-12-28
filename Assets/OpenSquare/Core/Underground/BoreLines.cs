using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// A utility line a tunnel can carry through its bores (#1745), each chosen on its own: the lines a road
    /// has under it, a 60 kV cable and a transmission cable. Sent in commands and kept in the road tool's
    /// settings: append only.
    /// </summary>
    public enum BoreLine : byte
    {
        Water,
        Sewer,
        StormDrain,
        LowVoltage,
        MediumVoltage,
        /// <summary>A 60 kV distribution cable.</summary>
        HighVoltage,
        /// <summary>A cable of the national grid (220 kV): a power link through a hill or under the sea.</summary>
        Transmission,
        Gas,
        Heating,
        Fibre,
        Telephone,
        CableTv,
        /// <summary>
        /// The cable of a direct-current link (±320 kV, both poles in one shield, #1756): beside the trains in a railway's
        /// bore, one link a bore.
        /// </summary>
        DirectCurrent,
        /// <summary>The cable of a second such link in the same tunnel: in the other bore, or in a service bore.</summary>
        SecondDirectCurrent,
    }

    /// <summary>Some of the lines a tunnel can carry: one bit for each <see cref="BoreLine"/>.</summary>
    [Flags]
    public enum BoreLineSet : ushort
    {
        None = 0,
        Water = 1 << (int)BoreLine.Water,
        Sewer = 1 << (int)BoreLine.Sewer,
        StormDrain = 1 << (int)BoreLine.StormDrain,
        LowVoltage = 1 << (int)BoreLine.LowVoltage,
        MediumVoltage = 1 << (int)BoreLine.MediumVoltage,
        HighVoltage = 1 << (int)BoreLine.HighVoltage,
        Transmission = 1 << (int)BoreLine.Transmission,
        Gas = 1 << (int)BoreLine.Gas,
        Heating = 1 << (int)BoreLine.Heating,
        Fibre = 1 << (int)BoreLine.Fibre,
        Telephone = 1 << (int)BoreLine.Telephone,
        CableTv = 1 << (int)BoreLine.CableTv,
        DirectCurrent = 1 << (int)BoreLine.DirectCurrent,
        SecondDirectCurrent = 1 << (int)BoreLine.SecondDirectCurrent,
    }

    /// <summary>What a line may lie beside in a bore.</summary>
    public enum BoreLineApart : byte
    {
        /// <summary>Beside any traffic.</summary>
        No,
        /// <summary>Not beside a railway's track: in a railway tunnel it needs a service bore or a gallery.</summary>
        FromTrains,
        /// <summary>Not beside traffic of any kind: it needs a service bore, a gallery, or the trench under a road tunnel's sidewalk.</summary>
        FromTraffic,
        /// <summary>
        /// Not beside a road's traffic or people on foot, as <see cref="FromTraffic"/>; beside a railway's track it may lie,
        /// in its own shield on the wall (#1756).
        /// </summary>
        FromRoad,
    }

    /// <summary>The tunnel a set of lines is to lie in: what runs in it, its bores and its sidewalks.</summary>
    public struct BoreLineSite
    {
        public TunnelUse Use;
        public TunnelSection Bores;

        /// <summary>
        /// Metres of raised sidewalk on each side of a road tunnel dug wider for its road's sidewalks (#1744); 0 on a
        /// side without one, and in a tunnel that has none: built without, a road that has none, any other use.
        /// </summary>
        public float SidewalkLeft, SidewalkRight;
    }

    /// <summary>The room a tunnel has for lines, in metres across: beside the traffic, and in a space apart from it.</summary>
    public struct BoreLineRoom
    {
        /// <summary>Cable troughs under the walkways of every bore, and the invert under their decks or track beds.</summary>
        public float Cables, Pipes;

        /// <summary>The same in the service bore, or in the gallery between a box's two cells; 0 without one.</summary>
        public float ApartCables, ApartPipes;

        /// <summary>The tunnel has a space apart from the traffic.</summary>
        public bool Apart;

        /// <summary>
        /// The filled trench under the left and under the right sidewalk of a road tunnel, below the level of its
        /// traffic: for the lines that may not lie beside it. 0 without a sidewalk on that side.
        /// </summary>
        public float UnderLeft, UnderRight;

        /// <summary>The tunnel has a trench under a sidewalk.</summary>
        public readonly bool Under => UnderLeft > 0f || UnderRight > 0f;
    }

    /// <summary>Where the lines of a tunnel lie that are not in its bores beside the traffic (<see cref="BoreLines.Places"/>).</summary>
    public struct BoreLinePlaces
    {
        /// <summary>In the service bore, or in the gallery between a box's two cells.</summary>
        public BoreLineSet Apart;

        /// <summary>In the trench under the left and under the right sidewalk of a road tunnel.</summary>
        public BoreLineSet UnderLeft, UnderRight;

        /// <summary>Under either sidewalk.</summary>
        public readonly BoreLineSet Under => UnderLeft | UnderRight;
    }

    /// <summary>How the works go that lay a line through a standing tunnel, or take it out (<see cref="BoreLines.Works"/>).</summary>
    public enum BoreLineWorks : byte
    {
        /// <summary>Beside the traffic, or under a sidewalk: the tunnel is closed for the days, half at a time where it can be.</summary>
        Closed,

        /// <summary>In the service bore or a box's gallery, apart from the traffic: the works take their days and close nothing.</summary>
        Apart,

        /// <summary>
        /// Beside the traffic or under a sidewalk of a tunnel with twin bores or a service bore: night works. The
        /// tunnel stays open by day and is closed in the hours of the night only, one bore at a time where it can
        /// be, and the works take several times as long.
        /// </summary>
        Night,
    }

    /// <summary>
    /// The numbers behind the lines a tunnel carries (#1745), a ruleset's <c>tunnels.lines</c> table by the keys in
    /// <see cref="Keys"/>: the room of a bore, what each line takes of it, what each may lie beside, what changing a
    /// standing tunnel costs against laying the line when it is built, how many days its works take and when they
    /// are night works, and what a line under a sidewalk costs and risks. All estimates: troughs under a 1 m walkway hold about 0.7 m of cables beside the tunnel's own; pipes take
    /// their diameter and working room.
    /// </summary>
    public sealed class BoreLineRules
    {
        static readonly string[] s_General =
        {
            "cable_room", "cable_room_foot", "pipe_room_share", "service_cable_room", "service_pipe_room", "gallery_cable_room", "gallery_pipe_room",
            "later_premium", "removal_share",
            "sidewalk_trench_share", "sidewalk_gas_factor", "sidewalk_gas_risk",
            "cable_metres_per_day", "pipe_metres_per_day", "removal_days_share",
            "night_works_factor", "night_works_from", "night_works_to",
            "join_reach",
        };

        /// <summary>The keys of the table: the general ones, then each line's <c>_width</c> and <c>_apart</c>.</summary>
        public static readonly string[] Keys = AllKeys();

        static string[] AllKeys()
        {
            // In the order of the enum, which is how Width and Apart find them.
            var keys = new List<string>(s_General);
            for (int i = 0; i < BoreLines.All.Length; i++)
            {
                if (Of((BoreLine)i) != (BoreLine)i) continue;
                keys.Add(BoreLines.Key((BoreLine)i) + "_width");
                keys.Add(BoreLines.Key((BoreLine)i) + "_apart");
            }

            return keys.ToArray();
        }

        /// <summary>The line whose numbers a line has: a second direct-current cable is as wide as the first and lies by the same rule.</summary>
        static BoreLine Of(BoreLine line) => line == BoreLine.SecondDirectCurrent ? BoreLine.DirectCurrent : line;

        readonly double[] m_Values = Defaults();

        static double[] Defaults()
        {
            var values = new double[Keys.Length];
            double[] general =
            {
                1.4,    // metres of cable trough in a bore: two walkways, 0.7 m of each beside the tunnel's own cables
                0.6,    // the same in a foot or cycle tunnel: ducts under the paving along one wall
                0.3,    // pipes: this share of a bore's inside width, in the invert under the deck or the track bed
                1.0, 1.2,   // a service bore: metres of cables and of pipes beside its own road
                0.6, 0.5,   // the gallery between a box's two cells (1.5 m wide)
                0.5,    // laying a line in a standing tunnel, at night beside the traffic: this much more than when it is built
                0.2,    // taking one out: this share of what laying it costs
                0.6,    // the trench under a road tunnel's sidewalk: this share of the sidewalk's width, the rest its kerb, drain and the wall's footing
                1.5,    // a gas main laid there costs this many times its price in a service bore: a filled trench with leak detection
                0.1,    // and while it lies there a lorry's fire becomes a major one this much more often (0.1: a tenth more)
                200.0,  // metres of standing tunnel a day a cable is laid through: troughs opened, the cable pulled and jointed; 0: at once
                60.0,   // the same for a pipe: lengths carried in, laid in the invert, welded and tested
                0.33,   // taking a line out takes this share of the days laying it does
                3.0,    // night works take this many times the days: a few hours' work a night between closing the bore and clearing it; 0: no night works
                22.0,   // the hour of the day night works close the tunnel from, and
                5.0,    // the hour they open it again: the usual window of night closures of road tunnels
                60.0,   // a funicular's or a monorail's tunnel: metres from its ends within which its lines join the network's (an estimate: its cutting and a street beside it)
            };
            Array.Copy(general, values, general.Length);
            foreach (BoreLine line in BoreLines.All)
            {
                if (Of(line) != line) continue;
                int i = s_General.Length + 2 * (int)line;
                values[i] = line switch
                {
                    BoreLine.Water => 0.4,          // a 150 mm main and room to work on it
                    BoreLine.Sewer => 0.6,          // 300 mm
                    BoreLine.StormDrain => 0.7,     // 400 mm
                    BoreLine.LowVoltage => 0.15,
                    BoreLine.MediumVoltage => 0.25, // three cores in trefoil
                    BoreLine.HighVoltage => 0.45,
                    BoreLine.Transmission => 0.9,   // three cables laid flat, apart from one another for their heat
                    BoreLine.DirectCurrent => 0.5,  // two cables, one for each pole, in their shield
                    BoreLine.Gas => 0.4,            // 110 mm
                    BoreLine.Heating => 1.0,        // flow and return, each 200 mm in its insulation
                    _ => 0.1,                       // a duct of fibre, telephone or television cable
                };
                values[i + 1] = line switch
                {
                    // A gas main is kept out of a bore with traffic, as most tunnel rules do; so is a cable of the national grid
                    // (heat, and what a fault lets loose). A 60 kV cable beside a track disturbs its signalling.
                    BoreLine.Gas or BoreLine.Transmission => (double)BoreLineApart.FromTraffic,
                    BoreLine.HighVoltage => (double)BoreLineApart.FromTrains,
                    // Direct current induces nothing in the track, and a link of two such cables lies in a real railway tunnel, shielded.
                    BoreLine.DirectCurrent => (double)BoreLineApart.FromRoad,
                    _ => (double)BoreLineApart.No,
                };
            }

            return values;
        }

        public static int IndexOf(string key) => Array.IndexOf(Keys, key);

        /// <summary>Sets a number by its ruleset key; false when there is no such key, or the number is not one it can be.</summary>
        public bool Set(string key, double value)
        {
            int i = IndexOf(key);
            if (i < 0 || double.IsNaN(value) || double.IsInfinity(value) || value < 0.0) return false;
            if (key.EndsWith("_apart", StringComparison.Ordinal) && value != 0.0 && value != 1.0 && value != 2.0 && value != 3.0) return false;
            if ((key == "night_works_from" || key == "night_works_to") && value > 24.0) return false;
            m_Values[i] = value;
            return true;
        }

        public double Get(string key) => m_Values[IndexOf(key)];

        public float CableRoom => (float)m_Values[0];
        public float CableRoomFoot => (float)m_Values[1];
        public float PipeRoomShare => (float)m_Values[2];
        public float ServiceCableRoom => (float)m_Values[3];
        public float ServicePipeRoom => (float)m_Values[4];
        public float GalleryCableRoom => (float)m_Values[5];
        public float GalleryPipeRoom => (float)m_Values[6];
        public double LaterPremium => m_Values[7];
        public double RemovalShare => m_Values[8];
        public float SidewalkTrenchShare => (float)m_Values[9];
        public double SidewalkGasFactor => m_Values[10];
        public double SidewalkGasRisk => m_Values[11];
        public double CableMetresPerDay => m_Values[12];
        public double PipeMetresPerDay => m_Values[13];
        public double RemovalDaysShare => m_Values[14];

        /// <summary>How many times the days night works take; 0 for none: every works that closes a tunnel closes it all day.</summary>
        public double NightWorksFactor => m_Values[15];

        /// <summary>The minute of the day night works close the tunnel from, and the minute they open it again (over midnight when that is earlier).</summary>
        public int NightWorksFromMinute => Minute(m_Values[16]);
        public int NightWorksToMinute => Minute(m_Values[17]);

        /// <summary>Whether the rules have night works at all: a factor, and hours that are not the whole day or none of it.</summary>
        public bool NightWorks => NightWorksFactor > 0.0 && NightWorksFromMinute != NightWorksToMinute;

        /// <summary>
        /// How far from an end of a funicular's or a monorail's tunnel its lines join the nearest of their kind, metres
        /// (#1763): the line has no streets with pipes under them at its ends, as a road's tunnel does.
        /// </summary>
        public float JoinReach => (float)m_Values[18];

        static int Minute(double hour) => (int)Math.Round(hour * 60.0) % (24 * 60);

        /// <summary>Metres of trough or invert the line takes.</summary>
        public float Width(BoreLine line) => (float)m_Values[s_General.Length + 2 * (int)Of(line)];

        /// <summary>What the line may lie beside.</summary>
        public BoreLineApart Apart(BoreLine line) => (BoreLineApart)(int)m_Values[s_General.Length + 2 * (int)Of(line) + 1];

        public BoreLineRules Clone()
        {
            var copy = new BoreLineRules();
            Array.Copy(m_Values, copy.m_Values, m_Values.Length);
            return copy;
        }
    }

    /// <summary>
    /// The lines a tunnel carries (#1745, docs/TUNNELS.md "Services"): which there are, the utility module each one is
    /// in the cross-section of the road or track, the room a tunnel's bores have for them, what may share a bore, and
    /// prices. The lines themselves are the way's utility modules, so they join their networks at its ends like any
    /// road's and are saved with it.
    /// </summary>
    public static class BoreLines
    {
        /// <summary>Every line, in the order they are shown: pipes, then cables by voltage, then telecommunications.</summary>
        public static readonly BoreLine[] All =
        {
            BoreLine.Water, BoreLine.Sewer, BoreLine.StormDrain, BoreLine.Gas, BoreLine.Heating,
            BoreLine.LowVoltage, BoreLine.MediumVoltage, BoreLine.HighVoltage, BoreLine.Transmission,
            BoreLine.DirectCurrent, BoreLine.SecondDirectCurrent,
            BoreLine.Fibre, BoreLine.Telephone, BoreLine.CableTv,
        };

        /// <summary>Power ratings (units of 100 V) from which a cable is high voltage, and the 60 kV cable's own.</summary>
        public const ushort HighVoltageFrom = 600, HighVoltage = 600;

        static BoreLineSet Bit(BoreLine line) => (BoreLineSet)(1 << (int)line);

        public static bool Has(this BoreLineSet set, BoreLine line) => (set & Bit(line)) != 0;

        /// <summary>The set with the line in it, or out of it.</summary>
        public static BoreLineSet With(this BoreLineSet set, BoreLine line, bool on = true) => on ? set | Bit(line) : set & ~Bit(line);

        /// <summary>
        /// The set with a line chosen for a tunnel to be built, or no longer: a second direct-current cable goes with the
        /// first when that one is no longer wanted, since it never lies alone.
        /// </summary>
        public static BoreLineSet Chosen(this BoreLineSet set, BoreLine line, bool on) =>
            line == BoreLine.DirectCurrent && !on ? set.With(line, false).With(BoreLine.SecondDirectCurrent, false) : set.With(line, on);

        /// <summary>A pipe (laid in the invert), not a cable (laid in a trough).</summary>
        public static bool IsPipe(BoreLine line) =>
            line == BoreLine.Water || line == BoreLine.Sewer || line == BoreLine.StormDrain || line == BoreLine.Gas || line == BoreLine.Heating;

        /// <summary>The road supplement that is the same line under a road; none for the cables a road never has.</summary>
        static RoadSupplement? Supplement(BoreLine line) => line switch
        {
            BoreLine.Water => RoadSupplement.WaterMain,
            BoreLine.Sewer => RoadSupplement.Sewer,
            BoreLine.StormDrain => RoadSupplement.StormDrain,
            BoreLine.LowVoltage => RoadSupplement.LowVoltage,
            BoreLine.MediumVoltage => RoadSupplement.MediumVoltage,
            BoreLine.Gas => RoadSupplement.GasMain,
            BoreLine.Heating => RoadSupplement.DistrictHeating,
            BoreLine.Fibre => RoadSupplement.Fibre,
            BoreLine.Telephone => RoadSupplement.Telephone,
            BoreLine.CableTv => RoadSupplement.CableTv,
            _ => null,
        };

        /// <summary>The line's utility and its usual size, as <see cref="UndergroundModule.Rating"/>.</summary>
        public static (UtilityKind kind, ushort rating) Module(BoreLine line) => line switch
        {
            BoreLine.HighVoltage => (UtilityKind.Power, HighVoltage),
            BoreLine.Transmission => (UtilityKind.Power, Utilities.Transmission.Kv220),
            BoreLine.DirectCurrent or BoreLine.SecondDirectCurrent => (UtilityKind.Power, Utilities.Transmission.Dc320),
            _ => RoadSupplements.Module(Supplement(line).Value),
        };

        /// <summary>A cable of a direct-current link, the first or the second.</summary>
        public static bool IsDirectCurrent(BoreLine line) => line == BoreLine.DirectCurrent || line == BoreLine.SecondDirectCurrent;

        /// <summary>
        /// The line a utility module is, or null for one no tunnel line stands for. A direct-current cable is
        /// <see cref="BoreLine.DirectCurrent"/>, whichever of the two it is: <see cref="Of"/> counts them.
        /// </summary>
        public static BoreLine? LineOf(in UndergroundModule module) => module.Kind switch
        {
            UtilityKind.Water => BoreLine.Water,
            UtilityKind.Sewage => BoreLine.Sewer,
            UtilityKind.Storm => BoreLine.StormDrain,
            UtilityKind.Gas => BoreLine.Gas,
            UtilityKind.Heating => BoreLine.Heating,
            UtilityKind.Fibre => BoreLine.Fibre,
            UtilityKind.Copper => BoreLine.Telephone,
            UtilityKind.Coax => BoreLine.CableTv,
            UtilityKind.Power => module.Rating < 10 ? BoreLine.LowVoltage
                : module.Rating < HighVoltageFrom ? BoreLine.MediumVoltage
                : UtilityCatalog.IsDirectCurrent(module.Rating) ? BoreLine.DirectCurrent
                : module.Rating < Utilities.Transmission.TransmissionFrom ? BoreLine.HighVoltage : BoreLine.Transmission,
            _ => (BoreLine?)null,
        };

        /// <summary>Whether the utility catalogue has a pipe or cable for the line: one it has none for cannot be laid.</summary>
        public static bool Offered(BoreLine line)
        {
            (UtilityKind kind, ushort rating) = Module(line);
            return UtilityCatalog.ForModule(kind, rating) != null;
        }

        /// <summary>The lines a road or track has under it.</summary>
        public static BoreLineSet Of(CrossSection section)
        {
            BoreLineSet set = BoreLineSet.None;
            if (section == null) return set;
            foreach (UndergroundModule m in section.Modules)
            {
                if (LineOf(m) is BoreLine line) set |= Bit(set.Has(line) && line == BoreLine.DirectCurrent ? BoreLine.SecondDirectCurrent : line);
            }

            return set;
        }

        /// <summary>The lines of a set, in the order of <see cref="All"/>.</summary>
        public static IEnumerable<BoreLine> In(BoreLineSet set)
        {
            foreach (BoreLine line in All)
            {
                if (set.Has(line)) yield return line;
            }
        }

        /// <summary>
        /// The cross-section with the line laid, or taken out. One it has already stays as it is, whatever its size; a
        /// cable is laid beside the other voltages, half a metre further out, and the pipes go where a road's do.
        /// </summary>
        public static CrossSection With(CrossSection section, BoreLine line, bool on)
        {
            if (!on)
            {
                CrossSection without = section.Clone();
                if (!IsDirectCurrent(line)) without.Modules.RemoveAll(m => LineOf(m) == line);
                // The last one laid: the first is taken out only when it is alone (OrderRefusal).
                else if (Of(section).Has(line)) without.Modules.RemoveAt(without.Modules.FindLastIndex(m => LineOf(m) == BoreLine.DirectCurrent));
                return without;
            }

            if (Of(section).Has(line)) return section.Clone();
            (UtilityKind kind, ushort rating) = Module(line);
            if (kind != UtilityKind.Power || !section.Modules.Exists(m => m.Kind == UtilityKind.Power)) return section.WithModule(kind, true, rating);

            // Another voltage beside the cables there are: outwards from the outermost, or inwards where the edge is near.
            CrossSection copy = section.Clone();
            UndergroundModule first = copy.Modules.Find(m => m.Kind == UtilityKind.Power);
            float way = first.Offset >= 0f ? 0.5f : -0.5f, limit = Math.Max(0f, copy.HalfWidth - 0.2f), offset = first.Offset;
            for (int step = 1; step <= 16; step++)
            {
                // Out, then in, further each time, until it lies clear of the other cables.
                offset = Math.Clamp(first.Offset + way * ((step + 1) / 2) * (step % 2 == 1 ? 1f : -1f), -limit, limit);
                float at = offset;
                if (!copy.Modules.Exists(m => m.Kind == UtilityKind.Power && Math.Abs(m.Offset - at) < 0.1f)) break;
            }

            copy.Modules.Add(new UndergroundModule(kind, rating, offset, first.Depth));
            return copy;
        }

        /// <summary>The cross-section with every line of the set laid as well; nothing it has is taken out.</summary>
        public static CrossSection Apply(CrossSection section, BoreLineSet lines)
        {
            CrossSection s = section.Clone();
            foreach (BoreLine line in In(lines)) s = With(s, line, true);
            return s;
        }

        // ------------------------------------------------------------------ room and what may share a bore

        /// <summary>The room a tunnel has for lines.</summary>
        public static BoreLineRoom Room(in BoreLineSite site, BoreLineRules rules = null)
        {
            rules ??= TunnelRules.Current.Lines;
            TunnelSection s = site.Bores;
            int bores = Math.Max(1, s.Bores);
            var room = new BoreLineRoom
            {
                Cables = bores * (site.Use == TunnelUse.FootCycle ? rules.CableRoomFoot : rules.CableRoom),
                Pipes = bores * rules.PipeRoomShare * Math.Max(0f, s.InnerWidth),
            };
            bool gallery = s.Shape == TunnelShape.Box && s.Bores > 1;
            if (s.HasService || (gallery && s.ServiceCell > 0f))
            {
                (room.Apart, room.ApartCables, room.ApartPipes) = (true, rules.ServiceCableRoom, rules.ServicePipeRoom);
            }
            else if (gallery)
            {
                (room.Apart, room.ApartCables, room.ApartPipes) = (true, rules.GalleryCableRoom, rules.GalleryPipeRoom);
            }

            // A road tunnel dug wider for its sidewalks has a trench under each, below the level of the traffic.
            if (TunnelUses.IsRoad(site.Use))
            {
                room.UnderLeft = rules.SidewalkTrenchShare * Math.Max(0f, site.SidewalkLeft);
                room.UnderRight = rules.SidewalkTrenchShare * Math.Max(0f, site.SidewalkRight);
            }

            return room;
        }

        /// <summary>
        /// Where the lines a tunnel carries lie that may not lie beside its traffic: each in the service bore or the
        /// gallery while it has room, else in the trench under the left sidewalk, else under the right; the widest is
        /// placed first, so a narrow line does not take the only trench a wide one fits in. A line needs one trench
        /// for itself: it is not split between two. One that finds no place (a tunnel from before the rules, or from
        /// other rules) is in none of the sets: it lies in the bore, like every line that may lie beside the traffic.
        /// Worked out from what the tunnel carries, not kept: the same lines in the same tunnel lie the same way.
        /// </summary>
        public static BoreLinePlaces Places(BoreLineSet carried, in BoreLineSite site, BoreLineRules rules = null)
        {
            rules ??= TunnelRules.Current.Lines;
            var places = new BoreLinePlaces();
            if (carried == BoreLineSet.None) return places;
            BoreLineRoom room = Room(site, rules);
            if (!room.Apart && !room.Under) return places;

            // The lines that must lie apart, the widest first; those of one width in the order of All.
            var apart = new List<BoreLine>();
            foreach (BoreLine line in In(carried))
            {
                if (!MustBeApart(line, site, rules)) continue;
                int at = apart.Count;
                while (at > 0 && rules.Width(apart[at - 1]) < rules.Width(line)) at--;
                apart.Insert(at, line);
            }

            const float slack = 1e-3f;
            float cables = room.Apart ? room.ApartCables : 0f, pipes = room.Apart ? room.ApartPipes : 0f, left = room.UnderLeft, right = room.UnderRight;
            foreach (BoreLine line in apart)
            {
                float width = rules.Width(line);
                bool pipe = IsPipe(line);
                if (room.Apart && width <= (pipe ? pipes : cables) + slack)
                {
                    if (pipe) pipes = Math.Max(0f, pipes - width);
                    else cables = Math.Max(0f, cables - width);
                    places.Apart |= Bit(line);
                }
                else if (left > 0f && width <= left + slack)
                {
                    left = Math.Max(0f, left - width);
                    places.UnderLeft |= Bit(line);
                }
                else if (right > 0f && width <= right + slack)
                {
                    right = Math.Max(0f, right - width);
                    places.UnderRight |= Bit(line);
                }
            }

            return places;
        }

        /// <summary>The lines of a tunnel that lie in the trench under one of its sidewalks.</summary>
        public static BoreLineSet UnderSidewalk(BoreLineSet carried, in BoreLineSite site, BoreLineRules rules = null) => Places(carried, site, rules).Under;

        /// <summary>Whether the line must lie apart from what runs in a tunnel of this use.</summary>
        public static bool MustBeApart(BoreLine line, TunnelUse use, BoreLineRules rules = null)
        {
            rules ??= TunnelRules.Current.Lines;
            BoreLineApart apart = rules.Apart(line);
            return apart == BoreLineApart.FromTraffic || (apart == BoreLineApart.FromTrains && TunnelTraffic.Trains(use)) ||
                   (apart == BoreLineApart.FromRoad && !TunnelTraffic.Trains(use));
        }

        /// <summary>The same in a tunnel of so many bores: beside the trains a bore takes one direct-current link, so a second one needs a bore of its own.</summary>
        public static bool MustBeApart(BoreLine line, in BoreLineSite site, BoreLineRules rules = null) =>
            MustBeApart(line, site.Use, rules) || (line == BoreLine.SecondDirectCurrent && site.Bores.Bores < 2);

        /// <summary>
        /// Why a line is not laid, or not taken out, for the order the two direct-current cables go in, in English for the UI
        /// to translate, or null: the second is laid when the first lies there, and taken out before it.
        /// <paramref name="carried"/> are the lines that lie in the tunnel, <paramref name="pending"/> those being laid.
        /// </summary>
        public static string OrderRefusal(BoreLineSet carried, BoreLineSet pending, BoreLine line, bool on)
        {
            if (on && line == BoreLine.SecondDirectCurrent && !carried.Has(BoreLine.DirectCurrent)) return FirstLink;
            // TRANSLATORS: Why a tunnel's direct-current cable (HVDC) is not taken out: a second one lies there too. On the tunnel's card and in the console
            if (!on && line == BoreLine.DirectCurrent && (carried | pending).Has(BoreLine.SecondDirectCurrent)) return Translations.Mark("Take the second direct-current cable out first.");
            return null;
        }

        // TRANSLATORS: Why a tunnel is not given a second direct-current cable (HVDC): it has none yet, or the first is still being laid. On the tunnel's card and in the console
        static readonly string FirstLink = Translations.Mark("The tunnel's first direct-current cable must lie there before a second one.");

        /// <summary>
        /// Why a new tunnel cannot carry these lines, in English for the UI to translate, or null: a line that may not lie
        /// beside its traffic and has no space apart, or more cables or pipes than its bores have room for.
        /// </summary>
        public static string Refusal(BoreLineSet lines, in BoreLineSite site, BoreLineRules rules = null) => Refusal(lines, lines, BoreLineSet.None, site, rules);

        /// <summary>
        /// The same for one more line in a tunnel that stands: what it carries already is not judged, only counted.
        /// But what has its place apart from the traffic keeps one (<see cref="Places"/> lays the widest first, so a
        /// wide new line would take the service bore or the trench of a narrower one that lies there): the new line
        /// is refused when it leaves such a line no place, whatever the order the lines were laid in.
        /// </summary>
        public static string RefusalToAdd(BoreLineSet carried, BoreLine line, in BoreLineSite site, BoreLineRules rules = null)
        {
            if (carried.Has(line)) return null;
            rules ??= TunnelRules.Current.Lines;
            BoreLinePlaces before = Places(carried, site, rules);
            return Refusal(carried.With(line), BoreLineSet.None.With(line), before.Apart | before.Under, site, rules);
        }

        /// <summary>
        /// <paramref name="judged"/> are the lines asked for: each needs its place, and their kind (cables, pipes) its
        /// room. <paramref name="kept"/> are lines that lie apart from the traffic now and may not lose their place
        /// to them.
        /// </summary>
        static string Refusal(BoreLineSet lines, BoreLineSet judged, BoreLineSet kept, in BoreLineSite site, BoreLineRules rules)
        {
            rules ??= TunnelRules.Current.Lines;
            if (judged.Has(BoreLine.SecondDirectCurrent) && !lines.Has(BoreLine.DirectCurrent)) return FirstLink;
            BoreLineRoom room = Room(site, rules);
            BoreLinePlaces places = Places(lines, site, rules);
            BoreLineSet placed = places.Apart | places.Under;
            bool judgesCables = false, judgesPipes = false;
            foreach (BoreLine line in In(judged))
            {
                judgesCables |= !IsPipe(line);
                judgesPipes |= IsPipe(line);
            }

            float cables = 0f, pipes = 0f;
            bool cableWithoutPlace = false, pipeWithoutPlace = false;
            foreach (BoreLine line in In(lines))
            {
                if (judged.Has(line) && !placed.Has(line) && MustBeApart(line, site, rules))
                {
                    if (!room.Apart && !room.Under) return ApartText(line, rules.Apart(line), TunnelTraffic.Trains(site.Use));
                    cableWithoutPlace |= !IsPipe(line);
                    pipeWithoutPlace |= IsPipe(line);
                }
                else if (kept.Has(line) && !placed.Has(line))
                {
                    // Pushed out by what is asked for: there is no room for that, by its kind.
                    cableWithoutPlace |= judgesCables;
                    pipeWithoutPlace |= judgesPipes;
                }

                // Under a sidewalk a line takes none of the bores' room. One with no place apart that is not judged lies in the bore.
                if (places.Under.Has(line)) continue;
                if (IsPipe(line)) pipes += rules.Width(line);
                else cables += rules.Width(line);
            }

            if ((cableWithoutPlace || pipeWithoutPlace) && !room.Apart)
            {
                // TRANSLATORS: Why a road tunnel cannot carry a gas main or a cable of the national grid: such a line lies in a trench under a sidewalk, and the sidewalks are too narrow or the trenches full. Shown in the road tool's hint and on the tunnel's card
                return Translations.Mark("There is not enough room under the sidewalks for that. The tunnel needs wider sidewalks or a service bore.");
            }

            const float slack = 1e-3f;
            if (cableWithoutPlace || (judgesCables && cables > room.Cables + room.ApartCables + slack))
            {
                // TRANSLATORS: Why a tunnel cannot be built with, or be given, the utility lines chosen for it. Shown in the road tool's hint and on the tunnel's card
                return Translations.Mark("The tunnel has no room for all these cables. Leave some out, or build twin bores or a service bore.");
            }

            if (pipeWithoutPlace || (judgesPipes && pipes > room.Pipes + room.ApartPipes + slack))
            {
                // TRANSLATORS: Why a tunnel cannot be built with, or be given, the utility lines chosen for it. Shown in the road tool's hint and on the tunnel's card
                return Translations.Mark("The tunnel has no room for all these pipes. Leave some out, or build twin bores or a service bore.");
            }

            return null;
        }

        static string ApartText(BoreLine line, BoreLineApart apart, bool trains) => line switch
        {
            // TRANSLATORS: Why a tunnel cannot carry a gas main: three kinds of tunnel can. In a road tunnel with sidewalks it lies in a trench under a sidewalk. Shown in the road tool's hint and on the tunnel's card
            BoreLine.Gas => Translations.Mark("A gas main may not lie beside the traffic. It needs a service bore, a box with a gallery between its two cells, or a road tunnel with sidewalks."),
            // TRANSLATORS: Why a tunnel cannot carry a cable of the national grid: three kinds of tunnel can. In a road tunnel with sidewalks it lies in a trench under a sidewalk. The plain gallery of a box is too narrow for it; the service passage is a wider one, a form of tunnel the player chooses. Shown in the road tool's hint and on the tunnel's card
            BoreLine.Transmission => Translations.Mark("A transmission cable may not lie beside the traffic. It needs a service bore, a box with a service passage between its two cells, or a road tunnel with sidewalks."),
            // TRANSLATORS: Why a railway tunnel of one bore cannot carry a second direct-current cable (HVDC). Shown in the road tool's hint and on the tunnel's card
            BoreLine.SecondDirectCurrent when trains => Translations.Mark("A bore takes one direct-current link beside its trains. A second one needs twin bores or a service bore."),
            // TRANSLATORS: Why a road or foot tunnel cannot carry a direct-current cable (HVDC): a railway tunnel can, and three other kinds. In a road tunnel with sidewalks it lies in a trench under a sidewalk. Shown in the road tool's hint and on the tunnel's card
            BoreLine.DirectCurrent or BoreLine.SecondDirectCurrent => Translations.Mark("A direct-current cable may lie beside trains, but not beside other traffic. It needs a service bore, a box with a gallery between its two cells, or a road tunnel with sidewalks."),
            // TRANSLATORS: Why a railway tunnel cannot carry a 60 kV cable. Shown in the road tool's hint and on the tunnel's card
            BoreLine.HighVoltage => Translations.Mark("A high-voltage cable may not lie beside a railway's track. The tunnel needs a service bore, or a box with a gallery between its two cells."),
            _ => apart == BoreLineApart.FromTrains
                // TRANSLATORS: Why a railway tunnel cannot carry one of the utility lines chosen for it. Shown in the road tool's hint and on the tunnel's card
                ? Translations.Mark("One of these lines may not lie beside a railway's track. The tunnel needs a service bore, or a box with a gallery between its two cells.")
                // TRANSLATORS: Why a tunnel cannot carry one of the utility lines chosen for it: three kinds of tunnel can. In a road tunnel with sidewalks it lies in a trench under a sidewalk. Shown in the road tool's hint and on the tunnel's card
                : Translations.Mark("One of these lines may not lie beside the traffic. It needs a service bore, a box with a gallery between its two cells, or a road tunnel with sidewalks."),
        };

        /// <summary>
        /// Why the sidewalks of a tunnel cannot be taken out, in English for the UI to translate, or null:
        /// <paramref name="under"/> are the lines in the trenches under them (<see cref="UnderSidewalk"/>), which
        /// would then lie beside the traffic. The player takes those lines out first.
        /// </summary>
        public static string SidewalksNeeded(BoreLineSet under)
        {
            if (under == BoreLineSet.None) return null;
            // TRANSLATORS: Why a road tunnel's sidewalks cannot be taken out. The gas main lies in a trench under a sidewalk. On the tunnel's card and in the console
            if (under == BoreLineSet.Gas) return Translations.Mark("A gas main lies under the sidewalks. Take it out of the tunnel first.");
            // TRANSLATORS: Why a road tunnel's sidewalks cannot be taken out. The cable of the national grid lies in a trench under a sidewalk. On the tunnel's card and in the console
            if (under == BoreLineSet.Transmission) return Translations.Mark("A transmission cable lies under the sidewalks. Take it out of the tunnel first.");
            // TRANSLATORS: Why a road tunnel's sidewalks cannot be taken out. Utility lines (a gas main and a cable of the national grid) lie in trenches under them. On the tunnel's card and in the console
            return Translations.Mark("Utility lines lie under the sidewalks. Take them out of the tunnel first.");
        }

        /// <summary>
        /// What to tell the player about a line that lies, or would lie, in the trench under a sidewalk, in English for
        /// the UI to translate: where it is, and for a gas main what that costs and risks.
        /// </summary>
        public static string UnderSidewalkNote(BoreLine line) => line == BoreLine.Gas
            // TRANSLATORS: On a tunnel's card and in the console, after the name and price of a gas main that lies, or would lie, in a trench under a sidewalk of a road tunnel
            ? Translations.Mark("It lies under the sidewalk. That costs more, and a lorry fire in the tunnel becomes a major fire a little more often.")
            // TRANSLATORS: On a tunnel's card and in the console, after the name and price of a utility line that lies, or would lie, in a trench under a sidewalk of a road tunnel
            : Translations.Mark("It lies under the sidewalk.");

        /// <summary>
        /// Whether laying a line through a tunnel, or taking it out, is the state's own work, which the state pays for
        /// and the tunnel's owner does not: a line the state builds (a transmission cable where the ruleset gives that
        /// layer to the state), asked of the state, outside the scenario editor (<see cref="Transmission.IsStateWork(UtilityRules, bool, bool, LineType)"/>).
        /// The price shown for it is 0, and <see cref="StatePaysNote"/> says why.
        /// </summary>
        public static bool StatePays(BoreLine line, bool asState, bool editor, UtilityRules rules = null)
        {
            (UtilityKind kind, ushort rating) = Module(line);
            return Transmission.IsStateWork(rules ?? UtilityRules.Current, asState, editor, UtilityCatalog.ForModule(kind, rating));
        }

        // TRANSLATORS: On a tunnel's card and in the console, after the price of laying a utility line through a tunnel or taking it out, when that price is 0 because the line is the state's own work (a transmission cable): the state pays, not the city
        public static readonly string StatePaysNote = Translations.Mark("The state pays for it.");

        /// <summary>
        /// How many times as often a lorry's fire in a road tunnel becomes a major one for the lines it carries: a
        /// little more while a gas main lies under a sidewalk (<see cref="BoreLineRules.SidewalkGasRisk"/>), else 1.
        /// </summary>
        public static double MajorFireFactor(BoreLineSet carried, in BoreLineSite site, BoreLineRules rules = null)
        {
            rules ??= TunnelRules.Current.Lines;
            return carried.Has(BoreLine.Gas) && UnderSidewalk(carried, site, rules).Has(BoreLine.Gas) ? 1.0 + rules.SidewalkGasRisk : 1.0;
        }

        /// <summary>
        /// The lines drawn in one bore of a tunnel: those that lie apart from the traffic in its service bore, the rest
        /// in the first of the bores with traffic, a second direct-current link in the other. In a box's gallery they lie behind the wall, and in the trench
        /// under a sidewalk below the paving: neither is drawn.
        /// </summary>
        public static BoreLineSet DrawnIn(BoreLineSet carried, in BoreLineSite site, bool serviceBore, bool firstTrafficBore, BoreLineRules rules = null)
        {
            rules ??= TunnelRules.Current.Lines;
            BoreLinePlaces places = Places(carried, site, rules);
            BoreLineSet drawn = BoreLineSet.None;
            foreach (BoreLine line in In(carried))
            {
                if (places.Under.Has(line)) continue;
                bool apart = places.Apart.Has(line);
                // The second direct-current link lies in the other bore.
                bool here = line == BoreLine.SecondDirectCurrent ? !firstTrafficBore : firstTrafficBore;
                if (serviceBore ? apart : !apart && here) drawn |= Bit(line);
            }

            return drawn;
        }

        // ------------------------------------------------------------------ prices

        /// <summary>
        /// What laying the line along so many metres of this road or track costs when it is built, by the rules in force:
        /// the road rules' price of the line a metre, and for a cable of 60 kV or more the utility catalogue's.
        /// </summary>
        public static long LayCents(CrossSection section, BoreLine line, double metres)
        {
            CrossSection without = With(section, line, false);
            if (IsDirectCurrent(line)) without.Modules.RemoveAll(m => LineOf(m) == BoreLine.DirectCurrent); // either is one cable's price
            CrossSection with = With(without, line, true);
            return Math.Max(0, RoadCosts.Build(with, metres)[RoadCostItem.Utilities] - RoadCosts.Build(without, metres)[RoadCostItem.Utilities]);
        }

        /// <summary>
        /// How many times its price elsewhere a line costs to lay in the trench under a sidewalk: a gas main more
        /// (<see cref="BoreLineRules.SidewalkGasFactor"/>), for the filled trench and its leak detection; any other line the same.
        /// </summary>
        public static double SidewalkFactor(BoreLine line, BoreLineRules rules = null) =>
            line == BoreLine.Gas ? (rules ?? TunnelRules.Current.Lines).SidewalkGasFactor : 1.0;

        /// <summary>What a line laid under a sidewalk when its tunnel is built costs more than <see cref="LayCents"/>; 0 for most lines.</summary>
        public static long SidewalkExtraCents(CrossSection section, BoreLine line, double metres, BoreLineRules rules = null) =>
            (long)Math.Round(LayCents(section, line, metres) * (SidewalkFactor(line, rules) - 1.0));

        /// <summary>
        /// What laying the line in a standing tunnel costs, or taking it out: a share more, or a share, of
        /// <see cref="LayCents"/>; of that times <see cref="SidewalkFactor"/> where it lies under a sidewalk.
        /// </summary>
        public static long ChangeCents(CrossSection section, BoreLine line, bool on, double metres, BoreLineRules rules = null, bool underSidewalk = false)
        {
            rules ??= TunnelRules.Current.Lines;
            double lay = LayCents(section, line, metres) * (underSidewalk ? SidewalkFactor(line, rules) : 1.0);
            return (long)Math.Round(lay * (on ? 1.0 + rules.LaterPremium : rules.RemovalShare));
        }

        /// <summary>
        /// How the works go that lay a line through a standing tunnel, or take it out, among the <paramref name="others"/>
        /// it carries and is being given: where the line lies, or will lie, decides (<see cref="Places"/>). In the
        /// service bore or a box's gallery the works are apart from the traffic and close nothing; beside the traffic
        /// or under a sidewalk they close the tunnel: at night only where it has twin bores or a service bore
        /// (<see cref="NightWorks"/>), else for all their days.
        /// </summary>
        public static BoreLineWorks Works(BoreLineSet others, BoreLine line, in BoreLineSite site, BoreLineRules rules = null)
        {
            rules ??= TunnelRules.Current.Lines;
            if (Places(others.With(line), site, rules).Apart.Has(line)) return BoreLineWorks.Apart;
            return NightWorks(site.Bores, rules) ? BoreLineWorks.Night : BoreLineWorks.Closed;
        }

        /// <summary>
        /// Whether works on a line beside the traffic of a tunnel are night works: it has twin bores (or a box's two
        /// cells) or a service bore, so the works can be reached and cleared between two days' traffic. A tunnel with
        /// one bore and no service bore is closed for the days.
        /// </summary>
        public static bool NightWorks(in TunnelSection bores, BoreLineRules rules = null) =>
            (rules ?? TunnelRules.Current.Lines).NightWorks && (bores.Bores >= 2 || bores.HasService || bores.ServiceCell > 0f);

        /// <summary>
        /// What to tell the player the works on a line do to the tunnel's traffic, in English for the UI to translate,
        /// after the price and the days. <paramref name="half"/>: works that close it can keep half of it open.
        /// </summary>
        public static string WorksNote(BoreLineWorks works, bool half) => works switch
        {
            // TRANSLATORS: On a tunnel's card and in the console, after the price and the days of laying a utility line or taking it out: the line lies in the tunnel's service bore or gallery, away from the road or track, so the works do not close the tunnel
            BoreLineWorks.Apart => Translations.Mark("The works are apart from the traffic: the tunnel stays open."),
            BoreLineWorks.Night => half
                // TRANSLATORS: On a tunnel's card and in the console, after the price and the days of laying a utility line or taking it out: the works are done at night, and one bore or half the lanes stay open then
                ? Translations.Mark("These are night works: the tunnel is open by day, and half of it stays open at night.")
                // TRANSLATORS: On a tunnel's card and in the console, after the price and the days of laying a utility line or taking it out: the works are done at night, when the tunnel is closed
                : Translations.Mark("These are night works: the tunnel is open by day and closed at night."),
            _ => half
                // TRANSLATORS: On a tunnel's card and in the console, after the price and the days of works: half the tunnel's lanes or one of its bores stays open during them
                ? Translations.Mark("Half of it stays open.")
                // TRANSLATORS: On a tunnel's card and in the console, after the price and the days of works: the tunnel is closed to traffic during them
                : Translations.Mark("It is closed meanwhile."),
        };

        /// <summary>
        /// The days of works laying the line through so many metres of a standing tunnel takes, or taking it out. By
        /// the rules' pace for cables and for pipes (a cable is pulled faster than a pipe is laid), a whole day at
        /// least; taking a line out a share of that, a whole day at least; night works
        /// (<see cref="BoreLineWorks.Night"/>) several times as long (<see cref="BoreLineRules.NightWorksFactor"/>).
        /// 0 where the rules give no pace: then it is done at once and nothing closes. Realistic days: the game's
        /// construction speed shortens them.
        /// </summary>
        public static int ChangeDays(BoreLine line, bool on, double metres, BoreLineRules rules = null, BoreLineWorks works = BoreLineWorks.Closed)
        {
            rules ??= TunnelRules.Current.Lines;
            double pace = IsPipe(line) ? rules.PipeMetresPerDay : rules.CableMetresPerDay;
            if (pace <= 0.0 || metres <= 0.0) return 0;
            // A hair over a whole day is that day (rounding must not add one).
            double days = metres / pace * (on ? 1.0 : rules.RemovalDaysShare);
            if (works == BoreLineWorks.Night && rules.NightWorksFactor > 0.0) days *= rules.NightWorksFactor;
            return Math.Max(1, (int)Math.Ceiling(days - 1e-6));
        }

        // ------------------------------------------------------------------ names

        /// <summary>English name, for the UI to translate.</summary>
        public static string Name(BoreLine line) => line switch
        {
            // TRANSLATORS: A utility line a tunnel can carry: a 60 kV cable. On a button's tooltip and on the tunnel's card. Short text: keep the translation short too
            BoreLine.HighVoltage => Translations.Mark("High-voltage cable"),
            // TRANSLATORS: A utility line a tunnel can carry: a cable of the national grid. On a button's tooltip and on the tunnel's card. Short text: keep the translation short too
            BoreLine.Transmission => Translations.Mark("Transmission cable"),
            // TRANSLATORS: A utility line a tunnel can carry: the cable of a direct-current (HVDC) link. On a button's tooltip and on the tunnel's card. Short text: keep the translation short too
            BoreLine.DirectCurrent => Translations.Mark("Direct-current cable"),
            // TRANSLATORS: A utility line a tunnel can carry: the cable of a second direct-current (HVDC) link beside the first. On a button's tooltip and on the tunnel's card. Short text: keep the translation short too
            BoreLine.SecondDirectCurrent => Translations.Mark("Second direct-current cable"),
            _ => RoadSupplements.Name(Supplement(line).Value),
        };

        /// <summary>The Lucide pictogram of a line.</summary>
        public static string Icon(BoreLine line) => line switch
        {
            BoreLine.HighVoltage => "utility-pole",
            BoreLine.Transmission => "plug-zap",
            BoreLine.DirectCurrent or BoreLine.SecondDirectCurrent => "arrow-left-right",
            _ => RoadSupplements.Icon(Supplement(line).Value),
        };

        /// <summary>What a ruleset's <c>tunnels.lines</c> table calls the line.</summary>
        public static string Key(BoreLine line) => line switch
        {
            BoreLine.Water => "water",
            BoreLine.Sewer => "sewer",
            BoreLine.StormDrain => "storm",
            BoreLine.LowVoltage => "low_voltage",
            BoreLine.MediumVoltage => "medium_voltage",
            BoreLine.HighVoltage => "high_voltage",
            BoreLine.Transmission => "transmission",
            BoreLine.DirectCurrent => "direct_current",
            BoreLine.SecondDirectCurrent => "second_direct_current",
            BoreLine.Gas => "gas",
            BoreLine.Heating => "heating",
            BoreLine.Fibre => "fibre",
            BoreLine.Telephone => "telephone",
            _ => "cable_tv",
        };

        /// <summary>The word the console takes for the line.</summary>
        public static string Word(BoreLine line) => line switch
        {
            BoreLine.LowVoltage => "lv",
            BoreLine.MediumVoltage => "mv",
            BoreLine.HighVoltage => "hv",
            BoreLine.CableTv => "cable-tv",
            BoreLine.DirectCurrent => "dc",
            BoreLine.SecondDirectCurrent => "dc2",
            _ => Key(line),
        };

        /// <summary>Reads a console word such as "water", "hv" or "transmission"; false when it names no line.</summary>
        public static bool TryParse(string text, out BoreLine line)
        {
            string word = (text ?? string.Empty).Trim().ToLowerInvariant();
            switch (word)
            {
                case "hv": case "high-voltage": line = BoreLine.HighVoltage; return true;
                case "transmission": case "link": line = BoreLine.Transmission; return true;
                case "dc": case "hvdc": case "direct-current": line = BoreLine.DirectCurrent; return true;
                case "dc2": case "hvdc2": case "second-direct-current": line = BoreLine.SecondDirectCurrent; return true;
            }

            if (RoadSupplements.TryParse(word, out RoadSupplement supplement))
            {
                foreach (BoreLine each in All)
                {
                    if (Supplement(each) == supplement)
                    {
                        line = each;
                        return true;
                    }
                }
            }

            line = default;
            return false;
        }
    }
}
