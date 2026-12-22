using System.Collections.Generic;
using System.Text;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Transit;
using OpenSquare.UI.Economy;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Three map modes that read the economy: the goods on their way (issue #723), the homes of residents
    /// working in the neighbouring towns (issue #682) and the firms in need (issue #753). The maps
    /// (<see cref="CargoLensMap"/>, <see cref="OutCommuterMap"/>, <see cref="FirmNeedMap"/>) are built from
    /// the economy on demand, at most every <see cref="RefreshSeconds"/> of real time, never in the tick,
    /// and never saved.
    /// </summary>
    public static class EconomyLensOverlay
    {
        /// <summary>Real seconds a built map is used before it is built again.</summary>
        public const float RefreshSeconds = 5f;

        public const float CellMetres = 16f;

        static LayerLens<CargoLensMap> s_Cargo;
        static LayerLens<OutCommuterMap> s_Out;
        static LayerLens<FirmNeedMap> s_Needs;

        static CargoLensMap s_CargoMap;
        static OutCommuterMap s_OutMap;
        static FirmNeedMap s_NeedMap;
        static EconomyWorld s_For;
        static float s_BuiltAt = float.MinValue;

        /// <summary>Whether the maps are older than <see cref="RefreshSeconds"/> or belong to another game.</summary>
        static bool Stale(EconomyWorld world) => world != s_For || Time.realtimeSinceStartup - s_BuiltAt >= RefreshSeconds;

        static void Remember(EconomyWorld world)
        {
            s_For = world;
            s_BuiltAt = Time.realtimeSinceStartup;
        }

        static CargoLensMap Cargo(EntityManager _)
        {
            EconomyWorld world = EconomySession.Current;
            if (world == null) return null;
            if (s_CargoMap == null || Stale(world))
            {
                s_CargoMap = new CargoLensMap(world.ShipmentsOnTheWay);
                Remember(world);
            }

            return s_CargoMap;
        }

        static OutCommuterMap Out(EntityManager _)
        {
            EconomyWorld world = EconomySession.Current;
            if (world == null) return null;
            if (s_OutMap == null || Stale(world))
            {
                s_OutMap = new OutCommuterMap(world);
                Remember(world);
            }

            return s_OutMap;
        }

        static FirmNeedMap Needs(EntityManager _)
        {
            EconomyWorld world = EconomySession.Current;
            if (world == null) return null;
            if (s_NeedMap == null || Stale(world))
            {
                s_NeedMap = new FirmNeedMap(world);
                Remember(world);
            }

            return s_NeedMap;
        }

        public static void Register()
        {
            s_Cargo ??= new LayerLens<CargoLensMap>
            {
                Id = "cargo-flows", Icon = IconKind.Freight, LayerName = "economy.cargo", CellMetres = CellMetres,
                Data = Cargo,
                Paint = (map, layer) => map.Paint(layer),
                Ramp = _ => NumberRamp.Of(0.5f, (1f, 0xFDE0C5), (20f, 0xF59E58), (100f, 0xD7501F), (500f, 0x6B1D5C)),
                // TRANSLATORS: Legend entry of the goods map (economy lens); {0} is a mass of goods already with its unit, for the colour of that step.
                Entries = (_, ramp) => NumberLegend.Entries(ramp, v => Translations.T("Goods starting or ending a trip here: {0}", DisplayUnits.Mass(v, "#,0")), rows: 5,
                    hiddenName: Translations.T("No goods on their way")),
                Note = CargoNote,
            };
            s_Cargo.ListAs("Goods on their way");

            s_Out ??= new LayerLens<OutCommuterMap>
            {
                Id = "out-commuters", Icon = IconKind.Residents, LayerName = "economy.outcommuters", CellMetres = CellMetres,
                Data = Out,
                Paint = (map, layer) => map.Homes.Paint(layer),
                Ramp = _ => NumberRamp.Of(0.5f, (1f, 0xD9E8F5), (5f, 0x7FB0E8), (20f, 0x2F6FBF), (60f, 0x1B2F6B)),
                // TRANSLATORS: Legend entry of the out-commuters map (economy lens); {0} is a number of residents, for the colour of that step.
                Entries = (_, ramp) => NumberLegend.Entries(ramp, v => Translations.T("Residents working in other towns: {0}", Mathf.RoundToInt(v)), rows: 5,
                    hiddenName: Translations.T("Nobody here works in another town")),
                Note = OutNote,
            };
            s_Out.ListAs("Residents working in other towns");

            s_Needs ??= new LayerLens<FirmNeedMap>
            {
                Id = "firms-in-need", Icon = IconKind.Warning, LayerName = "economy.firmneeds", CellMetres = CellMetres,
                Data = Needs,
                Paint = (map, layer) => map.Needs.Paint(layer),
                Ramp = _ => NumberRamp.Of(0.5f, (1f, 0xFDD49E), (3f, 0xFC8D59), (6f, 0xD7301F), (12f, 0x54278F)).Means(NumberRamp.Meaning.BadHigh),
                // TRANSLATORS: Legend entry of the firms-in-need map (economy lens); {0} is a number of needs (a firm short of workers, customers or supplies), for the colour of that step.
                Entries = (_, ramp) => NumberLegend.Entries(ramp, v => Translations.T("Needs of firms here: {0}", Mathf.RoundToInt(v)), rows: 5,
                    hiddenName: Translations.T("No firm here needs help")),
                Note = NeedsNote,
            };
            s_Needs.ListAs("Firms that need help");
        }

        // TRANSLATORS: Where a flow of goods starts or ends, in the note under the goods map (economy lens): {0} and {1} are the map's x and z coordinates, each a distance with its unit (from the map's centre).
        static string Place(float2 at) => Translations.T("near x {0}, z {1}", DisplayUnits.Length(Mathf.RoundToInt(at.x)), DisplayUnits.Length(Mathf.RoundToInt(at.y)));

        static string CargoNote(CargoLensMap map, float2 at)
        {
            if (map.Flows.Count == 0) return Translations.T("No goods are on their way.");
            // TRANSLATORS: First line of the note under the goods map (economy lens). {0} is a mass of goods leaving, {1} a mass arriving, both with their unit; {2} is a distance with its unit, the radius around the screen centre.
            string here = Translations.T("Where the camera looks: {0} leaving and {1} arriving within {2}.",
                DisplayUnits.Mass(map.Leaving.WeightNear(at.x, at.y), "#,0.#"), DisplayUnits.Mass(map.Arriving.WeightNear(at.x, at.y), "#,0.#"), DisplayUnits.Length(SpotMap<float>.Radius));
            long[] kg = map.KilosByMode;
            // TRANSLATORS: Second line of the note under the goods map (economy lens), the whole city. {0} to {4} are masses of goods already with their unit, carried by road, train, ship, air and pipeline.
            string city = Translations.T("Goods on their way: {0} by road, {1} by train, {2} by ship, {3} by air, {4} by pipeline.",
                DisplayUnits.Mass(kg[(int)TransportMode.Road] / 1000.0), DisplayUnits.Mass(kg[(int)TransportMode.Rail] / 1000.0), DisplayUnits.Mass(kg[(int)TransportMode.Sea] / 1000.0),
                DisplayUnits.Mass(kg[(int)TransportMode.Air] / 1000.0), DisplayUnits.Mass(kg[(int)TransportMode.Pipeline] / 1000.0));
            var sb = new StringBuilder(here).Append('\n').Append(city);
            CargoFlow top = map.Flows[0];
            // TRANSLATORS: Last line of the note under the goods map (economy lens). {0} is a mass with its unit; {1} and {2} are the start and end, each a place ("near x .., z .. m") or "beyond the map".
            sb.Append('\n').Append(Translations.T("Heaviest flow: {0} from {1} to {2}.",
                DisplayUnits.Mass(top.MassKg / 1000.0), top.FromOutside ? Translations.T("beyond the map") : Place(new float2(top.FromCellX * CargoFlows.DefaultCellMetres, top.FromCellZ * CargoFlows.DefaultCellMetres)),
                top.ToOutside ? Translations.T("beyond the map") : Place(new float2(top.ToCellX * CargoFlows.DefaultCellMetres, top.ToCellZ * CargoFlows.DefaultCellMetres))));
            return sb.ToString();
        }

        static string OutNote(OutCommuterMap map, float2 at)
        {
            if (map.Homes.Count == 0) return Translations.T("Nobody from the city works in another town.");
            int here = Mathf.RoundToInt(map.Homes.WeightNear(at.x, at.y));
            string note = here == 0
                // TRANSLATORS: First line of the note under the out-commuters map (economy lens), when no resident nearby works in another town. {0} is a distance with its unit.
                ? Translations.T("Where the camera looks: nobody works in another town within {0}.", DisplayUnits.Length(SpotMap<float>.Radius))
                // TRANSLATORS: First line of the note under the out-commuters map (economy lens). {0} is a number of residents near the screen centre; can be 1 or more.
                : Translations.T("Where the camera looks: {0} residents work in other towns.", DisplayUnits.Count(here));
            EconomyWorld world = EconomySession.Current;
            foreach ((int regionId, int workers) in map.RegionsNear(at.x, at.y))
            {
                string name = world != null && regionId >= 0 && regionId < world.Regions.Count ? world.Regions[regionId].Name : string.Empty;
                // TRANSLATORS: Line of the note under the out-commuters map (economy lens), one per town. {0} is the name of the town where they work; {1} is how many of the nearby residents work there.
                note += "\n" + Translations.T("{0}: {1} of them", name, DisplayUnits.Count(workers));
                if (note.Length > 400) break;
            }

            // TRANSLATORS: Last line of the note under the out-commuters map (economy lens). {0} is the number of residents of the whole city who work in other towns.
            return note + "\n" + Translations.T("In all, {0} residents work in other towns.", DisplayUnits.Count(map.Homes.Count));
        }

        static string NeedsNote(FirmNeedMap map, float2 at)
        {
            if (map.Needs.Count == 0) return Translations.T("No firm is short of workers, customers or supplies.");
            int[] counts = map.CountsNear(at.x, at.y);
            int total = 0;
            foreach (int c in counts) total += c;
            // TRANSLATORS: First line of the note under the firms-in-need map (economy lens), when no firm nearby needs help. {0} is a distance with its unit.
            if (total == 0) return Translations.T("Where the camera looks: no firm needs help within {0}.", DisplayUnits.Length(SpotMap<float>.Radius))
                // TRANSLATORS: Second line of the note under the firms-in-need map (economy lens). {0} is the number of needs of all firms in the city.
                + "\n" + Translations.T("In all, {0} needs of firms across the city.", DisplayUnits.Count(map.Needs.Count));
            // TRANSLATORS: First line of the note under the firms-in-need map (economy lens); a list of the worst needs follows. {0} is a number of needs; {1} is a distance with its unit.
            var sb = new StringBuilder(Translations.T("Where the camera looks: {0} needs of firms within {1}:", DisplayUnits.Count(total), DisplayUnits.Length(SpotMap<float>.Radius)));
            foreach (FirmNeed n in map.WorstNear(at.x, at.y, 3))
            {
                sb.Append('\n').Append(Translations.T(n.Firm.Industry.Name)).Append(": ").Append(NeedLine(n));
            }

            return sb.ToString();
        }

        /// <summary>One need in words: what is short, and what would help.</summary>
        public static string NeedLine(FirmNeed n) => EconomyPanels.NeedText(n) + ". " + EconomyPanels.NeedHelp(n.Help);

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Cargo = null;
            s_Out = null;
            s_Needs = null;
            s_CargoMap = null;
            s_OutMap = null;
            s_NeedMap = null;
            s_For = null;
            s_BuiltAt = float.MinValue;
        }
    }
}
