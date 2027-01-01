using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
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
    /// to draw the wagons' loads going off and on. At a drawn terminal (#1363,
    /// <see cref="TerminalVisits"/>) its trains are made up at both ends for the goods
    /// that wait, and hold the running line at a ground frame (<see cref="GroundFrame"/>).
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
                if (line.Freight && !IsRollingRoad(line) && line.Round.Count > 0 && line.Round[0].Key == key) return TrainSentFrom(key, line.Number);
            }

            return null;
        }

        readonly Dictionary<long, TerminalTrains> m_TerminalTrains = new Dictionary<long, TerminalTrains>();

        /// <summary>The trains of each drawn terminal (#1363) by its key, set with the yards (TransportSystem): a yard not in it is an old one.</summary>
        public void SetTerminalTrains(Dictionary<long, TerminalTrains> trains)
        {
            m_TerminalTrains.Clear();
            if (trains == null) return;
            foreach (KeyValuePair<long, TerminalTrains> kv in trains) m_TerminalTrains[kv.Key] = kv.Value;
        }

        /// <summary>The trains of the drawn terminal at <paramref name="key"/>, if it is one (for its card).</summary>
        public bool TryTerminalTrains(long key, out TerminalTrains trains) => m_TerminalTrains.TryGetValue(key, out trains);

        /// <summary>Whether a line serves a drawn terminal: its trains are made up at both ends, each for one class of goods.</summary>
        bool IsDrawn(Line line) => line.Freight && (line.Wagonload != null || (line.Round.Count > 0 && m_TerminalTrains.ContainsKey(line.Round[0].Key)));

        static MapPoint Metres(float2 at) => new MapPoint((int)math.round(at.x), (int)math.round(at.y));

        /// <summary>
        /// The freight line a new one takes over from (#1363): between the same yard and railway end, under a number no line has
        /// now, where either is a drawn terminal's. So an old yard's trains run on when it is made into a terminal, whose line
        /// goes by the terminal's number; <see cref="RailFreightBook.SetRoutes"/> keeps their goods aboard likewise.
        /// </summary>
        Line Renumbered(Dictionary<int, Line> old, IReadOnlyList<BusLineInput> inputs, Line line)
        {
            if (!line.Freight || line.OutsideIndex <= 0) return null;
            Line found = null;
            foreach (KeyValuePair<int, Line> kv in old)
            {
                Line l = kv.Value;
                if (!l.Freight || l.Service != line.Service || l.OutsideIndex <= 0 || l.Round[0].Key != line.Round[0].Key || (!IsDrawn(line) && l.Number < FreightRouting.LineBase)) continue;
                if (!Metres(l.Round[l.OutsideIndex].Position).Equals(Metres(line.Round[line.OutsideIndex].Position))) continue;
                bool stays = false;
                for (int i = 0; !stays && i < inputs.Count; i++) stays = inputs[i].Number == l.Number;
                if (!stays && (found == null || l.Number < found.Number)) found = l;
            }

            return found;
        }

        /// <summary>A freight train's own type, null when it is its line's.</summary>
        static TransitVehicleType OwnType(Line line, TransitVehicleType type) => type == null || type.Id == line.Type?.Id ? null : type;

        static bool IsFreightTrain(string typeId) =>
            typeId != null && (RailFreight.Find(typeId) != null || typeId.StartsWith(FreightTrains.IdPrefix, System.StringComparison.Ordinal));

        /// <summary>
        /// A train that has pulled in at a terminal worked by a ground frame goes into its tracks once the points are set and
        /// locked again; until then it stood on the running line.
        /// </summary>
        void EndHoldIn(Line line, Run run, ulong tick)
        {
            if (run.Agent >= 0 || tick < run.HeldUntil || !GroundFrame.OnTheWayIn(run.HeldUntil, run.ArrivedTick)) return;
            run.HeldUntil = 0;
            IntoSidings(line, run, run.At);
        }

        /// <summary>
        /// A train leaving the tracks of a terminal worked by a ground frame claims its way first and waits for the points
        /// (<see cref="GroundFrame.HoldTicks"/>): true when it does so now. It then stands on the running line, on the track it
        /// leaves by and has claimed, which may not be the one it came in on, and sets off from there when the hold is over.
        /// </summary>
        bool HoldsAtGroundFrame(Line line, Run run, List<long> claim, List<long> onward, int fromLane, float fromDistance, ulong tick)
        {
            if (!line.Freight || !run.InSiding || run.HeldUntil != 0 || EndOf(line, run) != 0 || !m_Yards.TryGetValue(line.Round[0].Key, out FreightYard yard) || !GroundFrame.Holds(yard.Work)) return false;
            Hold(run, claim);
            run.Onward.Clear();
            run.Onward.AddRange(onward);
            run.Lane = fromLane;
            // With its tail on the track, not past the buffer stop (#1749), as far as this lane goes.
            run.Distance = math.max(fromDistance, math.min(fromDistance + run.StartAhead, m_Sim.Network.Lanes[fromLane].Length));
            run.InSiding = false;
            run.WaitingSince = NotWaiting;
            run.Wants.Clear();
            run.HeldUntil = tick + GroundFrame.HoldTicks;
            m_HeldBack = true;
            return true;
        }

        /// <summary>The freight yard at a stop key, if it is one.</summary>
        public bool TryFreightYard(long key, out FreightYard yard) => m_Yards.TryGetValue(key, out yard);

        /// <summary>Freight trains standing in the sidings of the yard at <paramref name="key"/> now.</summary>
        public int TrainsInSidings(long key)
        {
            int n = 0;
            foreach (Line line in m_Lines)
            {
                if (!line.Freight || line.Round.Count == 0) continue;
                // A trip's trains stand at their terminal or at the sorting yard (#1364).
                int end = line.Round[0].Key == key ? 0 : line.FarStands != null && line.FarStands.Key == key ? line.FarStands.Index : -1;
                if (end < 0) continue;
                foreach (Run run in line.Runs)
                {
                    if (run.InSiding && EndOf(line, run) == end && (line.StandsAt(end) == null || run.Stand != null)) n++;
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
                    if (run.InSiding && (line.StandsAt(EndOf(line, run)) == null || run.Stand != null)) n++;
                }
            }

            return n;
        }

        /// <summary>Whether a freight train standing at its yard (the first place of its round, or a sorting yard it makes a trip to) may be in the yard's sidings: a yard there with sidings for a whole train.</summary>
        bool YardHasSidings(Line line, int index) =>
            (index != 0 && line.StandsAt(index) != null) || line.Freight && index == 0 && line.Round.Count > 0 && m_Yards.TryGetValue(line.Round[0].Key, out FreightYard yard) && (yard.TrainsHeld > 0 || line.Stands != null);

        /// <summary>
        /// Whether a train leaves this place of its round as soon as it is worked, without a rest or its turn in the timetable:
        /// a parcel train at its platform (#1363), where it would keep the passenger trains off the track, and any train worked on a
        /// running line (#1760). Its trains are spaced at the other end instead, beyond the map, where they hold no track. A trip
        /// to a sorting yard (#1364) leaves that as soon as it has other wagons, and is spaced at its terminal.
        /// </summary>
        static bool LeavesOnceWorked(Line line, Run run, int index) =>
            line.Leg == WagonloadLeg.Trip ? index != 0 || OnRunningLine(run) : index == 0 && line.OutsideIndex > 0 && (line.Service == TerminalServiceKind.Parcels || OnRunningLine(run));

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
            if (line.StandsAt(index) != null)
            {
                if (run.Stand != null) StandThere(line, run); // on tracks of its own (#1760): BusService.Stands.cs
                return;
            }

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

            FreightBook.Terms = TermsOfYards();
            FreightBook.SetYards(m_SortingYards.Values); // #1364: BusService.Wagonload.cs
            var routes = new List<FreightRoute>();
            var lorryEnds = new List<MapPoint>();
            foreach (Line line in m_Lines)
            {
                // Its railway end carries no goods by itself, also while its trains stand still (#2126).
                if (IsRollingRoad(line) && line.FarIndex > 0 && line.Round.Count >= 2) lorryEnds.Add(Metres(line.Round[line.FarIndex].Position));
                if (!line.Freight || IsRollingRoad(line) || line.Suspended || line.FarIndex <= 0 || line.Round.Count < 2)
                {
                    continue;
                }

                Point yard = line.Round[0];
                Point edge = line.Round[line.FarIndex]; // of a trip (#1364), the sorting yard
                // At a freight yard (#208) the lorries go to its gates on the road side, as many at once as it has.
                bool isYard = m_Yards.TryGetValue(yard.Key, out FreightYard info);
                routes.Add(new FreightRoute
                {
                    Line = line.Number,
                    YardKey = yard.Key,
                    Yard = isYard ? info.Gate : Metres(yard.Position),
                    EdgeKey = edge.Key,
                    Edge = Metres(edge.Position),
                    Trains = line.Runs.Count,
                    LorryGates = isYard ? info.LorryGates : 0,
                    Work = isYard ? info.Work : null,
                    Service = line.Service,
                    Leg = line.Leg,
                    TooLong = line.Wagonload?.TooLong(line.TrainMetres) ?? 0,
                });
            }

            FreightBook.SetLorryEnds(lorryEnds);
            FreightBook.SetRoutes(routes);
        }

        /// <summary>A freight train calls at a place of its round: goods for it off, goods waiting there on, and it stands while the wagons are handled.</summary>
        void ServeFreight(Line line, Run run, int index, ulong tick)
        {
            Stats.StopCalls++;
            int seconds = 0;
            RailFreightBook book = FreightBook;
            if (IsRollingRoad(line))
            {
                seconds = ServeRollingRoad(line, run, index); // no goods: BusService.RollingRoad.cs
            }
            else if (line.Wagonload != null)
            {
                seconds = book == null ? 0 : ServeWagonload(line, run, index, tick); // #1364: BusService.Wagonload.cs
            }
            else if (book != null && IsDrawn(line) && (index == 0 || index == line.OutsideIndex))
            {
                seconds = ServeTerminal(line, run, index, tick);
            }
            else if (book != null && index >= 0 && index < line.Round.Count)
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
                int off = RailFreight.HandlingSeconds(TerminalVisits.Each(book.KgToUnload(line.Number, train, key), run.RealTrains), perWagon, wagonKg, positions);
                ulong unloaded = tick + (ulong)off * (ulong)SimConstants.TicksPerSecond;
                long offKg = book.Unload(line.Number, train, key, unloaded);
                // At its yard, emptied, the train is made up afresh for what waits (#939): stanchion wagons
                // when most of it is timber, else the yard's own train. Saved with the train (#1363, WriteTrains).
                bool remade = false;
                int cameAs = TerminalVisits.Needed(before, FreightTrains.CargoKg(type), run.RealTrains);
                if (book.AboardKg(line.Number, train) == 0) run.RealTrains = math.max(1, FreightPace);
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

                long onKg = TerminalVisits.LoadOld(book, line.Number, train, key, unloaded, type, OnlyFor(run), run.RealTrains);
                seconds = off + RailFreight.HandlingSeconds(TerminalVisits.Each(onKg, run.RealTrains), perWagon, wagonKg, positions);
                // One that stands for several is drawn as one of them (#1694), with its share of the goods.
                onKg = TerminalVisits.Each(onKg, TerminalVisits.Needed(onKg, FreightTrains.CargoKg(type), run.RealTrains));
                (before, offKg) = (TerminalVisits.Each(before, cameAs), TerminalVisits.Each(offKg, cameAs));
                // What came off and went on, and how, for the view to draw the wagons worked one by one (#939).
                // A train made up afresh is drawn as its new wagons, empty until they are loaded.
                run.FreightCall = remade
                    ? new FreightCall(tick, 0, 0, onKg, wagonKg, perWagon, positions, off)
                    : new FreightCall(tick, before, offKg, onKg, wagonKg, perWagon, positions, off);
            }

            run.ArrivedTick = tick;
            run.DwellSeconds = seconds;
            run.ReadyTick = tick + (ulong)seconds * (ulong)SimConstants.TicksPerSecond;
            run.HeldUntil = 0;
            if (line.StandsAt(index) != null) FitStand(line, run); // made up afresh, it may be longer (#1760)
            if (index == 0 && line.FarIndex > 0 && !run.InSiding && YardHasSidings(line, index) && GroundFrame.Holds(m_Yards[line.Round[0].Key].Work))
            {
                run.HeldUntil = tick + GroundFrame.HoldTicks;
                run.ReadyTick = math.max(run.ReadyTick, run.HeldUntil);
                return;
            }

            IntoSidings(line, run, index);
        }

        /// <summary>What a drawn terminal can do now (#1363): its staff there, and how long until it opens. Null: all its staff, always open.</summary>
        public System.Func<TerminalModel, TerminalDuty> DutyOf { get; set; }

        /// <summary>
        /// Seconds a train that calls at a terminal stands before anybody works it, outside its hours. One the sidings have no
        /// room for is worked at once: it would keep the running line shut all night.
        /// </summary>
        int ClosedSeconds(Line line, Run run, in TerminalDuty duty) =>
            duty.ClosedSeconds > 0 && YardHasSidings(line, 0) && (line.Stands != null ? !OnRunningLine(run) : run.InSiding || TrainsInSidings(line.Round[0].Key) < m_Yards[line.Round[0].Key].TrainsHeld) ? duty.ClosedSeconds : 0;

        /// <summary>A drawn terminal's train calls there or at the map's edge (#1363): <see cref="TerminalVisits.Call"/>. The seconds it stands.</summary>
        int ServeTerminal(Line line, Run run, int index, ulong tick)
        {
            long yard = line.Round[0].Key, here = line.Round[index].Key, other = index == 0 && line.OutsideIndex > 0 ? line.Round[line.OutsideIndex].Key : yard;
            TerminalModel work = index == 0 && m_Yards.TryGetValue(yard, out FreightYard at) ? at.Work : null;
            int closed = 0;
            if (work != null && DutyOf != null)
            {
                TerminalDuty duty = DutyOf(work);
                work.Staffing = duty.Staffing;
                closed = ClosedSeconds(line, run, duty);
            }

            TerminalVisit visit = TerminalVisits.Call(FreightBook, m_TerminalTrains[yard], work, line.Number, line.Runs.IndexOf(run), here, other, tick, line.TypeOf(run), run.Stock, closed, run.RealTrains, FreightPace);
            run.RealTrains = visit.RealTrains;
            run.Type = OwnType(line, visit.Train);
            run.Stock = visit.Stock;
            run.TrainLength = line.ProfileFor(run)?.Length ?? run.TrainLength;
            run.FreightCall = visit.Call;
            return visit.Seconds;
        }

        /// <summary>A freight train leaving a terminus takes the goods handed in there since it was loaded, as far as it has room.</summary>
        void LoadLateFreight(Line line, Run run, ulong tick)
        {
            if (FreightBook == null || IsRollingRoad(line) || run.At < 0 || run.At >= line.Round.Count)
            {
                return;
            }

            if (line.Wagonload != null)
            {
                LoadLateWagons(line, run, tick);
                return;
            }

            if (IsDrawn(line) && line.OutsideIndex > 0)
            {
                // Outside its hours nobody loads: the goods wait for the next train.
                if (run.At == 0 && DutyOf != null && m_Yards.TryGetValue(line.Round[0].Key, out FreightYard at) && at.Work != null && DutyOf(at.Work).ClosedSeconds > 0) return;
                long other = line.Round[run.At == line.OutsideIndex ? 0 : line.OutsideIndex].Key;
                TerminalVisits.LoadLate(FreightBook, m_TerminalTrains[line.Round[0].Key], line.Number, line.Runs.IndexOf(run), line.Round[run.At].Key, other, tick, line.TypeOf(run), ref run.Stock, run.RealTrains);
                return;
            }

            TerminalVisits.LoadOld(FreightBook, line.Number, line.Runs.IndexOf(run), line.Round[run.At].Key, tick, line.TypeOf(run), OnlyFor(run), run.RealTrains);
        }

        // A timber train takes timber only and the rest waits for the yard's own train (#939); one that stands for several (#1694) for both kinds.
        static CargoClass? OnlyFor(Run run) => run.RealTrains > 1 ? null : FreightTrains.LoadsOnly(run.Type);

        /// <summary>
        /// Writes what every freight train is made up of (#1363, <see cref="Core.Freight.FreightRunRecord"/>), in the order of
        /// the lines: its own train when that is not its service's (a drawn terminal's always, since the service's may change), what it was made up for, and its hold at a ground frame.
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
                    trains.Add(Core.Freight.FreightRunRecord.Of(l, i, line.Service, IsDrawn(line) ? line.TypeOf(run) : run.Type, run.Stock, run.HeldUntil, run.RealTrains));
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
            run.Type = OwnType(line, own);
            run.HeldUntil = saved.HeldUntil;
            run.RealTrains = saved.RealTrains;
            if (own != null || saved.Wagons == 0) run.Stock = saved.Stock;
        }

        /// <summary>Kilograms of goods aboard a freight train (for the vehicle panel).</summary>
        public long FreightAboardKg(Line line, Run run) =>
            FreightBook == null || line == null || !line.Freight || IsRollingRoad(line) ? 0 : FreightBook.AboardKg(line.Number, line.Runs.IndexOf(run));

        /// <summary>What the train as it is drawn carries of them: its share, where it stands for several real ones (#1694).</summary>
        public long FreightDrawnKg(Line line, Run run)
        {
            if (FreightBook == null || line == null || !line.Freight || IsRollingRoad(line)) return 0;
            if (line.Wagonload != null)
            {
                long kg = 0;
                foreach (WagonGroup g in WagonloadTrains.GroupsOf(line.TypeOf(run), run.Stock)) kg += FreightDrawnKg(line, run, g);
                return kg;
            }

            TerminalTrains trains = null;
            if (IsDrawn(line)) m_TerminalTrains.TryGetValue(line.Round[0].Key, out trains);
            return TerminalVisits.DrawnKg(FreightBook, trains, line.Number, line.Runs.IndexOf(run), line.TypeOf(run), run.RealTrains);
        }

        /// <summary>The same of one group of a mixed train's wagons (#1364), each class in its own.</summary>
        public long FreightDrawnKg(Line line, Run run, in WagonGroup group) =>
            FreightBook == null || line == null || !line.Freight || IsRollingRoad(line) ? 0 : WagonloadTrains.DrawnKg(group, FreightBook.AboardKg(line.Number, line.Runs.IndexOf(run), group.Stock));
    }
}
