using System.Collections.Generic;
using System.Threading.Tasks;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics.Policies;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using OpenSquare.Presentation.Traffic;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Drawing a low-traffic neighbourhood (issue #735; docs/ROADS.md, "Low-traffic
    /// neighbourhoods"): clicks go round the area, and one on the first corner makes it
    /// (<see cref="PlaceLowTrafficSchemeCommand"/>). Meanwhile the preview shows the streets it
    /// takes and where its filters would stand, and the hint what they do: the ways through that
    /// stop, and how much further residents drive (<see cref="LowTrafficEffect"/>).
    /// </summary>
    public sealed partial class RoadTool
    {
        /// <summary>Bus gates on every filtered street; otherwise bollards, but on the streets buses use.</summary>
        public static bool LowTrafficBusGates { get; set; }

        /// <summary>The neighbourhood tool is in hand: the neighbourhoods' map shows with it.</summary>
        public static bool DrawingLowTraffic => s_Instance != null && s_Instance.isActiveAndEnabled && s_Instance.m_Mode == Mode.LowTraffic;

        /// <summary>A click this near the first corner closes the area, metres; and the least distance between corners.</summary>
        const float CloseCornerMetres = 12f, MinCornerMetres = 4f;

        /// <summary>Seconds the pointer rests before the detours are worked out: they are looked for on every street round.</summary>
        const float LowTrafficRest = 0.2f;

        readonly List<float2> m_LowTrafficCorners = new List<float2>();
        LowTrafficStreets m_LowTrafficStreets;
        uint m_LowTrafficRoads;
        LowTrafficProposal m_LowTrafficProposal;
        LowTrafficEffect? m_LowTrafficEffect;
        Task<LowTrafficEffect> m_LowTrafficWork;
        HashSet<Entity> m_LowTrafficBuses;
        (int2 at, int corners, uint roads, uint schemes) m_LowTrafficKey;
        float m_LowTrafficMoved;
        bool m_LowTrafficClosing;
        StreetStrips m_LowTrafficStrips;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetLowTraffic() => LowTrafficBusGates = false;

        /// <summary>The area drawn so far is dropped (another mode, another tool).</summary>
        void DropLowTraffic()
        {
            m_LowTrafficCorners.Clear();
            m_LowTrafficProposal = null;
            m_LowTrafficEffect = null;
            m_LowTrafficWork = null;
            m_LowTrafficStreets = null;
            m_LowTrafficBuses = null;
            m_LowTrafficKey = default;
        }

        /// <summary>Esc or a right click: the last corner goes; false when there was none.</summary>
        bool StepLowTrafficBack()
        {
            if (m_Mode != Mode.LowTraffic || m_LowTrafficCorners.Count == 0) return false;
            m_LowTrafficCorners.RemoveAt(m_LowTrafficCorners.Count - 1);
            m_LowTrafficKey = default;
            return true;
        }

        void UpdateLowTraffic(EntityManager em, float3 ground, Mouse mouse)
        {
            m_Hover = ground;
            if (!MapSession.HasMap) return;
            m_Hover.y = MapSession.GroundHeight(ground.x, ground.z);
            m_LowTrafficClosing = m_LowTrafficCorners.Count >= LowTrafficSchemes.MinPoints &&
                math.distance(ground.xz, m_LowTrafficCorners[0]) < CloseCornerMetres;
            PlanLowTraffic(em, ground.xz);

            if (!mouse.leftButton.wasPressedThisFrame) return;
            if (m_LowTrafficClosing)
            {
                if (m_LowTrafficProposal != null) SentCommands.Tell(m_LowTrafficProposal.Reason); // #1931
                if (m_LowTrafficProposal == null || m_LowTrafficProposal.Reason != null) return;
                CommandQueue.Enqueue(new PlaceLowTrafficSchemeCommand(m_LowTrafficCorners.ToArray(), LowTrafficBusGates, BusStreetsOf(em)));
                DropLowTraffic();
                return;
            }

            int n = m_LowTrafficCorners.Count;
            if (n < LowTrafficSchemes.MaxPoints && (n == 0 || math.distance(m_LowTrafficCorners[n - 1], ground.xz) >= MinCornerMetres))
            {
                m_LowTrafficCorners.Add(ground.xz);
            }
        }

        // The streets are read once a road network; the filters follow the pointer; the detours wait until it rests.
        void PlanLowTraffic(EntityManager em, float2 pointer)
        {
            uint roads = RoadNetworkEditor.GetVersion(em);
            var key = (m_LowTrafficClosing ? new int2(int.MinValue) : new int2(math.round(pointer / 4f)), m_LowTrafficCorners.Count, roads,
                MapSession.Current.LowTrafficSchemes.Revision);
            if (!key.Equals(m_LowTrafficKey))
            {
                m_LowTrafficKey = key;
                m_LowTrafficMoved = Time.unscaledTime;
                m_LowTrafficProposal = null;
                m_LowTrafficEffect = null;
                m_LowTrafficWork = null; // what is still worked out is of the area before
                var corners = new List<float2>(m_LowTrafficCorners);
                if (!m_LowTrafficClosing) corners.Add(pointer);
                if (corners.Count < LowTrafficSchemes.MinPoints) return;
                if (m_LowTrafficStreets == null || m_LowTrafficRoads != roads)
                {
                    m_LowTrafficStreets = LowTrafficStreets.Read(em);
                    m_LowTrafficBuses = BusSegments(em);
                    m_LowTrafficRoads = roads;
                }

                m_LowTrafficProposal = LowTrafficProposal.Of(MapSession.Current, m_LowTrafficStreets, corners);
            }

            if (m_LowTrafficProposal != null && m_LowTrafficEffect == null && m_LowTrafficWork == null && m_LowTrafficProposal.Reason == null &&
                Time.unscaledTime - m_LowTrafficMoved >= LowTrafficRest)
            {
                // Off the main thread, on a copy: a large area in a large city takes longer than a frame.
                var streets = new List<LowTrafficPlan.Street>(m_LowTrafficStreets.Streets);
                List<PolicyFilter> filters = m_LowTrafficProposal.Filters, standing = m_LowTrafficStreets.Standing;
                m_LowTrafficWork = Task.Run(() => LowTrafficEffect.Of(streets, filters, standing));
            }

            if (m_LowTrafficWork != null && m_LowTrafficWork.IsCompleted && m_LowTrafficEffect == null)
            {
                if (m_LowTrafficWork.IsFaulted) Debug.LogException(m_LowTrafficWork.Exception);
                m_LowTrafficEffect = m_LowTrafficWork.IsFaulted ? default(LowTrafficEffect) : m_LowTrafficWork.Result;
                m_LowTrafficWork = null;
            }
        }

        /// <summary>The roads the bus and trolleybus lines drive on.</summary>
        static HashSet<Entity> BusSegments(EntityManager em)
        {
            var roads = new HashSet<Entity>();
            TrafficSystem traffic = em.World?.GetExistingSystemManaged<TrafficSystem>();
            BusService service = TransportSystem.Of(em.World)?.Buses;
            if (traffic?.Sim == null || !traffic.FollowsRoads || service == null) return roads;
            foreach (BusService.Line line in service.Lines)
            {
                foreach (int t in service.WayOf(line))
                {
                    if (traffic.Sim.Network.IsTurnTraversable(t)) continue;
                    Entity road = traffic.SegmentOfLane(t);
                    if (road != Entity.Null) roads.Add(road);
                }
            }

            return roads;
        }

        bool TakesBusGate(Entity segment) => LowTrafficBusGates || m_LowTrafficBuses != null && m_LowTrafficBuses.Contains(segment);

        /// <summary>The middles of the streets to be filtered that buses use, for the command.</summary>
        float2[] BusStreetsOf(EntityManager em)
        {
            var middles = new List<float2>();
            foreach (PolicyFilter f in m_LowTrafficProposal.Filters)
            {
                Entity segment = m_LowTrafficStreets.ByKey[f.Road];
                if (m_LowTrafficBuses == null || !m_LowTrafficBuses.Contains(segment) || middles.Count >= PlaceLowTrafficSchemeCommand.MaxBusStreets) continue;
                middles.Add(em.GetComponentData<RoadSegment>(segment).Curve.Position(0.5f).xz);
            }

            return middles.ToArray();
        }

        string LowTrafficHint()
        {
            if (m_LowTrafficCorners.Count < 2)
            {
                return Translations.T("Click round the streets to keep through traffic out of, corner by corner. Cars still reach every street; people and bicycles pass everywhere.");
            }

            string what = m_LowTrafficClosing
                ? Translations.T("Click to put up the filters.")
                : Translations.T("Click the next corner, or the first one again to finish. Esc takes the last corner away.");
            LowTrafficProposal plan = m_LowTrafficProposal;
            if (plan == null) return what;
            if (plan.Reason != null) return what + "\n" + Translations.T(plan.Reason);
            // TRANSLATORS: A text in the road tool. {0} is a count of modal filters
            what += "\n" + Translations.N(plan.Filters.Count, "{0} filter", "{0} filters");
            if (!(m_LowTrafficEffect is LowTrafficEffect e)) return what;
            // TRANSLATORS: A text in the road tool: routes through a neighbourhood from one way in to another. {0} is how many there are; {1} is how many are left
            what += "  " + Translations.T("Ways through: {0}, then {1}.", e.ThroughBefore, e.ThroughAfter);
            // TRANSLATORS: A text in the road tool. {0} is a length; {1} is a length
            what += " " + Translations.T("Residents drive {0} further on average, {1} at most.", DisplayUnits.Length(e.MeanDetour), DisplayUnits.Length(e.LongestDetour));
            if (e.OneWayLeft > 0)
            {
                // TRANSLATORS: A text in the road tool. {0} is a count of streets
                what += "\n" + Translations.N(e.OneWayLeft, "{0} one-way street still leads through: turn it round or make it two-way.",
                    "{0} one-way streets still lead through: turn them round or make them two-way.");
            }

            return what;
        }

        void DrawLowTraffic()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            // Good: the streets it takes; mark: the outline and bollards; special: bus gates; invalid: why it cannot be.
            m_LowTrafficStrips ??= new StreetStrips("Low-traffic preview", ViewTone.Valid, ViewTone.Mark, ViewTone.Special, ViewTone.Invalid);
            m_LowTrafficStrips.Clear();
            LowTrafficProposal plan = m_LowTrafficProposal;
            int outline = plan?.Reason != null ? 3 : 1;
            for (int i = 0; i < m_LowTrafficCorners.Count; i++)
            {
                float3 a = On(m_LowTrafficCorners[i]);
                m_LowTrafficStrips.Disc(outline, a, i == 0 && m_LowTrafficClosing ? 4f : 2f, PreviewY + 0.62f);
                bool last = i + 1 == m_LowTrafficCorners.Count;
                m_LowTrafficStrips.Line(outline, a, last ? m_LowTrafficClosing ? On(m_LowTrafficCorners[0]) : m_Hover : On(m_LowTrafficCorners[i + 1]), 0.6f, PreviewY + 0.6f);
            }

            if (!m_LowTrafficClosing) m_LowTrafficStrips.Disc(outline, m_Hover, 2f, PreviewY + 0.62f);
            if (plan != null)
            {
                foreach (LowTrafficPlan.Street s in plan.Streets.Streets)
                {
                    if (!s.Inner || !plan.Streets.ByKey.TryGetValue(s.Key, out Entity e) || !em.Exists(e)) continue;
                    RoadSegment data = em.GetComponentData<RoadSegment>(e);
                    m_LowTrafficStrips.Road(0, data, SegmentCrossSection.HalfWidth(em, e) * 0.6f, PreviewY + 0.5f);
                }

                foreach (PolicyFilter f in plan.Filters)
                {
                    if (!plan.Streets.ByKey.TryGetValue(f.Road, out Entity e) || !em.Exists(e)) continue;
                    m_LowTrafficStrips.Disc(TakesBusGate(e) ? 2 : 1, LowTrafficView.FilterPoint(em, e, f.AtStart), LowTrafficView.FilterRadius, PreviewY + 0.64f);
                }
            }

            m_LowTrafficStrips.Lay();
            m_LowTrafficStrips.Draw();
        }

        static float3 On(float2 p) => new float3(p.x, MapSession.GroundHeight(p.x, p.y), p.y);
    }
}
