using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The card of a cargo port (#2124), one for the whole line of quay sections with its cranes, or a tanker jetty with its tanks,
    /// opened by a click on any of them: what it still needs, its ships and where they are, the goods waiting, what was lifted
    /// last month, its dues and upkeep, and its berths and cranes. Pictures; names and figures on mouse-over (<see cref="PortFacts"/>).
    /// Quays for cruise ships, ferries and fishing only have none.
    /// </summary>
    public sealed class PortInspector : IInspector
    {
        public static readonly PortInspector Instance = new PortInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        /// <summary>How opaque the picture of a ship beyond the map is.</summary>
        const float FaintOpacity = 0.5f;

        const string PlaceTool = "props.single";

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            PortFacilities ports = PortSession.Refresh(em);
            if (ports == null || ports.Lines.Count == 0) return false;
            float ground = !float.IsInfinity(groundDistance) && groundDistance > 0f ? groundDistance : float.MaxValue;
            Vector3 o = ray.origin, d = ray.direction;
            QuayDecks decks = PortSession.Decks;
            AssetCatalog catalog = AssetCatalog.Current;
            foreach (PortFacility f in ports.All)
            {
                PortLine line = ports.Line(f.LineId);
                if (!PortFacts.HasCard(line)) continue;
                float y = PortSession.StandingHeight(decks, f.X, f.Z), height = (float)(catalog?.Find(f.AssetId)?.Definition.HeightMetres ?? 1.0);
                (double fx, double fz) = f.Front;
                float t = InspectMaths.RayBox(o.x, o.y, o.z, d.x, d.y, d.z, f.X, f.Z, (float)fx, (float)fz, f.WidthMetres * 0.5f, f.DepthMetres * 0.5f, y - 0.5f, y + height);
                if (!InspectMaths.InFrontOfGround(t, ground) || t >= distance) continue;
                distance = t;
                target = new InspectTarget(Entity.Null, line.Id);
            }

            if (distance == float.MaxValue) return false;
            // The box of a crane is mostly air, and a ship lies under its boom: whatever stands or lies there is picked before the port,
            // which comes just before the quay wall (at a quarter of a metre) and the road.
            if (ground != float.MaxValue) distance = ground - 0.3f;
            return true;
        }

        public bool Exists(EntityManager em, in InspectTarget target) => PortFacts.HasCard(PortSession.Current?.Line((int)target.Id));

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            PortFacilities ports = PortSession.Refresh(em);
            PortLine line = ports?.Line((int)target.Id);
            if (line == null) return;
            bool jetty = line.Kind == PortKind.Jetty;
            view.Title(IconKind.Ferry, PortFacts.Title(line));
            view.GoTo(new float3(line.X, PortSession.StandingHeight(PortSession.Decks, line.X, line.Z), line.Z));
            view.Lens("transit.lines");
            // Edit takes another of its sections in hand, to make it longer.
            string asset = ports.Get(line.Id).AssetId;
            view.Edit(PlaceTool, () => NeedsChecklist.Pick(asset));
            view.Role(PlaceTool);

            TrafficSystem traffic = em.World.GetExistingSystemManaged<TrafficSystem>();
            SeaFreightFleet fleet = traffic?.Freight?.Sea;
            long key = PortSession.KeyOf(line);
            CargoPort? port = null;
            foreach (CargoPort p in PortSession.CargoPorts() ?? System.Array.Empty<CargoPort>())
            {
                if (p.Key == key) port = p;
            }

            PortNeed need = PortFacts.Need(ports, line, port, TankerTerminals.Types, HasSea(traffic, line), HasRoad(traffic, ports, line, port));
            if (need != PortNeed.None) view.Row(IconKind.Warning, PortFacts.NeedText(need, jetty), null, FactTone.Warning);

            List<PortShip> ships = jetty ? PortFacts.Tankers(TankerSession.Trade.Calls, line, TankerTerminals.Types, PortSession.NowMs)
                : fleet != null ? PortFacts.Ships(fleet, key, traffic.Tick) : new List<PortShip>();
            FillShips(ships, jetty, view);
            if (!jetty && fleet != null) FillWaiting(fleet, key, view);
            long month = PortSession.Month;
            PortMonth last = ports.Ledger.Of(line.Id, month - 1), now = ports.Ledger.Of(line.Id, month);
            FillLifted(last, now, view);

            var row = Ui.Box("os-dock-option-row");
            row.Add(FreightTerminalInspector.Shown("waves", IconKind.Ruler, PortFacts.Berths(line), need == PortNeed.Depth));
            if (!jetty) row.Add(FreightTerminalInspector.Shown("os-yard-crane", IconKind.Freight, PortFacts.Cranes(ports, line), need == PortNeed.Crane));
            if (line.StorageTonnes > 0) row.Add(FreightTerminalInspector.Shown(FreightGlyphs.Of(FreightStorageKind.Tank), IconKind.Box, PortFacts.Tanks(line), false));
            // Tankers pay no dues.
            if (!jetty) row.Add(FreightTerminalInspector.Shown(null, IconKind.Ticket, PortFacts.Dues(last, now), false));
            long upkeep = PortBudget.MonthlyCentsOf(ports.Parts(line), id => EconomySession.Current?.PublicStaff.MonthlyWagesCents(id) ?? 0);
            row.Add(FreightTerminalInspector.Shown(null, IconKind.Money, PortFacts.Upkeep(upkeep), false));
            view.Add(row);
        }

        /// <summary>Whether ships find a way from the line to the open sea: a sea lane was made for it.</summary>
        static bool HasSea(TrafficSystem traffic, PortLine line)
        {
            RoadExternalConnections links = traffic?.ExternalConnections;
            if (links == null) return true;
            long key = PortSession.KeyOf(line);
            foreach (SeaLinkInfo link in links.SeaLinks)
            {
                if (CargoPort.KeyOf(link.Position) == key) return true;
            }

            return false;
        }

        static bool HasRoad(TrafficSystem traffic, PortFacilities ports, PortLine line, CargoPort? port)
        {
            if (traffic?.Freight == null) return true;
            return traffic.Freight.HasRoad(port.HasValue ? port.Value.Gate : TankerSession.GateOf(ports, line));
        }

        static void FillShips(List<PortShip> ships, bool jetty, InspectView view)
        {
            // TRANSLATORS: Heading on the card of a port: its ships and where they are. Short text: keep the translation short too
            view.Section(IconKind.Ferry, Translations.T("Ships"));
            var row = Ui.Box("os-dock-option-row");
            foreach (PortShip ship in ships)
            {
                VisualElement tile = FreightTerminalInspector.Shown("ship", IconKind.Ferry, PortFacts.Ship(ship), ship.Phase == ShipPhase.AtAnchor);
                tile.Add(new Icon(MarkOf(ship.Phase)).Classes("os-lead-sm"));
                if (ship.Phase == ShipPhase.Away) tile.style.opacity = FaintOpacity;
                row.Add(tile);
            }

            // Nobody knows of a tanker before its load is complete.
            if (!jetty || ships.Count == 0) row.Add(FreightTerminalInspector.Shown(null, IconKind.Clock, PortFacts.Next(PortFacts.NextDays(ships)), ships.Count == 0 && !jetty));
            view.Add(row);
        }

        static IconKind MarkOf(ShipPhase phase) => phase switch
        {
            ShipPhase.Away => IconKind.Globe,
            ShipPhase.Inbound => IconKind.Import,
            ShipPhase.Approach => IconKind.Import,
            ShipPhase.AtAnchor => IconKind.Clock,
            ShipPhase.Berthed => IconKind.Box,
            _ => IconKind.Export,
        };

        static void FillWaiting(SeaFreightFleet fleet, long key, InspectView view)
        {
            (long[] here, long[] beyond) = PortFacts.Waiting(fleet, key);
            var row = Ui.Box("os-dock-option-row");
            for (int i = 1; i < StockClasses.Count; i++)
            {
                if (here[i] + beyond[i] > 0) row.Add(FreightTerminalInspector.Shown(FreightTerminalFacts.GlyphOf((StockClass)i), IconKind.Box, PortFacts.WaitingText((StockClass)i, here[i], beyond[i]), false));
            }

            if (row.childCount == 0) return;
            // TRANSLATORS: Heading on the card of a port: the goods waiting for a ship. Short text: keep the translation short too
            view.Section(IconKind.Box, Translations.T("Goods waiting"));
            view.Add(row);
        }

        static void FillLifted(PortMonth last, PortMonth now, InspectView view)
        {
            var row = Ui.Box("os-dock-option-row");
            foreach (StockClass stock in PortFacts.Lifted(last, now)) row.Add(FreightTerminalInspector.Shown(FreightTerminalFacts.GlyphOf(stock), IconKind.Box, PortFacts.LiftedText(stock, last, now), false));
            if (row.childCount == 0) return;
            // TRANSLATORS: Heading on the card of a port: the goods taken off and put on ships in a month. Short text: keep the translation short too
            view.Section(IconKind.Calendar, Translations.T("Off and on ships"));
            view.Add(row);
        }
    }
}
