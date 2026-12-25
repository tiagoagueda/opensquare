using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Freight;
using Unity.Entities;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>What the part in hand is to its neighbours (#1363): the danger zone drawn round it, and the distances shown round the others.</summary>
    public sealed partial class FreightToolDraft
    {
        /// <summary>
        /// The ground of the part being drawn with the goods it could hold, as its check judged it; empty when nothing that
        /// holds goods is. A ready-made terminal's are each of its own sort.
        /// </summary>
        public readonly List<HazardSite> Zones = new List<HazardSite>();

        /// <summary>Goes up each time what is in hand is worked out again or dropped: what is drawn round it is kept until then.</summary>
        public int Looks { get; private set; }

        void Zone(LoadingPlacePlan plan)
        {
            LoadingPlaceRequest r = plan.Request;
            HazardSite Site(in Rect2 ground) => LoadingPlaceChecks.SiteOf(r, ground);
            if (r.Host == LoadingHost.Ground)
            {
                Zones.Add(Site(r.Ground));
                return;
            }

            if (m_Track == null || r.Host != LoadingHost.Track) return;
            foreach ((float from, float to, Judgement _) in plan.Stretches)
            {
                Zones.Add(Site(LoadingPlaceChecks.StretchOf(m_Track, m_Track.Arc.TAt(from), m_Track.Arc.TAt(to), r.Side, r.Width)));
            }
        }

        // A ready-made terminal is not built yet: its own parts say only which of them hold dangerous goods. None gets the mark
        // for them, which the player asks for by drawing: only its racks and tanks count.
        void Zone(PresetOffer preset)
        {
            IReadOnlyList<GoodDef> goods = EconomySession.Catalog?.Goods;
            FreightPlaceRules rules = FreightPlaceRules.Current;
            foreach (PresetOffer.Part part in preset.Parts)
            {
                DeclaredPart p = part.Declared;
                uint classes = p.Place != LoadingPlaceKind.None ? rules.ClassesOf(p.Place, PlaceFlags.None, p.Product, goods)
                    : p.Store != FreightStorageKind.None ? rules.ClassesOf(p.Store, PlaceFlags.None, p.Product, goods) : 0;
                if (classes != 0) Zones.Add(new HazardSite { Kind = HazardSiteKind.Other, Footprint = part.Ground, Classes = classes, Product = p.Product });
            }
        }

        // ---- what the console sets --------------------------------------------------------------

        /// <summary>Sets a mark new places and stores get where their kind has it, rather than switching it.</summary>
        public void Set(PlaceFlags flag, bool on)
        {
            if (Has(flag) != on) Toggle(flag);
        }
    }
}
