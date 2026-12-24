using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// Presets with piers and satellites (issue #1450; docs/AVIATION.md
    /// "Presets"). <b>Piers</b> reach out from the hall's airside face towards
    /// the runway, stands nose in along both sides; a taxiway runs from the
    /// parallel one down each side of every pier, two piers sharing the one
    /// between them. <b>Satellites</b> stand in rows parallel to the runway
    /// between it and the hall, stands along both long sides, a taxiway behind
    /// each row joined to the parallel one at both ends; people movers (or
    /// walkways) run under the aprons from the hall to each in turn. Clearances
    /// are the code tables' (<see cref="AerodromeCode.TaxiwayToObject"/>); each
    /// gate stands at its stand's head within the bridges' reach; apron roads run
    /// along the heads, with the yards their stands need.
    /// </summary>
    public static partial class AirportPresets
    {
        /// <summary>The most piers, and satellites, of a preset.</summary>
        public const int MaxPiers = 8, MaxSatellites = 6;

        /// <summary>From a stand's head to the building it noses in to, metres: one lane of apron road (<see cref="HeadRoadM"/>), as along a hall.</summary>
        const float HeadGapM = 5f;

        /// <summary>Room between two yards, or a yard and what stands beside it, metres.</summary>
        const float YardGapM = 10f;

        /// <summary>How far before the end of a pier's stands the taxiway beside them ends, metres: about their last stand's middle, clear of the yards by the hall.</summary>
        const float LaneShortM = 36f;

        /// <summary>A satellite as measured: its middle and half its width along the runway, its faces, its stands' sides (towards the runway, towards the hall) and its yards' middles along.</summary>
        sealed class SatelliteRow
        {
            public float Face, Back, Half, Lane;
            public readonly List<(StandKind kind, CodeLetter letter)>[] Sides = { new List<(StandKind, CodeLetter)>(), new List<(StandKind, CodeLetter)>() };
            public readonly List<float> Yards = new List<float>();
            public float Mid => (Face + Back) * 0.5f;
        }

        /// <summary>A preset's piers or satellites, measured in the runway's frame (metres along it from its middle, and across towards the hall).</summary>
        sealed class Concourses
        {
            /// <summary>The widest stands' letter: the taxiways' between them and the piers'.</summary>
            public CodeLetter Letter;

            /// <summary>Half the ground they take along the runway, their outer taxiways' pavement included; those taxiways' distance along.</summary>
            public float HalfWidth, OuterLane;

            /// <summary>Where the remote (and walk-out) stands' tails are and how far along they start; where their apron starts across; the ground behind the concourses.</summary>
            public float RowTail, RowFrom, RowApronFrom, Behind;

            /// <summary>The width the hall needs for its piers.</summary>
            public float HallWidth;

            // Piers.
            public readonly List<float> PierAlong = new List<float>(), Lanes = new List<float>();
            public List<(StandKind kind, CodeLetter letter)>[] PierSides;
            public float PierHalf, Tip, PierLength;

            public readonly List<SatelliteRow> Satellites = new List<SatelliteRow>();
        }

        static CodeLetter LetterOf((StandKind kind, CodeLetter letter) s) => s.kind == StandKind.Mars ? (CodeLetter)Math.Max((int)CodeLetter.E, (int)s.letter) : s.letter;

        static float WidthOf((StandKind kind, CodeLetter letter) s) => AerodromeCode.StandWidth(LetterOf(s));

        static float DepthOf((StandKind kind, CodeLetter letter) s) => AerodromeCode.StandDepth(LetterOf(s)) + AerodromeRules.Current.StagingStripM;

        static float WidthOf(List<(StandKind kind, CodeLetter letter)> side)
        {
            float w = 0f;
            foreach (var s in side) w += WidthOf(s);
            return w;
        }

        static float DepthOf(List<(StandKind kind, CodeLetter letter)> side)
        {
            float d = 0f;
            foreach (var s in side) d = Math.Max(d, DepthOf(s));
            return d;
        }

        /// <summary>The yards a preset has for so many stands that need apron roads: its own count, or one for each of the rules' yard stands.</summary>
        static int YardsFor(AirportPreset preset, int needing)
        {
            int each = Math.Max(1, AerodromeRules.Current.HandlingYardStands);
            return needing <= 0 || preset.GseYards == 0 ? 0 : preset.GseYards > 0 ? preset.GseYards : (needing + each - 1) / each;
        }

        static int NeedingRoads(List<(StandKind kind, CodeLetter letter)> side)
        {
            int n = 0;
            foreach (var s in side)
            {
                if (LetterOf(s) >= AerodromeRules.Current.HandlingRoadLetter) n++;
            }

            return n;
        }

        /// <summary>
        /// Measures a preset's piers or satellites: the parallel taxiway at
        /// <paramref name="sep"/> metres across, the first ground clear of it at
        /// <paramref name="front"/>, the runway strip's edge at <paramref name="strip"/>
        /// (the buildings stay under the transitional surface).
        /// </summary>
        static Concourses Measure(AirportPreset preset, float front, float strip)
        {
            // MARS stands first, so each side has its share of the wide ones; then the contact stands.
            var stands = new List<(StandKind kind, CodeLetter letter)>();
            for (int i = 0; i < preset.MarsStands; i++) stands.Add((StandKind.Mars, CodeLetter.E));
            for (int i = 0; i < preset.ContactStands; i++) stands.Add((StandKind.Contact, preset.ContactLetter));
            var c = new Concourses();
            foreach (var s in stands) c.Letter = (CodeLetter)Math.Max((int)c.Letter, (int)LetterOf(s));
            float clear = AerodromeCode.TaxiwayToObject(c.Letter), paved = AerodromeCode.TaxiwayWithShoulders(c.Letter) * 0.5f;
            if (preset.Piers > 0)
            {
                int piers = preset.Piers;
                c.PierSides = new List<(StandKind, CodeLetter)>[piers * 2];
                for (int i = 0; i < c.PierSides.Length; i++) c.PierSides[i] = new List<(StandKind, CodeLetter)>();
                for (int i = 0; i < stands.Count; i++) c.PierSides[i % c.PierSides.Length].Add(stands[i]);
                var pier = new AirportPart { Kind = AirportPartKind.Pier, Letter = c.Letter };
                c.PierHalf = AirportTerminals.PierWidth(pier) * 0.5f;
                float depth = 0f;
                foreach (var side in c.PierSides)
                {
                    c.PierLength = Math.Max(c.PierLength, WidthOf(side));
                    depth = Math.Max(depth, DepthOf(side));
                }

                // Two piers share the taxiway between them; its half of the clearance either side.
                float lane = c.PierHalf + HeadGapM + depth + clear;
                for (int i = 0; i < piers; i++) c.PierAlong.Add((i - (piers - 1) * 0.5f) * 2f * lane);
                for (int i = 0; i <= piers; i++) c.Lanes.Add((i - piers * 0.5f) * 2f * lane);
                c.Tip = Math.Max(front + c.PierHalf, strip + AirportTerminals.HeightOf(pier) * 7f + 1f);
                c.OuterLane = piers * lane;
                c.HalfWidth = c.OuterLane + paved;
                c.HallWidth = 2f * (c.PierAlong[piers - 1] + c.PierHalf);
                c.RowTail = front;
                c.RowFrom = c.OuterLane + clear + YardGapM;
                c.Behind = c.Tip + c.PierLength + HeadGapM;
                return c;
            }

            int rows = Math.Max(1, preset.Satellites);
            for (int i = 0; i < rows; i++) c.Satellites.Add(new SatelliteRow());
            for (int i = 0; i < stands.Count; i++)
            {
                int side = i % (rows * 2);
                c.Satellites[side / 2].Sides[side % 2].Add(stands[i]);
            }

            float tail = front, yardWidth = AirportHandling.YardSize(AerodromeRules.Current.HandlingYardStands).x, reach = 0f;
            foreach (SatelliteRow sat in c.Satellites)
            {
                sat.Half = Math.Max(3, (int)Math.Ceiling(Math.Max(WidthOf(sat.Sides[0]), WidthOf(sat.Sides[1])) / AirportTerminals.BayM - 0.01f)) * AirportTerminals.BayM * 0.5f;
                sat.Face = Math.Max(tail + DepthOf(sat.Sides[0]) + HeadGapM, strip + AirportTerminals.HeightOf(SatelliteOf(sat)) * 7f + 1f);
                sat.Back = sat.Face + AirportTerminals.BayDepthM;
                sat.Lane = sat.Back + HeadGapM + DepthOf(sat.Sides[1]) + clear;
                tail = sat.Lane + clear;
                reach = Math.Max(reach, sat.Half + YardGapM);
                int yards = YardsFor(preset, NeedingRoads(sat.Sides[0]) + NeedingRoads(sat.Sides[1]));
                for (int i = 0; i < yards; i++)
                {
                    float off = sat.Half + YardGapM + yardWidth * 0.5f + (i / 2) * (yardWidth + YardGapM);
                    sat.Yards.Add(i % 2 == 0 ? off : -off);
                    reach = Math.Max(reach, off + yardWidth * 0.5f);
                }
            }

            c.OuterLane = reach + clear;
            c.HalfWidth = c.OuterLane + paved;
            c.RowTail = c.Behind = tail;
            c.RowApronFrom = tail - clear + paved;
            return c;
        }

        static AirportPart SatelliteOf(SatelliteRow sat) =>
            new AirportPart { Kind = AirportPartKind.Satellite, SizeX = sat.Half * 2f, SizeZ = AirportTerminals.BayDepthM, Value = 2 };

        /// <summary>What is wrong with a preset's piers and satellites (<see cref="Check"/>): both at once, too many, a side without a stand, no terminal, walk-out stands beside piers, or more ground than the shortest runway's.</summary>
        static void CheckConcourses(AirportPreset p, List<string> problems)
        {
            if (p.PeopleMover && p.Satellites <= 0) problems.Add("'people_mover' needs satellites");
            if (p.Piers == 0 && p.Satellites == 0) return;
            if (p.Piers < 0 || p.Piers > MaxPiers || p.Satellites < 0 || p.Satellites > MaxSatellites)
            {
                problems.Add($"'piers' is 0 to {MaxPiers} and 'satellites' 0 to {MaxSatellites}");
                return;
            }

            if (p.Piers > 0 && p.Satellites > 0) problems.Add("a preset has 'piers' or 'satellites', not both");
            if (p.TerminalPassengersPerHour <= 0) problems.Add("'piers' and 'satellites' need a terminal (terminal_passengers_per_hour)");
            if (p.ContactStands + p.MarsStands < 2 * Math.Max(p.Piers, p.Satellites)) problems.Add("each side of a pier or satellite needs a contact or MARS stand");
            if (p.Piers > 0 && p.WalkOutStands > 0) problems.Add("walk-out stands do not go with 'piers': make them remote");
            if (p.Stands > MaxStands) return;
            float half = Measure(p, 0f, 0f).HalfWidth;
            if (2f * half > p.MinRunwayM) problems.Add($"the piers or satellites take {2f * half:0} m along the runway: raise 'min_runway_m' or lower the stands");
        }

        /// <summary>Lays out a preset's piers' or satellites' stands, taxiways, aprons and gates, the satellites with their roads and yards; the piers and the connectors follow once the hall stands (<see cref="JoinConcourses"/>).</summary>
        static Concourses LayOutConcourses(AirportPreset preset, AirportRunway rw, int code, float sep, float paved, float front, float across, float facing,
            Func<float, float, (float x, float z)> at, Func<AirportPart, AirportPart> add, AirportPlan plan)
        {
            Concourses c = Measure(preset, front, AerodromeCode.StripHalfWidth(code, preset.Approach));

            void StandAt((StandKind kind, CodeLetter letter) k, float along, float acrossM, float nose, float gateAlong, float gateAcross)
            {
                var st = new AirportPart
                {
                    Kind = AirportPartKind.Stand, Stand = k.kind, Letter = k.letter, HeadingDeg = AirportRunway.NormaliseDegrees(nose),
                    Bridges = (byte)(k.kind == StandKind.Mars || k.letter >= CodeLetter.D ? 2 : 1),
                };
                st.Set(AirportPart.Hydrant, preset.Hydrant);
                st.Points.Add(at(along, acrossM));
                add(st);
                var gate = new AirportPart { Kind = AirportPartKind.GateLounge, Letter = LetterOf(k), HeadingDeg = AirportRunway.NormaliseDegrees(nose + 180f) };
                gate.Points.Add(at(gateAlong, gateAcross));
                add(gate);
            }

            void Apron(float a0, float a1, float c0, float c1) => add(ApronOf(preset.Letter, at, a0, a1, c0, c1));

            if (preset.Piers > 0)
            {
                Apron(-c.HalfWidth, c.HalfWidth, sep + paved, c.Behind);
                foreach (float lane in c.Lanes) add(Line(AirportPartKind.Taxiway, c.Letter, at(lane, sep), at(lane, c.Tip + Math.Max(c.PierHalf, c.PierLength - LaneShortM))));
                for (int i = 0; i < c.PierSides.Length; i++)
                {
                    float pier = c.PierAlong[i / 2], sign = i % 2 == 0 ? 1f : -1f, from = c.Tip;
                    foreach (var k in c.PierSides[i])
                    {
                        float w = WidthOf(k), mid = from + w * 0.5f;
                        // Nose to the pier: against the runway's heading on the side towards end B.
                        StandAt(k, pier + sign * (c.PierHalf + HeadGapM + DepthOf(k) * 0.5f), mid, sign > 0f ? rw.HeadingDeg + 180f : rw.HeadingDeg, pier + sign * (c.PierHalf - 7f), mid);
                        from += w;
                    }
                }

                return c;
            }

            Apron(-c.HalfWidth, c.HalfWidth, sep + paved, c.RowApronFrom);
            float last = c.Satellites[c.Satellites.Count - 1].Lane;
            foreach (float side in new[] { -c.OuterLane, c.OuterLane }) add(Line(AirportPartKind.Taxiway, c.Letter, at(side, sep), at(side, last)));
            foreach (SatelliteRow sat in c.Satellites)
            {
                add(Line(AirportPartKind.Taxiway, c.Letter, at(-c.OuterLane, sat.Lane), at(c.OuterLane, sat.Lane)));
                AirportPart building = SatelliteOf(sat);
                building.HeadingDeg = facing;
                building.Letter = c.Letter;
                building.Points.Add(at(0f, sat.Mid));
                add(building);
                for (int i = 0; i < 2; i++)
                {
                    float from = -WidthOf(sat.Sides[i]) * 0.5f;
                    foreach (var k in sat.Sides[i])
                    {
                        float w = WidthOf(k), mid = from + w * 0.5f, off = HeadGapM + DepthOf(k) * 0.5f;
                        if (i == 0) StandAt(k, mid, sat.Face - off, across, mid, sat.Face + 7f);
                        else StandAt(k, mid, sat.Back + off, facing, mid, sat.Back - 7f);
                        from += w;
                    }
                }

                if (sat.Yards.Count == 0) continue;
                // One road round the satellite along its stands' heads, the side towards the runway on to its yards.
                float ring = sat.Half + HeadGapM - HeadRoadM, near = sat.Face - HeadRoadM, far = sat.Back + HeadRoadM;
                float lo = -ring, hi = ring, yardHalf = AirportHandling.YardSize(AerodromeRules.Current.HandlingYardStands).x * 0.5f;
                foreach (float y in sat.Yards)
                {
                    lo = Math.Min(lo, y - yardHalf);
                    hi = Math.Max(hi, y + yardHalf);
                }

                add(Road(at(lo, near), at(hi, near)));
                add(Road(at(-ring, near), at(-ring, far), at(ring, far), at(ring, near)));
                foreach (float y in sat.Yards) AddYard(preset, plan, y, near, facing, at, add);
            }

            return c;
        }

        /// <summary>The piers' own roads and yards, and the aprons and roads of the remote stands either side of them: a road along the hall's face, one up each side of every pier along its stands' heads and one round to the remote stands; the yards beyond the hall's ends. The room it takes before the hall, metres.</summary>
        static float PierRoads(AirportPreset preset, AirportPlan plan, Concourses c, List<(float along, (StandKind kind, CodeLetter letter) k)> standAt,
            float rowTail, float behind, Func<(StandKind kind, CodeLetter letter), float> width, Func<(StandKind kind, CodeLetter letter), float> depth, float hallWidth,
            Func<float, float, (float x, float z)> at, Func<AirportPart, AirportPart> add, float facing)
        {
            float faceRoad = behind + HeadRoadM, edge = c.PierHalf + HeadRoadM;
            int needing = 0;
            foreach (var side in c.PierSides) needing += NeedingRoads(side);
            foreach (var s in standAt) needing += LetterOf(s.k) >= AerodromeRules.Current.HandlingRoadLetter ? 1 : 0;
            if (needing == 0) return 0f;

            float lo = c.PierAlong[0] - edge, hi = c.PierAlong[c.PierAlong.Count - 1] + edge;
            foreach (float sign in new[] { -1f, 1f })
            {
                float outer = 0f, head = 0f;
                foreach ((float along, var k) in standAt)
                {
                    if (along * sign <= 0f) continue;
                    outer = Math.Max(outer, along * sign + width(k) * 0.5f);
                    head = Math.Max(head, rowTail + depth(k) + HeadRoadM);
                }

                if (outer <= 0f) continue;
                float down = c.RowFrom - YardGapM * 0.5f;
                add(Road(at(sign * outer, head), at(sign * down, head), at(sign * down, faceRoad)));
                if (sign < 0f) lo = Math.Min(lo, -down);
                else hi = Math.Max(hi, down);
            }

            int yards = YardsFor(preset, needing);
            float yardWidth = AirportHandling.YardSize(AerodromeRules.Current.HandlingYardStands).x;
            var yardAlong = new List<float>();
            for (int i = 0; i < yards; i++)
            {
                float off = hallWidth * 0.5f + YardGapM + yardWidth * 0.5f + (i / 2) * (yardWidth + YardGapM);
                yardAlong.Add(i % 2 == 0 ? off : -off);
                hi = Math.Max(hi, i % 2 == 0 ? off + yardWidth * 0.5f : hi);
                lo = Math.Min(lo, i % 2 == 0 ? lo : -off - yardWidth * 0.5f);
            }

            add(Road(at(lo, faceRoad), at(hi, faceRoad)));
            foreach (float pier in c.PierAlong)
            {
                foreach (float sign in new[] { -1f, 1f }) add(Road(at(pier + sign * edge, c.Tip), at(pier + sign * edge, faceRoad)));
            }

            foreach (float y in yardAlong) AddYard(preset, plan, y, faceRoad, facing, at, add);
            return 0f;
        }

        /// <summary>The remote stands' aprons either side of the piers, from the parallel taxiway's shoulder to their heads.</summary>
        static void PierRowAprons(AirportPreset preset, List<(float along, (StandKind kind, CodeLetter letter) k)> standAt, float from, float to,
            Func<(StandKind kind, CodeLetter letter), float> width, Func<float, float, (float x, float z)> at, Func<AirportPart, AirportPart> add)
        {
            foreach (float sign in new[] { -1f, 1f })
            {
                float a0 = float.MaxValue, a1 = float.MinValue;
                foreach ((float along, var k) in standAt)
                {
                    if (along * sign <= 0f) continue;
                    a0 = Math.Min(a0, along - width(k) * 0.5f);
                    a1 = Math.Max(a1, along + width(k) * 0.5f);
                }

                if (a0 < a1) add(ApronOf(preset.Letter, at, a0, a1, from, to));
            }
        }

        /// <summary>The piers, from the hall's face at <paramref name="face"/> metres across to their tips, or the connectors under the apron from the hall to the nearest satellite and on to the next.</summary>
        static void JoinConcourses(AirportPreset preset, Concourses c, float face, TerminalPlan hall, float facing, Func<float, float, (float x, float z)> at, Func<AirportPart, AirportPart> add)
        {
            foreach (float along in c.PierAlong)
            {
                AirportPart pier = Line(AirportPartKind.Pier, c.Letter, at(along, face + 2f), at(along, c.Tip));
                pier.HeadingDeg = facing;
                add(pier);
            }

            float from = face + hall.Depth * 0.5f;
            for (int i = c.Satellites.Count - 1; i >= 0; i--)
            {
                AirportPart link = Line(AirportPartKind.Connector, c.Letter, at(0f, from), at(0f, c.Satellites[i].Mid));
                link.Set(AirportPart.Tunnel, true);
                link.Set(AirportPart.PeopleMover, preset.PeopleMover);
                add(link);
                from = c.Satellites[i].Mid;
            }
        }

        /// <summary>The hydrant lines to the piers' and satellites' stands, from the one along the hall's face at <paramref name="mainAcross"/>.</summary>
        static void ConcourseHydrants(Concourses c, float mainAcross, Func<float, float, (float x, float z)> at, Func<AirportPart, AirportPart> add)
        {
            foreach (float along in c.PierAlong) add(Line(AirportPartKind.HydrantLine, c.Letter, at(along, mainAcross), at(along, c.Tip)));
            if (c.Satellites.Count == 0) return;
            add(Line(AirportPartKind.HydrantLine, c.Letter, at(0f, mainAcross), at(0f, c.Satellites[0].Mid)));
            foreach (SatelliteRow sat in c.Satellites) add(Line(AirportPartKind.HydrantLine, c.Letter, at(-sat.Half, sat.Mid), at(sat.Half, sat.Mid)));
        }

        static AirportPart Road(params (float x, float z)[] points)
        {
            var road = new AirportPart { Kind = AirportPartKind.ServiceRoad, Count = 1 };
            road.Points.AddRange(points);
            return road;
        }

        static AirportPart ApronOf(CodeLetter letter, Func<float, float, (float x, float z)> at, float a0, float a1, float c0, float c1)
        {
            var apron = new AirportPart { Kind = AirportPartKind.Apron, Letter = letter };
            apron.Points.Add(at(a0, c0));
            apron.Points.Add(at(a1, c0));
            apron.Points.Add(at(a1, c1));
            apron.Points.Add(at(a0, c1));
            return apron;
        }

        /// <summary>A yard with its gate on the road at <paramref name="roadAcross"/>, on the side away from the runway (as <see cref="HeadRoad"/>'s).</summary>
        static void AddYard(AirportPreset preset, AirportPlan plan, float along, float roadAcross, float facing, Func<float, float, (float x, float z)> at, Func<AirportPart, AirportPart> add)
        {
            AerodromeRules rules = AerodromeRules.Current;
            var yard = new AirportPart { Kind = AirportPartKind.GseYard, HeadingDeg = facing, Count = AirportHandling.ChargersFor(0, preset.GseElectricPct, rules) };
            yard.Points.Add(at(along, roadAcross + 1.75f + 2f + AirportHandling.YardSize(rules.HandlingYardStands).z * 0.5f));
            AirportPart placed = add(yard);
            plan.SetYard(placed.Id, new YardSetting { HandlerId = 0, ElectricPct = preset.GseElectricPct, FleetPct = 100 });
        }

        /// <summary>How far along the runway from its middle the vehicle yards reach towards end B, metres (0: none): the car park beside the hall stands beyond them.</summary>
        static float YardsReach(AirportPlan plan, AirportRunway rw, float fromAcross)
        {
            float reach = 0f;
            foreach (AirportPart y in plan.Of(AirportPartKind.GseYard))
            {
                rw.ToLocal(y.At.x, y.At.z, out float along, out float right);
                if (Math.Abs(right) < fromAcross) continue;   // a satellite's, far before the hall
                reach = Math.Max(reach, along + AirportPartCatalog.Size(y).x * 0.5f);
            }

            return reach;
        }
    }
}
