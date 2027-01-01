using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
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

        // A ready-made terminal's parts that can hold dangerous goods, with the marks they get (#1728).
        void Zone(PresetOffer preset)
        {
            foreach (PresetOffer.Part part in preset.Parts)
            {
                if (part.Site.Classes != 0) Zones.Add(part.Site);
            }
        }

        // ---- what the console sets --------------------------------------------------------------

        /// <summary>Sets a mark new places and stores get where their kind has it, rather than switching it.</summary>
        public void Set(PlaceFlags flag, bool on)
        {
            if (Has(flag) != on) Toggle(flag);
        }
    }

    public static partial class FreightToolText
    {
        /// <summary>Which parts of a ready-made terminal go without the mark for dangerous goods where it is put, by their names (#2128).</summary>
        public static string Unmarked(List<string> parts)
        {
            var names = new List<string>();
            foreach (string part in parts) names.Add(Translations.T(part));
            // TRANSLATORS: By the cursor with a ready-made railway goods terminal (#2128): these parts of it are built, but may not take dangerous goods there. {0} is a list of parts, such as "Container pad, Shed"
            return Translations.T("Too close to others here to take dangerous goods: {0}", string.Join(", ", names));
        }
    }
}
