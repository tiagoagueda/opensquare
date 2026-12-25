using OpenSquare.Core.Freight;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>Parcel places that follow their platforms (#1363, 2.19).</summary>
    public static partial class FreightEditor
    {
        /// <summary>
        /// After an edit of the railway or of its platforms: gives every parcel place the platform, the track and the metres it
        /// is on now (<see cref="FreightQueries.ParcelsOn"/>). A closed one keeps what it had, less what is gone. Its two
        /// points on the map stay where the player put them. Returns whether any changed.
        /// </summary>
        internal static bool FollowPlatforms(EntityManager em)
        {
            bool any = false;
            foreach (Entity e in FreightQueries.All<LoadingPlace>(em))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (p.Host != LoadingHost.Platform || !Followed(em, ref p)) continue;
                em.SetComponentData(e, p);
                any = true;
            }

            if (any) FreightQueries.Changed();
            return any;
        }

        /// <summary>Brings one place up to date with its platform; whether that changed it.</summary>
        internal static bool Followed(EntityManager em, ref LoadingPlace p)
        {
            ParcelStretch on = FreightQueries.ParcelsOn(em, p);
            LoadingPlace was = p;
            if (on.Closed == null)
            {
                (p.Platform, p.Segment, p.From, p.To, p.Side, p.Width) = (on.Platform, on.Segment, on.From, on.To, on.Side, on.Width);
            }
            else
            {
                if (!em.Exists(p.Platform)) p.Platform = Entity.Null;
                if (!em.Exists(p.Segment)) p.Segment = Entity.Null;
            }

            return p.Platform != was.Platform || p.Segment != was.Segment || p.From != was.From || p.To != was.To || p.Side != was.Side || p.Width != was.Width;
        }
    }
}
