using OpenSquare.Core.Freight;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Parcel platforms with the freight tool (#1363, 2.19): the pointer takes the drawn platform under it, whose side and
    /// width the place has, and the drag stays on it.
    /// </summary>
    public sealed partial class FreightToolDraft
    {
        /// <summary>How near the pointer must be to a platform to draw along it, metres.</summary>
        const float PlatformReach = 8f;

        // The platform being drawn along or resized on; null for places beside a track.
        Entity m_Platform;

        // The platform under the pointer with its track and side; false when there is none, or its kind of place is not in hand.
        bool OnPlatform(EntityManager em, float3 hit)
        {
            m_Platform = LoadingPlaceKinds.Host(m_Kind) == LoadingHost.Platform ? StationQueries.PlatformAt(em, hit, PlatformReach) : Entity.Null;
            if (m_Platform == Entity.Null) return false;
            Platform p = em.GetComponentData<Platform>(m_Platform);
            m_Segment = p.Segment;
            m_Track = StationQueries.Track(em, m_Segment);
            m_Side = p.Side;
            if (m_Track == null)
            {
                m_Platform = Entity.Null;
                return false;
            }

            FreightQueries.ParcelMarks(em, m_Platform, Entity.Null, m_Marks);
            return true;
        }

        // The metres of track a place may lie on: its platform's, or all but the ends of the track.
        float2 RoomOn(EntityManager em)
        {
            if (m_Platform == Entity.Null || !em.Exists(m_Platform) || !em.HasComponent<Platform>(m_Platform)) return FreightDrawing.Room(m_Track);
            Platform p = em.GetComponentData<Platform>(m_Platform);
            return new float2(p.From, p.To);
        }
    }
}
