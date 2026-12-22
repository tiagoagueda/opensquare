using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// A ready-made airport of parts (issue #1415, decision AC10): what it is
    /// called, which old type it charges and is shown as, its runway's range,
    /// and what it is made of. <see cref="AirportPresets.Build"/> lays it out
    /// as true parts the player can then change; its price is the sum of them.
    /// </summary>
    public sealed class AirportPreset
    {
        public string Id;

        /// <summary>English, translated when shown.</summary>
        public string Name;

        /// <summary>The <see cref="AirportType"/> it is (its landing fees, group and menu place).</summary>
        public string TypeId;

        public int MinRunwayM, MaxRunwayM, DefaultRunwayM;

        /// <summary>The runway's and the main taxiways' letter, and the approach at both ends.</summary>
        public CodeLetter Letter;
        public ApproachKind Approach;

        /// <summary>Rapid exits: 0, 1 (for landings towards end B) or 2 (one each way).</summary>
        public int RapidExits;

        /// <summary>Stands: contact (one bridge each, two for D and up), MARS, walk-out and remote, and the letter of each kind but MARS.</summary>
        public int Contact, Mars, WalkOut, Remote;
        public CodeLetter ContactLetter = CodeLetter.C, RemoteLetter = CodeLetter.C;

        /// <summary>The terminal's busy-hour passengers (0: none), the tower's height in metres (0: none), the fire station's category (0: none).</summary>
        public int TerminalPassengersPerHour, TowerM, FireCategory;

        /// <summary>The fuel farm's storage, m³ (0: none); a hydrant line to the contact and MARS stands; refuellers at a bowser bay (0: none).</summary>
        public int FuelFarmM3;
        public bool Hydrant;
        public int Refuellers;

        public bool DeIcingPad, Hangar;
    }

    /// <summary>
    /// The ready-made airports (decision AC10): a general-aviation airfield, a
    /// regional airport, a low-cost airport, an international airport and a hub
    /// to start from. Each is laid out the same way, by the code tables
    /// (<see cref="AerodromeCode"/>): the runway; a parallel taxiway at the
    /// Annex 14 separation with a link at each end and its rapid exits; the
    /// stands in a row beyond the taxiway's object clearance, contact stands in
    /// the middle and the rest either side; the terminal behind them; the tower
    /// and the fire station at the apron's ends; the fuel, de-icing pad and
    /// hangar beyond. The values are [E] picks for a believable airport of each
    /// kind; nothing in them is regional.
    /// </summary>
    public static class AirportPresets
    {
        static readonly AirportPreset[] s_All =
        {
            new AirportPreset
            {
                // TRANSLATORS: A ready-made airport in the airport tool: a small field for light aircraft. Short text: keep the translation short too
                Id = "ga-airfield", Name = Translations.Mark("General aviation airfield"), TypeId = "airport.regional",
                MinRunwayM = 600, MaxRunwayM = 1200, DefaultRunwayM = 900, Letter = CodeLetter.B, Approach = ApproachKind.Visual,
                WalkOut = 6, ContactLetter = CodeLetter.B, RemoteLetter = CodeLetter.B,
                TerminalPassengersPerHour = 60, FireCategory = 2, Refuellers = 1, Hangar = true,
            },
            new AirportPreset
            {
                // TRANSLATORS: A ready-made airport in the airport tool. Short text: keep the translation short too
                Id = "regional", Name = Translations.Mark("Regional airport"), TypeId = "airport.regional",
                MinRunwayM = 1320, MaxRunwayM = 2700, DefaultRunwayM = 1800, Letter = CodeLetter.C, Approach = ApproachKind.NonPrecision,
                WalkOut = 4, TerminalPassengersPerHour = 400, TowerM = 25, FireCategory = 6, FuelFarmM3 = 500, Refuellers = 2,
            },
            new AirportPreset
            {
                // TRANSLATORS: A ready-made airport in the airport tool: for budget airlines, walk-out stands and a plain terminal. Short text: keep the translation short too
                Id = "low-cost", Name = Translations.Mark("Low-cost airport"), TypeId = "airport.regional",
                MinRunwayM = 1800, MaxRunwayM = 3000, DefaultRunwayM = 2400, Letter = CodeLetter.C, Approach = ApproachKind.Precision, RapidExits = 1,
                WalkOut = 8, TerminalPassengersPerHour = 1000, TowerM = 30, FireCategory = 7, FuelFarmM3 = 2_000, Refuellers = 4,
            },
            new AirportPreset
            {
                // TRANSLATORS: A ready-made airport in the airport tool. Short text: keep the translation short too
                Id = "international", Name = Translations.Mark("International airport"), TypeId = "airport.international",
                MinRunwayM = 2400, MaxRunwayM = 4020, DefaultRunwayM = 3000, Letter = CodeLetter.E, Approach = ApproachKind.Precision, RapidExits = 2,
                Contact = 6, Mars = 2, Remote = 4, TerminalPassengersPerHour = 1800, TowerM = 44, FireCategory = 9,
                FuelFarmM3 = 8_000, Hydrant = true, Refuellers = 3, DeIcingPad = true, Hangar = true,
            },
            new AirportPreset
            {
                // TRANSLATORS: A ready-made airport in the airport tool: the start of a big airline's hub, to grow. Short text: keep the translation short too
                Id = "hub-starter", Name = Translations.Mark("Hub airport (starter)"), TypeId = "airport.international",
                MinRunwayM = 3000, MaxRunwayM = 4200, DefaultRunwayM = 3600, Letter = CodeLetter.F, Approach = ApproachKind.Precision, RapidExits = 2,
                Contact = 8, Mars = 4, Remote = 8, ContactLetter = CodeLetter.C, RemoteLetter = CodeLetter.E,
                TerminalPassengersPerHour = 3000, TowerM = 60, FireCategory = 10,
                FuelFarmM3 = 20_000, Hydrant = true, Refuellers = 4, DeIcingPad = true, Hangar = true,
            },
        };

        public static IReadOnlyList<AirportPreset> All => s_All;

        public static AirportPreset Find(string id)
        {
            foreach (AirportPreset p in s_All)
            {
                if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) return p;
            }

            return null;
        }

        /// <summary>A runway length for a preset: whole 60 m pieces within its range.</summary>
        public static int ClampRunway(AirportPreset preset, float lengthM)
        {
            float l = lengthM > 0f ? lengthM : preset.DefaultRunwayM;
            int pieces = (int)Math.Round(Math.Max(preset.MinRunwayM, Math.Min(preset.MaxRunwayM, l)) / Airports.RunwayStepM);
            return Math.Max(2, pieces) * Airports.RunwayStepM;
        }

        /// <summary>The parallel taxiway's distance from the runway's centre line for a preset's letter and approach, metres: the Annex 14 value rounded up to 5 m.</summary>
        public static float TaxiwaySeparation(CodeLetter letter, int codeNumber, ApproachKind approach)
        {
            float v = AerodromeCode.TaxiwayToRunway(letter, codeNumber, approach != ApproachKind.Visual, AerodromeRules.Current);
            if (v <= 0f) v = AerodromeCode.TaxiwayToRunway(CodeLetter.C, Math.Max(3, codeNumber), approach != ApproachKind.Visual, AerodromeRules.Current);
            return (float)Math.Ceiling(v / 5f) * 5f;
        }

        /// <summary>
        /// Lays out <paramref name="preset"/> round <paramref name="runway"/>, its
        /// buildings on <paramref name="side"/> (+1 right of the heading), every part
        /// priced (<see cref="AirportPart.CostCents"/>) and opening
        /// <see cref="AirportPartCatalog.BuildDays"/> after <paramref name="today"/>
        /// (<see cref="long.MinValue"/>: open at once, the scenario editor's).
        /// </summary>
        public static AirportPlan Build(AirportPreset preset, in AirportRunway runway, int side, long today = long.MinValue)
        {
            if (preset == null) throw new ArgumentNullException(nameof(preset));
            var plan = new AirportPlan();
            int s = side < 0 ? -1 : 1;
            AirportRunway rw = runway;
            (float x, float z) P(float along, float across)
            {
                rw.ToWorld(along, across * s, out float x, out float z);
                return (x, z);
            }

            float across = AirportRunway.NormaliseDegrees(rw.HeadingDeg + 90f * s);
            float facing = AirportRunway.NormaliseDegrees(across + 180f);
            float half = rw.LengthM * 0.5f;
            int code = AerodromeCode.NumberOfLength(rw.LengthM);

            AirportPart Add(AirportPart p)
            {
                p.CostCents = AirportPartCatalog.PriceCents(p);
                p.OpensDay = today == long.MinValue ? long.MinValue : today + AirportPartCatalog.BuildDays(p);
                return plan.Add(p);
            }

            // The runway.
            var r = new AirportPart { Kind = AirportPartKind.Runway, Letter = preset.Letter };
            rw.End(0, out float ax, out float az, out float _);
            rw.End(1, out float bx, out float bz, out float _);
            r.Points.Add((ax, az));
            r.Points.Add((bx, bz));
            r.SetApproach(0, preset.Approach);
            r.SetApproach(1, preset.Approach);
            Add(r);

            // The parallel taxiway, a link at each end and the rapid exits.
            float sep = TaxiwaySeparation(preset.Letter, code, preset.Approach);
            float linkAlong = half - AirportLayout.RunwayPieceM * 0.5f;
            Add(Line(AirportPartKind.Taxiway, preset.Letter, P(-linkAlong, sep), P(linkAlong, sep)));
            Add(Line(AirportPartKind.Taxiway, preset.Letter, P(-linkAlong, 0f), P(-linkAlong, sep)));
            Add(Line(AirportPartKind.Taxiway, preset.Letter, P(linkAlong, 0f), P(linkAlong, sep)));
            for (int k = 0; k < preset.RapidExits; k++)
            {
                // Landing towards end B turns off ahead of the middle, towards end A behind it.
                float dir = k == 0 ? 1f : -1f;
                float start = -dir * half * 0.1f;
                var exit = new AirportPart { Kind = AirportPartKind.Taxiway, Letter = preset.Letter };
                exit.Points.AddRange(TaxiNetwork.RapidExit(rw, P(start, 0f), P(start + dir * half, sep)));
                exit.Set(AirportPart.RapidExit, true);
                Add(exit);
            }

            // The stands in a row: contact and MARS in the middle, walk-out and remote either side in turn.
            float paved = AerodromeCode.TaxiwayWithShoulders(preset.Letter) * 0.5f;
            float rowTail = sep + Math.Max(paved, AerodromeCode.TaxiwayToObject(preset.Letter));
            var row = new List<(StandKind kind, CodeLetter letter)>();
            for (int i = 0; i < preset.Contact; i++) row.Add((StandKind.Contact, preset.ContactLetter));
            for (int i = 0; i < preset.Mars; i++) row.Add((StandKind.Mars, CodeLetter.E));
            var outer = new List<(StandKind kind, CodeLetter letter)>();
            for (int i = 0; i < preset.WalkOut; i++) outer.Add((StandKind.WalkOut, preset.ContactLetter));
            for (int i = 0; i < preset.Remote; i++) outer.Add((StandKind.Remote, preset.RemoteLetter));

            float Width((StandKind kind, CodeLetter letter) k) => AerodromeCode.StandWidth(k.kind == StandKind.Mars ? CodeLetter.E : k.letter);
            float Depth((StandKind kind, CodeLetter letter) k) =>
                AerodromeCode.StandDepth(k.kind == StandKind.Mars ? CodeLetter.E : k.letter) + AerodromeRules.Current.StagingStripM;

            float rowWidth = 0f, rowDepth = 0f;
            foreach (var k in row)
            {
                rowWidth += Width(k);
                rowDepth = Math.Max(rowDepth, Depth(k));
            }

            foreach (var k in outer) rowDepth = Math.Max(rowDepth, Depth(k));
            if (rowDepth <= 0f) rowDepth = AerodromeCode.StandDepth(preset.ContactLetter);

            (float w, float d) terminal = (0f, 0f);
            if (preset.TerminalPassengersPerHour > 0)
            {
                // A terminal of about 25 m² a busy-hour passenger [E], as wide as the contact stands' row where it has one.
                double area = Math.Max(800, preset.TerminalPassengersPerHour * 25.0);
                float depth = preset.TerminalPassengersPerHour > 800 ? 75f : (float)Math.Max(20, Math.Min(42, Math.Sqrt(area / 2)));
                float width = Math.Max(rowWidth, (float)(area / depth / (preset.TerminalPassengersPerHour > 800 ? 2 : 1)));
                terminal = (width, depth);
            }

            var standAt = new List<(float along, (StandKind kind, CodeLetter letter) k)>();
            float a0 = -rowWidth * 0.5f;
            foreach (var k in row)
            {
                standAt.Add((a0 + Width(k) * 0.5f, k));
                a0 += Width(k);
            }

            float right = Math.Max(rowWidth, terminal.w) * 0.5f, left = -right;
            for (int i = 0; i < outer.Count; i++)
            {
                float wd = Width(outer[i]);
                if (i % 2 == 0)
                {
                    standAt.Add((right + wd * 0.5f, outer[i]));
                    right += wd;
                }
                else
                {
                    standAt.Add((left - wd * 0.5f, outer[i]));
                    left -= wd;
                }
            }

            standAt.Sort((p, q) => p.along.CompareTo(q.along));
            var standParts = new List<AirportPart>();
            foreach ((float along, var k) in standAt)
            {
                var st = new AirportPart
                {
                    Kind = AirportPartKind.Stand, Stand = k.kind, Letter = k.letter, HeadingDeg = across,
                    Bridges = (byte)(k.kind == StandKind.Contact ? (k.letter >= CodeLetter.D ? 2 : 1) : k.kind == StandKind.Mars ? 2 : 0),
                };
                st.Points.Add(P(along, rowTail + Depth(k) * 0.5f));
                st.Set(AirportPart.Hydrant, preset.Hydrant && (k.kind == StandKind.Contact || k.kind == StandKind.Mars));
                standParts.Add(Add(st));
            }

            // The apron under them, from the taxiway's shoulder to the stands' heads.
            if (standAt.Count > 0)
            {
                float lo = standAt[0].along - Width(standAt[0].k) * 0.5f, hi = standAt[standAt.Count - 1].along + Width(standAt[standAt.Count - 1].k) * 0.5f;
                var apron = new AirportPart { Kind = AirportPartKind.Apron, Letter = preset.Letter };
                apron.Points.Add(P(lo, sep + paved));
                apron.Points.Add(P(hi, sep + paved));
                apron.Points.Add(P(hi, rowTail + rowDepth));
                apron.Points.Add(P(lo, rowTail + rowDepth));
                Add(apron);
            }

            float behind = rowTail + rowDepth;
            float apronHalf = Math.Max(Math.Abs(left), Math.Abs(right));
            if (preset.TerminalPassengersPerHour > 0)
            {
                var t = new AirportPart { Kind = AirportPartKind.Terminal, Value = preset.TerminalPassengersPerHour, HeadingDeg = facing, SizeX = terminal.w, SizeZ = terminal.d };
                t.Points.Add(P(0f, behind + 5f + terminal.d * 0.5f));
                Add(t);
            }

            AirportPart Building(AirportPartKind kind, float along, float acrossM, Action<AirportPart> fill = null)
            {
                var b = new AirportPart { Kind = kind, HeadingDeg = facing, Letter = preset.Letter };
                fill?.Invoke(b);
                (float bx2, float bz2) = AirportPartCatalog.Size(b);
                b.Points.Add(P(along, acrossM + bz2 * 0.5f));
                return Add(b);
            }

            float clear = rowTail;
            if (preset.TowerM > 0) Building(AirportPartKind.Tower, apronHalf + 60f, clear + 10f, b => b.Value = preset.TowerM);
            if (preset.FireCategory > 0) Building(AirportPartKind.FireStation, -(apronHalf + 60f), clear, b => b.Value = preset.FireCategory);
            float fuelAlong = -(apronHalf + 140f);
            if (preset.FuelFarmM3 > 0)
            {
                AirportPart farm = Building(AirportPartKind.FuelFarm, fuelAlong - 60f, behind, b => b.Value = preset.FuelFarmM3);
                if (preset.Hydrant)
                {
                    // The hydrant line from the farm along the back of the stands to the far one.
                    var line = new AirportPart { Kind = AirportPartKind.HydrantLine };
                    line.Points.Add(farm.At);
                    line.Points.Add(P(fuelAlong - 60f, behind - 5f));
                    line.Points.Add(P(apronHalf, behind - 5f));
                    Add(line);
                }
            }

            if (preset.Refuellers > 0) Building(AirportPartKind.BowserBay, fuelAlong + 40f, behind + 10f, b => b.Count = preset.Refuellers);
            if (preset.DeIcingPad) Building(AirportPartKind.DeIcingPad, -half + 260f, sep + paved + 10f, b => b.Letter = preset.Letter >= CodeLetter.E ? CodeLetter.E : preset.Letter);
            if (preset.Hangar) Building(AirportPartKind.Hangar, apronHalf + 200f, clear + 10f);
            float strip = AerodromeCode.StripHalfWidth(code, preset.Approach);
            var sock = new AirportPart { Kind = AirportPartKind.Windsock };
            sock.Points.Add(P(-half + 300f, -(strip - 15f)));
            Add(sock);
            return plan;
        }

        static AirportPart Line(AirportPartKind kind, CodeLetter letter, (float x, float z) a, (float x, float z) b)
        {
            var p = new AirportPart { Kind = kind, Letter = letter };
            p.Points.Add(a);
            p.Points.Add(b);
            return p;
        }

        /// <summary>What a preset costs round <paramref name="runway"/>: the sum of its parts' prices, cents.</summary>
        public static long PriceCents(AirportPreset preset, in AirportRunway runway, int side) => Build(preset, runway, side).CostCents;

        // ---------------------------------------------------------------- old airports

        /// <summary>
        /// An old airport's fixed layout as parts (decision AO1, AC14): the same
        /// stands in the same order and first (their ids are the old stands' ids,
        /// so the planes keep their stands), runway, taxiways, terminal and buildings, already open and free; the stands keep
        /// the old 45 by 50 m size (<see cref="AirportPart.LegacySize"/>). A bowser
        /// bay of two refuellers stands in for the fuelling the old airport did
        /// without a part. No apron tiles: the old stands are paved already.
        /// </summary>
        public static AirportPlan FromLegacy(AirportLayout layout)
        {
            if (layout == null) throw new ArgumentNullException(nameof(layout));
            if (layout.Plan != null) return layout.Plan.Clone();
            AirportType type = layout.Type;
            AirportRunway rw = layout.Runway;
            var plan = new AirportPlan();
            CodeLetter letter = CodeLetter.C;
            ApproachKind approach = type.PrecisionApproach ? ApproachKind.Precision : ApproachKind.NonPrecision;

            // The stands first, so their part ids are the old stands' ids (place plus one) and the planes keep their stands.
            foreach (AirportStand s in layout.Stands)
            {
                var st = new AirportPart
                {
                    Kind = AirportPartKind.Stand, Letter = letter, HeadingDeg = s.NoseDeg,
                    Stand = s.Contact ? (type.JetBridges ? StandKind.Contact : StandKind.WalkOut) : StandKind.Remote,
                    Bridges = (byte)(s.Contact && type.JetBridges ? 1 : 0),
                };
                st.Points.Add((s.X, s.Z));
                st.Set(AirportPart.LegacySize, true);
                plan.Add(st);
            }

            var r = new AirportPart { Kind = AirportPartKind.Runway, Letter = letter, WidthM = rw.WidthM };
            rw.End(0, out float ax, out float az, out float _);
            rw.End(1, out float bx, out float bz, out float _);
            r.Points.Add((ax, az));
            r.Points.Add((bx, bz));
            r.SetApproach(0, approach);
            r.SetApproach(1, approach);
            plan.Add(r);

            // The parallel taxiway as long as its pieces ran, and the links.
            int m = Math.Max(1, (int)Math.Ceiling(rw.LengthM / AirportLayout.TaxiwayPieceM - 0.001));
            float reach = m * AirportLayout.TaxiwayPieceM * 0.5f;
            plan.Add(Line(AirportPartKind.Taxiway, letter, layout.Point(-reach, layout.TaxiwayAcross), layout.Point(reach, layout.TaxiwayAcross)));
            plan.Add(Line(AirportPartKind.Taxiway, letter, layout.Point(layout.LinkAlongA, 0f), layout.Point(layout.LinkAlongA, layout.TaxiwayAcross)));
            plan.Add(Line(AirportPartKind.Taxiway, letter, layout.Point(layout.LinkAlongB, 0f), layout.Point(layout.LinkAlongB, layout.TaxiwayAcross)));

            float facing = AirportRunway.NormaliseDegrees(layout.AcrossDeg + 180f);
            var t = new AirportPart
            {
                Kind = AirportPartKind.Terminal, Value = type.TerminalPassengersPerHour, HeadingDeg = facing,
                SizeX = type.TerminalWidthM, SizeZ = type.TerminalDepthM, AssetId = type.TerminalAsset ?? string.Empty,
            };
            t.Points.Add(layout.Terminal);
            plan.Add(t);

            AircraftCategory largest = Airports.AircraftOf(type.MaxAircraft);
            AircraftDesign design = largest != null ? AircraftDesign.Of(largest) : null;
            float apronHalf = 0f;
            foreach (AirportPiece p in layout.Pieces)
            {
                AirportPart b;
                switch (p.Kind)
                {
                    case AirportPieceKind.ControlTower: b = new AirportPart { Kind = AirportPartKind.Tower, Value = 44 }; break;
                    case AirportPieceKind.FireStation:
                        b = new AirportPart { Kind = AirportPartKind.FireStation, Value = Math.Max(5, design?.FireCategory ?? 7) };
                        b.Set(AirportPart.LegacySize, true);
                        apronHalf = Math.Abs(p.Along) - 60f;
                        break;
                    case AirportPieceKind.Hangar: b = new AirportPart { Kind = AirportPartKind.Hangar }; break;
                    case AirportPieceKind.Windsock: b = new AirportPart { Kind = AirportPartKind.Windsock }; break;
                    default: continue;
                }

                b.HeadingDeg = p.YawDeg;
                b.AssetId = p.AssetId ?? string.Empty;
                b.Points.Add((p.X, p.Z));
                plan.Add(b);
            }

            var bay = new AirportPart { Kind = AirportPartKind.BowserBay, Count = 2, HeadingDeg = facing };
            bay.Points.Add(layout.Point(apronHalf + 60f, layout.StandsAcross + 50f));
            plan.Add(bay);
            return plan;
        }
    }
}
