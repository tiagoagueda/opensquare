using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Freight;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>A loading place on a firm's lot (#1363): the lot is outlined before the click, for the place will be its firm's own siding.</summary>
    public sealed partial class FreightToolDraft
    {
        /// <summary>How wide the outline of a lot is, metres.</summary>
        const float LotLine = 1f;

        /// <summary>The persistent id of the building whose siding is being drawn or reshaped; 0 for none.</summary>
        public long FirmBuilding { get; private set; }

        /// <summary>Outlines the lot a place lies on, and says whose siding it is and who will pay for it.</summary>
        void Lot(EntityManager em, LoadingPlacePlan plan)
        {
            FirmBuilding = plan.FirmBuilding;
            Entity building = FreightQueries.BuildingById(em, plan.FirmBuilding);
            if (building == Entity.Null) return;
            Rect2 lot = em.GetComponentData<Building>(building).Plot;
            float2 h = lot.HalfSize;
            float line = math.min(LotLine, math.cmin(h)), half = line * 0.5f;
            Square(new Rect2(lot.Point(new float2(0f, h.y - half)), lot.Forward, new float2(h.x, half)), Held);
            Square(new Rect2(lot.Point(new float2(0f, half - h.y)), lot.Forward, new float2(h.x, half)), Held);
            Square(new Rect2(lot.Point(new float2(h.x - half, 0f)), lot.Forward, new float2(half, h.y)), Held);
            Square(new Rect2(lot.Point(new float2(half - h.x, 0f)), lot.Forward, new float2(half, h.y)), Held);

            bool open = !FreightQueries.FirmIn(em, building, out Firm firm).Gone;
            Offer.Note += "\n" + FreightToolText.Siding(open ? firm.Industry.Name : null);
            // The firm pays it, not the city.
            if (open) Offer.UpkeepCentsPerYear = 0;
        }
    }

    public static partial class FreightToolText
    {
        /// <summary>Whose siding a place would be, by its firm's industry (English); null: nobody is in the building.</summary>
        public static string Siding(string industry) => industry != null
            // TRANSLATORS: By the cursor while a place for loading goods is drawn on a firm's land beside a railway track (#1363): it will be that firm's own. {0} is what the firm is, such as "Steelworks"
            ? Translations.T("The firm's own siding: {0}. It pays the upkeep.", Translations.T(industry))
            // TRANSLATORS: By the cursor while a place for loading goods is drawn beside a railway track, on the land of an empty factory or shop (#1363)
            : Translations.T("The own siding of the firm in that building. Closed, and kept up by the city, until a firm with goods moves in.");
    }
}
