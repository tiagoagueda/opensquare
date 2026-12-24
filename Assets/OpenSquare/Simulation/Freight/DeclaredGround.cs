using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>
    /// Where the declared parts of a yard (#1363, <see cref="DeclaredPart"/>) lie on the map: the yard's middle and the way
    /// its front looks, to the railway. Docks, stores and gates look the other way, to the road.
    /// </summary>
    internal readonly struct DeclaredGround
    {
        public readonly float2 At, Forward;

        public DeclaredGround(float2 at, float yawDegrees)
        {
            At = at;
            Forward = FreightQueries.GroundOf(at, default, yawDegrees).Forward;
        }

        /// <summary>A point given from the yard's middle: along the tracks, and to the railway.</summary>
        public float2 Point(float x, float z) => At + new float2(Forward.y, -Forward.x) * x + Forward * z;

        /// <summary>The centre line of a declared track, on no height yet.</summary>
        public Bezier3 Track(in DeclaredPart track)
        {
            float2 a = Point(track.X - track.Length / 2f, track.Z), b = Point(track.X + track.Length / 2f, track.Z);
            return Bezier3.Line(new float3(a.x, 0f, a.y), new float3(b.x, 0f, b.y));
        }

        /// <summary>The way a part looks, degrees.</summary>
        public float YawOf(in DeclaredPart part)
        {
            float yaw = math.degrees(math.atan2(Forward.x, Forward.y)) + 180f + part.Yaw;
            return FreightSpans.Round(yaw - 360f * math.floor((yaw + 180f) / 360f));
        }

        /// <summary>The ground of a part that is not a track.</summary>
        public Rect2 GroundOf(in DeclaredPart part)
        {
            Rect2 r = FreightQueries.GroundOf(Point(part.X, part.Z), new float2(part.Length, part.Width), YawOf(part));
            return part.IsGate ? FreightPartChecks.GateGround(r.Centre, r.Forward, math.max(1, part.Count)) : FreightPartChecks.GroundOf(part.Store, part.Size, r);
        }

        /// <summary>The declared tracks, in their order: a place names one by its number in it.</summary>
        public static List<DeclaredPart> TracksOf(IReadOnlyList<DeclaredPart> parts)
        {
            var tracks = new List<DeclaredPart>();
            foreach (DeclaredPart p in parts)
            {
                if (p.IsTrack) tracks.Add(p);
            }

            return tracks;
        }

        /// <summary>The declared tracks as a yard to lay.</summary>
        public YardOffer Yard(IReadOnlyList<DeclaredPart> tracks, CrossSection section)
        {
            var offer = new YardOffer { Plan = new YardPlan(), Section = section };
            long cents = 0;
            foreach (DeclaredPart t in tracks)
            {
                offer.Plan.Tracks.Add(new YardTrackPlan { Curve = Track(t), Role = t.Role });
                cents += TerminalLayouts.ValueCents(t, FreightPlaceRules.Current, FreightPartCosts.Current);
            }

            offer.Plan.CostCents = FreightPartCosts.Marked(cents, false);
            return offer;
        }

        /// <summary>The laid piece of track a declared place stands beside, and its stretch of it; false when there is none.</summary>
        public bool Beside(EntityManager em, in DeclaredPart place, in DeclaredPart track, out LoadingPlace stretch)
        {
            (float from, float to, sbyte side) = TerminalLayouts.Stretch(place, track);
            stretch = new LoadingPlace { Host = LoadingHost.Track, Side = side, Width = FreightSpans.Round(place.Width) };
            float2 p = Point(track.X - track.Length / 2f + (from + to) / 2f, track.Z);
            stretch.Segment = RoadNetworkEditor.FindSegment(em, new float3(p.x, MapSession.GroundHeight(p.x, p.y), p.y), 1f, out float t, TrackNetwork.Rail);
            if (stretch.Segment == Entity.Null) return false;
            var arc = new ArcLength(em.GetComponentData<RoadSegment>(stretch.Segment).Curve);
            float middle = arc.DistanceAt(t), half = (to - from) / 2f;
            stretch.From = FreightSpans.Round(math.max(0f, middle - half));
            stretch.To = FreightSpans.Round(math.min(arc.Length, middle + half));
            return stretch.To > stretch.From;
        }
    }
}
