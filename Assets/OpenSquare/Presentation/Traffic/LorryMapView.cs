using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace OpenSquare.Presentation.Traffic
{
    /// <summary>What lorries may do on a road, as the lorry map colours it (issue #736).</summary>
    public enum LorryRoad
    {
        /// <summary>A lorry route.</summary>
        Route,

        /// <summary>Open to lorries, with nothing said about them.</summary>
        Open,

        /// <summary>For access only: no through lorries.</summary>
        Access,

        /// <summary>No lorries: an order, or no lane they may use.</summary>
        Closed,
    }

    /// <summary>
    /// The lorry map mode (issue #736): every road as a strip coloured by what lorries may do on it,
    /// its own order, its district's policy and the lorry-route rule taken together
    /// (<see cref="LaneNetworkSystem.LorryBanOf"/>). Shown as a lens and while the lorry brush is in
    /// hand; laid again only when the roads or the orders change. Reads the simulation only.
    /// </summary>
    public sealed class LorryMapView : MonoBehaviour
    {
        /// <summary>Whether the map mode is on (the HUD's overlay list).</summary>
        public static bool Shown;

        /// <summary>On the map now: the lens, or the brush.</summary>
        public static bool Visible => Shown || RoadTool.PaintingLorryRoutes;

        /// <summary>How long each kind of road is, metres (<see cref="LorryRoad"/>), while on the map.</summary>
        public static readonly double[] Metres = new double[4];

        static readonly ViewTone[] s_Tones = { ViewTone.Good, ViewTone.Neutral, ViewTone.Warn, ViewTone.Bad };

        public static Color ColourOf(LorryRoad kind) => ViewColours.Of(s_Tones[(int)kind]);

        const float Lift = 0.45f;

        StreetStrips m_Strips;
        readonly GroundWatch m_Ground = new GroundWatch();
        (uint roads, ulong orders)? m_Laid;

        void Awake() => m_Strips = new StreetStrips("Lorry map", s_Tones);

        void OnDestroy() => m_Strips.Destroy();

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (!Visible || !MapSession.HasMap || world == null || !world.IsCreated)
            {
                m_Laid = null;
                return;
            }

            EntityManager em = world.EntityManager;
            TerrainMap map = MapSession.Current;
            var key = (RoadNetworkEditor.GetVersion(em), LaneNetworkSystem.LorryBanStamp());
            if (m_Laid != key || m_Ground.Moved(map))
            {
                m_Laid = key;
                using (m_Ground.Watching(map)) Lay(em);
            }

            m_Strips.Draw();
        }

        void Lay(EntityManager em)
        {
            m_Strips.Clear();
            System.Array.Clear(Metres, 0, Metres.Length);
            bool routes = LaneNetworkSystem.AnyLorryRoute(em);
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
            using NativeArray<Entity> segments = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in segments)
            {
                CrossSection section = SegmentCrossSection.Read(em, e);
                if (section == null || section.Network != TrackNetwork.Road || !CarriesCars(section)) continue;
                LorryRoad kind = KindOf(LaneNetworkSystem.LorryBanOf(em, e, section, routes), section);
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                Metres[(int)kind] += s.Length;
                m_Strips.Road((int)kind, s.Curve, s.Length, section.HalfWidth * 0.6f, Lift);
            }

            m_Strips.Lay();
        }

        static LorryRoad KindOf(LorryBan ban, CrossSection section) =>
            !Commands.SetRoadLorryBanCommand.CarriesLorries(section) ? LorryRoad.Closed
            : ban switch
            {
                LorryBan.Route => LorryRoad.Route,
                LorryBan.ExceptAccess => LorryRoad.Access,
                LorryBan.All => LorryRoad.Closed,
                _ => LorryRoad.Open,
            };

        static bool CarriesCars(CrossSection section)
        {
            foreach (LaneSpec lane in section.Lanes)
            {
                if ((lane.Type.Allowed() & VehicleMask.Car) != 0) return true;
            }

            return false;
        }
    }
}
