using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Traffic
{
    /// <summary>
    /// The tram stop signals of drawn kerbside stops (#1561; #1403, C1): a mast on the pavement before the stop, an arm
    /// over the lanes between the kerb and the track and a head over each (<see cref="StreetStopDrawing.Signals"/>), red
    /// while the traffic is held behind a tram with its doors open, green otherwise. Laid out again only when the stops,
    /// the roads or the ground change.
    /// </summary>
    public sealed partial class TrafficPresenter
    {
        struct StopHead
        {
            public long Stop;
            public float2 Middle;
            public float Reach;
            public Vector3 At;
            public Quaternion Turn;
        }

        /// <summary>A lane held within this much of a stop's ends is held for that stop, metres: a long tram's tail stands before it.</summary>
        const float StopHoldReach = 60f;

        readonly List<StopHead> m_StopHeads = new();
        readonly ChunkedInstances m_StopSignalSteel = new();
        readonly GroundWatch m_StopSignalGround = new();
        uint m_StopSignalsFor = uint.MaxValue, m_StopSignalRoads = uint.MaxValue;
        World m_StopSignalWorld;

        /// <summary>The lamps of the stop signals this frame, added to the car signals'; and their masts and arms drawn.</summary>
        void DrawStopSignals(TrafficSim sim)
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            uint stops = TransportEditor.Version(em), roads = RoadNetworkEditor.GetVersion(em);
            if (stops != m_StopSignalsFor || roads != m_StopSignalRoads || world != m_StopSignalWorld || m_StopSignalGround.Moved(MapSession.Current))
            {
                m_StopSignalsFor = stops;
                m_StopSignalRoads = roads;
                m_StopSignalWorld = world;
                using (m_StopSignalGround.Watching(MapSession.Current)) LayOutStopSignals(em);
            }

            if (m_StopHeads.Count == 0) return;
            m_StopSignalSteel.Draw(new RenderParams(CityMaterials.Lit(new Color(0.22f, 0.24f, 0.26f)))
            {
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On, receiveShadows = true,
            }, m_Cube, 0, SignalReach);
            BusService buses = world.GetExistingSystemManaged<TransportSystem>()?.Buses;
            foreach (StopHead head in m_StopHeads)
            {
                (Held(sim, buses, head) ? m_Red : m_Green).Add(
                    Matrix4x4.TRS(head.At + head.Turn * new Vector3(0f, 0.15f, LampForward * 0.5f), head.Turn, Vector3.one * LampSize));
            }
        }

        /// <summary>Whether traffic is held at the stop now (<c>BusService.KeepKerbsideHolds</c>).</summary>
        static bool Held(TrafficSim sim, BusService buses, in StopHead head)
        {
            if (buses == null) return false;
            foreach (int lane in buses.KerbsideLanesOf(head.Stop))
            {
                if (lane < 0 || lane >= sim.Network.Lanes.Count || !sim.TryStopHold(lane, out float at)) continue;
                if (math.distance(sim.Network.Lanes[lane].Path.PointAt(at).xz, head.Middle) <= head.Reach) return true;
            }

            return false;
        }

        void LayOutStopSignals(EntityManager em)
        {
            m_StopHeads.Clear();
            var steel = new List<Matrix4x4>();
            foreach ((Entity e, TransportFacility _) in TransportEditor.Facilities(em))
            {
                if (!em.HasComponent<KerbsideStop>(e) || !TransportEditor.IsDrawnStreetStop(em, e)) continue;
                StreetStopLook look = TransportEditor.StopLookOf(em, e);
                if (!look.HoldSignal) continue;
                Entity segment = em.GetComponentData<StreetStop>(e).Segment;
                TrafficSides sides = SegmentSides.Of(em, segment); // #1729
                RoadSegment road = em.GetComponentData<RoadSegment>(segment);
                CrossSection section = SegmentCrossSection.Read(em, segment);
                var arc = new ArcLength(road.Curve);
                bool deck = road.Vertical.Elevates();
                float2 middle = road.Curve.Position(arc.TAt((look.From + look.To) * 0.5f)).xz;
                foreach (StopSignal signal in StreetStopDrawing.Signals(section, look, sides.Road, sides.Tram))
                {
                    float t = arc.TAt(signal.Along);
                    float3 centre = road.Curve.Position(t), right = road.Curve.Right(t);
                    float2 facing = -signal.Runs * math.normalizesafe(road.Curve.Direction(t).xz, new float2(0f, 1f)); // towards the drivers
                    Quaternion turn = Quaternion.Euler(0f, AssetModels.YawOf(facing), 0f);
                    float3 mast = centre + right * signal.Mast;
                    float foot = deck ? centre.y : MapSession.GroundHeight(mast.x, mast.z);
                    float tip = signal.Mast;
                    foreach (float across in signal.Heads)
                    {
                        if (math.abs(across - signal.Mast) > math.abs(tip - signal.Mast)) tip = across;
                        float3 at = centre + right * across;
                        var head = new Vector3(at.x, foot + ArmHeight - 0.5f, at.z);
                        steel.Add(Matrix4x4.TRS(head, turn, new Vector3(0.35f, 0.9f, 0.3f)));
                        m_StopHeads.Add(new StopHead
                        {
                            Stop = (long)PersistentIds.Of(em, e), Middle = middle, Reach = (look.To - look.From) * 0.5f + StopHoldReach, At = head, Turn = turn,
                        });
                    }

                    float3 arm = centre + right * ((signal.Mast + tip) * 0.5f);
                    steel.Add(Matrix4x4.TRS(new Vector3(mast.x, foot + ArmHeight * 0.5f, mast.z), Quaternion.identity, new Vector3(ArmThickness, ArmHeight, ArmThickness)));
                    steel.Add(Matrix4x4.TRS(new Vector3(arm.x, foot + ArmHeight, arm.z), Quaternion.Euler(0f, AssetModels.YawOf(right.xz), 0f),
                        new Vector3(ArmThickness, ArmThickness, math.max(0.1f, math.abs(tip - signal.Mast)))));
                }
            }

            m_StopSignalSteel.Set(m_Cube, steel);
        }
    }
}
