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
    }

    /// <summary>What a line may lie beside in a bore.</summary>
    public enum BoreLineApart : byte
    {
        /// <summary>Beside any traffic.</summary>
        No,
        /// <summary>Not beside a railway's track: in a railway tunnel it needs a service bore or a gallery.</summary>
        FromTrains,
        /// <summary>Not beside traffic of any kind: it needs a service bore or a gallery.</summary>
        FromTraffic,
    }

    /// <summary>The tunnel a set of lines is to lie in: what runs in it and its bores.</summary>
    public struct BoreLineSite
    {
        public TunnelUse Use;
        public TunnelSection Bores;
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
    }

    /// <summary>
    /// The numbers behind the lines a tunnel carries (#1745), a ruleset's <c>tunnels.lines</c> table by the keys in
    /// <see cref="Keys"/>: the room of a bore, what each line takes of it, what each may lie beside, and what changing a
    /// standing tunnel costs against laying the line when it is built. All estimates: troughs under a 1 m walkway hold
    /// about 0.7 m of cables beside the tunnel's own; pipes take their diameter and working room.
    /// </summary>
    public sealed class BoreLineRules
    {
        static readonly string[] s_General =
        {
            "cable_room", "cable_room_foot", "pipe_room_share", "service_cable_room", "service_pipe_room", "gallery_cable_room", "gallery_pipe_room",
            "later_premium", "removal_share",
        };

        /// <summary>The keys of the table: the general ones, then each line's <c>_width</c> and <c>_apart</c>.</summary>
        public static readonly string[] Keys = AllKeys();

        static string[] AllKeys()
        {
            // In the order of the enum, which is how Width and Apart find them.
            var keys = new List<string>(s_General);
            for (int i = 0; i < BoreLines.All.Length; i++)
            {
                keys.Add(BoreLines.Key((BoreLine)i) + "_width");
                keys.Add(BoreLines.Key((BoreLine)i) + "_apart");
            }

            return keys.ToArray();
        }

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
            };
            Array.Copy(general, values, general.Length);
            foreach (BoreLine line in BoreLines.All)
            {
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
            if (key.EndsWith("_apart", StringComparison.Ordinal) && value != 0.0 && value != 1.0 && value != 2.0) return false;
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

        /// <summary>Metres of trough or invert the line takes.</summary>
        public float Width(BoreLine line) => (float)m_Values[s_General.Length + 2 * (int)line];

        /// <summary>What the line may lie beside.</summary>
        public BoreLineApart Apart(BoreLine line) => (BoreLineApart)(int)m_Values[s_General.Length + 2 * (int)line + 1];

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
            BoreLine.Fibre, BoreLine.Telephone, BoreLine.CableTv,
        };

        /// <summary>Power ratings (units of 100 V) from which a cable is high voltage, and the 60 kV cable's own.</summary>
        public const ushort HighVoltageFrom = 600, HighVoltage = 600;

        static BoreLineSet Bit(BoreLine line) => (BoreLineSet)(1 << (int)line);

        public static bool Has(this BoreLineSet set, BoreLine line) => (set & Bit(line)) != 0;

        /// <summary>The set with the line in it, or out of it.</summary>
        public static BoreLineSet With(this BoreLineSet set, BoreLine line, bool on = true) => on ? set | Bit(line) : set & ~Bit(line);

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
            _ => RoadSupplements.Module(Supplement(line).Value),
        };

        /// <summary>The line a utility module is, or null for one no tunnel line stands for.</summary>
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
                if (LineOf(m) is BoreLine line) set |= Bit(line);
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
                without.Modules.RemoveAll(m => LineOf(m) == line);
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

            return room;
        }

        /// <summary>Whether the line must lie apart from what runs in a tunnel of this use.</summary>
        public static bool MustBeApart(BoreLine line, TunnelUse use, BoreLineRules rules = null)
        {
            rules ??= TunnelRules.Current.Lines;
            BoreLineApart apart = rules.Apart(line);
            return apart == BoreLineApart.FromTraffic || (apart == BoreLineApart.FromTrains && TunnelTraffic.Trains(use));
        }

        /// <summary>
        /// Why a new tunnel cannot carry these lines, in English for the UI to translate, or null: a line that may not lie
        /// beside its traffic and has no space apart, or more cables or pipes than its bores have room for.
        /// </summary>
        public static string Refusal(BoreLineSet lines, in BoreLineSite site, BoreLineRules rules = null) => Refusal(lines, lines, site, rules);

        /// <summary>The same for one more line in a tunnel that stands: what it carries already is not judged, only counted.</summary>
        public static string RefusalToAdd(BoreLineSet carried, BoreLine line, in BoreLineSite site, BoreLineRules rules = null) =>
            carried.Has(line) ? null : Refusal(carried.With(line), BoreLineSet.None.With(line), site, rules);

        static string Refusal(BoreLineSet lines, BoreLineSet judged, in BoreLineSite site, BoreLineRules rules)
        {
            rules ??= TunnelRules.Current.Lines;
            BoreLineRoom room = Room(site, rules);
            float cables = 0f, pipes = 0f, apartCables = 0f, apartPipes = 0f;
            foreach (BoreLine line in In(lines))
            {
                bool apart = MustBeApart(line, site.Use, rules);
                if (apart && !room.Apart && judged.Has(line)) return ApartText(line, rules.Apart(line));
                float width = rules.Width(line);
                if (IsPipe(line))
                {
                    pipes += width;
                    if (apart) apartPipes += width;
                }
                else
                {
                    cables += width;
                    if (apart) apartCables += width;
                }
            }

            const float slack = 1e-3f;
            bool judgesCables = false, judgesPipes = false;
            foreach (BoreLine line in In(judged))
            {
                judgesCables |= !IsPipe(line);
                judgesPipes |= IsPipe(line);
            }

            if (judgesCables && ((room.Apart && apartCables > room.ApartCables + slack) || cables > room.Cables + room.ApartCables + slack))
            {
                // TRANSLATORS: Why a tunnel cannot be built with, or be given, the utility lines chosen for it. Shown in the road tool's hint and on the tunnel's card
                return Translations.Mark("The tunnel has no room for all these cables. Leave some out, or build twin bores or a service bore.");
            }

            if (judgesPipes && ((room.Apart && apartPipes > room.ApartPipes + slack) || pipes > room.Pipes + room.ApartPipes + slack))
            {
                // TRANSLATORS: Why a tunnel cannot be built with, or be given, the utility lines chosen for it. Shown in the road tool's hint and on the tunnel's card
                return Translations.Mark("The tunnel has no room for all these pipes. Leave some out, or build twin bores or a service bore.");
            }

            return null;
        }

        static string ApartText(BoreLine line, BoreLineApart apart) => line switch
        {
            // TRANSLATORS: Why a tunnel cannot carry a gas main. Shown in the road tool's hint and on the tunnel's card
            BoreLine.Gas => Translations.Mark("A gas main may not lie beside the traffic. The tunnel needs a service bore, or a box with a gallery between its two cells."),
            // TRANSLATORS: Why a tunnel cannot carry a cable of the national grid. Shown in the road tool's hint and on the tunnel's card
            BoreLine.Transmission => Translations.Mark("A transmission cable may not lie beside the traffic. The tunnel needs a service bore, or a box with a gallery between its two cells."),
            // TRANSLATORS: Why a railway tunnel cannot carry a 60 kV cable. Shown in the road tool's hint and on the tunnel's card
            BoreLine.HighVoltage => Translations.Mark("A high-voltage cable may not lie beside a railway's track. The tunnel needs a service bore, or a box with a gallery between its two cells."),
            _ => apart == BoreLineApart.FromTrains
                // TRANSLATORS: Why a railway tunnel cannot carry one of the utility lines chosen for it. Shown in the road tool's hint and on the tunnel's card
                ? Translations.Mark("One of these lines may not lie beside a railway's track. The tunnel needs a service bore, or a box with a gallery between its two cells.")
                // TRANSLATORS: Why a tunnel cannot carry one of the utility lines chosen for it. Shown in the road tool's hint and on the tunnel's card
                : Translations.Mark("One of these lines may not lie beside the traffic. The tunnel needs a service bore, or a box with a gallery between its two cells."),
        };

        /// <summary>
        /// The lines drawn in one bore of a tunnel: those that lie apart from the traffic in its service bore, the rest
        /// in the first of the bores with traffic. In a box's gallery they lie behind the wall, and none is drawn.
        /// </summary>
        public static BoreLineSet DrawnIn(BoreLineSet carried, in BoreLineSite site, bool serviceBore, bool firstTrafficBore, BoreLineRules rules = null)
        {
            rules ??= TunnelRules.Current.Lines;
            bool hasApart = Room(site, rules).Apart;
            BoreLineSet drawn = BoreLineSet.None;
            foreach (BoreLine line in In(carried))
            {
                bool apart = hasApart && MustBeApart(line, site.Use, rules);
                if (serviceBore ? apart : !apart && firstTrafficBore) drawn |= Bit(line);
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
            CrossSection without = With(section, line, false), with = With(without, line, true);
            return Math.Max(0, RoadCosts.Build(with, metres)[RoadCostItem.Utilities] - RoadCosts.Build(without, metres)[RoadCostItem.Utilities]);
        }

        /// <summary>What laying the line in a standing tunnel costs, or taking it out: a share more, or a share, of <see cref="LayCents"/>.</summary>
        public static long ChangeCents(CrossSection section, BoreLine line, bool on, double metres, BoreLineRules rules = null)
        {
            rules ??= TunnelRules.Current.Lines;
            return (long)Math.Round(LayCents(section, line, metres) * (on ? 1.0 + rules.LaterPremium : rules.RemovalShare));
        }

        // ------------------------------------------------------------------ names

        /// <summary>English name, for the UI to translate.</summary>
        public static string Name(BoreLine line) => line switch
        {
            // TRANSLATORS: A utility line a tunnel can carry: a 60 kV cable. On a button's tooltip and on the tunnel's card. Short text: keep the translation short too
            BoreLine.HighVoltage => Translations.Mark("High-voltage cable"),
            // TRANSLATORS: A utility line a tunnel can carry: a cable of the national grid. On a button's tooltip and on the tunnel's card. Short text: keep the translation short too
            BoreLine.Transmission => Translations.Mark("Transmission cable"),
            _ => RoadSupplements.Name(Supplement(line).Value),
        };

        /// <summary>The Lucide pictogram of a line.</summary>
        public static string Icon(BoreLine line) => line switch
        {
            BoreLine.HighVoltage => "utility-pole",
            BoreLine.Transmission => "plug-zap",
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
