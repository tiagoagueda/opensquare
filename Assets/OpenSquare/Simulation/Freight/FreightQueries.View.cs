using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>What the terminals' view and card ask of parts that stand already.</summary>
    public static partial class FreightQueries
    {
        /// <summary>
        /// What is said against a part as it stands, English, translated when shown (the amber mark on its card): narrower,
        /// steeper or more sloping than it should be, wires over a crane, too near dangerous goods, or a front that no longer faces a road. Null when
        /// nothing is, and for the parts of a converted yard, which are not judged. The same checks as when it was drawn,
        /// without the buildings and roads around it.
        /// </summary>
        public static string WarningOf(EntityManager em, Entity part)
        {
            if (part == Entity.Null || !em.Exists(part)) return null;
            if (em.HasComponent<LoadingPlace>(part))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(part);
                if (p.Host == LoadingHost.Platform) return ParcelWarning(em, p);
                if ((p.Flags & PlaceFlags.Exempt) != 0) return null;
                var r = new LoadingPlaceRequest
                {
                    Id = (long)PersistentIds.Of(em, part), Kind = p.Kind, Host = p.Host, Product = p.Product, From = p.From, To = p.To, Side = p.Side, Width = p.Width,
                    Flags = p.Flags & ~(PlaceFlags.Legacy | PlaceFlags.FirmOwned),
                };
                Sorts(em, p.Terminal, ref r);
                if (p.Host == LoadingHost.Ground)
                {
                    r.Ground = GroundOf(p.Centre, p.Size, p.Yaw);
                    LoadingPlacePlan ground = LoadingPlaceChecks.OnGround(r, FacesRoad(em, r.Ground), SlopeOf(r.Ground), Sites(em), null, null);
                    return ground.Warns || !ground.Allowed ? ground.Reason : null;
                }

                PlatformTrack track = StationQueries.Track(em, p.Segment);
                if (track == null) return null;
                // Only warnings: the halves of a place whose track was split may be shorter than one may be drawn.
                LoadingPlacePlan plan = LoadingPlaceChecks.OnTrack(r, track, RoleOf(em, p.Segment), IsFirms(em, p.Terminal), Sites(em), null, null, null);
                return plan.Warns ? plan.Reason : null;
            }

            if (em.HasComponent<FreightStorage>(part))
            {
                FreightStorage s = em.GetComponentData<FreightStorage>(part);
                if ((s.Flags & PlaceFlags.Exempt) != 0) return null;
                Rect2 on = GroundOf(s.Centre, s.Size, s.Yaw);
                Judgement j = Judgement.Worst(FreightPartChecks.Slope(SlopeOf(on), FreightPlaceRules.Current), ZoneOf(em, part, s, on));
                return j.Verdict == LimitVerdict.Ok ? null : j.Reason;
            }

            if (!em.HasComponent<TerminalPart>(part)) return null;
            TerminalPart g = em.GetComponentData<TerminalPart>(part);
            Rect2 at = FreightPartChecks.GateGround(g.Centre, GroundOf(g.Centre, default, g.Yaw).Forward, g.Lanes);
            // A converted yard's gate stands where the old one did, whatever its ground.
            if (em.HasComponent<FreightTerminal>(g.Terminal) && em.GetComponentData<FreightTerminal>(g.Terminal).Facility != Entity.Null) return null;
            FreightPartPlan gate = FreightPartChecks.Gate(g.Centre, at.Forward, g.Lanes, FacesRoad(em, at), SlopeOf(at), null, null);
            return gate.Verdict == LimitVerdict.Ok ? null : gate.Reason;
        }

        /// <summary>
        /// Where the control tower of a hump stands: free ground beside the middle of the track, as near as there is some, its
        /// front to the track. False for a track without a hump, and where everything near is built on: then none is drawn.
        /// </summary>
        public static bool TryTower(EntityManager em, Entity track, out float2 at, out float yaw)
        {
            at = default;
            yaw = 0f;
            if (RoleOf(em, track) != FreightTrackRole.Hump) return false;
            PlatformTrack hump = StationQueries.Track(em, track);
            if (hump == null) return false;
            float t = hump.Arc.TAt(hump.Length * 0.5f);
            float2 middle = hump.Curve.Position(t).xz, along = math.normalizesafe(hump.Curve.Direction(t).xz, new float2(0f, 1f));
            float2 right = new float2(along.y, -along.x);
            float2 half = new float2(FreightPartModels.HumpTower.Width, FreightPartModels.HumpTower.Length) * 0.5f;
            var ground = new List<Rect2>(1);
            for (float off = 9f; off < 25f; off += 5f)
            {
                for (int side = 1; side >= -1; side -= 2)
                {
                    var site = new Rect2(middle + right * (side * off), -side * right, half);
                    ground.Clear();
                    ground.Add(site);
                    if (SiteRefusal(em, ground, null, Entity.Null, Entity.Null, FreightPartModels.HumpTower.Rise, false) != null) continue;
                    at = site.Centre;
                    yaw = math.degrees(math.atan2(site.Forward.x, site.Forward.y));
                    return true;
                }
            }

            return false;
        }
    }
}
