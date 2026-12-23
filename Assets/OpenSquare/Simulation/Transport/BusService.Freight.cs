using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Freight trains (issue #207, docs/TRANSIT.md "Freight trains"): a freight
    /// service is a line of the service like any other (its trains hold blocks,
    /// wait at passing places and cross level crossings with the passenger
    /// trains), run with its yard's train (<see cref="FreightTrains"/>, #919;
    /// by default <see cref="RailFreight.Train"/>), between its yard
    /// (the first stop) and the railway end at the map edge. At each call the
    /// train unloads the goods for that stop, then loads those waiting there,
    /// standing for the time the wagons take (<see cref="RailFreight.HandlingSeconds"/>);
    /// goods handed in while it stood go with it when it leaves. The goods
    /// themselves are in <see cref="FreightBook"/>, which the economy's carrier
    /// owns and saves (TrafficFreightCarrier.Rail). At a freight yard (#208,
    /// <see cref="FreightYard"/>) the wagons are worked at the yard's rate and
    /// the train stands in its sidings when they have room, off the running line
    /// (<see cref="Run.InSiding"/>; not saved as such: a freight train standing
    /// at its yard holding no track is in the sidings, see ApplySaved). Each
    /// call is kept by its run (<see cref="Run.FreightCall"/>, #939) for the view
    /// to draw the wagons' loads going off and on.
    /// </summary>
    public sealed partial class BusService
    {
        /// <summary>The goods waiting for and aboard freight trains (the carrier's); null runs the freight trains empty.</summary>
        public RailFreightBook FreightBook { get; set; }

        readonly Dictionary<long, FreightYard> m_Yards = new Dictionary<long, FreightYard>();

        /// <summary>The freight yards (#208) by stop key, set before the lines are built (TransportSystem). A freight service whose yard is not one (a rail station) works as before.</summary>
        public void SetFreightYards(Dictionary<long, FreightYard> yards)
        {
            m_Yards.Clear();
            if (yards == null) return;
            foreach (KeyValuePair<long, FreightYard> kv in yards) m_Yards[kv.Key] = kv.Value;
        }

        readonly Dictionary<long, TransitVehicleType> m_TimberTrains = new Dictionary<long, TransitVehicleType>();

        /// <summary>
        /// The train each yard sends when most goods waiting there are timber (#939,
        /// <see cref="FreightTrains.TimberTrain"/>), by stop key; a yard not in it
        /// always sends its own train. Set with the yards (TransportSystem).
        /// </summary>
        public void SetTimberTrains(Dictionary<long, TransitVehicleType> trains)
        {
            m_TimberTrains.Clear();
            if (trains == null) return;
            foreach (KeyValuePair<long, TransitVehicleType> kv in trains)
            {
                if (kv.Value != null) m_TimberTrains[kv.Key] = kv.Value;
            }
        }

        /// <summary>The train the yard at <paramref name="key"/> sends when most goods waiting are timber (#939), if it has one.</summary>
        public bool TryTimberTrain(long key, out TransitVehicleType train) => m_TimberTrains.TryGetValue(key, out train);

        /// <summary>
        /// The train the yard at <paramref name="key"/> sends next for service
        /// <paramref name="line"/> (#939): its timber train when timber is the
        /// largest share by mass of the goods waiting there
        /// (<see cref="FreightTrains.SendsTimber"/>), else null, the player's train.
        /// </summary>
        public TransitVehicleType TrainSentFrom(long key, int line) =>
            FreightBook != null && m_TimberTrains.TryGetValue(key, out TransitVehicleType timber) && FreightTrains.SendsTimber(FreightBook.Waiting, line, key)
                ? timber
                : null;

        /// <summary>The train the yard at <paramref name="key"/> sends for the goods waiting there now (#939): its timber train or null (its own), for the yard's card.</summary>
        public TransitVehicleType TrainSentFrom(long key)
        {
            foreach (Line line in m_Lines)
            {
                if (line.Freight && line.Round.Count > 0 && line.Round[0].Key == key) return TrainSentFrom(key, line.Number);
            }

            return null;
        }

        /// <summary>The freight yard at a stop key, if it is one.</summary>
        public bool TryFreightYard(long key, out FreightYard yard) => m_Yards.TryGetValue(key, out yard);

        /// <summary>Freight trains standing in the sidings of the yard at <paramref name="key"/> now.</summary>
        public int TrainsInSidings(long key)
        {
            int n = 0;
            foreach (Line line in m_Lines)
            {
                if (!line.Freight || line.Round.Count == 0 || line.Round[0].Key != key) continue;
                foreach (Run run in line.Runs)
                {
                    if (run.InSiding) n++;
                }
            }

            return n;
        }

        /// <summary>Freight trains standing in sidings now, all yards (for the console).</summary>
        public int TrainsInSidings()
        {
            int n = 0;
            foreach (Line line in m_Lines)
            {
                if (!line.Freight) continue;
                foreach (Run run in line.Runs)
                {
                    if (run.InSiding) n++;
                }
            }

            return n;
        }

        /// <summary>Whether a freight train standing at its yard (the first place of its round) may be in the yard's sidings: a yard there with sidings for a whole train.</summary>
        bool YardHasSidings(Line line, int index) =>
            line.Freight && index == 0 && line.Round.Count > 0 && m_Yards.TryGetValue(line.Round[0].Key, out FreightYard yard) && yard.TrainsHeld > 0;

        /// <summary>
        /// A freight train that has pulled in at its yard runs into the sidings
        /// when they have room (#208): off the running line, it lets go of the
        /// track it held (its platform and the single track beyond), so passenger
        /// trains may pass and call while it is worked. It claims its way out
        /// again when it leaves, waiting at the signal like any train.
        /// </summary>
        void IntoSidings(Line line, Run run, int index)
        {
            if (!YardHasSidings(line, index) || run.InSiding) return;
            long key = line.Round[0].Key;
            if (TrainsInSidings(key) >= m_Yards[key].TrainsHeld) return;
            run.InSiding = true;
            foreach (long b in run.Onward) LetGo(b, run);
            run.Onward.Clear();
            run.Tail.Clear();
            Release(run);
        }

        /// <summary>Tells the book which freight services run now: their yard, their way out of the map and their trains. A suspended one carries nothing.</summary>
        void PublishFreightRoutes()
        {
            if (FreightBook == null)
            {
                return;
            }

            var routes = new List<FreightRoute>();
            foreach (Line line in m_Lines)
            {
                if (!line.Freight || line.Suspended || line.OutsideIndex <= 0 || line.Round.Count < 2)
                {
                    continue;
                }

                Point yard = line.Round[0];
                Point edge = line.Round[line.OutsideIndex];
                // At a freight yard (#208) the lorries go to its gates on the road side, as many at once as it has.
                bool isYard = m_Yards.TryGetValue(yard.Key, out FreightYard info);
                routes.Add(new FreightRoute
                {
                    Line = line.Number,
                    YardKey = yard.Key,
                    Yard = isYard ? info.Gate : new MapPoint((int)math.round(yard.Position.x), (int)math.round(yard.Position.y)),
                    EdgeKey = edge.Key,
                    Edge = new MapPoint((int)math.round(edge.Position.x), (int)math.round(edge.Position.y)),
                    Trains = line.Runs.Count,
                    LorryGates = isYard ? info.LorryGates : 0,
                });
            }

            FreightBook.SetRoutes(routes);
        }

        /// <summary>A freight train calls at a place of its round: goods for it off, goods waiting there on, and it stands while the wagons are handled.</summary>
        void ServeFreight(Line line, Run run, int index, ulong tick)
        {
            Stats.StopCalls++;
            int seconds = 0;
            RailFreightBook book = FreightBook;
            if (book != null && index >= 0 && index < line.Round.Count)
            {
                int train = line.Runs.IndexOf(run);
                long key = line.Round[index].Key;
                // A freight yard works the wagons at its own rate (#208); a station standing in for one, at the reach stackers'.
                // Each kind of cargo its own way, by the wagons' payload (#919: crane, gravity, pump, forklift, driven on).
                int yardRate = m_Yards.TryGetValue(key, out FreightYard yard) ? yard.SecondsPerWagon : RailFreight.SecondsPerWagon;
                TransitVehicleType type = line.TypeOf(run);
                int perWagon = FreightTrains.SecondsPerWagon(type, yardRate);
                long wagonKg = FreightTrains.WagonKg(type);
                // Its wagons spread over the yard's positions for the cargo (#919); a station works one at a time.
                int positions = m_Yards.TryGetValue(key, out FreightYard at) ? at.Positions(FreightTrains.CargoKindOf(type)) : 1;
                long before = book.AboardKg(line.Number, train);
                int off = RailFreight.HandlingSeconds(book.KgToUnload(line.Number, train, key), perWagon, wagonKg, positions);
                ulong unloaded = tick + (ulong)off * (ulong)SimConstants.TicksPerSecond;
                long offKg = book.Unload(line.Number, train, key, unloaded);
                // At its yard, emptied, the train is made up afresh for what waits (#939): stanchion wagons
                // when most of it is timber, else the yard's own train. Saved with the train (#1363, WriteTrains).
                bool remade = false;
                if (index == 0 && m_Yards.ContainsKey(key) && book.AboardKg(line.Number, train) == 0)
                {
                    TransitVehicleType sent = TrainSentFrom(key, line.Number);
                    if (sent != null && sent.Id == line.Type?.Id) sent = null;
                    if (sent != run.Type)
                    {
                        run.Type = sent;
                        run.TrainLength = line.ProfileFor(run)?.Length ?? run.TrainLength;
                        type = line.TypeOf(run);
                        perWagon = FreightTrains.SecondsPerWagon(type, yardRate);
                        wagonKg = FreightTrains.WagonKg(type);
                        positions = at.Positions(FreightTrains.CargoKindOf(type));
                        remade = true;
                    }
                }

                // A timber train takes timber only; the rest waits for the yard's own train (#939).
                long onKg = book.Load(line.Number, train, key, unloaded, FreightTrains.CargoKg(type), FreightTrains.LoadsOnly(run.Type));
                seconds = off + RailFreight.HandlingSeconds(onKg, perWagon, wagonKg, positions);
                // What came off and went on, and how, for the view to draw the wagons worked one by one (#939).
                // A train made up afresh is drawn as its new wagons, empty until they are loaded.
                run.FreightCall = remade
                    ? new FreightCall(tick, 0, 0, onKg, wagonKg, perWagon, positions, off)
                    : new FreightCall(tick, before, offKg, onKg, wagonKg, perWagon, positions, off);
            }

            run.ArrivedTick = tick;
            run.DwellSeconds = seconds;
            run.ReadyTick = tick + (ulong)seconds * (ulong)SimConstants.TicksPerSecond;
            IntoSidings(line, run, index);
        }

        /// <summary>A freight train leaving a terminus takes the goods handed in there since it was loaded, as far as it has room.</summary>
        void LoadLateFreight(Line line, Run run, ulong tick)
        {
            if (FreightBook == null || run.At < 0 || run.At >= line.Round.Count)
            {
                return;
            }

            FreightBook.Load(line.Number, line.Runs.IndexOf(run), line.Round[run.At].Key, tick, FreightTrains.CargoKg(line.TypeOf(run)), FreightTrains.LoadsOnly(run.Type));
        }

        /// <summary>
        /// Writes what every freight train is made up of (#1363, <see cref="Core.Freight.FreightRunRecord"/>), in the order of
        /// the lines: its own train when that is not its service's, what it was made up for, and its hold at a ground frame.
        /// </summary>
        void WriteTrains(System.IO.BinaryWriter b)
        {
            var trains = new List<Core.Freight.FreightRunRecord>();
            for (int l = 0; l < m_Lines.Count; l++)
            {
                Line line = m_Lines[l];
                for (int i = 0; line.Freight && i < line.Runs.Count; i++)
                {
                    Run run = line.Runs[i];
                    trains.Add(Core.Freight.FreightRunRecord.Of(l, i, line.Service, run.Type, run.Stock, run.HeldUntil));
                }
            }

            Core.Freight.FreightRunRecord.Write(b, trains);
        }

        /// <summary>
        /// A saved freight train is made up again as it was, so its length on the track and its room are the same. A train
        /// whose stock is gone, or whose line now carries something else, becomes the line's own; its goods stay aboard.
        /// </summary>
        static void TakeTrain(Line line, Run run, in Core.Freight.FreightRunRecord saved)
        {
            if (!line.Freight || line.Service != saved.Service) return;
            TransitVehicleType own = saved.OwnTrain(Core.Assets.AssetCatalog.Current);
            run.Type = own == null || own.Id == line.Type.Id ? null : own;
            run.HeldUntil = saved.HeldUntil;
            if (own != null || saved.Wagons == 0) run.Stock = saved.Stock;
        }

        /// <summary>Kilograms of goods aboard a freight train (for the vehicle panel).</summary>
        public long FreightAboardKg(Line line, Run run) =>
            FreightBook == null || line == null || !line.Freight ? 0 : FreightBook.AboardKg(line.Number, line.Runs.IndexOf(run));
    }
}
