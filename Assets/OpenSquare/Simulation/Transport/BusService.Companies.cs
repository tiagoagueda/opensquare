using System.Collections.Generic;
using OpenSquare.Core.Transit;

namespace OpenSquare.Simulation.Transport
{
    // Companies' own books (issue #1411): what each leg costs the operator that ran it and each fare it took, noted
    // as the vehicles run, for TransportSystem to book to the company that owns the operator (CompanyAccounts). The
    // town's budget is paid as before; this only tells the company's side. The state's lines are the state's ledger's.
    public sealed partial class BusService
    {
        /// <summary>A leg run or a fare taken on a line of <see cref="Operator"/>, for its company's books.</summary>
        public struct CompanyMoneyNote
        {
            public TransitOperator Operator;
            public TransitVehicleType Type;
            public double Km, Hours;
            public long FareCents;

            /// <summary>A leg's track access where it runs through companies' tunnels (issue #1414).</summary>
            public Core.Politics.TrackAccess Access;

            /// <summary>Set (alone, with <see cref="AccessCents"/>) for what a train owes a tunnel's owner: the owner's transit operator's id.</summary>
            public string TunnelOwner;
            public long AccessCents;
        }

        readonly List<CompanyMoneyNote> m_CompanyMoney = new List<CompanyMoneyNote>();

        void NoteCompanyLeg(TransitOperator op, TransitVehicleType type, double km, double hours, Core.Politics.TrackAccess access)
        {
            // Whoever runs the train, the tunnels' owners get what it was charged (#1414).
            foreach ((string owner, long cents) in access.Due) m_CompanyMoney.Add(new CompanyMoneyNote { TunnelOwner = owner, AccessCents = cents });
            if (op == null || type == null || StateLinePlan.IsNational(op.Id) || op.Kind == OperatorKind.Authority) return;
            m_CompanyMoney.Add(new CompanyMoneyNote { Operator = op, Type = type, Km = km, Hours = hours, Access = access });
        }

        /// <summary>
        /// The track access charge, cents, a main-line leg of the town's own company costs the town's budget: its company
        /// pays it like every operator's (CompanyRoutes.BookLeg), and the town pays its company's costs. Nothing when the
        /// town's operator belongs to no company (no governance organisations): the town then pays as before roles.
        /// </summary>
        static double TownTrackAccessCents(TransitOperator op, TransitVehicleType type, double km)
        {
            if (op == null || type == null || km <= 0 || !Core.Politics.CompanyRoutes.TownPays(op) || !TransitRules.PaysTrackAccess(type.Mode)) return 0;
            if (OpenSquare.Simulation.Economy.CompanyBooks.OfOperator(op.Id) == null) return 0;
            return TransitRules.Current.TrackAccessPerKmCents * km;
        }

        void NoteCompanyFare(TransitOperator op, long cents)
        {
            if (op == null || cents <= 0 || StateLinePlan.IsNational(op.Id) || op.Kind == OperatorKind.Authority) return;
            m_CompanyMoney.Add(new CompanyMoneyNote { Operator = op, FareCents = cents });
        }

        // Riders who boarded since the last call, per operator (by id, sorted): how many, the seconds they waited, and the
        // seconds they would have waited had the vehicles kept the line's headway then (half of it each); and every line's.
        readonly SortedDictionary<string, (long riders, double waited, double scheduled)> m_CompanyRiders =
            new SortedDictionary<string, (long, double, double)>(System.StringComparer.Ordinal);
        long m_TownRiders;

        void NoteRiders(Line line, List<Rider> boarded, float waitedSeconds)
        {
            long riders = 0;
            foreach (Rider r in boarded) riders += r.Count;
            if (riders <= 0) return;
            m_TownRiders += riders;
            TransitOperator op = line.Operator;
            if (op == null || line.HeadwayNow <= 0 || StateLinePlan.IsNational(op.Id) || op.Kind == OperatorKind.Authority) return;
            m_CompanyRiders.TryGetValue(op.Id, out (long riders, double waited, double scheduled) n);
            m_CompanyRiders[op.Id] = (n.riders + riders, n.waited + waitedSeconds, n.scheduled + riders * line.HeadwayNow * 0.5);
        }

        /// <summary>Riders since the last call per operator (riders, seconds waited, seconds the headway promised), and on every line in town.</summary>
        public long TakeRiders(List<(string operatorId, long riders, long waited, long scheduled)> into)
        {
            foreach (KeyValuePair<string, (long riders, double waited, double scheduled)> e in m_CompanyRiders)
            {
                into.Add((e.Key, e.Value.riders, (long)System.Math.Round(e.Value.waited), (long)System.Math.Round(e.Value.scheduled)));
            }

            m_CompanyRiders.Clear();
            long town = m_TownRiders;
            m_TownRiders = 0;
            return town;
        }

        /// <summary>The legs and fares of every operator but the state's since the last call, in the order they happened.</summary>
        public void TakeCompanyMoney(List<CompanyMoneyNote> into)
        {
            into.AddRange(m_CompanyMoney);
            m_CompanyMoney.Clear();
        }
    }
}
