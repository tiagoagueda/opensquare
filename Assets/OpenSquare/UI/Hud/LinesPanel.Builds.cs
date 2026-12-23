using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>The fleet view's builds for the lines' gauges, to buy ahead beside the catalog's own vehicles (#1344).</summary>
    public sealed partial class LinesPanel
    {
        /// <summary>
        /// What can be bought ahead (#1344): the catalog's vehicles, each followed by its builds for the gauges and couplings of the
        /// city's lines (<see cref="FleetFits.BuildsFor"/>).
        /// </summary>
        static IEnumerable<TransitVehicleType> BuyAhead()
        {
            var running = new List<TransitVehicleType>();
            if (TryWorld(out EntityManager em, out _))
            {
                List<(Entity e, BusLine line)> lines = TransportEditor.Lines(em);
                lines.Sort((a, b) => a.line.Number.CompareTo(b.line.Number));
                foreach ((Entity _, BusLine line) in lines)
                {
                    if (!TransportEditor.IsStateLine(line)) running.Add(TransitVehicleCatalog.Type(line.VehicleTypeId));
                }
            }

            List<TransitVehicleType> builds = FleetFits.BuildsFor(running);
            foreach (TransitVehicleType t in TransitVehicleCatalog.Types)
            {
                yield return t;
                foreach (TransitVehicleType b in builds)
                {
                    if (b.AssetId == t.AssetId && b.Name == t.Name) yield return b;
                }
            }

            foreach (TransitVehicleType b in builds)
            {
                bool listed = false;
                foreach (TransitVehicleType t in TransitVehicleCatalog.Types) listed |= b.AssetId == t.AssetId && b.Name == t.Name;
                if (!listed) yield return b; // units of different models coupled
            }
        }

        /// <summary>What tells a build from the catalog's vehicle of the same name: its gauge, and its length for units coupled; null for the catalog's own.</summary>
        static VisualElement BuildMark(TransitVehicleType type)
        {
            bool gauged = type.Id.IndexOf('@') >= 0, coupled = TransitVehicleCatalog.UnitsOf(type) > 1;
            if (!gauged && !coupled) return null;
            var mark = Ui.Box("os-row", "os-lines-stat");
            var said = new List<string>();
            if (gauged) said.Add(DisplayUnits.Millimetres(TrainRoutes.GaugeOf(type, RailRules.Current)));
            if (coupled) said.Add(DisplayUnits.Height(type.LengthMetres));
            mark.Add(new Icon("ruler").Classes("os-icon-sm"));
            mark.Add(Ui.Raw(string.Join(" · ", said), "os-vehicle-card-small"));
            // TRANSLATORS: The tooltip of a mark beside a tram or train to buy, which shows a track gauge such as "1450 mm" (gauge: the distance between the rails)
            if (gauged) Ui.LocaliseTooltip(mark, "Built for track of this gauge, as one of your lines has");
            return mark;
        }
    }
}
