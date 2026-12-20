using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Transit
{
    /// <summary>Goods going the same way: from one square of the map to another, by one kind of carrier (<see cref="CargoFlows"/>).</summary>
    public struct CargoFlow
    {
        /// <summary>The squares the goods leave and arrive at: the map's coordinates divided by the square's side, rounded down.</summary>
        public int FromCellX, FromCellZ, ToCellX, ToCellZ;

        /// <summary>The goods come in through, or leave by, a link beyond the map.</summary>
        public bool FromOutside, ToOutside;

        /// <summary>Lorries (road), freight trains (rail), ships, planes or a pipeline.</summary>
        public TransportMode Mode;

        public int Shipments;
        public long MassKg;

        /// <summary>Metres between the two squares' centres.</summary>
        public double Metres(int cellMetres)
        {
            double dx = (double)(ToCellX - FromCellX) * cellMetres, dz = (double)(ToCellZ - FromCellZ) * cellMetres;
            return Math.Sqrt(dx * dx + dz * dz);
        }
    }

    /// <summary>
    /// The cargo flow lens (issue #723): the shipments on their way, added up by where they
    /// leave and arrive and how they travel, heaviest first. Reads the economy's shipments
    /// and changes nothing, so it is the same on every machine.
    /// </summary>
    public static class CargoFlows
    {
        /// <summary>Side of the squares goods are grouped by, metres.</summary>
        public const int DefaultCellMetres = 500;

        public static List<CargoFlow> Aggregate(IEnumerable<Shipment> shipments, int cellMetres = DefaultCellMetres, int top = 0)
        {
            cellMetres = Math.Max(1, cellMetres);
            var flows = new Dictionary<(int, int, int, int, bool, bool, TransportMode), CargoFlow>();
            if (shipments != null)
            {
                foreach (Shipment s in shipments)
                {
                    bool fromOut = s.FromFirm < 0, toOut = s.ToFirm < 0;
                    int fx = Cell(s.From.X, cellMetres), fz = Cell(s.From.Z, cellMetres), tx = Cell(s.To.X, cellMetres), tz = Cell(s.To.Z, cellMetres);
                    var key = (fx, fz, tx, tz, fromOut, toOut, s.Mode);
                    flows.TryGetValue(key, out CargoFlow f);
                    f.FromCellX = fx;
                    f.FromCellZ = fz;
                    f.ToCellX = tx;
                    f.ToCellZ = tz;
                    f.FromOutside = fromOut;
                    f.ToOutside = toOut;
                    f.Mode = s.Mode;
                    f.Shipments++;
                    f.MassKg += Math.Max(0, s.MassKg);
                    flows[key] = f;
                }
            }

            var list = new List<CargoFlow>(flows.Values);
            list.Sort(Heavier);
            if (top > 0 && list.Count > top)
            {
                list.RemoveRange(top, list.Count - top);
            }

            return list;
        }

        /// <summary>Heaviest first; equal weights by their squares and carrier, so the order never depends on the order they were added in.</summary>
        public static int Heavier(CargoFlow a, CargoFlow b)
        {
            int c = b.MassKg.CompareTo(a.MassKg);
            if (c != 0) return c;
            c = a.Mode.CompareTo(b.Mode);
            if (c != 0) return c;
            c = a.FromCellX.CompareTo(b.FromCellX);
            if (c != 0) return c;
            c = a.FromCellZ.CompareTo(b.FromCellZ);
            if (c != 0) return c;
            c = a.ToCellX.CompareTo(b.ToCellX);
            if (c != 0) return c;
            c = a.ToCellZ.CompareTo(b.ToCellZ);
            if (c != 0) return c;
            c = a.FromOutside.CompareTo(b.FromOutside);
            return c != 0 ? c : a.ToOutside.CompareTo(b.ToOutside);
        }

        /// <summary>The square a coordinate is in (rounded down, so squares on both sides of zero are the same size).</summary>
        public static int Cell(int coordinate, int cellMetres)
        {
            int q = coordinate / cellMetres;
            return coordinate % cellMetres < 0 ? q - 1 : q;
        }

        /// <summary>Tonnes carried by each kind of carrier.</summary>
        public static long[] MassByMode(IEnumerable<CargoFlow> flows)
        {
            var kg = new long[Enum.GetValues(typeof(TransportMode)).Length];
            if (flows != null)
            {
                foreach (CargoFlow f in flows)
                {
                    kg[(int)f.Mode] += f.MassKg;
                }
            }

            return kg;
        }
    }
}
