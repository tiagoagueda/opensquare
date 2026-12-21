using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.People;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Simulation.People;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The rent and displacement map modes (issue #754; docs/design/LAND.md
    /// "Rent and affordability"): the share of income homes take round each
    /// place, and where households were pushed out of their homes in the past
    /// year (<see cref="Affordability"/>). They only read the city.
    /// </summary>
    public static class AffordabilityOverlay
    {
        static LayerLens<Affordability> s_Rent, s_Displacement;

        public static void Register()
        {
            s_Rent ??= new LayerLens<Affordability>
            {
                Id = "rent", Icon = IconKind.Home, LayerName = Affordability.RentLayerName, CellMetres = Affordability.CellMetres,
                Data = AffordabilitySession.Current,
                Paint = (map, layer) => map.PaintRent(layer),
                Ramp = _ => Affordability.RentRamp(),
                Entries = RentEntries,
                Note = RentNote,
            };
            s_Rent.ListAs("Rent and affordability");

            s_Displacement ??= new LayerLens<Affordability>
            {
                Id = "displacement", Icon = IconKind.Warning, LayerName = Affordability.DisplacementLayerName, CellMetres = Affordability.CellMetres,
                Data = AffordabilitySession.Current,
                Paint = (map, layer) => map.PaintDisplacement(layer),
                Ramp = _ => Affordability.DisplacementRamp(),
                // TRANSLATORS: A text in the affordability overlay, beside the warning icon. {0} is the round to int
                Entries = (_, ramp) => NumberLegend.Entries(ramp, v => Translations.T("Households displaced: {0}", Mathf.RoundToInt(v)), rows: 5,
                    // TRANSLATORS: A text in the affordability overlay, beside the warning icon. Short text: keep the translation short too
                    hiddenName: Translations.T("Nobody displaced")),
                Note = DisplacementNote,
            };
            // TRANSLATORS: A text in the affordability overlay. Short text: keep the translation short too
            s_Displacement.ListAs("Displacement");
        }

        static IEnumerable<MapLegend.Entry> RentEntries(Affordability map, NumberRamp ramp)
        {
            foreach (int share in new[] { 60, HomeMoving.RentSharePercent, 30, 20 })
            {
                yield return new MapLegend.Entry
                {
                    Colour = NumberLegend.ColourOf(ramp.Rgb(share)),
                    // TRANSLATORS: A map lens title in the affordability overlay. {0} is the share
                    Name = Translations.T("{0} % of income", share),
                };
            }

            yield return new MapLegend.Entry { Colour = UiColours.Clear, Name = Translations.T("Nobody lives here") };
        }

        static string Money(long cents) => DisplayUnits.Money(cents / 100.0);

        static string RentNote(Affordability map, float2 at)
        {
            AffordabilityArea city = map.City;
            if (city.Households == 0) return Translations.T("No household has paid for a home yet.");
            AffordabilityArea here = map.At(at.x, at.y);
            string place = here.Households == 0
                // TRANSLATORS: A text in the affordability overlay. {0} is a length
                ? Translations.T("Where the camera looks: nobody lives within {0}.", DisplayUnits.Length(Affordability.Radius))
                // TRANSLATORS: A text in the affordability overlay. {0} is the share percent; {1} is an amount of money; {2} is an amount of money; {3} is a number; {4} is a number
                : Translations.T("Where the camera looks: homes take {0} % of income ({1} of {2} a month on average); households paying more than they can afford: {3} of {4}.",
                    here.SharePercent, Money(here.MeanCostCents), Money(here.MeanIncomeCents), DisplayUnits.Count(here.OverBudget), DisplayUnits.Count(here.Households));
            // TRANSLATORS: A text in the affordability overlay. {0} is the share percent; {1} is a number; {2} is a number
            return place + "\n" + Translations.T("City: {0} % of income; households paying more than they can afford: {1} of {2}. A home's cost is the rent, or an owner's upkeep and mortgage.",
                city.SharePercent, DisplayUnits.Count(city.OverBudget), DisplayUnits.Count(city.Households));
        }

        static string DisplacementNote(Affordability map, float2 at)
        {
            AffordabilityArea city = map.City;
            if (city.Displaced == 0) return Translations.T("No household was displaced in the past year.");
            AffordabilityArea here = map.At(at.x, at.y);
            // TRANSLATORS: A text in the affordability overlay. {0} is a number; {1} is a number; {2} is a number
            return Translations.T("Where the camera looks, past year: {0} moved for a cheaper home, {1} left the city unable to pay, {2} lost their home.",
                    DisplayUnits.Count(here.MovedForCost), DisplayUnits.Count(here.LeftForCost), DisplayUnits.Count(here.LostHome))
                // TRANSLATORS: A text in the affordability overlay. {0} is a number; {1} is a number; {2} is a number
                + "\n" + Translations.T("City, past year: {0} moved for a cheaper home, {1} left the city unable to pay, {2} lost their home.",
                    DisplayUnits.Count(city.MovedForCost), DisplayUnits.Count(city.LeftForCost), DisplayUnits.Count(city.LostHome));
        }

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Rent = null;
            s_Displacement = null;
        }
    }
}
