using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.UI
{
    /// <summary>A ship of a port and where it is (#2124): <see cref="Days"/> of the calendar until it is at the port, or leaves it; NaN when nobody knows.</summary>
    public readonly struct PortShip
    {
        public readonly ShipPhase Phase;
        public readonly double Days;

        public PortShip(ShipPhase phase, double days)
        {
            Phase = phase;
            Days = days;
        }
    }

    /// <summary>What keeps a port from working, the first first.</summary>
    public enum PortNeed
    {
        None,
        Depth,
        Sea,
        Road,
        Crane,
    }

    /// <summary>What the card of a cargo port (#2124, <see cref="PortInspector"/>) says, Unity-free so it can be tested. The texts are translated already.</summary>
    public static class PortFacts
    {
        /// <summary>What a port with this card handles; a quay only for fish, ferries or cruise passengers has none.</summary>
        public const PortCargo Cargo = PortCargo.Containers | PortCargo.General | PortCargo.Bulk | PortCargo.Liquid | PortCargo.Gas;

        public static bool HasCard(PortLine line) => line != null && (line.Kind == PortKind.Quay || line.Kind == PortKind.Jetty) && (line.Handles & Cargo) != 0;

        public static string Title(PortLine line) => line.Kind == PortKind.Jetty
            // TRANSLATORS: Title of the card of a jetty where tankers bring or fetch oil, chemicals or gas. Short text: keep the translation short too
            ? Translations.T("Tanker jetty")
            // TRANSLATORS: Title of the card of a quay with its cranes, where cargo ships load and unload. Short text: keep the translation short too
            : Translations.T("Cargo port");

        // ---- the ships -----------------------------------------------------------------------

        /// <summary>The cargo ships of a port, those at the port first, then by when they are there.</summary>
        public static List<PortShip> Ships(SeaFreightFleet fleet, long portKey, ulong now)
        {
            var ships = new List<PortShip>();
            foreach (CargoShip c in fleet.Ships)
            {
                if (!fleet.TryService(c.Line, out SeaService s) || s.Port.Key != portKey) continue;
                // Under way its boat says when it is there: till then what is left of the voyage as reckoned.
                double left = c.UntilTick != ulong.MaxValue ? Seconds(now, c.UntilTick) : Math.Max(0.0, s.ReckonedSeconds - Seconds(c.SinceTick, now));
                double seconds = c.Phase switch
                {
                    ShipPhase.Away => left + s.ReckonedSeconds,
                    ShipPhase.Inbound => left,
                    ShipPhase.Berthed => left,
                    ShipPhase.Approach => 0.0,
                    _ => double.NaN,
                };
                ships.Add(new PortShip(c.Phase, seconds / 3_600.0 * fleet.Pace));
            }

            return ships.OrderBy(s => Order(s.Phase)).ThenBy(s => s.Days).ToList();
        }

        static double Seconds(ulong from, ulong to) => to > from ? (to - from) / (double)SimConstants.TicksPerSecond : 0.0;

        /// <summary>The tankers on the map for a jetty: a call is known only once its load is complete, so none is foretold.</summary>
        public static List<PortShip> Tankers(IReadOnlyList<TankerPortCall> calls, PortLine line, IEnumerable<TankerType> types, long nowMs)
        {
            var ships = new List<PortShip>();
            foreach (TankerPortCall call in calls)
            {
                if (call.JettyId != line.Id) continue;
                TankerType type = types.FirstOrDefault(t => t.Id == call.TypeId);
                if (type == null) continue;
                double hours = TankerTerminals.BerthHours(type, type.CargoTonnes, line.PerHour[(int)PortUnit.Tonnes]);
                if (!TankerTrade.ShipAt(call, hours, nowMs, out double along, out bool leaving)) continue;
                double until = (call.AtMs - nowMs) / 86_400_000.0;
                ships.Add(leaving ? new PortShip(ShipPhase.Outbound, double.NaN)
                    : along > 0 ? new PortShip(ShipPhase.Inbound, until)
                    : new PortShip(ShipPhase.Berthed, until + hours / 24.0));
            }

            return ships.OrderBy(s => Order(s.Phase)).ThenBy(s => s.Days).ToList();
        }

        static int Order(ShipPhase phase) => phase switch
        {
            ShipPhase.Berthed => 0,
            ShipPhase.Approach => 1,
            ShipPhase.AtAnchor => 2,
            ShipPhase.Inbound => 3,
            ShipPhase.Away => 4,
            _ => 5,
        };

        /// <summary>Calendar days until the next ship is at the port; NaN when none is on its way.</summary>
        public static double NextDays(IEnumerable<PortShip> ships)
        {
            double next = double.NaN;
            foreach (PortShip s in ships)
            {
                if (s.Phase != ShipPhase.Away && s.Phase != ShipPhase.Inbound && s.Phase != ShipPhase.Approach) continue;
                if (double.IsNaN(next) || s.Days < next) next = s.Days;
            }

            return next;
        }

        public static string Next(double days)
        {
            if (double.IsNaN(days)) return Translations.T("No ship is on its way");
            int n = (int)Math.Round(days);
            // TRANSLATORS: On the card of a port. {0} is a number of days of the calendar
            return n < 1 ? Translations.T("The next ship is here in less than a day") : Translations.N(n, "The next ship is here in about {0} day", "The next ship is here in about {0} days");
        }

        public static string Ship(in PortShip ship)
        {
            int n = double.IsNaN(ship.Days) ? 0 : (int)Math.Round(ship.Days);
            switch (ship.Phase)
            {
                case ShipPhase.Away:
                    return Translations.T("Beyond the map") + "\n" + Here(n);
                case ShipPhase.Inbound:
                    return Translations.T("Coming in from the sea") + "\n" + Here(n);
                case ShipPhase.Approach:
                    return Translations.T("Sailing to its berth");
                case ShipPhase.AtAnchor:
                    return Translations.T("At anchor, until a berth is free");
                case ShipPhase.Berthed:
                    return Translations.T("Alongside, loading and unloading") + "\n" + (n < 1
                        ? Translations.T("It leaves in less than a day")
                        // TRANSLATORS: On the card of a port, under "Alongside, loading and unloading". {0} is a number of days of the calendar
                        : Translations.N(n, "It leaves in about {0} day", "It leaves in about {0} days"));
                default:
                    return Translations.T("On its way out to sea");
            }
        }

        static string Here(int days) => days < 1
            ? Translations.T("It is here in less than a day")
            // TRANSLATORS: On the card of a port, under where a ship is. {0} is a number of days of the calendar
            : Translations.N(days, "It is here in about {0} day", "It is here in about {0} days");

        // ---- the goods -----------------------------------------------------------------------

        /// <summary>Goods waiting for a port's ships by class: on the quay to go out, and beyond the map to come in.</summary>
        public static (long[] Here, long[] Beyond) Waiting(SeaFreightFleet fleet, long portKey)
        {
            var here = new long[StockClasses.Count];
            var beyond = new long[StockClasses.Count];
            foreach (SeaService s in fleet.Services)
            {
                if (s.Port.Key != portKey) continue;
                for (int i = 1; i < StockClasses.Count; i++)
                {
                    here[i] += fleet.Book.WaitingKg(s.Line, portKey, (StockClass)i);
                    beyond[i] += fleet.Book.WaitingKg(s.Line, SeaFreight.LinkKeyFor(s.Line), (StockClass)i);
                }
            }

            return (here, beyond);
        }

        static string Tonnes(long kg) => DisplayUnits.Mass(kg / 1_000.0);

        static string Name(StockClass stock) => Translations.T(StockClasses.Name(stock));

        public static string WaitingText(StockClass stock, long here, long beyond) => Name(stock)
            // TRANSLATORS: On the card of a port, under a kind of goods. {0} is a weight
            + (here > 0 ? "\n" + Translations.T("{0} waiting here for a ship", Tonnes(here)) : string.Empty)
            // TRANSLATORS: On the card of a port, under a kind of goods. {0} is a weight of goods for the city that lie at other ports
            + (beyond > 0 ? "\n" + Translations.T("{0} waiting beyond the map to come in", Tonnes(beyond)) : string.Empty);

        /// <summary>The classes there is anything of in a month or the one before it.</summary>
        public static IEnumerable<StockClass> Lifted(PortMonth last, PortMonth now)
        {
            for (int i = 1; i < StockClasses.Count; i++)
            {
                if (last.OffKg[i] + last.OnKg[i] + now.OffKg[i] + now.OnKg[i] > 0) yield return (StockClass)i;
            }
        }

        public static string LiftedText(StockClass stock, PortMonth last, PortMonth now)
        {
            int i = (int)stock;
            return Name(stock)
                // TRANSLATORS: On the card of a port, under a kind of goods. {0} is the weight taken off ships, {1} the weight put on ships
                + "\n" + Translations.T("Last month: {0} off ships, {1} on", Tonnes(last.OffKg[i]), Tonnes(last.OnKg[i]))
                // TRANSLATORS: On the card of a port, under "Last month: ...". {0} is the weight taken off ships, {1} the weight put on ships
                + "\n" + Translations.T("This month so far: {0} off, {1} on", Tonnes(now.OffKg[i]), Tonnes(now.OnKg[i]));
        }

        // ---- money ---------------------------------------------------------------------------

        public static string Dues(PortMonth last, PortMonth now) =>
            // TRANSLATORS: On the card of a port: what ships paid the city for calling there. {0} is an amount of money
            Translations.T("Harbour dues last month: {0}", MunicipalBudget.Money(last.DuesCents))
            // TRANSLATORS: On the card of a port, under "Harbour dues last month". {0} is an amount of money
            + "\n" + Translations.T("This month so far: {0}", MunicipalBudget.Money(now.DuesCents));

        public static string Upkeep(long monthlyCents) =>
            // TRANSLATORS: On the card of a port. {0} is the money its quays, cranes and tanks and the people working there cost each month
            Translations.T("Upkeep and wages a month: {0}", MunicipalBudget.Money(monthlyCents));

        // ---- its parts -----------------------------------------------------------------------

        public static string Berths(PortLine line)
        {
            float length = 0f, least = float.PositiveInfinity, most = 0f;
            int shallow = 0;
            foreach (PortBerth b in line.Berths)
            {
                length += b.LengthMetres;
                least = Math.Min(least, b.DepthMetres);
                most = Math.Max(most, b.MaxDraughtMetres);
                if (!b.Usable) shallow++;
            }

            // TRANSLATORS: On the card of a port. {0} is a length, {1} a depth of water, {2} how deep ships may lie in it
            string text = Translations.T("{0} of quay, {1} deep at low tide, for ships up to {2} draught", DisplayUnits.Length(length), DisplayUnits.Height(least), DisplayUnits.Height(most));
            // TRANSLATORS: On the card of a port. {0} is a number of berths (places where a ship lies)
            if (shallow > 0) text += "\n" + Translations.N(shallow, "{0} berth is too shallow", "{0} berths are too shallow");
            return text;
        }

        public static string Cranes(PortFacilities ports, PortLine line)
        {
            int boxes = line.Cranes.Count(id => (ports.Get(id).Spec.Handles & PortCargo.Containers) != 0), other = line.Cranes.Count - boxes;
            // TRANSLATORS: On the card of a port. {0} is a number of cranes that lift containers
            string text = Translations.N(boxes, "{0} container crane", "{0} container cranes");
            // TRANSLATORS: On the card of a port, under the number of container cranes. {0} is a number of cranes that lift anything but containers
            return other > 0 ? text + "\n" + Translations.N(other, "{0} harbour crane for other goods", "{0} harbour cranes for other goods") : text;
        }

        public static string Tanks(PortLine line) =>
            // TRANSLATORS: On the card of a tanker jetty. {0} is the weight its tanks hold
            Translations.T("Its tanks hold {0}", DisplayUnits.Mass(line.StorageTonnes));

        /// <summary>
        /// How far away a click finds a port. Its boxes are mostly air, and ships lie under the cranes' booms: where the pointer is on
        /// the port (<paramref name="onPort"/>) it comes just before the quay wall (at a quarter of a metre) and the ground, after
        /// whatever stands or lies there; where the pointer only goes through a crane, after everything on the ground behind it too.
        /// </summary>
        /// <param name="ground">How far the ground is, <see cref="float.MaxValue"/> when the pointer is on none.</param>
        public static float PickDistance(float hit, float ground, bool onPort) => ground == float.MaxValue ? hit : onPort ? ground - 0.3f : ground + 1f;

        /// <summary>
        /// The first thing that keeps a port from working: water deep enough for its ships, a way to the open sea, a road within a
        /// lorry's reach, and, where it has none, a crane for containers (the ships then lift them themselves, three times slower).
        /// </summary>
        /// <param name="port">The cargo port a quay is, null for a jetty or where no berth can be used.</param>
        public static PortNeed Need(PortFacilities ports, PortLine line, CargoPort? port, IEnumerable<TankerType> types, bool sea, bool road)
        {
            bool jetty = line.Kind == PortKind.Jetty;
            bool deep = jetty ? TakesTanker(ports, line, types) : port.HasValue && port.Value.Takes(SeaFreight.DraughtMetres);
            if (!deep) return PortNeed.Depth;
            if (!sea) return PortNeed.Sea;
            if (!road) return PortNeed.Road;
            return !jetty && !line.Cranes.Any(id => (ports.Get(id).Spec.Handles & PortCargo.Containers) != 0) ? PortNeed.Crane : PortNeed.None;
        }

        static bool TakesTanker(PortFacilities ports, PortLine line, IEnumerable<TankerType> types)
        {
            foreach (PortCargo cargo in new[] { PortCargo.Liquid, PortCargo.Gas })
            {
                if ((line.Handles & cargo) == 0) continue;
                if (TankerTerminals.TankerAt(ports, line, cargo, types, false, out _) != null || TankerTerminals.TankerAt(ports, line, cargo, types, true, out _) != null) return true;
            }

            return false;
        }

        public static string NeedText(PortNeed need, bool jetty) => need switch
        {
            PortNeed.Depth => jetty ? Translations.T("The water is not deep enough for a tanker")
                // TRANSLATORS: On the card of a port no ship comes to. {0} is a depth of water
                : Translations.T("Cargo ships need {0} of water at low tide, all along the quay", DisplayUnits.Height(SeaFreight.DraughtMetres + SeaFreight.UnderKeelMetres)),
            PortNeed.Sea => Translations.T("Ships have no way from here to the open sea"),
            PortNeed.Road => Translations.T("No road comes near for the lorries"),
            PortNeed.Crane => Translations.T("No container crane: ships unload with their own gear, three times slower"),
            _ => null,
        };
    }
}
