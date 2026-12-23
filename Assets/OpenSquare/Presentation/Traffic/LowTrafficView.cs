using System.Collections.Generic;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Traffic
{
    /// <summary>
    /// The low-traffic neighbourhoods on the map (issue #735): the outline and streets of each one
    /// drawn, and every filter in the city that stops cars, bollards and bus gates apart. Shown as a
    /// lens and while the tool is in hand. The traffic of each neighbourhood now is looked at every
    /// few seconds, for the legend. Reads the simulation only.
    /// </summary>
    public sealed class LowTrafficView : MonoBehaviour
    {
        /// <summary>Whether the map mode is on (the HUD's overlay list).</summary>
        public static bool Shown;

        /// <summary>On the map now: the lens, or the tool.</summary>
        public static bool Visible => Shown || RoadTool.DrawingLowTraffic;

        /// <summary>The scheme the legend points at, drawn stronger; 0 for none.</summary>
        public static int Highlighted;

        /// <summary>The radius of a filter's mark, metres.</summary>
        public const float FilterRadius = 3f;

        /// <summary>Streets of a neighbourhood, bollards, bus gates.</summary>
        static readonly ViewTone[] s_Tones = { ViewTone.Good, ViewTone.Mark, ViewTone.Special };

        public static Color StreetColour => ViewColours.Of(s_Tones[0]);
        public static Color BollardColour => ViewColours.Of(s_Tones[1]);
        public static Color BusGateColour => ViewColours.Of(s_Tones[2]);

        static readonly Dictionary<int, StreetFlow> s_Now = new Dictionary<int, StreetFlow>();

        /// <summary>The traffic on each scheme's streets now, as last looked at (the hour's mean).</summary>
        public static IReadOnlyDictionary<int, StreetFlow> Now => s_Now;

        /// <summary>Goes up at each look.</summary>
        public static int Looks { get; private set; }

        const float Lift = 0.45f, LookSeconds = 5f;

        StreetStrips m_Strips;
        readonly GroundWatch m_Ground = new GroundWatch();
        (uint roads, uint schemes, int highlighted)? m_Laid;
        LowTrafficStreets m_Streets;
        uint m_StreetsRoads;
        float m_NextLook;

        void Awake() => m_Strips = new StreetStrips("Low-traffic map", s_Tones);

        void OnDestroy() => m_Strips.Destroy();

        /// <summary>Where a filter's mark stands: a little way into the street from the junction, clear of its turns.</summary>
        public static float3 FilterPoint(EntityManager em, Entity segment, bool atStart)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            float t = math.min(0.4f, 12f / math.max(1f, s.Length));
            return s.Curve.Position(atStart ? t : 1f - t);
        }

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (!Visible || !MapSession.HasMap || world == null || !world.IsCreated)
            {
                if (m_Laid == null) return;
                m_Laid = null;
                m_Streets = null;
                Highlighted = 0;
                s_Now.Clear();
                return;
            }

            EntityManager em = world.EntityManager;
            TerrainMap map = MapSession.Current;
            uint roads = RoadNetworkEditor.GetVersion(em);
            if (m_Streets == null || m_StreetsRoads != roads)
            {
                m_StreetsRoads = roads;
                m_Streets = LowTrafficStreets.Read(em);
                m_NextLook = 0f;
            }

            var key = (roads, map.LowTrafficSchemes.Revision, Highlighted);
            if (m_Laid != key || m_Ground.Moved(map))
            {
                if (m_Laid?.schemes != key.Revision) m_NextLook = 0f;
                m_Laid = key;
                using (m_Ground.Watching(map)) Lay(em, map);
            }

            if (Time.unscaledTime >= m_NextLook)
            {
                m_NextLook = Time.unscaledTime + LookSeconds;
                s_Now.Clear();
                foreach (LowTrafficScheme scheme in map.LowTrafficSchemes.All)
                {
                    m_Streets.Choose(p => scheme.Contains(p.x, p.y));
                    s_Now[scheme.Id] = LowTrafficStreets.Flow(em, m_Streets);
                }

                Looks++;
            }

            m_Strips.Draw();
        }

        void Lay(EntityManager em, TerrainMap map)
        {
            m_Strips.Clear();
            foreach (LowTrafficScheme scheme in map.LowTrafficSchemes.All)
            {
                bool strong = scheme.Id == Highlighted;
                m_Streets.Choose(p => scheme.Contains(p.x, p.y));
                foreach (LowTrafficPlan.Street s in m_Streets.Streets)
                {
                    if (!s.Inner || !m_Streets.ByKey.TryGetValue(s.Key, out Entity e) || !em.Exists(e)) continue;
                    RoadSegment data = em.GetComponentData<RoadSegment>(e);
                    m_Strips.Road(0, data.Curve, data.Length, SegmentCrossSection.HalfWidth(em, e) * (strong ? 1f : 0.6f), Lift);
                }

                for (int i = 0; i < scheme.Points.Count; i++)
                {
                    (float ax, float az) = scheme.Points[i];
                    (float bx, float bz) = scheme.Points[(i + 1) % scheme.Points.Count];
                    m_Strips.Line(0, new float3(ax, 0f, az), new float3(bx, 0f, bz), strong ? 1.2f : 0.6f, Lift + 0.05f);
                }
            }

            foreach ((Entity segment, Entity node, Core.Roads.Lanes.VehicleMask stopped) in ModalFilterEditor.All(em))
            {
                if ((stopped & Core.Roads.Lanes.VehicleMask.Car) == 0) continue;
                bool atStart = em.GetComponentData<RoadSegment>(segment).Start == node;
                bool buses = (stopped & Core.Roads.Lanes.VehicleMask.Bus) == 0;
                m_Strips.Disc(buses ? 2 : 1, FilterPoint(em, segment, atStart), FilterRadius, Lift + 0.1f);
            }

            m_Strips.Lay();
        }
    }
}
