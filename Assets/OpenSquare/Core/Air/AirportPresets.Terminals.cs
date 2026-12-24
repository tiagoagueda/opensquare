using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>A preset's processor hall as sized (issue #1416): its footprint and levels, and its processors.</summary>
    public struct TerminalPlan
    {
        public float Width, Depth;
        public int Levels;
        public int CheckIn, BagDrops, Security, Passport, Reclaim, RetailM2;
        public bool WideBelts;
    }

    /// <summary>
    /// The terminal a preset lays out (issue #1416; docs/AVIATION.md "Terminals"):
    /// a linear processor hall behind the stands, sized for the preset's busy-hour
    /// passengers; its processors; a gate lounge at the head of each contact and
    /// MARS stand, a ground lounge for each walk-out stand and a bus gate for
    /// every two remote stands along its airside face; the kerb along its
    /// landside face; a car park beside it; and a rail hub under it where the
    /// preset asks for one.
    /// </summary>
    public static partial class AirportPresets
    {
        /// <summary>The passengers a flight brings that a preset's terminal is sized for [E]: a wide-body's 80 % of 350 seats where it has code D and up stands, an A320's of 180 at code C, a small commuter's below.</summary>
        static int PlanningLoad(AirportPreset p, out bool wide)
        {
            wide = p.MarsStands > 0 || (p.ContactStands + p.WalkOutStands > 0 && p.ContactLetter >= CodeLetter.D) || (p.RemoteStands > 0 && p.RemoteLetter >= CodeLetter.D);
            return wide ? 280 : p.Letter >= CodeLetter.C ? 144 : 20;
        }

        /// <summary>A preset's hall: its processors for its passengers (<see cref="AirportTerminals.Size"/>), one level up to 800 an hour and two above, one bay deep and two above, as wide as the floor needs and at least the contact stands' row.</summary>
        public static TerminalPlan PlanHall(AirportPreset preset, float rowWidth)
        {
            int pax = Math.Max(1, preset.TerminalPassengersPerHour);
            int ppm = PlanningLoad(preset, out bool wide);
            (int checkIn, int drops, int lanes, int desks, int belts, int shops) = AirportTerminals.Size(pax, ppm, preset.International, wide);
            var plan = new TerminalPlan
            {
                CheckIn = checkIn, BagDrops = drops, Security = lanes, Passport = desks, Reclaim = belts, RetailM2 = shops, WideBelts = wide,
                Levels = pax > 800 ? 2 : 1,
                Depth = pax > 800 ? 2 * AirportTerminals.BayDepthM : AirportTerminals.BayDepthM,
            };
            double area = (checkIn + drops) * 34.0 + lanes * 200.0 + desks * 25.0 + belts * (wide ? 700.0 : 400.0) + shops;
            double footprint = area / AerodromeRules.Current.UsableFloorShare / plan.Levels;
            float width = Math.Max(rowWidth, (float)(footprint / plan.Depth));
            plan.Width = Math.Max(3, (int)Math.Ceiling(width / AirportTerminals.BayM - 0.01f)) * AirportTerminals.BayM;
            return plan;
        }

        /// <summary>Lays out a preset's terminal (see the class) with its airside face at <paramref name="face"/> metres across from the runway's centre line, facing <paramref name="facing"/>; its car park clear of the vehicle yards beside it, which reach <paramref name="yardsReach"/> metres along.</summary>
        static void LayOutTerminal(AirportPreset preset, TerminalPlan hall, List<(float along, AirportPart stand)> stands, float face, float facing, float yardsReach,
            Func<float, float, (float x, float z)> at, Func<AirportPart, AirportPart> add)
        {
            AerodromeRules r = AerodromeRules.Current;
            AirportPart Part(AirportPartKind kind, float along, float across, Action<AirportPart> fill = null)
            {
                var p = new AirportPart { Kind = kind, HeadingDeg = facing, Letter = preset.ContactLetter };
                fill?.Invoke(p);
                p.Points.Add(at(along, across));
                return add(p);
            }

            float middle = face + hall.Depth * 0.5f;
            Part(AirportPartKind.ProcessorHall, 0f, middle, h =>
            {
                h.SizeX = hall.Width;
                h.SizeZ = hall.Depth;
                h.Value = hall.Levels;
                h.Set(AirportPart.International, preset.International);
            });

            void Module(AirportPartKind kind, int count, CodeLetter letter = CodeLetter.C)
            {
                if (count > 0) Part(kind, 0f, middle, m => { m.Count = count; m.Letter = letter; });
            }

            Module(AirportPartKind.CheckIn, hall.CheckIn);
            Module(AirportPartKind.BagDrop, hall.BagDrops);
            Module(AirportPartKind.Security, hall.Security);
            Module(AirportPartKind.Passport, hall.Passport);
            Module(AirportPartKind.Reclaim, hall.Reclaim, hall.WideBelts ? CodeLetter.E : CodeLetter.C);
            Module(AirportPartKind.Retail, hall.RetailM2);

            // The gates on the airside face: a lounge at each contact and MARS stand's head, ground lounges and bus gates spread along it.
            int walkOut = 0, remote = 0;
            foreach ((float along, AirportPart s) in stands)
            {
                if (s.Stand == StandKind.Contact || s.Stand == StandKind.Mars)
                {
                    CodeLetter letter = s.Stand == StandKind.Mars ? (CodeLetter)Math.Max((int)CodeLetter.E, (int)s.Letter) : s.Letter;
                    Part(AirportPartKind.GateLounge, along, face + 8f, g => g.Letter = letter);
                }
                else if (s.Stand == StandKind.WalkOut) walkOut++;
                else remote++;
            }

            void Spread(AirportPartKind kind, int n, float across, CodeLetter letter)
            {
                for (int i = 0; i < n; i++) Part(kind, -hall.Width * 0.5f + hall.Width * (i + 0.5f) / n, across, g => g.Letter = letter);
            }

            bool contactRow = stands.Exists(x => x.stand.Stand == StandKind.Contact || x.stand.Stand == StandKind.Mars);
            Spread(AirportPartKind.GateLounge, walkOut, face + (contactRow ? 24f : 8f), preset.ContactLetter);
            Spread(AirportPartKind.BusGate, (remote + 1) / 2, face + (contactRow || walkOut > 0 ? 24f : 8f) + 8f, preset.RemoteLetter);

            // The kerb along the landside face: as long as the busy hour needs (decision AT4), at least 40 m.
            float kerb = (float)Math.Max(40, Math.Ceiling(preset.TerminalPassengersPerHour * r.KerbMPerThousand / 1_000.0 / 10.0) * 10.0);
            float landside = face + hall.Depth + 8f;
            var line = new AirportPart { Kind = AirportPartKind.Kerb };
            line.Points.Add(at(-kerb * 0.5f, landside));
            line.Points.Add(at(kerb * 0.5f, landside));
            add(line);

            // A car park beside the hall: for the road share that parks, its days, the busy day's departures (multi-storey above 1 000 spaces).
            int spaces = preset.CarParkSpaces;
            if (spaces <= 0)
            {
                double need = preset.TerminalPassengersPerHour * Airports.BusyHoursPerDay / 2.0 * r.ParkSharePct / 100.0 * r.ParkStayDays;
                spaces = Math.Max(50, (int)Math.Ceiling(need / 50.0) * 50);
            }

            int levels = spaces > 1_000 ? 5 : 1;
            (float cw, float cd) = AirportTerminals.CarParkSize(spaces, levels);
            float side = Math.Max(Math.Max(hall.Width, kerb) * 0.5f + 30f, yardsReach > 0f ? yardsReach + YardGapM : 0f) + cw * 0.5f;
            Part(AirportPartKind.CarPark, side, face + 2f + cd * 0.5f, c =>
            {
                c.Count = spaces;
                c.Value = levels;
                c.SizeX = cw;
                c.SizeZ = cd;
            });

            if (preset.RailHub) Part(AirportPartKind.RailHub, 0f, middle, h => { h.SizeX = Math.Min(hall.Width, 250f); h.SizeZ = 30f; });
        }
    }
}
