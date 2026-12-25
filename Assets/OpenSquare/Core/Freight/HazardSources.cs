using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Core.Freight
{
    /// <summary>
    /// What the danger zones (<see cref="HazardZones"/>, #1363) need to know of things that are no part of a goods terminal:
    /// the classes a port's tank farm or an airport's fuel farm handles, and what already stands too near to be asked again.
    /// </summary>
    public static class HazardSources
    {
        /// <summary>What an airport's fuel farm and fuel rack hold: jet fuel, a flammable liquid.</summary>
        public static readonly uint JetFuel = UnClassSet.Of(UnClass.C3);

        /// <summary>
        /// What a port's tank farm or jetty handles, from the goods of the game: the dangerous liquids if it takes liquids, the
        /// gases if it takes gas; one for food liquids has no classes, and food.
        /// </summary>
        public static (uint classes, bool food) OfPort(PortSpec port, IReadOnlyList<GoodDef> goods)
        {
            if (port == null || (port.Kind != PortKind.TankFarm && port.Kind != PortKind.Jetty) || goods == null) return (0, false);
            bool liquid = (port.Handles & PortCargo.Liquid) != 0, gas = (port.Handles & PortCargo.Gas) != 0;
            uint classes = 0;
            foreach (GoodDef g in goods)
            {
                if (!g.IsDangerous) continue;
                if ((gas && g.Cargo == CargoClass.Gas) || (liquid && !port.FoodGrade && !g.FoodGrade && g.Cargo == CargoClass.Liquid)) classes |= g.UnClasses;
            }

            return (classes, liquid && port.FoodGrade);
        }

        /// <summary>Whether two sites stand nearer than drawing would allow now: a converted yard's parts, or the two halves of a place whose track was cut.</summary>
        public static bool TooNear(in HazardSite a, in HazardSite b)
        {
            float hard = Segregation.RequiredMetres(a, b, limit: true);
            return hard > 0f && HazardZones.Distance(a.Footprint, b.Footprint) + 0.01f < hard;
        }

        /// <summary>The ground of a strip as one rectangle when its pieces lie in one line, else as they are.</summary>
        public static void AddWhole(List<Rect2> pieces, List<Rect2> into)
        {
            if (pieces.Count < 2)
            {
                into.AddRange(pieces);
                return;
            }

            Rect2 first = pieces[0], last = pieces[pieces.Count - 1];
            float2 a = first.Centre - first.Forward * first.HalfSize.y, b = last.Centre + last.Forward * last.HalfSize.y;
            var whole = new Rect2((a + b) * 0.5f, b - a, new float2(first.HalfSize.x, math.distance(a, b) * 0.5f));
            foreach (Rect2 r in pieces)
            {
                for (int i = 0; i < 4; i++)
                {
                    float2 corner = r.Point(r.HalfSize * new float2((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f));
                    if (whole.Contains(corner, 0.02f)) continue;
                    into.AddRange(pieces);
                    return;
                }
            }

            into.Add(whole);
        }
    }
}
