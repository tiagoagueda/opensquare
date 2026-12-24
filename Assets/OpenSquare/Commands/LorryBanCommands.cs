using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// A heavy-traffic ban on the road segment nearest a point (issue #167, <see cref="LorryBans"/>):
    /// no through lorries (<see cref="LorryBan.ExceptAccess"/>), no lorries at all
    /// (<see cref="LorryBan.All"/>), a lorry route (<see cref="LorryBan.Route"/>, issue #736),
    /// or (<see cref="LorryBan.None"/>) lifted. A traffic order of
    /// the municipality's traffic office, as turn bans are; on the state's roads, the state's.
    /// A whole district's ban is the <c>lorry_ban</c> policy, enacted through politics. The lanes
    /// are rebuilt with it on the next tick; lorries already on their way keep their routes.
    /// Addressed by position so replays do not depend on entity ids.
    /// </summary>
    public sealed class SetRoadLorryBanCommand : ISimCommand, IWorldGovernedCommand
    {
        public readonly float3 Point;
        public readonly LorryBan Ban;

        public bool Applied { get; private set; }

        /// <summary>Why the command did nothing, in English for the UI to translate; null when applied.</summary>
        public string Refusal { get; private set; }

        public SetRoadLorryBanCommand(float3 point, LorryBan ban)
        {
            Point = point;
            Ban = LorryBans.Clean(ban);
        }

        /// <summary>The traffic office's (<see cref="Permissions.RoadsTraffic"/>); on a state road, the state's.</summary>
        public string PermissionIn(EntityManager em) => RoadCharges.PermissionAt(em, Point, RoadSpec.SnapRadius, Permissions.RoadsTraffic);

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            Refusal = null;
            if (!MapSession.HasMap)
            {
                Refusal = Translations.Mark("There is no map.");
                return;
            }

            Entity segment = RoadNetworkEditor.FindSegment(em, Point, RoadSpec.SnapRadius, out _);
            if (segment == Entity.Null)
            {
                Refusal = Translations.Mark("There is no road there.");
                return;
            }

            CrossSection section = SegmentCrossSection.Read(em, segment);
            if (!CarriesLorries(section))
            {
                Refusal = Translations.Mark("No lorries drive on this road.");
                return;
            }

            MapSession.Current.LorryBans.SetRoad(LaneNetworkSystem.SegmentKey(em, segment), Ban);
            Applied = true;
        }

        /// <summary>Whether any lane of a cross-section is one lorries may drive on (a footway or a railway has none).</summary>
        public static bool CarriesLorries(CrossSection section)
        {
            if (section?.Lanes == null) return false;
            foreach (LaneSpec lane in section.Lanes)
            {
                if ((lane.Type.Allowed() & VehicleMask.Lorry) != 0) return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Paints lorry routes and bans over an area (issue #736): every road of the municipality the
    /// brush takes (<see cref="SpeedZones.Covers"/>) that lorries can drive on becomes a lorry route,
    /// is closed to through lorries or to all of them, or (<see cref="LorryBan.None"/>) is left with
    /// no order of its own. The state's roads keep theirs. The town's first route makes its other
    /// local streets and collectors access only (<see cref="LorryBans.UnderRoutes"/>). The traffic
    /// office's; free: only signs change.
    /// </summary>
    public sealed class SetLorryRoutesCommand : ISimCommand, IValidatedCommand
    {
        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Radius", Radius, 1f, SpeedZones.MaxRadius),
            Ban > LorryBan.Route ? "Ban is not one of the lorry orders" : null);

        public readonly float2 Centre;
        public readonly float Radius;
        public readonly LorryBan Ban;

        /// <summary>Roads whose order changed when applied.</summary>
        public int RoadsChanged { get; private set; }

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public SetLorryRoutesCommand(float2 centre, float radius, LorryBan ban)
        {
            Centre = centre;
            Radius = math.clamp(radius, 1f, SpeedZones.MaxRadius);
            Ban = LorryBans.Clean(ban);
        }

        public void Apply(EntityManager em, ulong tick)
        {
            RoadsChanged = 0;
            Reason = null;
            if (!MapSession.HasMap)
            {
                Reason = Translations.Mark("There is no map.");
                return;
            }

            var changes = new List<Entity>();
            Find(em, Centre, Radius, Ban, changes, out int kept);
            foreach (Entity segment in changes)
            {
                if (MapSession.Current.LorryBans.SetRoad(LaneNetworkSystem.SegmentKey(em, segment), Ban)) RoadsChanged++;
            }

            if (RoadsChanged == 0 && kept > 0)
            {
                Reason = Translations.Mark("The state's roads stay open to lorries: only the state may close them.");
            }
        }

        /// <summary>The roads the brush would change; <paramref name="kept"/> counts the state's roads it takes and may not. The command applies it and the tool previews it.</summary>
        public static void Find(EntityManager em, float2 centre, float radius, LorryBan ban, List<Entity> changes, out int kept)
        {
            changes.Clear();
            kept = 0;
            if (!MapSession.HasMap) return;
            LorryBans bans = MapSession.Current.LorryBans;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            foreach (Entity segment in entities)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                float halfWidth = SegmentCrossSection.HalfWidth(em, segment);
                float reach = radius + halfWidth;
                float2 lo = math.min(math.min(data.Curve.A.xz, data.Curve.B.xz), math.min(data.Curve.C.xz, data.Curve.D.xz)) - reach;
                float2 hi = math.max(math.max(data.Curve.A.xz, data.Curve.B.xz), math.max(data.Curve.C.xz, data.Curve.D.xz)) + reach;
                if (math.any(centre < lo) || math.any(centre > hi)) continue;

                float3 nearest = data.Curve.Position(data.Curve.ClosestT(new float3(centre.x, 0f, centre.y)));
                if (!SpeedZones.Covers(radius, math.distance(centre, data.Curve.Position(0.5f).xz), math.distance(centre, nearest.xz), halfWidth)) continue;

                CrossSection section = SegmentCrossSection.Read(em, segment);
                if (section == null || section.Network != TrackNetwork.Road || !SetRoadLorryBanCommand.CarriesLorries(section)) continue;
                if (RoadCosts.IsState(section))
                {
                    kept++;
                    continue;
                }

                if (bans.OfRoad(LaneNetworkSystem.SegmentKey(em, segment)) != ban) changes.Add(segment);
            }
        }
    }
}
