using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Freight;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>What a parcel terminal's card has beside the others' (#1363, 2.19): its stretch of platform and the passenger lines on its track.</summary>
    public sealed partial class FreightTerminalInspector
    {
        /// <summary>A tile for each parcel place, amber with the reason while it is closed, and one for the passenger lines whose trains wait for the parcel train and it for them.</summary>
        static void FillParcels(EntityManager em, Entity terminal, InspectView view)
        {
            var row = Ui.Box("os-dock-option-row");
            var lines = new SortedSet<int>();
            foreach (Entity e in FreightQueries.Of<LoadingPlace>(em, terminal))
            {
                LoadingPlace p = em.GetComponentData<LoadingPlace>(e);
                if (p.Host != LoadingHost.Platform) continue;
                float metres = FreightQueries.PlatformStretch(em, p, out string closed);
                row.Add(Shown(FreightGlyphs.Of(p.Kind), IconKind.Freight, closed != null ? Translations.T(closed) : FreightTerminalFacts.Stretch(metres), closed != null));
                lines.UnionWith(FreightQueries.PassengerLines(em, p));
            }

            if (lines.Count > 0) row.Add(Shown(null, IconKind.Person, FreightTerminalFacts.SharedTrack(new List<int>(lines)), true));
            view.Add(row);
        }
    }
}
