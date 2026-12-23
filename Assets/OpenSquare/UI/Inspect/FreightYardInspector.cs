using System.Collections.Generic;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Inspects a freight yard (#208, #919): a click on its site shows its
    /// handling positions (cranes, hoppers, pumps, forklifts, ramps), the
    /// track its trains work on and the train it sends out, as pictures, names
    /// and numbers only on mouse-over. The track rows are the track nearest the yard, then
    /// the gauges and the power the player may set instead
    /// (<see cref="SetFreightYardTrackCommand"/>). The train rows are the
    /// locomotives that fit that track (the container train first), then the
    /// wagons on its gauge once a locomotive is chosen; a click sends
    /// <see cref="SetFreightYardTrainCommand"/>. Where a stanchion wagon runs on
    /// its gauge, a last row shows which train it is sending now and why: the
    /// timber train when timber is most of the goods waiting, else its own
    /// (#939, <see cref="FreightTrains.SendsTimber"/>). The rows are
    /// kept across the card's refreshes and made again only when what they
    /// offer changes, so a click is never lost.
    /// </summary>
    public sealed class FreightYardInspector : IInspector
    {
        public static readonly FreightYardInspector Instance = new FreightYardInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        /// <summary>The height of the box picked, metres.</summary>
        const float PickHeight = 8f;

        readonly VisualElement m_Page = new VisualElement();
        string m_Shape;

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            Vector3 o = ray.origin, d = ray.direction;
            float ground = !float.IsInfinity(groundDistance) && groundDistance > 0f ? groundDistance : float.MaxValue;
            bool found = false;
            HashSet<Entity> converted = OpenSquare.Simulation.Freight.YardConversion.ConvertedFacilities(em); // #1363: terminals now
            foreach ((Entity e, TransportFacility f) in TransportEditor.Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || !type.IsFreightYard || converted.Contains(e)) continue;
                float t = InspectMaths.RayBox(o.x, o.y, o.z, d.x, d.y, d.z, f.Position.x, f.Position.z, f.Forward.x, f.Forward.y,
                    type.Width * 0.5f, type.Depth * 0.5f, f.Position.y, f.Position.y + PickHeight);
                if (!InspectMaths.InFrontOfGround(t, ground) || t >= distance) continue;
                distance = t;
                target = new InspectTarget(e);
                found = true;
            }

            return found;
        }

        public bool Exists(EntityManager em, in InspectTarget target) =>
            target.Entity != Entity.Null && em.Exists(target.Entity) && em.HasComponent<TransportFacility>(target.Entity);

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            TransportFacility facility = em.GetComponentData<TransportFacility>(target.Entity);
            TransportFacilityType type = TransportCatalog.Type(facility.Type.ToString());
            view.Title(type != null && type.Sidings > 1 ? IconKind.Train : IconKind.Warehouse, type != null ? Translations.T(type.Name) : facility.Type.ToString());
            view.GoTo(facility.Position);
            view.Lens("transit.lines");
            if (type == null || !type.IsFreightYard) return;

            AssetCatalog catalog = AssetCatalog.Current;
            YardTrack track = TransportSystem.TrackOf(em, target.Entity, TrafficSystem.Of(em.World));
            bool trackSet = em.HasComponent<FreightYardTrack>(target.Entity);
            long? today = Today(em);
            List<CatalogAsset> locos = FreightTrains.Locomotives(catalog, track, today);
            List<CatalogAsset> wagons = FreightTrains.Wagons(catalog, track, today);
            // On a vacuum tube (#1228) the yard's own train is the tube's container train, its track the tube's.
            TransitVehicleType standard = FreightTrains.DefaultTrain(catalog, track, today) ?? RailFreight.Train;
            string chosenLoco = string.Empty, chosenWagons = string.Empty;
            if (em.HasComponent<FreightYardTrain>(target.Entity))
            {
                FreightYardTrain chosen = em.GetComponentData<FreightYardTrain>(target.Entity);
                chosenLoco = chosen.Locomotive.ToString();
                chosenWagons = chosen.Wagons.ToString();
            }

            view.Section(IconKind.Freight, Translations.T("Its freight train"));
            float2 at = facility.Position.xz;
            // Which train it sends now (#939): its timber train when timber is most of what waits.
            BusService buses = TransportSystem.Of(em.World)?.Buses;
            long key = (long)Core.Saving.PersistentIds.Of(em, target.Entity);
            TransitVehicleType timber = null;
            bool hasTimber = buses != null && buses.TryTimberTrain(key, out timber);
            bool sendsTimber = hasTimber && buses.TrainSentFrom(key) != null;
            string shape = Shape(target.Entity, track, locos, wagons, chosenLoco, chosenWagons) + (trackSet ? "|set" : "|nearest")
                + (hasTimber ? (sendsTimber ? "|timber" : "|own") : string.Empty);
            if (shape != m_Shape)
            {
                m_Shape = shape;
                m_Page.Clear();
                m_Page.Add(PositionsRow(FreightYard.Of(type, default)));
                if (!track.OwnTrains)
                {
                    m_Page.Add(GaugeRow(at, track, trackSet));
                    m_Page.Add(PowerRow(at, track, trackSet));
                }

                m_Page.Add(LocomotiveRow(at, standard, locos, chosenLoco, chosenWagons, wagons));
                if (chosenLoco.Length > 0) m_Page.Add(WagonRow(at, wagons, chosenLoco, chosenWagons));
                if (hasTimber) m_Page.Add(SendingRow(timber, sendsTimber, chosenWagons));
            }

            view.Add(m_Page);
        }

        /// <summary>The track nearest the yard, then each gauge the rules' main and commuter lines come in; the yard's is lit.</summary>
        static VisualElement GaugeRow(float2 at, YardTrack track, bool trackSet)
        {
            VisualElement row = Ui.Box("os-dock-option-row");
            row.Add(Tile(IconKind.Link, null, Translations.T("The track nearest the yard"), !trackSet,
                () => CommandQueue.Enqueue(SetFreightYardTrackCommand.ToNearest(at))));
            foreach (int gauge in FreightTrains.YardGauges(Core.Rail.RailRules.Current))
            {
                int g = gauge;
                // TRANSLATORS: A text in the freight yard inspector. {0} is a value
                // A length of track, its rails as far apart as the gauge; the number on mouse-over.
                // units-ignore: a gauge is named by its millimetres everywhere, as on the track tools.
                Button tile = Tile(new Icon(Core.Pictures.GlyphNames.Gauge(g)), null, Translations.T("{0} mm gauge", g), trackSet && track.GaugeMm == g,
                    () => CommandQueue.Enqueue(new SetFreightYardTrackCommand(at, false, g, track.Wired, track.ThirdRail)));
                row.Add(tile);
            }

            return row;
        }

        /// <summary>No wires (diesels only), overhead wires, a third rail; the yard's power is lit once the player set it.</summary>
        static VisualElement PowerRow(float2 at, YardTrack track, bool trackSet)
        {
            VisualElement row = Ui.Box("os-dock-option-row", "os-dock-option-row-next");
            void Add(IconKind icon, string name, bool wired, bool thirdRail) =>
                row.Add(Tile(icon, null, name, trackSet && track.Wired == wired && track.ThirdRail == thirdRail,
                    () => CommandQueue.Enqueue(new SetFreightYardTrackCommand(at, false, track.GaugeMm, wired, thirdRail))));
            Add(IconKind.Ban, Translations.T("No wires: diesel locomotives only"), false, false);
            // TRANSLATORS: A text in the freight yard inspector, beside the power line icon. Short text: keep the translation short too
            Add(IconKind.PowerLine, Translations.T("Overhead wires"), true, false);
            // TRANSLATORS: A text in the freight yard inspector, beside the cable icon. Short text: keep the translation short too
            Add(IconKind.Cable, Translations.T("Third rail"), false, true);
            return row;
        }

        /// <summary>
        /// The train the yard sends now (#939), shown, not clicked: its own train
        /// and its timber train, the one sent lit, why on mouse-over.
        /// </summary>
        static VisualElement SendingRow(TransitVehicleType timber, bool sendsTimber, string chosenWagons)
        {
            VisualElement row = Ui.Box("os-dock-option-row", "os-dock-option-row-next");
            void Add(IconKind icon, string assetId, string tooltip, bool on)
            {
                var tile = new VisualElement();
                tile.AddToClassList("os-option");
                tile.AddToClassList("os-dock-tile");
                tile.EnableInClassList("os-on", on);
                tile.Add(new Icon(icon));
                if (!string.IsNullOrEmpty(assetId)) DockPictures.OfTool(tile, null, assetId);
                tile.tooltip = tooltip;
                row.Add(tile);
            }

            string own = chosenWagons.Length > 0 ? chosenWagons : RailFreight.Train.AssetId;
            Add(IconKind.Train, own, sendsTimber
                ? Translations.T("Its own train: sent again when timber is no longer most of the goods waiting")
                : Translations.T("Sending its own train: timber is not most of the goods waiting"), !sendsTimber);
            Add(IconKind.Trees, timber.MiddleAssetId, sendsTimber
                ? Translations.T("Sending a timber train: most of the goods waiting are timber")
                : Translations.T("A timber train: sent when most of the goods waiting are timber"), sendsTimber);
            return row;
        }

        /// <summary>
        /// The yard's handling positions (#919): a picture for each kind it has,
        /// how many on mouse-over. Shown, not clicked.
        /// </summary>
        static VisualElement PositionsRow(FreightYard yard)
        {
            VisualElement row = Ui.Box("os-dock-option-row");
            void Add(string glyph, int count, string tooltip)
            {
                if (count <= 0) return;
                var tile = new VisualElement();
                tile.AddToClassList("os-option");
                tile.AddToClassList("os-dock-tile");
                tile.Add(new Icon(glyph));
                tile.tooltip = tooltip;
                row.Add(tile);
            }

            // TRANSLATORS: A text in the freight yard inspector (element os-yard-crane). {0} is the count
            Add("os-yard-crane", yard.Cranes, Translations.N(yard.Cranes, "{0} crane or reach stacker, for containers", "{0} cranes or reach stackers, for containers"));
            // TRANSLATORS: A text in the freight yard inspector (element os-yard-hopper). {0} is the count
            Add("os-yard-hopper", yard.Hoppers, Translations.N(yard.Hoppers, "{0} track hopper, for bulk", "{0} track hoppers, for bulk"));
            // TRANSLATORS: A text in the freight yard inspector (element os-yard-pump). {0} is the count
            Add("os-yard-pump", yard.Pumps, Translations.N(yard.Pumps, "{0} pump, for liquids", "{0} pumps, for liquids"));
            // TRANSLATORS: A text in the freight yard inspector (element os-yard-forklift). {0} is the count
            Add("os-yard-forklift", yard.Forklifts, Translations.N(yard.Forklifts, "{0} forklift, for goods", "{0} forklifts, for goods"));
            // TRANSLATORS: A text in the freight yard inspector (element os-yard-ramp). {0} is the count
            Add("os-yard-ramp", yard.Ramps, Translations.N(yard.Ramps, "{0} ramp, for vehicles", "{0} ramps, for vehicles"));
            return row;
        }

        static long? Today(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(typeof(SimClock));
            return query.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : (long?)null;
        }

        static string Shape(Entity yard, YardTrack track, List<CatalogAsset> locos, List<CatalogAsset> wagons, string loco, string wagon)
        {
            var sb = new StringBuilder();
            sb.Append(yard.Index).Append(':').Append(yard.Version).Append('|').Append(track).Append('|').Append(loco).Append('|').Append(wagon);
            foreach (CatalogAsset a in locos) sb.Append('|').Append(a.FullId);
            sb.Append('#');
            foreach (CatalogAsset a in wagons) sb.Append('|').Append(a.FullId);
            return sb.ToString();
        }

        /// <summary>The container train, then each locomotive that fits; the one the yard sends out is lit.</summary>
        static VisualElement LocomotiveRow(float2 at, TransitVehicleType standard, List<CatalogAsset> locos, string chosenLoco, string chosenWagons, List<CatalogAsset> wagons)
        {
            VisualElement row = Ui.Box("os-dock-option-row");
            Button container = Tile(IconKind.Train, standard.AssetId, Translations.T(standard.Name), chosenLoco.Length == 0,
                () => CommandQueue.Enqueue(new SetFreightYardTrainCommand(at, string.Empty, string.Empty)));
            row.Add(container);
            foreach (CatalogAsset loco in locos)
            {
                string id = loco.FullId;
                string wagon = WagonsFor(loco, chosenWagons, wagons);
                Button tile = Tile(IconKind.Train, id, Translations.T(loco.Definition.Name), id == chosenLoco,
                    () => CommandQueue.Enqueue(new SetFreightYardTrainCommand(at, id, wagon)));
                tile.SetEnabled(wagon.Length > 0);
                row.Add(tile);
            }

            return row;
        }

        /// <summary>The wagons on the yard's gauge for the chosen locomotive; the ones it hauls are lit.</summary>
        static VisualElement WagonRow(float2 at, List<CatalogAsset> wagons, string chosenLoco, string chosenWagons)
        {
            VisualElement row = Ui.Box("os-dock-option-row", "os-dock-option-row-next");
            foreach (CatalogAsset wagon in wagons)
            {
                string id = wagon.FullId;
                row.Add(Tile(IconKind.Box, id, Translations.T(wagon.Definition.Name), id == chosenWagons,
                    () => CommandQueue.Enqueue(new SetFreightYardTrainCommand(at, chosenLoco, id))));
            }

            return row;
        }

        /// <summary>
        /// The wagons a newly chosen locomotive hauls: those the yard has now when they
        /// may run behind it, else its own usual wagons, else the first on the gauge.
        /// </summary>
        static string WagonsFor(CatalogAsset loco, string chosenWagons, List<CatalogAsset> wagons)
        {
            foreach (CatalogAsset w in wagons)
            {
                if (w.FullId == chosenWagons) return chosenWagons;
            }

            string usual = loco.Definition.Spec.MiddleCar.Length > 0 && loco.Package != null
                ? AssetDefinition.FullId(loco.Package.Id, loco.Definition.Spec.MiddleCar)
                : null;
            foreach (CatalogAsset w in wagons)
            {
                if (w.FullId == usual) return usual;
            }

            return wagons.Count > 0 ? wagons[0].FullId : string.Empty;
        }

        /// <summary>A picture tile: the asset's picture over a pictogram, its name as the tooltip, lit when chosen.</summary>
        static Button Tile(IconKind icon, string assetId, string name, bool chosen, System.Action click) =>
            Tile(new Icon(icon), assetId, name, chosen, click);

        static Button Tile(Icon icon, string assetId, string name, bool chosen, System.Action click)
        {
            var tile = new Button(click);
            tile.AddToClassList("os-tool");
            tile.AddToClassList("os-option");
            tile.AddToClassList("os-dock-tile");
            tile.EnableInClassList("os-on", chosen);
            tile.Add(icon);
            if (!string.IsNullOrEmpty(assetId)) DockPictures.OfTool(tile, null, assetId);
            tile.tooltip = name;
            return tile;
        }
    }
}
