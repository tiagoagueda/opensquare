using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>A place on a passenger's way, when it is reached and when it is left, minutes after the plane stopped; the leg to it.</summary>
    public struct WalkerStep
    {
        /// <summary>The place, and the height of its floor over the ground, metres.</summary>
        public float X, Z, HeightM;
        public double At, Until;

        /// <summary>Metres on foot from the start.</summary>
        public float Travelled;

        /// <summary>The building or pier the leg to it runs through (null: outdoors).</summary>
        public AirportPart Area;

        /// <summary>The leg to it is not seen: on a people mover, or under the ground.</summary>
        public bool Hidden;
    }

    /// <summary>One drawn passenger of a flight (issue #1451): its way from the kerb to the plane, or from the plane to the kerb.</summary>
    public sealed class TerminalWalker
    {
        /// <summary>A number of its own: which person model it is drawn as.</summary>
        public uint Seed;

        /// <summary>Off the plane and out of the terminal, not in to it.</summary>
        public bool Arriving;

        public readonly List<WalkerStep> Steps = new List<WalkerStep>();

        public double Start => Steps[0].At;
        public double End => Steps[Steps.Count - 1].Until;
    }

    /// <summary>Where a drawn passenger is at a minute.</summary>
    public struct WalkerPose
    {
        public float X, Z, HeightM, YawDeg;

        /// <summary>The building or pier it is in (null: outdoors).</summary>
        public AirportPart Area;
        public uint Seed;

        /// <summary>Metres a second (0: standing), and metres walked so far: its gait.</summary>
        public float Speed, Travelled;
    }

    /// <summary>
    /// The passengers seen walking between the kerb and the gates (issue #1451;
    /// docs/AVIATION.md "Passengers on foot"): for each plane at its stand a few
    /// of those of its flight, one for every <see cref="PassengersEach"/> and at
    /// most <see cref="MaxEach"/> each way. Those leaving come from the kerb, a
    /// car park, the rail hub or the hotel, through check-in, security and
    /// passport control where the hall has them drawn
    /// (<see cref="TerminalInterior"/>), along the shortest way to their gate
    /// (<see cref="AirportTerminals.Paths"/>), and board in their flight's
    /// boarding time; those arriving go the other way from its deplaning, past
    /// the reclaim belts. People movers are ridden. Everything is a function of
    /// the minute of the turn, so nothing is simulated or saved, and a flight's
    /// walks are worked out once. Looks only: what the terminal handles is the
    /// chain's (<see cref="AirportTerminals.Chain"/>).
    /// </summary>
    public static class TerminalWalkers
    {
        /// <summary>A flight's passengers for each one drawn, and the most drawn of a flight each way.</summary>
        public const int PassengersEach = 6, MaxEach = 30;

        /// <summary>Walking, and riding a people mover with its wait and stops, metres a second [E].</summary>
        public const double WalkMps = 1.3, RideMps = 9;

        /// <summary>How much faster than that a passenger hurries when boarding is near; one who still would not make it is not drawn.</summary>
        public const double Hurry = 2.0;

        /// <summary>How many are drawn each way for a flight of <paramref name="seats"/> seats.</summary>
        public static int CountFor(int seats) => Math.Max(1, Math.Min(MaxEach, seats * Turnaround.LoadFactorPct / 100 / PassengersEach));

        /// <summary>
        /// The drawn passengers of the plane at <paramref name="stand"/>, arriving
        /// and departing in turn, so that the first of the list are spread over
        /// the whole flight; empty when no gate of the stand is joined to a hall.
        /// </summary>
        public static List<TerminalWalker> Of(TerminalScene scene, AirportPart stand, AircraftDesign design, Turnaround.Plan turn, int flight, AerodromeRules rules = null)
        {
            var list = new List<TerminalWalker>();
            if (scene == null || stand == null || design == null || turn == null) return list;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            GatePath path = scene.GateFor(stand, r);
            if (path == null || !scene.Inside.TryGetValue(path.Hall.Id, out TerminalInterior hall)) return list;
            TurnStep off = turn.Step(TurnTask.Deplane), on = turn.Step(TurnTask.Board);
            int n = CountFor(design.Seats);
            for (int i = 0; i < n; i++)
            {
                double at = Spread(i + 1);
                uint seed = Mix(unchecked((uint)flight * 2654435761u ^ (uint)(i + 1) * 40503u));
                if (off.Minutes > 0) list.Add(new Way(scene, hall, path, stand, r, seed).Arrive(off.Start + at * off.Minutes));
                if (on.Minutes <= 0) continue;
                TerminalWalker leaving = new Way(scene, hall, path, stand, r, seed ^ 0x5bd1e995u).Depart(on.Start + at * on.Minutes);
                if (leaving != null) list.Add(leaving);
            }

            return list;
        }

        /// <summary>Adds where the first <paramref name="most"/> of a flight's passengers are at a minute of its turn, those under way and seen; only those outdoors when <paramref name="indoors"/> is false.</summary>
        public static void Poses(IReadOnlyList<TerminalWalker> walkers, double minute, int most, bool indoors, List<WalkerPose> into)
        {
            for (int i = 0; i < walkers.Count && i < most; i++)
            {
                if (PoseOf(walkers[i], minute, out WalkerPose p) && (indoors || p.Area == null)) into.Add(p);
            }
        }

        /// <summary>Where a passenger is at a minute; false before and after its way, and where it is not seen.</summary>
        public static bool PoseOf(TerminalWalker w, double minute, out WalkerPose pose)
        {
            pose = default;
            if (w.Steps.Count == 0 || minute < w.Start || minute >= w.End) return false;
            for (int i = 0; i < w.Steps.Count; i++)
            {
                WalkerStep s = w.Steps[i];
                if (minute >= s.Until) continue;
                if (s.Hidden) return false;
                WalkerStep from = i > 0 ? w.Steps[i - 1] : s;
                pose.Seed = w.Seed;
                pose.Area = s.Area;
                pose.HeightM = s.HeightM;
                pose.YawDeg = Yaw(from, s);
                if (minute >= s.At)
                {
                    // Standing where it came to, turned the way it came.
                    pose.X = s.X;
                    pose.Z = s.Z;
                    pose.Travelled = s.Travelled;
                    return true;
                }

                double takes = Math.Max(1e-9, s.At - from.Until), t = (minute - from.Until) / takes;
                pose.X = from.X + (float)((s.X - from.X) * t);
                pose.Z = from.Z + (float)((s.Z - from.Z) * t);
                pose.Travelled = from.Travelled + (float)((s.Travelled - from.Travelled) * t);
                pose.Speed = (float)((s.Travelled - from.Travelled) / (takes * 60));
                return true;
            }

            return false;
        }

        static float Yaw(in WalkerStep a, in WalkerStep b)
        {
            float dx = b.X - a.X, dz = b.Z - a.Z;
            return dx * dx + dz * dz < 1e-4f ? 0f : (float)(Math.Atan2(dx, dz) * 180 / Math.PI);
        }

        /// <summary>The n-th of a sequence that fills 0 to 1 evenly however many are taken (van der Corput).</summary>
        static double Spread(int n)
        {
            double v = 0, f = 0.5;
            for (; n > 0; n >>= 1, f *= 0.5)
            {
                if ((n & 1) != 0) v += f;
            }

            return v;
        }

        static uint Mix(uint h)
        {
            unchecked
            {
                h ^= h >> 16;
                h *= 0x85ebca6bu;
                h ^= h >> 13;
                h *= 0xc2b2ae35u;
                return h ^ (h >> 16);
            }
        }

        /// <summary>One passenger's way as it is laid down, leg after leg.</summary>
        sealed class Way
        {
            readonly TerminalScene m_Scene;
            readonly TerminalInterior m_Hall;
            readonly GatePath m_Path;
            readonly AirportPart m_Stand;
            readonly AerodromeRules m_Rules;
            readonly TerminalWalker m_Walker;

            /// <summary>Where in the hall's middle aisle it walks, metres across; the hall's gap between rows.</summary>
            readonly float m_Aisle, m_Gap;
            uint m_Draw;
            double m_Now;
            float m_Foot;

            public Way(TerminalScene scene, TerminalInterior hall, GatePath path, AirportPart stand, AerodromeRules rules, uint seed)
            {
                m_Scene = scene;
                m_Hall = hall;
                m_Path = path;
                m_Stand = stand;
                m_Rules = rules;
                m_Draw = seed;
                m_Walker = new TerminalWalker { Seed = seed };
                m_Aisle = (float)(Next() - 0.5) * TerminalInterior.AisleM * 0.6f;
                m_Gap = TerminalInterior.RowGapM * hall.Scale;
            }

            AirportPart Hall => m_Hall.Building;

            PathPoint Gate => m_Path.Points[m_Path.Points.Count - 1];

            /// <summary>The next of its draws, 0 to 1.</summary>
            double Next()
            {
                m_Draw = Mix(unchecked(m_Draw + 0x9e3779b9u));
                return m_Draw / 4294967296.0;
            }

            // ---- legs

            void Begin((float x, float z) q, float height, AirportPart area) =>
                m_Walker.Steps.Add(new WalkerStep { X = q.x, Z = q.z, HeightM = height, Area = area, At = m_Now, Until = m_Now });

            /// <summary>On to a point; the floor changes where the leg starts (stairs and lifts are not drawn).</summary>
            void Go((float x, float z) q, float height, AirportPart area, bool ride = false, bool under = false)
            {
                WalkerStep last = m_Walker.Steps[m_Walker.Steps.Count - 1];
                double dx = q.x - last.X, dz = q.z - last.Z, d = Math.Sqrt(dx * dx + dz * dz);
                if (d < 0.05) return;
                m_Now += d / (ride ? RideMps : WalkMps) / 60;
                if (!ride) m_Foot += (float)d;
                m_Walker.Steps.Add(new WalkerStep
                {
                    X = q.x, Z = q.z, HeightM = height, Area = area, At = m_Now, Until = m_Now, Travelled = m_Foot, Hidden = ride || under,
                });
            }

            void Stay(double minutes)
            {
                m_Now += minutes;
                WalkerStep last = m_Walker.Steps[m_Walker.Steps.Count - 1];
                last.Until = m_Now;
                m_Walker.Steps[m_Walker.Steps.Count - 1] = last;
            }

            // ---- the hall

            (float x, float z) In(float across, float ahead) => AirportTerminals.World(Hall, across, ahead);

            /// <summary>The landside face, in the hall's frame.</summary>
            float Door => -m_Hall.Depth * 0.5f;

            float TopFloor => m_Hall.TopLevel * TerminalInterior.LevelM;

            /// <summary>One of the hall's processors of a kind by draw; false when it has none.</summary>
            bool Pick(AirportPartKind kind, out InteriorUnit unit)
            {
                unit = default;
                int n = 0;
                foreach (InteriorUnit u in m_Hall.Units) n += u.Kind == kind ? 1 : 0;
                if (n == 0) return false;
                int k = Math.Min(n - 1, (int)(Next() * n));
                foreach (InteriorUnit u in m_Hall.Units)
                {
                    if (u.Kind != kind || k-- > 0) continue;
                    unit = u;
                    return true;
                }

                return false;
            }

            /// <summary>To a processor along the aisle and the gap before its row (<paramref name="side"/>: -1 from the landside, 1 from the airside), some minutes at it; then through it, or back to the aisle.</summary>
            void Visit(in InteriorUnit u, double minutes, bool through, int side)
            {
                float h = u.Level * TerminalInterior.LevelM, off = side * (u.Depth + m_Gap) * 0.5f, leave = through ? u.Ahead - off : u.Ahead + off;
                Go(In(m_Aisle, u.Ahead + off), h, Hall);
                Go(In(u.Across, u.Ahead + off), h, Hall);
                Stay(minutes);
                Go(In(u.Across, leave), h, Hall);
                Go(In(m_Aisle, leave), h, Hall);
            }

            bool Passport => Hall.Has(AirportPart.International);

            float GateFloor => m_Scene.GateFloorOf(m_Path);

            // ---- outdoors

            /// <summary>Where it comes from or goes to: the trains (the share the stations take, where a rail hub stands), the hotel, a car park (the share that parks), or the kerb.</summary>
            (float x, float z) Landside()
            {
                double how = Next(), a = Next(), b = Next();
                (float x, float z) InPart(AirportPart p)
                {
                    (float w, float d) = AirportPartCatalog.Size(p);
                    return AirportTerminals.World(p, (float)(a - 0.5) * w * 0.8f, (float)(b - 0.5) * d * 0.8f);
                }

                if (m_Scene.RailHubs.Count > 0 && how < AirportTerminals.TransitShare(m_Scene.Airport.Access, m_Rules)) return InPart(m_Scene.RailHubs[0]);
                how = Next();
                if (m_Scene.Hotels.Count > 0 && how < 0.1) return InPart(m_Scene.Hotels[0]);
                if (m_Scene.CarParks.Count > 0 && how > 1 - m_Rules.ParkSharePct / 100) return InPart(m_Scene.CarParks[(int)(Next() * m_Scene.CarParks.Count) % m_Scene.CarParks.Count]);
                if (m_Scene.Kerbs.Count == 0) return In(m_Aisle, Door - 5f);
                AirportPart k = m_Scene.Kerbs[(int)(Next() * m_Scene.Kerbs.Count) % m_Scene.Kerbs.Count];
                (float x, float z) p0 = k.Points[0], p1 = k.Points[k.Points.Count - 1];
                return (p0.x + (p1.x - p0.x) * (float)a, p0.z + (p1.z - p0.z) * (float)a);
            }

            /// <summary>The corners between a landside place and the hall's door, from the place: to the line before the hall's landside face, and along it.</summary>
            (float x, float z)[] Corners((float x, float z) place)
            {
                (float across, float _) = AirportTerminals.Local(Hall, place);
                float line = Door - 3f;
                return new[] { In(across, line), In(m_Aisle, line) };
            }

            // ---- the two ways

            /// <summary>In to the plane, boarding at a minute; null when it could not make it however it hurried.</summary>
            public TerminalWalker Depart(double boards)
            {
                (float x, float z) from = Landside();
                bool within = AirportTerminals.Inside(Hall, from);
                Begin(from, 0f, within ? Hall : null);
                if (within)
                {
                    Go(In(m_Aisle, AirportTerminals.Local(Hall, from).ahead), 0f, Hall);
                }
                else
                {
                    foreach ((float x, float z) q in Corners(from)) Go(q, 0f, null);
                    Go(In(m_Aisle, Door), 0f, null);
                    Go(In(m_Aisle, Door + 2f), 0f, Hall);
                }

                // Two in five have their boarding pass and no bag to drop.
                double checks = Next();
                InteriorUnit u = default;
                if (checks < 0.3 && Pick(AirportPartKind.BagDrop, out u)) Visit(u, 1 + Next(), false, -1);
                else if (checks < 0.6 && Pick(AirportPartKind.CheckIn, out u)) Visit(u, 1 + Next(), false, -1);
                if (Pick(AirportPartKind.Security, out u)) Visit(u, 1 + 2 * Next(), true, -1);
                if (Passport && Next() < 0.5 && Pick(AirportPartKind.Passport, out u)) Visit(u, 0.7, true, -1);
                if (Next() < 0.3 && Pick(AirportPartKind.Retail, out u)) Visit(u, 1 + 3 * Next(), false, -1);

                // Along the airside face to where the way leaves the hall, and on to the gate.
                PathPoint exit = m_Path.Points[m_Path.InHall - 1];
                (float across, float ahead) = AirportTerminals.Local(Hall, (exit.X, exit.Z));
                float corridor = Corridor(ahead);
                Go(In(m_Aisle, corridor), TopFloor, Hall);
                Go(In(across, corridor), TopFloor, Hall);
                if (m_Path.InHall < m_Path.Points.Count) Go((exit.X, exit.Z), TopFloor, Hall);
                for (int i = m_Path.InHall; i < m_Path.Points.Count - 1; i++)
                {
                    PathPoint p = m_Path.Points[i];
                    Go((p.X, p.Z), m_Scene.BoardingFloor(p.Area), p.Area, p.Ride, p.Under);
                }

                // A place to wait in the gate's lounge.
                Go(AirportTerminals.World(m_Path.Gate, (float)(Next() - 0.5) * 10f, (float)(Next() - 0.5) * 6f), GateFloor, Gate.Area);

                // It set out early enough to board when its turn comes, or hurries.
                double takes = m_Now, scale = takes > boards ? boards / takes : 1;
                if (scale < 1 / Hurry) return null;
                double start = Math.Max(0, boards - takes * scale - (2 + 8 * Next()));
                for (int i = 0; i < m_Walker.Steps.Count; i++)
                {
                    WalkerStep s = m_Walker.Steps[i];
                    s.At = start + s.At * scale;
                    s.Until = start + s.Until * scale;
                    m_Walker.Steps[i] = s;
                }

                m_Now = start + takes * scale;
                Stay(Math.Max(0, boards - m_Now));
                if (m_Stand.Stand == StandKind.WalkOut) Go(PlaneDoor(), 0f, null);
                return m_Walker;
            }

            /// <summary>Out from the plane, off it at a minute.</summary>
            public TerminalWalker Arrive(double leaves)
            {
                m_Walker.Arriving = true;
                m_Now = leaves;
                if (m_Stand.Stand == StandKind.WalkOut)
                {
                    Begin(PlaneDoor(), 0f, null);
                    Go((Gate.X, Gate.Z), 0f, null);
                }
                else
                {
                    Begin((Gate.X, Gate.Z), GateFloor, Gate.Area);
                }

                for (int i = m_Path.Points.Count - 1; i >= m_Path.InHall; i--)
                {
                    PathPoint leg = m_Path.Points[i], to = m_Path.Points[i - 1];
                    Go((to.X, to.Z), m_Scene.BoardingFloor(leg.Area), leg.Area, leg.Ride, leg.Under);
                }

                WalkerStep last = m_Walker.Steps[m_Walker.Steps.Count - 1];
                (float across, float ahead) = AirportTerminals.Local(Hall, (last.X, last.Z));
                Go(In(across, Corridor(ahead)), TopFloor, Hall);
                Go(In(m_Aisle, Corridor(ahead)), TopFloor, Hall);
                InteriorUnit u = default;
                if (Passport && Next() < 0.5 && Pick(AirportPartKind.Passport, out u)) Visit(u, 0.7, true, 1);
                if (Next() < 0.5 && Pick(AirportPartKind.Reclaim, out u))
                {
                    // Beside the belt until the bag comes.
                    float h = u.Level * TerminalInterior.LevelM, beside = u.Ahead + (u.Depth + m_Gap) * 0.5f;
                    Go(In(m_Aisle, beside), h, Hall);
                    Go(In(u.Across + (float)(Next() - 0.5) * u.Width, beside), h, Hall);
                    Stay(2 + 5 * Next());
                    Go(In(m_Aisle, beside), h, Hall);
                }

                (float x, float z) goes = Landside();
                if (AirportTerminals.Inside(Hall, goes))
                {
                    Go(In(m_Aisle, AirportTerminals.Local(Hall, goes).ahead), 0f, Hall);
                    Go(goes, 0f, Hall);
                    return m_Walker;
                }

                Go(In(m_Aisle, Door), 0f, Hall);
                (float x, float z)[] corners = Corners(goes);
                for (int i = corners.Length - 1; i >= 0; i--) Go(corners[i], 0f, null);
                Go(goes, 0f, null);
                return m_Walker;
            }

            /// <summary>How far ahead in the hall it walks across to a way out: just inside the airside face; straight to a way out in the middle (an underground train's).</summary>
            float Corridor(float ahead) => ahead > 1f ? m_Hall.Depth * 0.5f - 3f : ahead;

            /// <summary>The foot of the stairs at the front door of the plane, on its left.</summary>
            (float x, float z) PlaneDoor()
            {
                (float x, float z, float heading) = GroundMovements.StopOf(m_Scene.Airport.Layout, m_Stand, m_Rules);
                double h = heading * Math.PI / 180;
                float fx = (float)Math.Sin(h), fz = (float)Math.Cos(h);
                return (x - fx * 6f - fz * 7f, z - fz * 6f + fx * 7f);
            }
        }
    }
}
