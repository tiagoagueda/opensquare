using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using Unity.Entities;

namespace OpenSquare.Simulation.Freight
{
    /// <summary>Which parts of a terminal take dangerous goods, and which could (#1695): for its card.</summary>
    public struct DangerousMarks
    {
        /// <summary>Loading places and stores whose kind can have the mark.</summary>
        public int Able;

        /// <summary>Those of them that have it.</summary>
        public int Marked;

        /// <summary>Those without it that could have it where they stand.</summary>
        public int Free;

        /// <summary>Why the first of the others could not (marked for translation); null when all could.</summary>
        public string Reason;
    }

    /// <summary>The mark for dangerous goods of parts that stand (#1695).</summary>
    public static partial class FreightQueries
    {
        /// <summary>The loading places and stores of a terminal whose kind can have the mark, in persistent-id order, places first. Racks and tanks are for one product and have none.</summary>
        public static List<Entity> Markable(EntityManager em, Entity terminal)
        {
            List<Entity> parts = Of<LoadingPlace>(em, terminal);
            parts.RemoveAll(e => (FreightPlaceRules.Current.FlagsOf(em.GetComponentData<LoadingPlace>(e).Kind) & PlaceFlags.DangerousGoods) == 0);
            foreach (Entity e in Of<FreightStorage>(em, terminal))
            {
                if ((FreightPlaceRules.Current.FlagsOf(em.GetComponentData<FreightStorage>(e).Kind) & PlaceFlags.DangerousGoods) != 0) parts.Add(e);
            }

            return parts;
        }

        /// <summary>The marks of a loading place or a store.</summary>
        public static PlaceFlags MarksOn(EntityManager em, Entity part) =>
            em.HasComponent<LoadingPlace>(part) ? em.GetComponentData<LoadingPlace>(part).Flags : em.GetComponentData<FreightStorage>(part).Flags;

        /// <summary>How a terminal stands to dangerous goods.</summary>
        public static DangerousMarks MarksOf(EntityManager em, Entity terminal)
        {
            var marks = new DangerousMarks();
            foreach (Entity e in Markable(em, terminal))
            {
                marks.Able++;
                if ((MarksOn(em, e) & PlaceFlags.DangerousGoods) != 0) marks.Marked++;
                else if (MarkRefusal(em, e) is string reason) marks.Reason ??= reason;
                else marks.Free++;
            }

            return marks;
        }

        /// <summary>
        /// Why a part that stands may not take dangerous goods now: it is nearer than the limit to another part, a building, a
        /// public road or a passenger platform, as when it is drawn with the mark. Null when it may. A converted yard's part is
        /// asked too, for it had no such goods before.
        /// </summary>
        public static string MarkRefusal(EntityManager em, Entity part)
        {
            HazardSite like = LikeMarked(em, part);
            // None of the game's goods that go there is dangerous: the mark makes no zone.
            if (like.Classes == 0) return null;
            var ground = new List<Rect2>();
            var whole = new List<Rect2>();
            Footprint(em, part, ground);
            HazardSources.AddWhole(ground, whole);
            List<HazardSite> now = SitesOf(em, part);
            List<HazardSite> sites = SitesFor(em, part);
            FreightSurroundings around = FreightSurroundings.Of(em, whole, now);
            foreach (Rect2 r in whole)
            {
                like.Footprint = r;
                Judgement judged = Judgement.Worst(HazardZones.Site(like, sites), around.Judge(r));
                if (judged.IsRefused) return judged.Reason;
            }

            return null;
        }

        /// <summary>Why a part may not have the mark back (undo): only the limit counts, as for every undo (<see cref="BackRefusal"/>).</summary>
        internal static string MarkBackRefusal(EntityManager em, Entity part)
        {
            var ground = new List<Rect2>();
            var whole = new List<Rect2>();
            Footprint(em, part, ground);
            HazardSources.AddWhole(ground, whole);
            return BackRefusal(em, LikeMarked(em, part), whole, MarksOn(em, part), part);
        }

        // The part as a site with the mark on, without its ground.
        static HazardSite LikeMarked(EntityManager em, Entity part)
        {
            HazardSite like;
            if (em.HasComponent<LoadingPlace>(part))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(part);
                p.Flags |= PlaceFlags.DangerousGoods;
                like = SiteLike(em, p);
            }
            else
            {
                FreightStorage s = em.GetComponentData<FreightStorage>(part);
                s.Flags |= PlaceFlags.DangerousGoods;
                like = SiteLike(em, s);
            }

            like.Id = (long)PersistentIds.Of(em, part);
            return like;
        }

        // TRANSLATORS: why a railway goods terminal cannot be set to take dangerous goods: none of its loading places and stores is of a kind that can hold packed ones (containers, trailers, a shed).
        public static readonly string NothingToMark = Translations.Mark("Nothing at this goods terminal can take dangerous goods in containers, trailers or packages");
    }

    public static partial class FreightEditor
    {
        /// <summary>
        /// Puts the mark for dangerous goods on every part of a terminal that can have it, or takes it off all (#1695); the parts
        /// changed, each noted for undo. One after another: a part marked first may stand too near the next, which then stays
        /// without. <paramref name="reason"/> says why, when none was changed that should have been.
        /// </summary>
        public static List<Entity> SetDangerousGoods(EntityManager em, Entity terminal, bool takes, out string reason)
        {
            reason = null;
            var changed = new List<Entity>();
            List<Entity> parts = FreightQueries.Markable(em, terminal);
            long now = Stations.PlatformBuilds.CalendarMs(em);
            foreach (Entity e in parts)
            {
                PlaceFlags before = FreightQueries.MarksOn(em, e);
                if ((before & PlaceFlags.DangerousGoods) != 0 == takes) continue;
                if (takes && FreightQueries.MarkRefusal(em, e) is string refusal)
                {
                    reason ??= refusal;
                    continue;
                }

                PutDangerousGoods(em, e, takes);
                FreightBuilds.Note(em, e, new FreightMarkChange { CalendarMs = now, Before = before });
                changed.Add(e);
            }

            if (parts.Count == 0) reason = FreightQueries.NothingToMark;
            else if (changed.Count > 0) reason = null;
            return changed;
        }

        /// <summary>Puts the mark on one part or takes it off, unchecked.</summary>
        internal static void PutDangerousGoods(EntityManager em, Entity part, bool takes)
        {
            PlaceFlags With(PlaceFlags flags) => takes ? flags | PlaceFlags.DangerousGoods : flags & ~PlaceFlags.DangerousGoods;
            if (em.HasComponent<LoadingPlace>(part))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(part);
                p.Flags = With(p.Flags);
                em.SetComponentData(part, p);
                Refresh(em, p.Terminal);
            }
            else
            {
                FreightStorage s = em.GetComponentData<FreightStorage>(part);
                s.Flags = With(s.Flags);
                em.SetComponentData(part, s);
                Refresh(em, s.Terminal);
            }
        }
    }
}
