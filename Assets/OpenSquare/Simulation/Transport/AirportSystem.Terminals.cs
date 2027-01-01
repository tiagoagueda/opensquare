using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Terminals from parts on the map (issue #1416; docs/AVIATION.md
    /// "Terminals"): the ground under the landside parts, the stations under a
    /// hall or in its rail hub (their tracks may run in tunnels under the airport),
    /// and the processors' counts. The arithmetic is <see cref="AirportTerminals"/>.
    /// </summary>
    public static partial class AirportEditor
    {
        /// <summary>
        /// Why the landside parts of an airport laid out as <paramref name="layout"/>
        /// may not stand where they are (untranslated), or null: a car park, hotel or
        /// rail hub over roads (but tunnels), buildings or utilities; a kerb with no
        /// road beside it (<see cref="ForecourtReachM"/>). What <paramref name="self"/> has already is not asked again (issue #1703).
        /// </summary>
        public static string CheckLandside(EntityManager em, AirportLayout layout, Airport self = null)
        {
            AirportPlan plan = layout?.Plan;
            if (plan == null) return null;
            foreach (AirportPart p in plan.Parts)
            {
                if (!AirportTerminals.IsLandside(p.Kind) || !IsNew(self, p.Id)) continue;
                if (p.Kind == AirportPartKind.Kerb)
                {
                    if (p.Points.Count < 2) continue;
                    (float x0, float z0) = p.Points[0];
                    (float x1, float z1) = p.Points[p.Points.Count - 1];
                    float mx = (x0 + x1) * 0.5f, mz = (z0 + z1) * 0.5f;
                    float my = MapSession.HasMap ? MapSession.GroundHeight(mx, mz) : 0f;
                    if (RoadNetworkEditor.FindSegment(em, new float3(mx, my, mz), ForecourtReachM, out _, TrackNetwork.Road) == Entity.Null)
                    {
                        // TRANSLATORS: A check of the airport tool: the kerb, where cars drop passengers at the terminal, must run beside a road.
                        return Translations.Mark("The kerb needs a road beside it.");
                    }

                    continue;
                }

                if (p.Kind == AirportPartKind.RailHub) continue;   // a box under the ground: its station's own checks hold
                Rect2 footprint = FootprintOf(p);
                if (OverlapsSurfaceRoad(em, footprint)) return Translations.Mark("A road or railway runs through it.");
                if (TransportEditor.OverlapsBuilding(em, footprint)) return Translations.Mark("Buildings are in the way.");
                if (TransportEditor.OverlapsUtility(em, footprint)) return Translations.Mark("Something else stands here.");
            }

            return null;
        }

        /// <summary>A building part's footprint on the map.</summary>
        public static Rect2 FootprintOf(AirportPart p)
        {
            (float w, float d) = AirportPartCatalog.Size(p);
            Core.Terrain.Layers.GreenCover.SinCosDegrees(p.HeadingDeg, out float sin, out float cos); // the same on every machine (#1823)
            return new Rect2(new float2(p.At.x, p.At.z), new float2(sin, cos), new float2(w, d) * 0.5f);
        }

        /// <summary>Whether a transport facility stands in a hall's or rail hub's footprint (issue #1416): the terminal's own station, not in the airport's way.</summary>
        public static bool InTerminal(AirportPlan plan, float2 at)
        {
            if (plan == null) return false;
            foreach (AirportPart p in plan.Parts)
            {
                if ((p.Kind == AirportPartKind.ProcessorHall || p.Kind == AirportPartKind.RailHub) && AirportTerminals.Inside(p, (at.x, at.y), 20f)) return true;
            }

            return false;
        }

        /// <summary>Whether a road or railway on the surface (not in a tunnel) crosses a footprint: the railway to a station under the hall may pass under the airport.</summary>
        public static bool OverlapsSurfaceRoad(EntityManager em, in Rect2 footprint)
        {
            float4 bounds = footprint.Bounds();
            using var query = em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in entities)
            {
                if (em.HasComponent<RoadTunnel>(e)) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                float half = SegmentCrossSection.HalfWidth(em, e);
                float4 b = s.Curve.BoundsXZ();
                if (b.z + half < bounds.x || b.x - half > bounds.z || b.w + half < bounds.y || b.y - half > bounds.w) continue;
                int samples = math.max(2, (int)math.ceil(s.Length / 2f));
                for (int i = 0; i <= samples; i++)
                {
                    if (TransportEditor.DistanceToRect(footprint, s.Curve.Position(i / (float)samples).xz) < half) return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Sets how many of a processor (<paramref name="kind"/>: check-in, bag drop,
        /// security, passport, reclaim of <paramref name="letter"/>'s class, shops in
        /// m²) a hall holds (decision AT1). More are a new module part, built in its
        /// own time and paid for (works never close what is open, AN2); fewer come off
        /// the newest modules first. Null when done, else why not (untranslated).
        /// </summary>
        public static string SetProcessors(EntityManager em, int number, int hallId, AirportPartKind kind, CodeLetter letter, int count, bool editor, out long costCents)
        {
            costCents = 0;
            AirportBook book = Book(em);
            Airport a = book.Find(number);
            AirportPart hall = a?.Plan?.Find(hallId);
            if (hall == null || !AirportTerminals.IsTerminalBuilding(hall.Kind)) return Translations.Mark("There is no such part.");
            if (!AirportTerminals.IsModule(kind)) return Translations.Mark("There is no such part.");
            count = Math.Max(0, Math.Min(100_000, count));
            bool wide = kind == AirportPartKind.Reclaim && letter >= CodeLetter.D;
            var modules = new List<AirportPart>();
            int have = 0;
            foreach (AirportPart p in a.Plan.Parts)
            {
                if (p.Kind != kind || AirportTerminals.BuildingOf(a.Plan, p) != hall) continue;
                if (kind == AirportPartKind.Reclaim && AirportTerminals.WideBelt(p) != wide) continue;
                modules.Add(p);
                have += Math.Max(0, p.Count);
            }

            if (count == have) return null;
            if (count > have)
            {
                var more = new AirportPart { Kind = kind, Count = count - have, Letter = wide ? CodeLetter.E : CodeLetter.C, HeadingDeg = hall.HeadingDeg };
                more.Points.Add(hall.At);
                return AddPart(em, number, more, editor, out string reason, out costCents) != 0 ? null : reason;
            }

            int less = have - count;
            for (int i = modules.Count - 1; i >= 0 && less > 0; i--)
            {
                AirportPart m = modules[i];
                int take = Math.Min(less, m.Count);
                m.Count -= take;
                less -= take;
                if (m.Count <= 0) a.Plan.Remove(m.Id);
            }

            book.Touch(a);
            return null;
        }
    }

    /// <summary>The stations and stops that serve each airport's terminal (issue #1416, decision AT4).</summary>
    public sealed partial class AirportSystem
    {
        long m_AccessDay = long.MinValue;
        uint m_AccessRevision = uint.MaxValue;

        /// <summary>
        /// Each airport with a processor hall: the railway stations (an underground
        /// one counts as a metro) in its hall or rail hub, and the bus and coach stops
        /// within <see cref="AirportTerminals.BusReachM"/> of its hall or kerb (<see cref="Airport.Access"/>).
        /// Again when the airports change and once a day (stations come and go);
        /// an airport whose access changed is touched, so its flights and air routes follow.
        /// </summary>
        void RefreshAccess(long day)
        {
            if (day == m_AccessDay && Book.Revision == m_AccessRevision) return;
            m_AccessDay = day;
            List<(Entity entity, TransportFacility facility)> facilities = null;
            var changed = new List<Airport>();
            foreach (Airport a in Book.All)
            {
                if (a.Plan == null || !AirportTerminals.HasHall(a.Plan))
                {
                    a.Access = default;
                    continue;
                }

                facilities ??= TransportEditor.Facilities(EntityManager);
                var access = new TerminalAccess();
                foreach ((Entity _, TransportFacility f) in facilities)
                {
                    TransportFacilityType t = TransportCatalog.Type(f.Type.ToString());
                    if (t == null) continue;
                    float2 at = f.Position.xz;
                    if (t.Kind == TransportFacilityKind.RailStation && AirportEditor.InTerminal(a.Plan, at))
                    {
                        if (t.IsUndergroundStation) access.MetroStations++;
                        else access.RailStations++;
                    }
                    else if ((t.Kind == TransportFacilityKind.BusStop || t.Kind == TransportFacilityKind.CoachTerminal) && NearTerminal(a.Plan, at))
                    {
                        access.BusStops++;
                    }
                }

                if (access.RailStations != a.Access.RailStations || access.MetroStations != a.Access.MetroStations || access.BusStops != a.Access.BusStops)
                {
                    a.Access = access;
                    changed.Add(a);
                }
            }

            foreach (Airport a in changed) Book.Touch(a);
            m_AccessRevision = Book.Revision;
        }

        static bool NearTerminal(AirportPlan plan, float2 at)
        {
            foreach (AirportPart p in plan.Parts)
            {
                if (p.Kind == AirportPartKind.ProcessorHall && AirportTerminals.Inside(p, (at.x, at.y), AirportTerminals.BusReachM)) return true;
                if (p.Kind != AirportPartKind.Kerb) continue;
                for (int i = 0; i + 1 < p.Points.Count; i++)
                {
                    if (TaxiNetwork.Distance((at.x, at.y), p.Points[i], p.Points[i + 1], out float _) <= AirportTerminals.BusReachM) return true;
                }
            }

            return false;
        }
    }
}
