using System.Collections.Generic;
using OpenSquare.Core.People;
using OpenSquare.Core.Shipping;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using Vector2 = System.Numerics.Vector2;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Where the ships at the ports are drawn on the last stretch to their berth, alongside, and on the first away from it
    /// (#2127, <see cref="BerthCourse"/>): cargo ships, tankers and cruise ships. The courses are worked out once and kept until
    /// the ship gets another, or the ports change (not when the water does: a ship would jump). Reads the simulation only.
    /// </summary>
    public static class ShipCourses
    {
        struct Kept
        {
            public BerthCourse Course;
            public Vector2 From, To;
            public int Points, Slot;
            public bool Leaving;
            public int Frame;
        }

        static readonly Dictionary<(byte kind, long id), Kept> s_Kept = new Dictionary<(byte kind, long id), Kept>();
        static readonly List<(byte kind, long id)> s_Gone = new List<(byte kind, long id)>();
        static PortFacilities s_Ports;
        static TerrainMap s_Map;
        static uint s_Revision;
        static int s_Swept;

        const byte ByBoat = 0, ByFleet = 1, ByTanker = 2;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Kept.Clear();
            s_Ports = null;
            s_Map = null;
        }

        static bool Water(Vector2 p) => s_Map.IsWater(new float2(p.X, p.Y));

        /// <summary>The ports now; courses of other ports, and of ships not drawn for some time, are let go.</summary>
        static PortFacilities Ports()
        {
            PortFacilities ports = PortSession.Current;
            TerrainMap map = MapSession.Current;
            if (ports != s_Ports || map != s_Map || (ports != null && ports.FacilitiesRevision != s_Revision))
            {
                s_Kept.Clear();
                s_Ports = ports;
                s_Map = map;
                s_Revision = ports?.FacilitiesRevision ?? 0;
            }

            int frame = UnityEngine.Time.frameCount;
            if (frame - s_Swept > 600)
            {
                s_Swept = frame;
                s_Gone.Clear();
                foreach (KeyValuePair<(byte kind, long id), Kept> kv in s_Kept)
                {
                    if (frame - kv.Value.Frame > 600) s_Gone.Add(kv.Key);
                }

                foreach ((byte kind, long id) key in s_Gone) s_Kept.Remove(key);
            }

            return map == null ? null : ports;
        }

        /// <summary>The course kept for a ship if it is still on it (null: it has no place at a quay); false when one is to be worked out.</summary>
        static bool Find((byte kind, long id) key, IReadOnlyList<Vector2> path, bool leaving, int slot, out BerthCourse course)
        {
            course = null;
            if (!s_Kept.TryGetValue(key, out Kept k) || k.Leaving != leaving || k.Slot != slot || k.Points != path.Count || k.From != path[0] || k.To != path[path.Count - 1]) return false;
            k.Frame = UnityEngine.Time.frameCount;
            s_Kept[key] = k;
            course = k.Course;
            return true;
        }

        static BerthCourse Keep((byte kind, long id) key, IReadOnlyList<Vector2> path, bool leaving, int slot, BerthCourse course)
        {
            s_Kept[key] = new Kept { Course = course, From = path[0], To = path[path.Count - 1], Points = path.Count, Leaving = leaving, Slot = slot, Frame = UnityEngine.Time.frameCount };
            return course;
        }

        /// <summary>The place of a cargo port's berth, or false when no placed quay stands for the port (a port at a sea link).</summary>
        static bool TryPlace(PortFacilities ports, in CargoPort port, int slot, float length, float beam, out ShipPlace place)
        {
            foreach (PortLine l in ports.Lines)
            {
                if (CargoPort.KeyOf(new Core.Economy.MapPoint((int)math.round(l.X), (int)math.round(l.Z))) != port.Key) continue;
                return ShipPlace.TryAt(l.Berths, slot, port.Berths, length, beam, Water, out place);
            }

            place = default;
            return false;
        }

        static BerthCourse Of((byte kind, long id) key, in CargoShip ship, in SeaService service, IReadOnlyList<Vector2> path, BoatType type)
        {
            bool leaving = ship.Phase == ShipPhase.Outbound;
            if (!leaving && ship.Phase != ShipPhase.Approach && ship.Phase != ShipPhase.Berthed && (key.kind == ByBoat || ship.Phase != ShipPhase.Inbound)) return null;
            PortFacilities ports = Ports();
            if (ports == null || path.Count == 0) return null;
            if (Find(key, path, leaving, ship.Slot, out BerthCourse course)) return course;
            return Keep(key, path, leaving, ship.Slot, TryPlace(ports, service.Port, ship.Slot, type.LengthM, type.BeamM, out ShipPlace place)
                ? new BerthCourse(path, leaving, place, type.LengthM, type.BeamM, Water) : null);
        }

        /// <summary>Where a boat is drawn near its berth, and its heading; false where it is on its own course, or is none of these ships.</summary>
        public static bool TryBoat(Boat boat, SeaFreightFleet fleet, out Vector2 at, out Vector2 heading)
        {
            at = default;
            heading = default;
            BerthCourse course = null;
            bool leaving = false;
            if (boat.Owner == SeaFreightBoats.Owner && fleet != null)
            {
                foreach (CargoShip ship in fleet.Ships)
                {
                    if (ship.BoatId != boat.Id || !fleet.TryService(ship.Line, out SeaService service)) continue;
                    leaving = ship.Phase == ShipPhase.Outbound;
                    course = Of((ByBoat, boat.Id), ship, service, boat.Path, boat.Type);
                    break;
                }
            }
            else if (boat.Owner == CruiseFleet.Owner && boat.Path.Count > 0)
            {
                PortFacilities ports = Ports();
                if (ports == null) return false;
                // In to a berth, or out from one: the end of its course that is at a quay.
                if (!Find((ByBoat, boat.Id), boat.Path, false, 0, out course) && !(leaving = Find((ByBoat, boat.Id), boat.Path, true, 0, out course)))
                {
                    leaving = !TryNear(ports, boat.Path[boat.Path.Count - 1], boat.Type.BeamM, out ShipPlace place);
                    bool found = !leaving || TryNear(ports, boat.Path[0], boat.Type.BeamM, out place);
                    course = Keep((ByBoat, boat.Id), boat.Path, leaving, 0, found ? new BerthCourse(boat.Path, leaving, place, boat.Type.LengthM, boat.Type.BeamM, Water) : null);
                }
            }

            float from = leaving ? boat.Along : boat.Remaining;
            if (course == null || from >= course.Reach) return false;
            course.At(from, out at, out heading);
            // What it stands aside for another boat it gives up as it nears the berth.
            float t = from / math.max(1f, course.Reach);
            at += (boat.Position - boat.Centre) * (t * t);
            return true;
        }

        static bool TryNear(PortFacilities ports, Vector2 at, float beam, out ShipPlace place)
        {
            foreach (PortLine l in ports.Lines)
            {
                if (ShipPlace.TryNear(l.Berths, at, beam, out place)) return true;
            }

            place = default;
            return false;
        }

        /// <summary>The same for a cargo ship that keeps the fleet's own timing, <paramref name="from"/> metres of its route from the quay.</summary>
        public static bool TryShip(in CargoShip ship, in SeaService service, IReadOnlyList<Vector2> path, float from, BoatType type, out Vector2 at, out Vector2 heading)
        {
            at = default;
            heading = default;
            BerthCourse course = Of((ByFleet, SeaFreightBoats.TagOf(ship.Line, ship.Index)), ship, service, path, type);
            if (course == null || from >= course.Reach) return false;
            course.At(from, out at, out heading);
            return true;
        }

        /// <summary>A tanker <paramref name="along"/> metres out from its jetty, alongside at 0; false when the jetty has no berth for it.</summary>
        public static bool TryTanker(long call, PortLine jetty, float length, float beam, float along, bool leaving, out Vector2 at, out Vector2 heading)
        {
            at = default;
            heading = default;
            if (Ports() == null || !ShipPlace.TryAt(jetty.Berths, 0, 1, length, beam, null, out ShipPlace place)) return false;
            Vector2 sea = place.At + place.Out * (float)TankerTrade.ApproachMetres;
            Vector2[] path = leaving ? new[] { place.At, sea } : new[] { sea, place.At };
            if (!Find((ByTanker, call), path, leaving, 0, out BerthCourse course)) course = Keep((ByTanker, call), path, leaving, 0, new BerthCourse(path, leaving, place, length, beam, Water));
            course.At(along, out at, out heading);
            return true;
        }
    }
}
