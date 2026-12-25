using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>The drawn street stops the roads are drawn with (#1550, #1561), and the road they raise, for what drives over it.</summary>
    public sealed partial class RoadMeshPresenter
    {
        /// <summary>The roads raised at kerbside tram stops, as they are drawn now.</summary>
        public static readonly RaisedRoads Raised = new RaisedRoads();

        Dictionary<Entity, List<StreetStopLook>> m_StopLooks = new Dictionary<Entity, List<StreetStopLook>>();
        uint m_StopLooksFor = uint.MaxValue;

        /// <summary>Whether a drawn stop came, went or changed since the roads were drawn: looked at only when the stops and lines changed, and most changes are to lines.</summary>
        bool StopLooksChanged(EntityManager em)
        {
            uint version = TransportEditor.Version(em);
            if (version == m_StopLooksFor) return false;
            m_StopLooksFor = version;
            Dictionary<Entity, List<StreetStopLook>> before = m_StopLooks;
            m_StopLooks = TransportEditor.StopLooks(em);
            bool changed = before.Count != m_StopLooks.Count;
            foreach (KeyValuePair<Entity, List<StreetStopLook>> road in m_StopLooks)
            {
                changed |= !before.TryGetValue(road.Key, out List<StreetStopLook> was) || StampOf(was) != StampOf(road.Value);
            }

            return changed;
        }

        void CollectStopLooks(EntityManager em)
        {
            m_StopLooksFor = TransportEditor.Version(em);
            m_StopLooks = TransportEditor.StopLooks(em);
            Raised.Clear();
            foreach (KeyValuePair<Entity, List<StreetStopLook>> road in m_StopLooks)
            {
                if (!em.Exists(road.Key) || RoadNetworkEditor.IsLandmarkDeck(em, road.Key)) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(road.Key);
                Core.Roads.Lanes.CrossSection section = SegmentCrossSection.Read(em, road.Key);
                foreach (StreetStopLook stop in road.Value) Raised.Add(s.Curve, section, stop, s.Vertical.Elevates());
            }
        }

        /// <summary>A number that changes with the drawn stops of a road and how they were built, 0 for none.</summary>
        int StopLooksStamp(Entity segment) => m_StopLooks.TryGetValue(segment, out List<StreetStopLook> looks) ? StampOf(looks) : 0;

        static int StampOf(List<StreetStopLook> looks)
        {
            int h = 17;
            foreach (StreetStopLook s in looks)
            {
                h = unchecked(h * 31 + ((int)s.Layout | (int)s.Serves << 4 | (s.HoldSignal ? 256 : 0)));
                h = unchecked(h * 31 + s.Strip * 64 + s.Side * 8 + s.Runs);
                h = unchecked(h * 31 + s.ParkingStrip);
                foreach (float x in new[] { s.From, s.To, s.Across, s.PlatformWidth, s.Height, s.RampMetres, s.KerbWidth, s.RaisedRoadWidth })
                {
                    h = unchecked(h * 31 + (int)Unity.Mathematics.math.round(x * 1000f));
                }
            }

            return h == 0 ? 1 : h;
        }
    }
}
