using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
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
            QuayDecks decks = PortSession.Decks(em);
            AssetCatalog catalog = AssetCatalog.Current;
            Vector3 foot = o + d * ground;
            bool onPort = false;
            foreach (PortFacility f in ports.All)
            {
                PortLine line = ports.Line(f.LineId);
                if (!PortFacts.HasCard(line)) continue;
                float y = PortSession.StandingHeight(decks, f.X, f.Z), height = (float)(catalog?.Find(f.AssetId)?.Definition.HeightMetres ?? 1.0);
                (double fx, double fz) = f.Front;
                float t = InspectMaths.RayBox(o.x, o.y, o.z, d.x, d.y, d.z, f.X, f.Z, (float)fx, (float)fz, f.WidthMetres * 0.5f, f.DepthMetres * 0.5f, y - 0.5f, y + height);
                if (!InspectMaths.InFrontOfGround(t, ground)) continue;
                bool on = ground != float.MaxValue && f.Covers(foot.x, foot.z);
                // The deck of a quay stands over the ground: from the side the ground met is behind it.
                if (!on && f.Kind == PortKind.Quay && decks != null && decks.TryQuay(f.Id, out float deck, out _))
                {
                    float top = InspectMaths.RayBox(o.x, o.y, o.z, d.x, d.y, d.z, f.X, f.Z, (float)fx, (float)fz, f.WidthMetres * 0.5f, f.DepthMetres * 0.5f, deck - 0.5f, deck + 0.1f);
                    on = InspectMaths.InFrontOfGround(top, ground);
                }

                // What the pointer is on, before what it only meets the box of.
                if (onPort && !on || onPort == on && t >= distance) continue;
                distance = t;
                onPort = on;
                target = new InspectTarget(Entity.Null, line.Id);
            }

            if (distance == float.MaxValue) return false;
            distance = PortFacts.PickDistance(distance, ground, onPort);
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
            view.GoTo(new float3(line.X, PortSession.StandingHeight(PortSession.Decks(em), line.X, line.Z), line.Z));
            view.Lens("transit.lines");
            // Edit takes another of its sections in hand, to make it longer.
            string asset = ports.Get(line.Id).AssetId;
            view.Edit(PlaceTool, () => NeedsChecklist.Pick(asset));
            view.Role(PlaceTool);

            // The clock itself: in a game just loaded and still paused no tick has told the ports the time.
            using EntityQuery clocks = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            if (!clocks.TryGetSingleton(out SimClock clock)) return;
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

            List<PortShip> ships = jetty ? PortFacts.Tankers(TankerSession.Trade.Calls, line, TankerTerminals.Types, clock.CalendarMs)
                : fleet != null ? PortFacts.Ships(fleet, key, clock.Tick) : new List<PortShip>();
            FillShips(ships, jetty, view);
            if (!jetty && fleet != null) FillWaiting(fleet, key, view);
            long month = GameCalendar.MonthNumber(clock.CalendarMs);
            PortMonth last = ports.Ledger.Of(ports, line.Id, month - 1), now = ports.Ledger.Of(ports, line.Id, month);
            FillLifted(last, now, view);

            var row = Ui.Box("os-dock-option-row");
            row.Add(FreightTerminalInspector.Shown("waves", IconKind.Ruler, PortFacts.Berths(line), need == PortNeed.Depth));
            if (!jetty) row.Add(FreightTerminalInspector.Shown("os-yard-crane", IconKind.Freight, PortFacts.Cranes(ports, line), need == PortNeed.Crane));
            if (line.StorageTonnes > 0) row.Add(FreightTerminalInspector.Shown(FreightGlyphs.Of(FreightStorageKind.Tank), IconKind.Box, PortFacts.Tanks(line), false));
            // Tankers pay no dues, but what other ships paid there shows.
            if (!jetty || last.DuesCents + now.DuesCents > 0) row.Add(FreightTerminalInspector.Shown(null, IconKind.Ticket, PortFacts.Dues(last, now), false));
            long upkeep = PortBudget.MonthlyCentsOf(ports.Parts(line), id => EconomySession.Current?.PublicStaff.MonthlyWagesCents(id) ?? 0);
            row.Add(FreightTerminalInspector.Shown(null, IconKind.Money, PortFacts.Upkeep(upkeep), false));
            view.Add(row);
        }

        /// <summary>Whether ships find a way from the line to the open sea: a sea lane was made for it; true while that is not known yet (a game just loaded).</summary>
        static bool HasSea(TrafficSystem traffic, PortLine line)
        {
            RoadExternalConnections links = traffic?.ExternalConnections;
            if (links == null || !links.SeaLinksAreCurrent) return true;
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
