using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Traffic
{
    // Points indicators where single tram track opens into a passing loop or double track (#1279): the points there lie
    // one way only, for the track trams leave by, so their indicator always shows it (TrackSwitches.FacingLoopEnds).
    public sealed partial class TrafficPresenter
    {
        /// <summary>An indicator before each loop end a tram comes to from the single track, after those of the facing points.</summary>
        void LayOutLoopIndicators(TrafficSim sim, bool driveOnLeft)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (sim == null || world == null || !world.IsCreated || !TramSignals.HasTramHeads(m_TramStyle))
            {
                return;
            }

            LaneNetwork lanes = LaneNetworkSystem.Get(world.EntityManager)?.Network;
            foreach ((int laneId, PointsLie lie) in TrackSwitches.FacingLoopEnds(lanes, sim.Network))
            {
                Lane lane = sim.Network.Lanes[laneId];
                float2 heading = math.normalizesafe(lane.Path.EndHeading, new float2(0f, 1f));
                float2 aside = KerbOnLeft(lane.Id, driveOnLeft) ? new float2(-heading.y, heading.x) : new float2(heading.y, -heading.x); // the kerb side of the track
                float back = math.min(PointsBefore, lane.Length * 0.5f);
                float2 xz = lane.Path.End.xz - heading * back + aside * TramPostAside;
                float yaw = AssetModels.YawOf(-heading); // facing the driver
                float ground = MapSession.GroundHeight(xz.x, xz.y);
                m_PointsIndicators.Add(new PointsIndicator
                {
                    Lane = laneId, Turn = Quaternion.Euler(0f, yaw, 0f), Yaw = yaw, At = new Vector3(xz.x, ground + PointsHeight, xz.y),
                    Always = lie == PointsLie.Left ? TramLamps.BarLeft : lie == PointsLie.Right ? TramLamps.BarRight : TramLamps.BarVertical,
                });
                m_Steel.Add(Matrix4x4.TRS(new Vector3(xz.x, ground + PointsHeight * 0.5f, xz.y), Quaternion.identity, new Vector3(0.1f, PointsHeight, 0.1f)));
            }
        }
    }
}
