using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Shipping;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The cargo ships of the sea services as boats on the water (issue #955,
    /// over the boats of #214 and the fleet of #216). The fleet
    /// (<see cref="SeaFreightFleet"/>) still decides when a ship sails, where
    /// to, and what it carries; the boats' traffic (<see cref="BoatTraffic"/>)
    /// moves it, so it keeps clear of the other boats like any of them. A ship
    /// comes in from where its sea lane leaves the map (<see cref="ExitOf"/>,
    /// else the map edge nearest the port) already under way, and
    /// <see cref="DecideMetres"/> before the quay it is told whether a berth is
    /// free: then it sails to its berth (berths side by side,
    /// <see cref="BerthGapMetres"/> apart); if not, it anchors in line on its
    /// way in, the first <see cref="AnchorOffMetres"/> short of the quay and
    /// each next <see cref="AnchorGapMetres"/> further out. Worked, it sails
    /// out to the lane's exit and leaves the map. Boats are the owner
    /// <see cref="Owner"/>'s, tagged with their line and ship
    /// (<see cref="TagOf"/>), of the type <see cref="TypeId"/>. Not saved: the
    /// boats are saved with the boats' traffic and the fleet keeps each ship's
    /// boat id.
    /// </summary>
    public sealed class SeaFreightBoats : IBoatOwner
    {
        /// <summary>The boats' owner name.</summary>
        public const string Owner = "sea-freight";

        /// <summary>The boat type the ships sail as (the container feeder, the fleet's model).</summary>
        public const string TypeId = "container-feeder";

        /// <summary>Metres short of the quay the first ship at anchor lies, and between ships at anchor.</summary>
        public const float AnchorOffMetres = 400f;
        public const float AnchorGapMetres = 200f;

        /// <summary>Metres between ships alongside, side by side.</summary>
        public const float BerthGapMetres = 35f;

        /// <summary>Metres before the quay a ship coming in learns whether it berths or anchors: room for the furthest anchorage.</summary>
        public const float DecideMetres = AnchorOffMetres + AnchorGapMetres * SeaFreight.MaxShips;

        /// <summary>The boats the ships sail as.</summary>
        public BoatTraffic Traffic;

        /// <summary>Where a sea link's lane leaves the map (by the link's id), or null to take the map edge nearest the port. Not saved: set by whoever owns the links.</summary>
        public Func<int, Vector2?> ExitOf;

        public SeaFreightBoats(BoatTraffic traffic, Func<int, Vector2?> exitOf = null)
        {
            Traffic = traffic;
            ExitOf = exitOf;
        }

        /// <summary>Whether ships can be boats now: a traffic with a water network, and the feeder's boat type.</summary>
        public bool Ready => Traffic?.Network != null && BoatTypes.Get(TypeId) != null;

        /// <summary>Hears of its boats' arrivals (called before each advance with boats).</summary>
        public void Listen() => Traffic?.SetOwner(Owner, this);

        /// <summary>The tag of the boat of ship <paramref name="index"/> of a service's line.</summary>
        public static long TagOf(int line, int index) => ((long)line << 8) | (uint)(index & 0xFF);

        /// <summary>The boat of a ship, or null when it is gone (or the id is another's now).</summary>
        public Boat Find(int boatId, int line, int index)
        {
            if (boatId <= 0 || Traffic == null) return null;
            Boat b = Traffic.Get(boatId);
            return b != null && b.Owner == Owner && b.Tag == TagOf(line, index) ? b : null;
        }

        /// <summary>The service's port quay on the water.</summary>
        public static Vector2 Quay(in SeaService s) => new Vector2(s.Port.Quay.X, s.Port.Quay.Z);

        /// <summary>Where the service's ships come in and go out: the lane's exit, or the map edge node nearest the quay (ties by id); false with neither.</summary>
        public bool TryExit(in SeaService s, out Vector2 exit)
        {
            Vector2? given = ExitOf?.Invoke(s.LinkId);
            if (given.HasValue)
            {
                exit = given.Value;
                return true;
            }

            exit = default;
            WaterwayNetwork net = Traffic?.Network;
            if (net == null) return false;
            Vector2 quay = Quay(s);
            int best = -1;
            float bestD = float.PositiveInfinity;
            foreach (int id in net.EdgeNodes())
            {
                float d = Vector2.DistanceSquared(net.Node(id).Position, quay);
                if (d < bestD)
                {
                    bestD = d;
                    best = id;
                }
            }

            if (best < 0) return false;
            exit = net.Node(best).Position;
            return true;
        }

        /// <summary>The way in, unit length: from the exit to the quay (berths lie side by side across it).</summary>
        Vector2 Approach(in SeaService s)
        {
            Vector2 quay = Quay(s);
            Vector2 d = TryExit(s, out Vector2 exit) ? quay - exit : new Vector2(0f, 1f);
            float l = d.Length();
            return l > 1e-3f ? d / l : new Vector2(0f, 1f);
        }

        /// <summary>Where berth <paramref name="slot"/> of the service's port is: the quay, each next one <see cref="BerthGapMetres"/> to the right of the way in.</summary>
        public Vector2 BerthAt(in SeaService s, int slot)
        {
            Vector2 a = Approach(s);
            return Quay(s) + new Vector2(a.Y, -a.X) * (BerthGapMetres * Math.Max(0, slot));
        }

        /// <summary>Metres along a course in to the quay that anchorage <paramref name="slot"/> lies at.</summary>
        public static float AnchorAlong(float length, int slot) => Math.Max(0f, length - AnchorOffMetres - AnchorGapMetres * Math.Max(0, slot));

        // ------------------------------------------------------------ the fleet's orders

        /// <summary>Ship <paramref name="index"/> of a service comes in from the lane's exit to the quay, under way: its boat's id, or 0 when it cannot (it then keeps the fleet's own timing).</summary>
        public int SailIn(in SeaService s, int index)
        {
            if (!Ready || !TryExit(s, out Vector2 exit)) return 0;
            BoatType type = BoatTypes.Get(TypeId);
            Boat boat = Traffic.Spawn(type, exit, Quay(s), Owner, TagOf(s.Line, index));
            if (boat == null) return 0;
            // It comes in from the sea at its service speed.
            boat.Speed = Math.Min(type.SpeedMs, boat.LimitAt(0f));
            return boat.Id;
        }

        /// <summary>Seconds a boat needs for the whole of its course, at its service speed or the speed limit of each piece of it.</summary>
        public static int SailSeconds(Boat boat)
        {
            if (boat == null) return 0;
            double seconds = 0;
            for (int i = 1; i < boat.Path.Count; i++)
            {
                float limit = boat.Limits.Count == 0 ? float.PositiveInfinity : boat.Limits[Math.Min(boat.Limits.Count, i) - 1];
                seconds += Vector2.Distance(boat.Path[i - 1], boat.Path[i]) / Math.Max(0.1, Math.Min(boat.Type.SpeedMs, limit));
            }

            return (int)Math.Min(int.MaxValue, Math.Ceiling(seconds));
        }

        /// <summary>Sends a ship to berth <paramref name="slot"/>: on its way in, on along its course; from anywhere else, by the water network. False when there is no way.</summary>
        public bool ToBerth(Boat boat, in SeaService s, int slot)
        {
            if (boat == null) return false;
            Vector2 berth = BerthAt(s, slot);
            if (boat.State != BoatState.Docked && Vector2.Distance(boat.Destination, Quay(s)) < 1f)
            {
                if (slot <= 0) return true;
                Traffic.SendOnRoute(boat, Ahead(boat, boat.Length, berth));
                return true;
            }

            return Traffic.SendTo(boat, berth);
        }

        /// <summary>Sends a ship to anchorage <paramref name="slot"/>: on its way in, it stops there along its course; otherwise it goes back out to that place on the way in.</summary>
        public bool ToAnchor(Boat boat, in SeaService s, int slot)
        {
            if (boat == null) return false;
            if (boat.State != BoatState.Docked && Vector2.Distance(boat.Destination, Quay(s)) < 1f)
            {
                Traffic.SendOnRoute(boat, Ahead(boat, Math.Max(boat.Along, AnchorAlong(boat.Length, slot)), null));
                return true;
            }

            if (!TryExit(s, out Vector2 exit)) return false;
            WaterwayRoute way = Traffic.Network.FindRoute(exit, Quay(s), boat.Type.Fit, Traffic);
            if (way == null) return false;
            Vector2 at = way.PointAt(AnchorAlong(way.Length, slot), out _);
            return Traffic.SendTo(boat, at);
        }

        /// <summary>Sends a worked ship out to the lane's exit; false when there is no way (the fleet then takes the boat out).</summary>
        public bool SailOut(Boat boat, in SeaService s) => boat != null && TryExit(s, out Vector2 exit) && Traffic.SendTo(boat, exit);

        /// <summary>Takes a ship's boat out of the game (it left the map, or its service ended).</summary>
        public void Remove(int boatId, int line, int index)
        {
            Boat b = Find(boatId, line, index);
            if (b != null) Traffic.Despawn(b.Id);
        }

        /// <summary>
        /// Puts a ship that has no boat yet (a game saved before ships were
        /// boats, or boats just come into play) on the water where its phase
        /// says: on its way in or out as far as its voyage has gone, at its
        /// anchorage, or at its berth. Its boat's id, or 0 when it cannot.
        /// </summary>
        public int Adopt(in CargoShip ship, in SeaService s, ulong now)
        {
            if (!Ready || !TryExit(s, out Vector2 exit)) return 0;
            BoatType type = BoatTypes.Get(TypeId);
            long tag = TagOf(ship.Line, ship.Index);
            Vector2 quay = Quay(s);
            Boat boat;
            switch (ship.Phase)
            {
                case ShipPhase.Inbound:
                    boat = Traffic.Spawn(type, exit, quay, Owner, tag);
                    if (boat == null) return 0;
                    PlaceAt(boat, ship.Progress(now) * boat.Length);
                    boat.Speed = Math.Min(type.SpeedMs, boat.LimitAt(boat.Along));
                    return boat.Id;

                case ShipPhase.Outbound:
                    boat = Traffic.Spawn(type, BerthAt(s, ship.Slot), exit, Owner, tag);
                    if (boat == null) return 0;
                    PlaceAt(boat, ship.Progress(now) * boat.Length);
                    boat.Speed = Math.Min(type.SpeedMs, boat.LimitAt(boat.Along));
                    return boat.Id;

                case ShipPhase.AtAnchor:
                    boat = Traffic.Spawn(type, exit, quay, Owner, tag);
                    if (boat == null) return 0;
                    PlaceAt(boat, AnchorAlong(boat.Length, ship.Slot));
                    Traffic.Dock(boat);
                    return boat.Id;

                case ShipPhase.Berthed:
                case ShipPhase.Approach:
                    boat = Traffic.Spawn(type, exit, BerthAt(s, ship.Slot), Owner, tag);
                    if (boat == null) return 0;
                    PlaceAt(boat, boat.Length);
                    Traffic.Dock(boat);
                    return boat.Id;

                default:
                    return 0;
            }
        }

        /// <summary>A ship at the end of its course stays there (moored or at anchor) until the fleet sends it on.</summary>
        public void Arrived(BoatTraffic traffic, Boat boat) => traffic.Dock(boat);

        /// <summary>Takes out the owner's boats that no ship has (its service ended while no one was listening); <paramref name="kept"/> are the ships' boat ids.</summary>
        public void Sweep(HashSet<int> kept)
        {
            if (Traffic == null) return;
            List<int> gone = null;
            foreach (Boat b in Traffic.Boats)
            {
                if (b.Owner == Owner && !kept.Contains(b.Id)) (gone ??= new List<int>()).Add(b.Id);
            }

            if (gone == null) return;
            foreach (int id in gone) Traffic.Despawn(id);
        }

        // ------------------------------------------------------------ courses

        /// <summary>Puts a boat <paramref name="along"/> metres along its course, past the bridges behind it.</summary>
        static void PlaceAt(Boat boat, float along)
        {
            boat.Along = Math.Max(0f, Math.Min(boat.Length, along));
            float half = boat.Type.LengthM * 0.5f;
            while (boat.NextGate < boat.Gates.Count && boat.Gates[boat.NextGate].Along + half <= boat.Along) boat.NextGate++;
        }

        /// <summary>
        /// The rest of a boat's course from where it is to <paramref name="to"/>
        /// metres along it, then on to <paramref name="then"/> when given: the
        /// same water, the same limits and the bridges still ahead (one opened
        /// for it stays open for it; one beyond the new end is let close).
        /// </summary>
        WaterwayRoute Ahead(Boat boat, float to, Vector2? then)
        {
            var route = new WaterwayRoute();
            float from = boat.Along;
            to = Math.Max(from, Math.Min(boat.Length, to));
            route.Points.Add(boat.Position);
            float run = 0f;
            for (int i = 1; i < boat.Path.Count; i++)
            {
                run += Vector2.Distance(boat.Path[i - 1], boat.Path[i]);
                if (run <= from + 0.01f) continue;
                if (run >= to - 0.01f) break;
                route.Limits.Add(boat.LimitAt(Math.Max(from, run - 0.01f)));
                route.Points.Add(boat.Path[i]);
            }

            Vector2 end = boat.PointAt(to);
            if (Vector2.Distance(end, route.Points[route.Points.Count - 1]) > 0.01f)
            {
                route.Limits.Add(boat.LimitAt(Math.Max(from, to - 0.01f)));
                route.Points.Add(end);
            }

            if (then.HasValue && Vector2.Distance(then.Value, end) > 0.5f)
            {
                route.Limits.Add(boat.LimitAt(Math.Max(from, to - 0.01f)));
                route.Points.Add(then.Value);
            }

            float length = to - from;
            float half = boat.Type.LengthM * 0.5f;
            for (int g = boat.NextGate; g < boat.Gates.Count; g++)
            {
                RouteGate gate = boat.Gates[g];
                float along = gate.Along - from;
                if (along <= length + half)
                {
                    route.Gates.Add(new RouteGate(along, gate.Key) { Granted = gate.Granted });
                }
                else if (gate.Granted)
                {
                    Traffic.Gate(gate.Key)?.Passed(gate.Key, boat);
                }
            }

            return route;
        }
    }
}
