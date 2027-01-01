using System;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Economy;
using Unity.Entities;

namespace OpenSquare.Simulation.Zoning
{
    // What a command felled and what moved for it, so that undoing the command within its minute gives all of it back:
    // the fee to who paid it, the timber's money from who sold it, and the very same wood (issue #1823). The stands keep
    // the list (ForestStands.OpenJournal), the same on every machine and in the save.
    public static partial class WoodlandWorks
    {
        /// <summary>The budget's line for a felling fee given back.</summary>
        public const string RefundLine = "refund:woodland";

        /// <summary>The most ticks after which a felling can still be undone: as for any build (<c>UndoBuildCommand.MaxTicks</c>).</summary>
        public const ulong UndoTicks = (ulong)(UndoHistory<object>.WindowSeconds * SimConstants.TicksPerSecond * 16 * 2);

        static bool s_TakingBack, s_StatePays;

        static bool TryClock(EntityManager em, out SimClock clock)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.TryGetSingleton(out clock);
        }

        /// <summary>A command begins to apply: what it fells is noted. Give what it returns to <see cref="EndCommand"/>, whatever happens in between.</summary>
        public static ForestStands BeginCommand(int issuer, in SimClock clock)
        {
            ForestStands stands = Ready;
            stands?.OpenJournal(issuer, clock.Tick, GovernanceSession.MunicipalityOf(issuer));
            return stands;
        }

        public static void EndCommand(ForestStands stands) => stands?.CloseJournal();

        /// <summary>
        /// Runs <paramref name="undo"/>, which takes away what <paramref name="issuer"/>'s command built, and gives back what that
        /// command's felling (<see cref="LastFelling"/> as it applied) did: the wood, the permits, the money, to the
        /// municipality that paid. Returns what came back, cents, timber taken off. One undo inside another leaves it to the outer one.
        /// Where <paramref name="done"/> then says that nothing was taken away, a refused undo, the felling stays as it is for another try (#2006).
        /// </summary>
        public static long TakeBack(EntityManager em, int issuer, long felling, Action undo, Func<bool> done = null)
        {
            ForestStands stands = s_TakingBack ? null : Ready;
            if (stands == null)
            {
                undo();
                return 0;
            }

            TerrainMap map = MapSession.Current;
            GroundClearing Ground(LayerArea area)
            {
                var ground = new GroundClearing { Within = area };
                AddReservoirs(map, ground);
                AddEverything(em, map, ground, plants: false);
                return ground;
            }

            ForestStands.TakingBack taking = stands.BeginTakingBack(issuer, felling, Ground);
            s_TakingBack = true;
            try
            {
                undo();
            }
            finally
            {
                s_TakingBack = false;
            }

            if (!taking.Any || (done != null && !done())) return 0;
            ForestStands.FellingMoney money = stands.EndTakingBack(taking, Ground(taking.Area));
            GameSession.StateRoadSpent -= money.StateCents / 100.0;
            if (EconomySession.Current?.Budget == null) return 0;
            foreach (System.Collections.Generic.KeyValuePair<byte, ForestStands.FellingMoney> paid in taking.ByPayer)
            {
                using (GovernanceSession.EnterMunicipality(paid.Key))
                {
                    MunicipalBudget budget = EconomySession.Current.Budget;
                    budget.Refund(RefundLine, paid.Value.FeeCents);
                    budget.Receive(WoodlandFelling.TimberLine, -paid.Value.TimberCents);
                }
            }

            return money.NetCents;
        }

        /// <summary>The same for work a command began and takes up again itself, because the rest of it cannot be built.</summary>
        public static void TakeBackOpen(EntityManager em, Action takeUp) => TakeBack(em, ForestStands.DailyBill, long.MaxValue, takeUp);

        /// <summary>What a command's felling cost the city, its timber taken off, cents: comes back with the undo of the command.</summary>
        public static long UndoCents(int issuer, long felling) => Ready?.JournalNetCents(issuer, felling) ?? 0;

        /// <summary>The number of the command that applied last, for its undo to name (<see cref="ForestStands.LastFelling"/>); 0 without woods.</summary>
        public static long LastFelling => Ready?.LastFelling ?? 0;

        /// <summary>While the state pays for works on the municipality's roads, the fee is its own and so is the timber. Dispose it when they are done.</summary>
        public static StatePaying PaidByState(bool state)
        {
            var paying = new StatePaying(s_StatePays);
            s_StatePays |= state;
            return paying;
        }

        public readonly struct StatePaying : IDisposable
        {
            readonly bool m_Before;

            internal StatePaying(bool before) => m_Before = before;

            public void Dispose() => s_StatePays = m_Before;
        }

        /// <summary>Whether the state pays for everything now (<see cref="PaidByState"/>).</summary>
        public static bool StatePays => s_StatePays;

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_TakingBack = s_StatePays = false;
    }
}
