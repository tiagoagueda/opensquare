using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Setup
{
    /// <summary>A town's month, as the scenario check reads it. Money in the game's currency, shares as fractions.</summary>
    public struct TownMonth
    {
        public double Population, Homes, Households, Jobs, Unemployment, Money, MonthlySpending, Debt;
    }

    /// <summary>
    /// How the scenario check (<c>-osscenariocheck</c>, #1793) plays a shipped
    /// scenario: as a careful but plain mayor who grows the town's own street
    /// grid block by block while money lasts, homes when people have work and
    /// workshops or shops when they have none, and puts up the usual services
    /// as the town grows. It is a yardstick, not a clever player: a goal it
    /// reaches is within anybody's reach, a goal it misses needs a person's
    /// look. Pure and without chance, so two runs decide alike.
    /// </summary>
    public sealed class ScenarioGrowth
    {
        /// <summary>Months of the last month's spending kept in the bank.</summary>
        public const int ReserveMonths = 3;

        /// <summary>Months a new block takes to fill: until then it counts as homes on the way.</summary>
        public const int SettleMonths = 4;

        /// <summary>Farthest a block may lie outside the first grid, in blocks.</summary>
        public const int Reach = 30;

        /// <summary>Unemployment above which the next blocks are for work.</summary>
        public const double MuchUnemployment = 0.08;

        /// <summary>The services put up, once each, and the residents a town has by then.</summary>
        public static readonly IReadOnlyList<(string service, int residents)> Services = new[]
        {
            ("education.primary", 0), ("health.centre", 0), ("police.station", 2500), ("fire.station", 2500), ("education.secondary", 4000),
            ("education.primary", 5000), ("health.centre", 6000), ("education.primary", 8000), ("police.station", 12000), ("fire.station", 12000),
        };

        /// <summary>One side of a block: from node (<see cref="C"/>, <see cref="R"/>) along the columns or across the rows. Nodes count from the first grid's corner.</summary>
        public readonly struct Edge : IEquatable<Edge>
        {
            public readonly int C, R;
            public readonly bool Along;

            public Edge(int c, int r, bool along)
            {
                C = c;
                R = r;
                Along = along;
            }

            /// <summary>The node it ends at.</summary>
            public (int c, int r) End => Along ? (C + 1, R) : (C, R + 1);

            public bool Equals(Edge other) => C == other.C && R == other.R && Along == other.Along;
            public override bool Equals(object obj) => obj is Edge other && Equals(other);
            public override int GetHashCode() => (C * 397 ^ R) * 2 + (Along ? 1 : 0);
        }

        readonly int m_Columns, m_Rows;
        readonly HashSet<(int, int)> m_Used = new HashSet<(int, int)>();
        readonly HashSet<(int, int)> m_Refused = new HashSet<(int, int)>();
        readonly HashSet<Edge> m_Streets = new HashSet<Edge>();
        readonly List<int> m_BuiltMonths = new List<int>();
        readonly bool[] m_ServiceDone = new bool[Services.Count];
        int m_Blocks;

        public ScenarioGrowth(ScenarioTownPlan plan)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            m_Columns = plan.Columns;
            m_Rows = plan.Rows;
            for (int c = 0; c < m_Columns; c++)
            {
                for (int r = 0; r < m_Rows; r++) Take(c, r);
            }

            // What the town starts with.
            m_ServiceDone[0] = m_ServiceDone[1] = true;
            m_ServiceDone[2] = plan.Police;
            m_ServiceDone[3] = m_ServiceDone[4] = plan.FullServices;
        }

        /// <summary>Blocks added since the start.</summary>
        public int Blocks => m_Blocks;

        void Take(int c, int r)
        {
            m_Used.Add((c, r));
            foreach (Edge e in Sides(c, r)) m_Streets.Add(e);
        }

        /// <summary>The four sides of a block.</summary>
        public static Edge[] Sides(int c, int r) =>
            new[] { new Edge(c, r, true), new Edge(c, r + 1, true), new Edge(c, r, false), new Edge(c + 1, r, false) };

        /// <summary>The sides of a block that have no street yet.</summary>
        public List<Edge> Missing(int c, int r)
        {
            var missing = new List<Edge>();
            foreach (Edge e in Sides(c, r))
            {
                if (!m_Streets.Contains(e)) missing.Add(e);
            }

            return missing;
        }

        /// <summary>The free block nearest the first grid's middle that shares a street with the town, or null when none is left within <see cref="Reach"/>.</summary>
        public (int c, int r)? Next()
        {
            (int c, int r)? best = null;
            double nearest = double.MaxValue;
            for (int c = -Reach; c < m_Columns + Reach; c++)
            {
                for (int r = -Reach; r < m_Rows + Reach; r++)
                {
                    if (m_Used.Contains((c, r)) || m_Refused.Contains((c, r)) || Missing(c, r).Count == 4) continue;
                    double u = c - (m_Columns - 1) / 2.0, v = r - (m_Rows - 1) / 2.0, d = u * u + v * v;
                    if (d >= nearest) continue;
                    nearest = d;
                    best = (c, r);
                }
            }

            return best;
        }

        /// <summary>A block got its streets in this month of the game.</summary>
        public void Built(int c, int r, int month)
        {
            Take(c, r);
            m_BuiltMonths.Add(month);
            m_Blocks++;
        }

        /// <summary>A side of a block got its street, though the block may not be whole.</summary>
        public void BuiltSide(Edge side) => m_Streets.Add(side);

        /// <summary>A block cannot be built on (water, a steep slope, the map's edge): never asked for again.</summary>
        public void Refuse(int c, int r) => m_Refused.Add((c, r));

        /// <summary>How many blocks to add this month: none while the homes there are stand empty or the last blocks still fill, more in a bigger town.</summary>
        public int BlocksWanted(in TownMonth town, int month)
        {
            int filling = 0;
            foreach (int built in m_BuiltMonths)
            {
                if (month - built < SettleMonths) filling++;
            }

            int most = 2 + (int)(town.Population / 1000.0);
            double free = town.Homes <= 0 ? 0 : (town.Homes - town.Households) / town.Homes;
            bool work = town.Unemployment > MuchUnemployment;
            if (free > 0.1 && !work) return 0;
            return Math.Max(0, most - filling);
        }

        /// <summary>What the next block is for: work when many have none, else homes, every sixth with shops and every eighth for workshops.</summary>
        public TownBlock NextKind(in TownMonth town)
        {
            if (town.Unemployment > MuchUnemployment) return m_Blocks % 3 == 2 ? TownBlock.Shops : TownBlock.Workshops;
            if (m_Blocks % 6 == 5) return TownBlock.Shops;
            if (m_Blocks % 8 == 7) return TownBlock.Workshops;
            return town.Population >= 1500 ? TownBlock.Dense : TownBlock.Houses;
        }

        /// <summary>What may be spent this month: the money over the reserve.</summary>
        public static double Free(in TownMonth town) => Math.Max(0, town.Money - ReserveMonths * town.MonthlySpending);

        /// <summary>The services due at this size and not put up yet, as indices into <see cref="Services"/>.</summary>
        public List<int> ServicesDue(double population)
        {
            var due = new List<int>();
            for (int i = 0; i < Services.Count; i++)
            {
                if (!m_ServiceDone[i] && population >= Services[i].residents) due.Add(i);
            }

            return due;
        }

        public void ServiceBuilt(int index) => m_ServiceDone[index] = true;
    }
}
