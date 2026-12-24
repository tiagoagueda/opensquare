using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>What a ready-made layout is of: an airport (heliports, #1423, and seaplane bases, #1424, will share the format).</summary>
    public enum AirportPresetKind : byte
    {
        Airport = 0,
        Heliport = 1,
        SeaplaneBase = 2,
    }

    /// <summary>
    /// A ready-made airport of parts (issue #1415, decision AC10): what it is
    /// called, which old type it charges and is shown as, its runway's range,
    /// and what it is made of. <see cref="AirportPresets.Build"/> lays it out
    /// as true parts the player can then change; its price is the sum of them.
    /// Package data: the <c>airport-presets</c> catalogue of the transport
    /// files (<see cref="OpenSquare.Core.Transport.TransportContent"/>), keys
    /// the fields in snake_case; the base game's are
    /// <c>core.transport/transport/airport-presets.toml</c>.
    /// </summary>
    public sealed class AirportPreset
    {
        public string Id;

        /// <summary>English, translated when shown.</summary>
        public string Name;

        /// <summary>What it lays out: an airport, or a heliport or vertiport (#1423; <see cref="HeliportPresets.Build"/>).</summary>
        public AirportPresetKind Kind;

        /// <summary>The <see cref="AirportType"/> it is (its landing fees, group and menu place).</summary>
        public string TypeId;

        public int MinRunwayM, MaxRunwayM, DefaultRunwayM;

        /// <summary>The runway's and the main taxiways' letter, and the approach at both ends.</summary>
        public CodeLetter Letter = CodeLetter.C;
        public ApproachKind Approach;

        /// <summary>Rapid exits: 0, 1 (for landings towards end B) or 2 (one each way).</summary>
        public int RapidExits;

        /// <summary>Stands: contact (one bridge each, two for D and up), MARS (code E), walk-out and remote; the contact and walk-out stands' letter and the remote stands'.</summary>
        public int ContactStands, MarsStands, WalkOutStands, RemoteStands;
        public CodeLetter ContactLetter = CodeLetter.C, RemoteLetter = CodeLetter.C;

        /// <summary>The terminal's busy-hour passengers (0: none), the tower's height in metres (0: none), the fire station's category (0: none).</summary>
        public int TerminalPassengersPerHour, TowerM, FireCategory;

        /// <summary>The fuel farm's storage, m³ (0: none); a hydrant line to the contact and MARS stands; refuellers at a bowser bay (0: none).</summary>
        public int FuelFarmM3;
        public bool Hydrant;
        public int Refuellers;

        /// <summary>How fuel reaches the farm (issue #1420): road tankers at a rack (0: no rack) and a pipeline of 2 km to the supplier.</summary>
        public int FuelTankers;
        public bool FuelPipeline;

        public bool DeIcingPad, Hangar;

        /// <summary>Air traffic control and navigation aids (issue #1418): the approach kit (<see cref="AtcParts.AddKit"/>), a surveillance radar with ADS-B/MLAT, an AFIS unit where it has no tower.</summary>
        public AtcKitLevel Navaids;
        public bool Radar, Afis;
        /// <summary>
        /// Ground vehicle yards (issue #1417 follow-up): -1, the default, one for each
        /// of the rules' yard stands (10) of the stands that need apron roads; 0 none.
        /// Their fleets' electric share, percent (decision AG4).
        /// </summary>
        public int GseYards = -1;

        public int GseElectricPct;

        /// <summary>
        /// The terminal of parts (issue #1416): whether its hall takes international
        /// flights (passport control, decision AT2); a rail hub under the hall; the car
        /// park's spaces (0: sized to the terminal's passengers). The hall, its
        /// processors, the gates, the kerb and the car park are sized from
        /// <see cref="TerminalPassengersPerHour"/>.
        /// </summary>
        public bool International, RailHub;
        public int CarParkSpaces;

        /// <summary>
        /// Concourses (issue #1450; <c>AirportPresets.Concourses.cs</c>): how many
        /// piers reach out from the hall towards the runway, or how many satellites
        /// stand in rows on the apron before it, the contact and MARS stands shared
        /// out along their sides (0 of both: they stand along the hall). The
        /// satellites are reached by underground people movers, or by walkways
        /// under the apron without <see cref="PeopleMover"/>.
        /// </summary>
        public int Piers, Satellites;
        public bool PeopleMover;

        /// <summary>Whether its contact stands are at piers or satellites.</summary>
        public bool HasConcourses => Piers > 0 || Satellites > 0;

        // ---- Seaplane bases (kind = "seaplane-base", #1424): see SeaplanePresets. The lane's range is min_runway_m, max_runway_m and default_runway_m.

        /// <summary>The aircraft it is designed for, as &lt;package id&gt;/&lt;asset id&gt;.</summary>
        public string DesignAircraft;

        /// <summary>The waterlane's width, metres (0: the rules' preferred); how many parallel lanes and the distance between them.</summary>
        public int LaneWidthM, Lanes = 1, LaneSpacingM = 400;

        /// <summary>Floating berths and the widest wingspan each takes; a ramp; the fuel dock's places (0: none); turning basins (0 to 2); a windsock; night flights.</summary>
        public int Berths, BerthSpanM = SeaplanePartCatalog.DefaultBerthSpanM, FuelDockPlaces, TurningBasins = 2;
        public bool Ramp, Windsock = true, NightOps;

        // ---- heliports and vertiports (#1423, kind heliport): what <see cref="HeliportPresets.Build"/> lays out.

        /// <summary>The design helicopter's length D, metres, and how many pads (in a row across the first path), each with this many approach paths (spread over 180°).</summary>
        public float PadDM = 13f;
        public int Pads = 1, Paths = 2;

        /// <summary>The pads' height above the ground, metres (0: on the ground), the facility whose roof they are (<see cref="HeliHost"/>) and its lift and stair core.</summary>
        public float PadHeightM;
        public HeliHost Host;
        public bool Lift, Stair;

        /// <summary>A vertiport (the vertical box, chargers), its stands (all pads together), the power of the charger at each (kW; 0: none) and fire cover of the category the pad's D needs.</summary>
        public bool Vertiport;
        public int HeliStands, ChargerKw;
        public bool FireCover;

        /// <summary>Every stand it lays out.</summary>
        public int Stands => ContactStands + MarsStands + WalkOutStands + RemoteStands;
    }

    /// <summary>
    /// The ready-made airports (decision AC10), package data (the base game's:
    /// a general-aviation airfield, a regional airport, a low-cost airport, an
    /// international airport and a hub to start from). Each is laid out the
    /// same way, by the code tables (<see cref="AerodromeCode"/>): the runway;
    /// a parallel taxiway at the Annex 14 separation with a link at each end
    /// and its rapid exits; the stands in a row beyond the taxiway's object
    /// clearance, contact stands in the middle and the rest either side; the
    /// terminal behind them (or piers and satellites between them,
    /// <c>AirportPresets.Concourses.cs</c>); the tower and the fire station at the apron's
    /// ends; the fuel, de-icing pad and hangar beyond.
    /// </summary>
    public static partial class AirportPresets
    {
        /// <summary>The airport presets in play, in catalogue order (what the airport tool offers).</summary>
        public static IReadOnlyList<AirportPreset> All => OfKind(AirportPresetKind.Airport);

        /// <summary>The heliport and vertiport presets in play, in catalogue order (#1423).</summary>
        public static IReadOnlyList<AirportPreset> Heliports => OfKind(AirportPresetKind.Heliport);

        /// <summary>The presets of one kind, in catalogue order (airports, heliports: #1423, seaplane bases: #1424).</summary>
        public static IReadOnlyList<AirportPreset> OfKind(AirportPresetKind kind)
        {
            var list = new List<AirportPreset>();
            foreach (AirportPreset p in OpenSquare.Core.Transport.TransportContent.Current.AirportPresets.All)
            {
                if (p.Kind == kind) list.Add(p);
            }

            return list;
        }

        public static AirportPreset Find(string id)
        {
            foreach (AirportPreset p in OpenSquare.Core.Transport.TransportContent.Current.AirportPresets.All)
            {
                if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) return p;
            }

            return null;
        }

        /// <summary>The most stands a preset lays out.</summary>
        public const int MaxStands = 200;

        /// <summary>
        /// What is wrong with a preset read from a file, by the code's rules
        /// (Annex 14, <see cref="AerodromeCode"/>): a kind not built yet, a
        /// runway range out of order, a letter the runway's code number has no
        /// separations for, stands of a bigger letter than the runway, MARS
        /// stands below code E, rapid exits off a code 3 or 4 runway, a
        /// hydrant without a fuel farm or stands it reaches, or counts out of range.
        /// </summary>
        public static void Check(AirportPreset p, List<string> problems)
        {
            if (p.Kind == AirportPresetKind.SeaplaneBase)
            {
                SeaplanePresets.Check(p, problems);
                return;
            }

            if (p.Kind == AirportPresetKind.Heliport)
            {
                HeliportPresets.Check(p, problems);
                return;
            }

            if (p.Kind != AirportPresetKind.Airport) problems.Add("unknown preset kind");
            if (string.IsNullOrEmpty(p.TypeId)) problems.Add("an airport preset needs 'type_id'");
            if (!(p.MinRunwayM >= Airports.RunwayStepM * 2 && p.MinRunwayM <= p.DefaultRunwayM && p.DefaultRunwayM <= p.MaxRunwayM && p.MaxRunwayM <= 6_000))
                problems.Add($"runway lengths must be {Airports.RunwayStepM * 2} <= min_runway_m <= default_runway_m <= max_runway_m <= 6000");
            int code = AerodromeCode.NumberOfLength(Math.Max(1, p.MinRunwayM));
            if (AerodromeCode.TaxiwayToRunway(p.Letter, code, p.Approach != ApproachKind.Visual) <= 0f)
                problems.Add($"a code {code} runway does not take letter {p.Letter} (Annex 14 gives it no taxiway separation): raise min_runway_m or lower 'letter'");
            if (p.ContactLetter > p.Letter) problems.Add($"'contact_letter' {p.ContactLetter} is bigger than the runway's letter {p.Letter}");
            if (p.RemoteLetter > p.Letter) problems.Add($"'remote_letter' {p.RemoteLetter} is bigger than the runway's letter {p.Letter}");
            if (p.MarsStands > 0 && p.Letter < CodeLetter.E) problems.Add("MARS stands are code E: they need a runway of letter e or f");
            if (p.RapidExits > 2) problems.Add("'rapid_exits' is 0, 1 or 2");
            if (p.RapidExits > 0 && code < 3) problems.Add($"rapid exits are for code 3 and 4 runways (min_runway_m {p.MinRunwayM} is code {code})");
            if (p.Stands < 1 || p.Stands > MaxStands) problems.Add($"an airport has 1 to {MaxStands} stands");
            if (p.FireCategory > 10) problems.Add("'fire_category' is 0 to 10");
            if (p.TowerM > 150) problems.Add("'tower_m' is 0 to 150");
            if (p.Hydrant && (p.FuelFarmM3 <= 0 || p.ContactStands + p.MarsStands == 0)) problems.Add("a hydrant needs a fuel farm and contact or MARS stands");
            if (p.Refuellers > 50) problems.Add("'refuellers' is 0 to 50");
            if (p.GseYards < -1 || p.GseYards > 20) problems.Add("'gse_yards' is -1 (by the stands), or 0 to 20");
            if (p.GseElectricPct < 0 || p.GseElectricPct > 100) problems.Add("'gse_electric_pct' is 0 to 100");
            // Issue #1418: an instrument kit needs an instrument runway, CAT II and III a precision one.
            if (p.Navaids != AtcKitLevel.None && p.Approach == ApproachKind.Visual) problems.Add("'navaids' needs an instrument runway ('approach' non-precision or precision)");
            if (p.Navaids >= AtcKitLevel.Cat1 && p.Approach != ApproachKind.Precision) problems.Add("'navaids' cat1 and up needs 'approach' precision");
            if (p.Afis && p.TowerM > 0) problems.Add("'afis' is for an airport without a tower ('tower_m' 0)");
            if (p.CarParkSpaces < 0 || p.CarParkSpaces > 100_000) problems.Add("'car_park_spaces' is 0 to 100000");
            if ((p.International || p.RailHub || p.CarParkSpaces > 0) && p.TerminalPassengersPerHour <= 0) problems.Add("'international', 'rail_hub' and 'car_park_spaces' need a terminal (terminal_passengers_per_hour)");
            CheckConcourses(p, problems);
            if (p.FuelTankers < 0 || p.FuelTankers > 100) problems.Add("'fuel_tankers' is 0 to 100");
            if ((p.FuelTankers > 0 || p.FuelPipeline) && p.FuelFarmM3 <= 0) problems.Add("'fuel_tankers' and 'fuel_pipeline' bring fuel to a farm: set 'fuel_farm_m3'");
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
            float front = sep + Math.Max(paved, AerodromeCode.TaxiwayToObject(preset.Letter));

            // Piers or satellites (issue #1450) take the contact and MARS stands; the row then stands either side of the piers, or behind the satellites.
            Concourses concourses = preset.HasConcourses ? LayOutConcourses(preset, rw, code, sep, paved, front, across, facing, P, Add, plan) : null;
            float rowTail = concourses?.RowTail ?? front;
            var row = new List<(StandKind kind, CodeLetter letter)>();
            if (concourses == null)
            {
                for (int i = 0; i < preset.ContactStands; i++) row.Add((StandKind.Contact, preset.ContactLetter));
                for (int i = 0; i < preset.MarsStands; i++) row.Add((StandKind.Mars, CodeLetter.E));
            }

            var outer = new List<(StandKind kind, CodeLetter letter)>();
            for (int i = 0; i < preset.WalkOutStands; i++) outer.Add((StandKind.WalkOut, preset.ContactLetter));
            for (int i = 0; i < preset.RemoteStands; i++) outer.Add((StandKind.Remote, preset.RemoteLetter));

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
            if (rowDepth <= 0f && concourses == null) rowDepth = AerodromeCode.StandDepth(preset.ContactLetter);

            (float w, float d) terminal = (0f, 0f);
            TerminalPlan hall = default;
            if (preset.TerminalPassengersPerHour > 0)
            {
                // The processor hall (issue #1416), sized for the terminal's passengers and as wide as the contact stands' row.
                hall = PlanHall(preset, concourses?.HallWidth ?? rowWidth);
                terminal = (hall.Width, hall.Depth);
            }

            var standAt = new List<(float along, (StandKind kind, CodeLetter letter) k)>();
            float a0 = -rowWidth * 0.5f;
            foreach (var k in row)
            {
                standAt.Add((a0 + Width(k) * 0.5f, k));
                a0 += Width(k);
            }

            float right = concourses?.RowFrom ?? Math.Max(rowWidth, terminal.w) * 0.5f, left = -right;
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
            if (preset.Piers > 0) PierRowAprons(preset, standAt, sep + paved, rowTail + rowDepth, Width, P, Add);
            else if (standAt.Count > 0)
            {
                float lo = standAt[0].along - Width(standAt[0].k) * 0.5f, hi = standAt[standAt.Count - 1].along + Width(standAt[standAt.Count - 1].k) * 0.5f;
                var apron = new AirportPart { Kind = AirportPartKind.Apron, Letter = preset.Letter };
                float from = concourses?.RowApronFrom ?? sep + paved;
                apron.Points.Add(P(lo, from));
                apron.Points.Add(P(hi, from));
                apron.Points.Add(P(hi, rowTail + rowDepth));
                apron.Points.Add(P(lo, rowTail + rowDepth));
                Add(apron);
            }

            float behind = Math.Max(concourses?.Behind ?? 0f, rowTail + rowDepth);
            float apronHalf = Math.Max(concourses?.HalfWidth ?? 0f, Math.Max(Math.Abs(left), Math.Abs(right)));
            // The head-of-stand apron road and the yards beyond the terminal's ends (#1417 follow-up).
            float roadBand = preset.Piers > 0
                ? PierRoads(preset, plan, concourses, standAt, rowTail, behind, Width, Depth, terminal.w, P, Add, facing)
                : HeadRoad(preset, plan, standParts, standAt, rowTail, Width, Depth, terminal.w, P, Add, facing);
            if (preset.TerminalPassengersPerHour > 0)
            {
                var stands = new List<(float along, AirportPart stand)>();
                for (int i = 0; i < standParts.Count; i++) stands.Add((standAt[i].along, standParts[i]));
                LayOutTerminal(preset, hall, stands, behind + 5f + roadBand, facing, YardsReach(plan, rw, concourses?.Behind ?? 0f), P, Add);
                if (concourses != null) JoinConcourses(preset, concourses, behind + 5f + roadBand, hall, facing, P, Add);
            }

            AirportPart Building(AirportPartKind kind, float along, float acrossM, Action<AirportPart> fill = null)
            {
                var b = new AirportPart { Kind = kind, HeadingDeg = facing, Letter = preset.Letter };
                fill?.Invoke(b);
                (float bx2, float bz2) = AirportPartCatalog.Size(b);
                b.Points.Add(P(along, acrossM + bz2 * 0.5f));
                return Add(b);
            }

            float clear = front;
            if (preset.TowerM > 0) Building(AirportPartKind.Tower, apronHalf + 60f, clear + 10f, b => b.Value = preset.TowerM);
            if (preset.FireCategory > 0) Building(AirportPartKind.FireStation, -(apronHalf + 60f), clear, b => b.Value = preset.FireCategory);
            float fuelAlong = -(apronHalf + 140f);
            if (preset.FuelFarmM3 > 0)
            {
                // Its tanks (15 m) stay under the transitional surface, which rises 1 in 7 from the strip's edge: it is set back far enough (a limit, #1420).
                float farmAcross = Math.Max(behind, AerodromeCode.StripHalfWidth(code, preset.Approach) + 15f * 7f + 10f);
                AirportPart farm = Building(AirportPartKind.FuelFarm, fuelAlong - 60f, farmAcross, b =>
                {
                    b.Value = preset.FuelFarmM3;
                    b.Set(AirportPart.Bunded, true);
                });
                if (preset.FuelTankers > 0) Building(AirportPartKind.FuelRack, fuelAlong - 125f, farmAcross, b => { b.Count = Math.Max(1, (preset.FuelTankers + 3) / 4); b.Value = preset.FuelTankers; });
                if (preset.FuelPipeline)
                {
                    // The pipeline runs out behind the farm, away from the runway, to the supplier.
                    var pipe = new AirportPart { Kind = AirportPartKind.FuelPipeline };
                    pipe.Points.Add(farm.At);
                    pipe.Points.Add(P(fuelAlong - 60f, farmAcross + 2_000f));
                    Add(pipe);
                }

                if (preset.Hydrant)
                {
                    // The hydrant line from the farm along the back of the stands to the far one.
                    var line = new AirportPart { Kind = AirportPartKind.HydrantLine };
                    line.Points.Add(farm.At);
                    line.Points.Add(P(fuelAlong - 60f, behind - 5f));
                    line.Points.Add(P(apronHalf, behind - 5f));
                    Add(line);
                    if (concourses != null) ConcourseHydrants(concourses, behind - 5f, P, Add);
                }
            }

            if (preset.Refuellers > 0) Building(AirportPartKind.BowserBay, fuelAlong + 40f, behind + 10f, b => b.Count = preset.Refuellers);
            if (preset.DeIcingPad) Building(AirportPartKind.DeIcingPad, -half + 260f, sep + paved + 10f, b => b.Letter = preset.Letter >= CodeLetter.E ? CodeLetter.E : preset.Letter);
            if (preset.Hangar) Building(AirportPartKind.Hangar, apronHalf + 200f, clear + 10f);
            float strip = AerodromeCode.StripHalfWidth(code, preset.Approach);
            // A lit windsock on a mast where the airport works at night (issue #1418).
            var sock = new AirportPart { Kind = AirportPartKind.Windsock, Value = preset.TowerM > 0 || preset.Afis ? 1 : 0 };
            sock.Points.Add(P(-half + 300f, -(strip - 15f)));
            Add(sock);

            // Air traffic control and navigation aids (issue #1418).
            if (preset.Afis && preset.TowerM <= 0) Building(AirportPartKind.AfisUnit, apronHalf + 60f, clear + 10f);
            AtcParts.AddKit(preset.Navaids, preset.Radar, rw, r, s, P(apronHalf + 100f, clear + 10f), Add);
            return plan;
        }

        /// <summary>
        /// Where a preset's apron road runs beyond the head of the stands, metres, and
        /// how much room it takes before the terminal: one lane under the bridges, in
        /// the 5 m between the deepest stand's head and the hall, so the bridges still
        /// reach their gates (#1416's bridge reach).
        /// </summary>
        public const float HeadRoadM = 2.5f, HeadRoadBandM = 0f;

        /// <summary>
        /// A preset's ground handling (issue #1417 follow-up, decisions AG3, AG4): an
        /// apron road along the heads of the stands that need one, stepping with their
        /// depths, and yards (one for each of the rules' yard stands, unless the preset
        /// says) just behind it beyond the terminal's ends, right then left, their
        /// gates on the road. The room it takes before the terminal, metres (0 without a road).
        /// </summary>
        static float HeadRoad(AirportPreset preset, AirportPlan plan, List<AirportPart> standParts, List<(float along, (StandKind kind, CodeLetter letter) k)> standAt,
            float rowTail, Func<(StandKind kind, CodeLetter letter), float> width, Func<(StandKind kind, CodeLetter letter), float> depth, float terminalWidth,
            Func<float, float, (float x, float z)> at, Func<AirportPart, AirportPart> add, float facing)
        {
            AerodromeRules rules = AerodromeRules.Current;
            int needing = 0;
            foreach (AirportPart s in standParts)
            {
                if (GroundService.NeedsRoad(s, rules)) needing++;
            }

            if (needing == 0 || standAt.Count == 0) return 0f;
            int yards = preset.GseYards >= 0 ? preset.GseYards : (needing + Math.Max(1, rules.HandlingYardStands) - 1) / Math.Max(1, rules.HandlingYardStands);
            (float w, float d) yardSize = AirportHandling.YardSize(rules.HandlingYardStands);
            var yardAlong = new List<float>();
            float termHalf = terminalWidth * 0.5f;
            for (int i = 0; i < yards; i++)
            {
                float off = termHalf + yardSize.w * 0.5f + 10f + (i / 2) * (yardSize.w + 10f);
                yardAlong.Add(i % 2 == 0 ? off : -off);
            }

            // The road: across each stand at its head, stepping where the depth changes, on to the outermost yard.
            var road = new AirportPart { Kind = AirportPartKind.ServiceRoad, Count = 1 };
            float lo = standAt[0].along - width(standAt[0].k) * 0.5f, hi = standAt[standAt.Count - 1].along + width(standAt[standAt.Count - 1].k) * 0.5f;
            foreach (float y in yardAlong)
            {
                lo = Math.Min(lo, y - yardSize.w * 0.5f);
                hi = Math.Max(hi, y + yardSize.w * 0.5f);
            }

            float firstHead = rowTail + depth(standAt[0].k) + HeadRoadM, lastHead = rowTail + depth(standAt[standAt.Count - 1].k) + HeadRoadM;
            road.Points.Add(at(lo, firstHead));
            float prev = firstHead;
            foreach ((float along, var k) in standAt)
            {
                float head = rowTail + depth(k) + HeadRoadM;
                float a0 = along - width(k) * 0.5f, a1 = along + width(k) * 0.5f;
                if (Math.Abs(head - prev) > 0.01f)
                {
                    road.Points.Add(at(a0, prev));
                    road.Points.Add(at(a0, head));
                }

                prev = head;
            }

            road.Points.Add(at(hi, lastHead));
            // Drop points on the straight between their neighbours.
            for (int i = road.Points.Count - 2; i > 0; i--)
            {
                (float x0, float z0) = road.Points[i - 1];
                (float x1, float z1) = road.Points[i];
                (float x2, float z2) = road.Points[i + 1];
                if (Math.Abs((x1 - x0) * (z2 - z0) - (z1 - z0) * (x2 - x0)) < 0.5f) road.Points.RemoveAt(i);
            }

            add(road);
            int chargers = AirportHandling.ChargersFor(0, preset.GseElectricPct, rules);
            foreach (float y in yardAlong)
            {
                // Its gate on the road's far side, facing the stands.
                float head = HeadOf(y);
                var yard = new AirportPart { Kind = AirportPartKind.GseYard, HeadingDeg = facing, Count = chargers };
                yard.Points.Add(at(y, head + 1.75f + 2f + yardSize.d * 0.5f));
                AirportPart placed = add(yard);
                plan.SetYard(placed.Id, new YardSetting { HandlerId = 0, ElectricPct = preset.GseElectricPct, FleetPct = 100 });
            }

            return HeadRoadBandM;

            float HeadOf(float along)
            {
                // The road's line across at that place: the stand there, else the nearer end's.
                foreach ((float a, var k) in standAt)
                {
                    if (along >= a - width(k) * 0.5f && along <= a + width(k) * 0.5f) return rowTail + depth(k) + HeadRoadM;
                }

                return along < standAt[0].along ? firstHead : lastHead;
            }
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
            // It keeps version 1's counted vehicles (no apron roads needed) until the player adds a yard (#1417 follow-up).
            plan.Ground = AirportGround.Counted;

            // The kit the old type took for granted (issue #1418): its windsock lit, a precision type an ILS and CAT I
            // lights at end A, radar and ADS-B/MLAT; a non-precision one RNAV procedures and ADS-B/MLAT. Open and free.
            foreach (AirportPart sock in plan.Of(AirportPartKind.Windsock)) sock.Value = 1;
            int legacySide = layout.Side;
            AtcParts.AddKit(type.PrecisionApproach ? AtcKitLevel.Cat1 : AtcKitLevel.Rnav, type.PrecisionApproach, rw, r, legacySide,
                layout.Point(apronHalf + 100f, layout.StandsAcross), p => plan.Add(p));
            if (!type.PrecisionApproach)
            {
                var mlat = new AirportPart { Kind = AirportPartKind.AdsbMlat };
                mlat.Points.Add(layout.Point(-rw.LengthM * 0.25f, -(AerodromeCode.StripHalfWidth(AerodromeCode.NumberOfLength(rw.LengthM), approach) + 200f)));
                plan.Add(mlat);
            }

            return plan;
        }
    }
}
