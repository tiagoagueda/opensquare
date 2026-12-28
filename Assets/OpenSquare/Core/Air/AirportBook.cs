using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// A built airport (issue #219): its number, type, runway and which side
    /// of it the terminal stands, what it cost and when it opened. Its layout
    /// (<see cref="Layout"/>) and capacity (<see cref="Capacity"/>) follow from
    /// these. Part of the save format (<see cref="AirportBook"/>).
    /// </summary>
    public sealed partial class Airport
    {
        /// <summary>From 1, never reused while the game goes on: how the airport is known (commands, other systems, its height limits).</summary>
        public int Number;

        /// <summary><see cref="AirportType.Id"/>.</summary>
        public string TypeId;

        public AirportRunway Runway;

        /// <summary>+1: the terminal to the right of the runway's heading; -1: to its left.</summary>
        public int Side = 1;

        /// <summary>What it cost to build, cents (0 when the scenario editor placed it).</summary>
        public long CostCents;

        /// <summary>The simulation tick it was ordered (placed).</summary>
        public ulong OpenedTick;

        /// <summary>
        /// The calendar day number it opens (issue #570, <see cref="AirportType.ConstructionDays"/>
        /// after it was ordered); <see cref="long.MinValue"/>: open from the start
        /// (the scenario editor's, and every airport of a save before construction times).
        /// </summary>
        public long OpensDay = long.MinValue;

        /// <summary>
        /// An airport still being built takes the new construction speed (#633)
        /// for the days left on day <paramref name="today"/> (rounded up).
        /// </summary>
        public void Reschedule(long today, Setup.ConstructionSpeed from, Setup.ConstructionSpeed to)
        {
            if (from == to || today == long.MinValue || IsOpenOn(today)) return;
            long left = OpensDay - today;
            int now = Setup.ConstructionSpeeds.Permille(from), then = Setup.ConstructionSpeeds.Permille(to);
            OpensDay = today + Math.Max(1L, (left * then + now - 1) / now);
        }

        /// <summary>Whether it is built on day <paramref name="day"/> (<see cref="AirportBook.Day"/>).</summary>
        public bool IsOpenOn(long day) => OpensDay == long.MinValue || (day != long.MinValue && day >= OpensDay);

        AirportLayout m_Layout;
        int m_LayoutOpen = -1;

        /// <summary>
        /// Its parts (issue #1415, docs/AVIATION.md "Parts"); null for an airport
        /// of the old fixed layout, which stays as it was until the player converts
        /// it (<see cref="AirportPresets.FromLegacy"/>, decision AC14).
        /// </summary>
        public AirportPlan Plan;

        /// <summary>Whether it is an old airport of a fixed layout (<see cref="Plan"/> null).</summary>
        public bool IsLegacy => Plan == null;

        /// <summary>The day its parts are laid out for (the book's, <see cref="AirportBook.Advance"/>): the parts still being built are left out of the flights' and the view's layout.</summary>
        public long Today = long.MinValue;

        public AirportType Type => Airports.Type(TypeId);

        /// <summary>
        /// What the city round it does to its air traffic control (issue #1418:
        /// stands the tower cannot see, minima raised by buildings, radar clutter),
        /// surveyed by the simulation (<see cref="AtcSiting.Survey"/>); null: none
        /// known. Not saved: surveyed again after a load.
        /// </summary>
        public AtcSurvey AtcSurvey;

        /// <summary>The share of its air traffic control posts filled (issue #1418, AC8: fewer lower the rate); 1 when not known. Not saved: from the labour market.</summary>
        public double AtcStaffing = 1;

        /// <summary>Its air traffic control today (issue #1418): tier, approach categories, minima, gaps; null for an old airport.</summary>
        public AtcStatus Atc => Plan == null ? null : AtcStatus.Of(Plan, Today, AtcSurvey);

        /// <summary>Where everything stands (worked out once, again when a part opens or the plan changes; null for an unknown type).</summary>
        public AirportLayout Layout
        {
            get
            {
                if (Type == null) return null;
                if (Plan == null)
                {
                    if (m_Layout == null) m_Layout = new AirportLayout(Type, Runway, Side);
                    return m_Layout;
                }

                int open = OpenParts(Today);
                if (m_Layout == null || m_LayoutOpen != open || m_Layout.Plan != Plan)
                {
                    m_Layout = new AirportLayout(Type, Runway, Plan, Today);
                    m_LayoutOpen = open;
                }

                return m_Layout;
            }
        }

        AirportLayout m_Whole;

        /// <summary>Every part laid out, those still being built too (what the view draws, each at its stage); an old airport's <see cref="Layout"/>.</summary>
        public AirportLayout WholeLayout
        {
            get
            {
                if (Plan == null || Type == null) return Layout;
                if (m_Whole == null || m_Whole.Plan != Plan) m_Whole = new AirportLayout(Type, Runway, Plan);
                return m_Whole;
            }
        }

        AirportLayout m_TakenOf;
        List<TakenGround> m_Taken;

        /// <summary>The ground it really uses, parts still being built included (<see cref="TakenGround"/>): roads keep off what stops them (<see cref="TakenGround.StopsRoads"/>).</summary>
        public IReadOnlyList<TakenGround> Taken
        {
            get
            {
                AirportLayout whole = WholeLayout;
                if (m_Taken == null || m_TakenOf != whole)
                {
                    m_Taken = TakenGround.Of(whole);
                    m_TakenOf = whole;
                }

                return m_Taken;
            }
        }

        /// <summary>Forgets the layout, after its plan was changed.</summary>
        public void Invalidate()
        {
            m_Layout = null;
            m_Whole = null;
            m_LayoutOpen = -1;
        }

        /// <summary>A count of the parts open on <paramref name="day"/> and every part's id, so the layout knows when it changed.</summary>
        int OpenParts(long day)
        {
            int n = Plan.Parts.Count * 7919 + Plan.NextPartId;
            foreach (AirportPart p in Plan.Parts)
            {
                if (p.IsOpenOn(day)) n++;
            }

            return n;
        }

        /// <summary>
        /// What serves its terminal from the city's network (issue #1416, decision
        /// AT4): the stations in its hall or rail hub, the bus stops by its kerb. Set
        /// by the simulation (<c>AirportSystem</c>) from what is built; not saved.
        /// </summary>
        public TerminalAccess Access;

        /// <summary>What it handles: an old airport's from its type, runway and the aerodrome's elevation; one of parts from its parts (<see cref="AirportReview.Capacity"/>).</summary>
        public AirportCapacity Capacity => Plan != null
            ? AirportReview.Capacity(Layout, Today, null, null, Access, AtcStaffing)
            : Airports.Capacity(Type, (int)Math.Round(Runway.LengthM), Runway.Elevation);

        /// <summary>
        /// The airport as its flights see it (issue #220, <see cref="Airfield"/>):
        /// id its <see cref="Number"/>; its runway end A to end B; its stands,
        /// each where the nose stops at the stop bar, the nose towards the
        /// terminal; the parallel taxiway between the link taxiways (planes
        /// leave the runway's end across the link onto it); and the movements
        /// an hour its capacity allows. Heights are the aerodrome's elevation.
        /// </summary>
        public Airfield ToAirfield()
        {
            var f = new Airfield(Number) { NarrowFreighters = AirportCargo.WorksFreighters(Plan) };
            AirportLayout layout = Layout;
            if (layout == null) return f;
            double y = Runway.Elevation;
            if (Plan == null) f.Runways.Add(Runway.ToFlightRunway());
            else
            {
                // Every runway (issue #1419): the first always, the others once built, each with its taxi line and how its ends' approaches are flown (issue #1449).
                AtcStatus atc = Atc;
                foreach (LaidRunway r in layout.Runways)
                {
                    if (!r.Primary && !r.Open) continue;
                    f.Runways.Add(r.ToFlightRunway());
                    var line = new List<FlightPoint>();
                    if (!r.Primary)
                    {
                        foreach ((float x, float z) q in layout.RunwayTaxiLine(r.PartId)) line.Add(new FlightPoint(q.x, y, q.z));
                    }

                    f.RunwayTaxiways.Add(line);
                    for (int end = 0; end < 2; end++) f.Procedures.Add(ApproachPaths.Of(atc.End(r.PartId, end).Category));
                    f.HoldingM.Add(r.Primary ? layout.HoldingM : AerodromeCode.HoldingPosition(AerodromeCode.NumberOfLength(r.Geometry.LengthM), r.BestApproach));
                }
            }

            long day = Today;
            foreach (AirportStand s in layout.Stands)
            {
                // A stand of parts is known by its part id for life, so removing one moves no plane; one still being built is left out.
                if (s.PartId > 0 && Plan != null && day != long.MinValue && !(Plan.Find(s.PartId)?.IsOpenOn(day) ?? false)) continue;
                f.Stands.Add(new Stand(s.StopX, y, s.StopZ, s.NoseDeg * Math.PI / 180.0, s.MaxSpanM) { Id = s.PartId });
            }

            if (Plan != null)
            {
                f.Network = layout.Network;   // each plane's own way over it (issue #1427)
                foreach ((float x, float z) q in layout.Spine) f.Taxiway.Add(new FlightPoint(q.x, y, q.z));
                AirportCapacity capacity = Capacity;
                f.MovementsPerHour = capacity.MovementsPerHour;
                FillFromParts(f, layout);
                FillFreighters(f, layout);   // issue #1421
                return f;
            }

            (float ax, float az) = layout.Point(layout.LinkAlongA, layout.TaxiwayAcross);
            (float bx, float bz) = layout.Point(layout.LinkAlongB, layout.TaxiwayAcross);
            f.Taxiway.Add(new FlightPoint(ax, y, az));
            f.Taxiway.Add(new FlightPoint(bx, y, bz));
            f.MovementsPerHour = Capacity.MovementsPerHour;
            return f;
        }

        /// <summary>
        /// What an airport of parts tells its flights besides the stands (issue
        /// #1415): which aircraft it takes (its runway's and stands' letters, length
        /// and fire cover: <see cref="AirportReview.Admits"/>), each turnaround's
        /// time from its task graph (<see cref="Turnaround"/>, issue #1417) and
        /// each type's crosswind limit (decision AR1).
        /// </summary>
        void FillFromParts(Airfield f, AirportLayout layout)
        {
            AirportPlan plan = Plan;
            long day = Today;
            AirportPart runway = plan.First(AirportPartKind.Runway);
            FireCover fire = AirportReview.Fire(layout, day);
            CodeLetter standLetter = CodeLetter.A;
            bool legacy = false;
            var parts = new List<AirportPart>(plan.Stands());
            foreach (AirportPart s in parts)
            {
                if ((day != long.MinValue && !s.IsOpenOn(day)) || AirportCargo.IsFreighterStand(s)) continue;   // a freighter stand brings no larger passenger planes (#1421)
                legacy |= s.Has(AirportPart.LegacySize);
                CodeLetter l = s.Stand == StandKind.Mars ? (CodeLetter)Math.Max((int)CodeLetter.E, (int)s.Letter) : s.Letter;
                if (l > standLetter) standLetter = l;
            }

            if (legacy) standLetter = CodeLetter.F;
            int fireCategory = fire.Category;
            f.Admits = t => AirportReview.Admits(layout, runway, standLetter, fireCategory, t.Design);
            Func<AircraftType, bool> byParts = f.Admits;
            f.Admits = t => byParts(t) && AirportFuel.Admits(plan, t.Design, day);   // with the tanks empty, the long-haul flights are cancelled first (#1420)
            if (f.Runways.Count > 1)
            {
                // Each runway takes what its own letter and length take (issue #1419).
                var laid = new List<LaidRunway>();
                foreach (LaidRunway r in layout.Runways)
                {
                    if (r.Primary || r.Open) laid.Add(r);
                }

                f.AdmitsOn = (t, i) => i >= 0 && i < laid.Count && AirportReview.AdmitsOn(laid[i].Part ?? runway, laid[i].Geometry, standLetter, fireCategory, t.Design);
            }

            Turnaround.Setting setting = AirportReview.SettingOf(plan, day);
            var supply = new Dictionary<int, FuelSupply>();
            foreach (AirportPart s in parts) supply[s.Id] = AirportReview.FuelOf(plan, s, day);
            GroundService ground = layout.Ground;
            // A stand the tower cannot see turns its planes round more slowly (issue #1418, AX8: a follow-me leads them).
            double hiddenS = AerodromeRules.Current.Atc.HiddenStandDelayMin * 60;
            AtcSurvey survey = AtcSurvey;
            double Seconds(AircraftType t, int standId, int busy, Turnaround.FreightWork? freight)
            {
                Turnaround.Setting here = setting;
                AirportPart stand = parts.Find(s => s.Id == standId);
                if (stand != null)
                {
                    here.Stand = AirportTerminals.BoardsAs(plan, stand, day);   // by bus when its bridges reach no gate (#1416)
                    here.NoseIn = GroundVehicles.NoseIn(stand);   // its tug all the same (#1455)
                    here.Bridges = stand.Bridges;
                    here.Fuel = supply[stand.Id];
                }

                // The vehicles of the stand's yard (#1417 follow-up), shared with the turns at its other stands: the airport's turns by its share.
                here.Pools = ground?.PoolsFor(standId);
                here.Busy = ground != null && ground.UsesYards ? (int)Math.Round(busy * ground.ShareOf(standId)) : busy;
                here.Freight = freight;   // null but for a freighter whose goods are known (issue #1421)
                double minutes = Turnaround.Work(t.Design, here).Minutes;
                double seconds = minutes > 0 ? minutes * 60 : t.TurnaroundSeconds;
                return survey != null && survey.HiddenStands.Contains(standId) ? seconds + hiddenS : seconds;
            }

            f.TurnaroundSeconds = (t, standId, busy) => Seconds(t, standId, busy, null);
            f.CrosswindLimitKt = t => t.Design.CrosswindLimitKt();
            if (!AirportCargo.WorksFreighters(plan)) return;
            double shedTPerHour = AirportCargo.AirsideTonnesPerHour(plan, day);
            f.FreighterTurnSeconds = (t, standId, busy, freighters, goods) =>
                Seconds(t, standId, busy, new Turnaround.FreightWork { InT = goods.InT, OutT = goods.OutT, ShedTPerHour = shedTPerHour, Others = freighters });
        }

        /// <summary>The airport as the external connections see it (issue #223): its terminal, its runways (issue #1419), a day's passengers.</summary>
        public Economy.AirportSite ToSite()
        {
            AirportLayout layout = Layout;
            (float x, float z) = layout != null ? layout.Terminal : (Runway.CentreX, Runway.CentreZ);
            // Its open runways and the longest of them (issue #1419).
            int runways = 0;
            float longest = Runway.LengthM;
            if (layout != null)
            {
                foreach (LaidRunway r in layout.Runways)
                {
                    if (!r.Primary && !r.Open) continue;
                    runways++;
                    longest = Math.Max(longest, r.Geometry.LengthM);
                }
            }

            var site = new Economy.AirportSite
            {
                Position = new MapPoint((int)Math.Round(x), (int)Math.Round(z)),
                Runways = Math.Max(1, runways),
                LongestRunwayM = (int)Math.Round(longest),
                TerminalPassengersPerDay = Capacity.PassengersPerDay,
            };
            AirportCargo.FillSite(this, ref site);   // from its first cargo shed on (issue #1421)
            return site;
        }
    }

    /// <summary>
    /// The city's airports, in number order, and the number the next one
    /// gets. <see cref="Revision"/> changes whenever one is built, removed
    /// or the book is read, so whatever follows them (the view, the flights,
    /// the height limits, the air routes) knows to look again. Plain C#;
    /// saved by <see cref="Write"/> and <see cref="Read"/>. It is where the
    /// flights find their airports (<see cref="IAirfieldSource"/>, issue
    /// #220); <see cref="GetSites"/> gives the air routes theirs (#223).
    /// </summary>
    public sealed class AirportBook : IAirfieldSource
    {
        /// <summary>
        /// Layout written by <see cref="Write"/>; <see cref="Read"/> reads it and every older one.
        /// 2: each airport's opening day (<see cref="Airport.OpensDay"/>, issue #570).
        /// 3: each airport's parts (<see cref="Airport.Plan"/>, issue #1415), a flag and the plan.
        /// </summary>
        public const int SaveVersion = 3;

        readonly List<Airport> m_Airports = new List<Airport>();

        /// <summary>The number the next airport gets.</summary>
        public int NextNumber { get; private set; } = 1;

        public uint Revision { get; private set; }

        /// <summary>
        /// Today's calendar day number, as the simulation last said
        /// (<see cref="Advance"/>); <see cref="long.MinValue"/> before. Airports
        /// still being built (<see cref="Airport.IsOpenOn"/>) have no flights,
        /// no air routes, no staff and no upkeep. Not saved.
        /// </summary>
        public long Day { get; private set; } = long.MinValue;

        /// <summary>Moves an airport's fuel to a day (<see cref="AirportFuelSupply.StepTo"/>: disruptions, sources on the map, driven tankers); null: <see cref="AirportFuel.Step"/> alone. Set by the simulation, not saved.</summary>
        public Action<Airport, long> FuelDay;

        public IReadOnlyList<Airport> All => m_Airports;

        /// <summary>The airports open today, by number.</summary>
        public IEnumerable<Airport> Open
        {
            get
            {
                foreach (Airport a in m_Airports)
                {
                    if (a.IsOpenOn(Day)) yield return a;
                }
            }
        }

        /// <summary>Moves to day <paramref name="day"/>; when an airport opens (or closes, going back) the <see cref="Revision"/> changes. True if one did.</summary>
        public bool Advance(long day)
        {
            if (day == Day) return false;
            bool changed = false;
            foreach (Airport a in m_Airports)
            {
                changed |= a.IsOpenOn(day) != a.IsOpenOn(Day);
            }

            Day = day;
            foreach (Airport a in m_Airports)
            {
                if (a.Plan != null)
                {
                    foreach (AirportPart p in a.Plan.Parts) changed |= p.IsOpenOn(day) != p.IsOpenOn(a.Today);
                }

                a.Today = day;
                // The day's fuel deliveries and demand (#1420), by the simulation's supply when it runs (#1440, #1442).
                if (a.Plan != null && FuelDay != null) FuelDay(a, day);
                else if (a.Plan != null) AirportFuel.Step(a.Plan, day);
                AirportCargo.Step(a);   // the first cargo shed and freighter stand (#1421)
            }

            if (changed) Revision++;
            return changed;
        }

        /// <summary>Finishes every airport and part still being built today (the instant-construction cheat turned on mid-game).</summary>
        public void OpenAll()
        {
            foreach (Airport a in m_Airports)
            {
                bool opened = !a.IsOpenOn(Day);
                if (opened) a.OpensDay = long.MinValue;
                if (a.Plan != null) opened |= a.Plan.OpenAll(Day);
                if (opened) Touch(a);
            }
        }

        // What the integrators were last asked for: nothing changes for them until one of these does.
        uint m_IntegratorsRevision;
        long m_IntegratorsDay = long.MinValue;
        bool m_IntegratorsNight, m_IntegratorsAsked;

        /// <summary>
        /// The express firms (issue #1421, <see cref="AirportIntegrator.Step"/>) as the airports, the day and the curfew
        /// are now; the simulation calls it every step, after <see cref="Advance"/>. Whether one came or left.
        /// A firm's coming and going follows from saved state alone, so a game just loaded or joined does the same.
        /// </summary>
        public bool StepIntegrators(AirportCurfew curfew)
        {
            if (Day == long.MinValue) return false;
            bool night = AirportIntegrator.NightAllowed(curfew);
            if (m_IntegratorsAsked && m_IntegratorsRevision == Revision && m_IntegratorsDay == Day && m_IntegratorsNight == night) return false;
            bool changed = false;
            foreach (Airport a in m_Airports) changed |= AirportIntegrator.Step(a, night);
            if (changed) Revision++;   // its flights and its posts
            m_IntegratorsAsked = true;
            m_IntegratorsRevision = Revision;
            m_IntegratorsDay = Day;
            m_IntegratorsNight = night;
            return changed;
        }

        public int Count => m_Airports.Count;

        public Airport Find(int number)
        {
            foreach (Airport a in m_Airports)
            {
                if (a.Number == number) return a;
            }

            return null;
        }

        /// <summary>The airport whose ground (<see cref="AirportLayout.Area"/>) holds a point, with <paramref name="margin"/> metres more, the nearest runway first (the lower number on a tie); null when none.</summary>
        public Airport FindAt(float x, float z, float margin = 0f)
        {
            Airport best = null;
            float bestDistance = float.MaxValue;
            foreach (Airport a in m_Airports)
            {
                AirportLayout layout = a.Layout;
                if (layout == null || !layout.Area.Contains(x, z, margin)) continue;
                float d = a.Runway.DistanceToCentreLine(x, z);
                if (best == null || d < bestDistance)
                {
                    best = a;
                    bestDistance = d;
                }
            }

            return best;
        }

        /// <summary>Adds an airport, giving it the next number (any number it had is replaced). Returns it.</summary>
        public Airport Add(Airport airport)
        {
            if (airport == null) throw new ArgumentNullException(nameof(airport));
            airport.Number = NextNumber++;
            airport.Today = Day;
            m_Airports.Add(airport);
            AirportCargo.Step(airport);
            Revision++;
            return airport;
        }

        /// <summary>Removes an airport by number; whether it was there.</summary>
        public bool Remove(int number)
        {
            int at = m_Airports.FindIndex(a => a.Number == number);
            if (at < 0) return false;
            m_Airports.RemoveAt(at);
            Revision++;
            return true;
        }

        /// <summary>Tells the book an airport's plan changed (a part built, removed or converted), so whatever follows it looks again.</summary>
        public void Touch(Airport airport)
        {
            airport?.Invalidate();
            AirportCargo.Step(airport);
            Revision++;
        }

        /// <summary><see cref="Revision"/>, for <see cref="IAirfieldSource"/>.</summary>
        public int Version => unchecked((int)Revision);

        /// <summary>Every open airport as its flights see it (<see cref="Airport.ToAirfield"/>), by number.</summary>
        public void GetAirfields(List<Airfield> into)
        {
            foreach (Airport a in Open)
            {
                if (a.Type != null) into.Add(a.ToAirfield());
            }
        }

        /// <summary>Every open airport as the external connections see it (<see cref="Airport.ToSite"/>), by number.</summary>
        public void GetSites(List<Economy.AirportSite> into)
        {
            foreach (Airport a in Open)
            {
                if (a.Type != null) into.Add(a.ToSite());
            }
        }

        public void Clear()
        {
            m_Airports.Clear();
            NextNumber = 1;
            Revision++;
        }

        /// <summary>
        /// Writes the book: the next number and the count, then each airport
        /// in number order: number, type id, the runway's middle (x, z),
        /// heading, length, width and the heights of its ends, the side, the
        /// price, the tick it was ordered, (version 2) the day it opens and
        /// (version 3) whether it has parts, and then its plan (<see cref="AirportPlan.Write"/>).
        /// </summary>
        public void Write(BinaryWriter w)
        {
            w.Write(NextNumber);
            w.Write(m_Airports.Count);
            foreach (Airport a in m_Airports)
            {
                w.Write(a.Number);
                w.Write(a.TypeId ?? "");
                AirportRunway r = a.Runway;
                w.Write(r.CentreX);
                w.Write(r.CentreZ);
                w.Write(r.HeadingDeg);
                w.Write(r.LengthM);
                w.Write(r.WidthM);
                w.Write(r.ElevationA);
                w.Write(r.ElevationB);
                w.Write((sbyte)(a.Side < 0 ? -1 : 1));
                w.Write(a.CostCents);
                w.Write(a.OpenedTick);
                w.Write(a.OpensDay);
                w.Write(a.Plan != null);
                a.Plan?.Write(w);
            }
        }

        /// <summary>Replaces the book with what <see cref="Write"/> wrote (layout <paramref name="version"/>).</summary>
        public void Read(BinaryReader r, int version)
        {
            m_Airports.Clear();
            NextNumber = Math.Max(1, r.ReadInt32());
            int count = r.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                var a = new Airport { Number = r.ReadInt32(), TypeId = r.ReadString() };
                float cx = r.ReadSingle(), cz = r.ReadSingle(), heading = r.ReadSingle(), length = r.ReadSingle(), width = r.ReadSingle();
                float ea = r.ReadSingle(), eb = r.ReadSingle();
                a.Runway = new AirportRunway(cx, cz, heading, length, width, ea, eb);
                a.Side = r.ReadSByte() < 0 ? -1 : 1;
                a.CostCents = r.ReadInt64();
                a.OpenedTick = r.ReadUInt64();
                a.OpensDay = version >= 2 ? r.ReadInt64() : long.MinValue; // before #570 airports opened at once
                a.Plan = version >= 3 && r.ReadBoolean() ? AirportPlan.Read(r) : null; // before #1415 every airport was of the fixed layout
                a.Today = Day;
                m_Airports.Add(a);
                NextNumber = Math.Max(NextNumber, a.Number + 1);
            }

            m_Airports.Sort((x, y) => x.Number.CompareTo(y.Number));
            Revision++;
        }
    }

    /// <summary>
    /// The city's airports in the budget (issue #570, docs/AVIATION.md
    /// "Money"): each open airport's staff as posts on the labour market
    /// (its type's <see cref="AirportType.Jobs"/>, by <see cref="Airports.StaffSkillsMilli"/>),
    /// and the landing fee and passenger charge each landing brings in, booked
    /// when it lands as <see cref="LandingLine"/> and <see cref="PassengerLine"/>.
    /// </summary>
    public static class AirportCharges
    {
        public const string LandingLine = "tariff:airport_landing";
        public const string PassengerLine = "tariff:airport_passengers";

        /// <summary>A concession's fee (decision AC4): the share of the charges the operator pays the city (<see cref="AerodromeRules.ConcessionFeeBp"/>).</summary>
        public const string ConcessionLine = "tariff:airport_concession";

        /// <summary>The shops' takings and the parking fees at an airport with a terminal of parts (issue #1416, decisions AT3, AT4).</summary>
        public const string RetailLine = "tariff:airport_retail";
        public const string ParkingLine = "tariff:airport_parking";

        /// <summary>Jet fuel and avgas sold into planes at the city's airports (issue #1420 version 1), and what the city paid for it.</summary>
        public const string FuelSaleLine = "tariff:airport_fuel";
        public const string FuelPurchaseLine = "airport_fuel";

        /// <summary>Posts the city does not pay (a concession's, the shops', the state's tower) carry ids from <see cref="PostIdBase"/> plus this plus the airport's number.</summary>
        public const int OtherPostsOffset = 1 << 26;

        /// <summary>The post id of an airport's staff the city does not pay.</summary>
        public static int OtherPostId(int number) => PostIdBase + OtherPostsOffset + number;

        /// <summary>Airports' posts carry ids from here (plus the airport's number), above the service buildings'.</summary>
        public const int PostIdBase = 1 << 27;

        /// <summary>The post id of an airport.</summary>
        public static int PostId(int number) => PostIdBase + number;

        /// <summary>One real flight, in the thousandths <see cref="RealFlightsMilli"/> counts them in.</summary>
        public const long OneFlight = 1_000;

        /// <summary><paramref name="cents"/> a flight, for <paramref name="flightsMilli"/> thousandths of flights.</summary>
        public static long ForFlights(long cents, long flightsMilli) => (cents * Math.Max(0, flightsMilli) + OneFlight / 2) / OneFlight;

        /// <summary>
        /// How many real flights a plane that lands is charged for (#1782), thousandths. Planes fly on the movement
        /// clock, so a drawn one stands for as many as the calendar runs faster (<see cref="FlightCargo.StandsFor"/>), while
        /// the airport's wages and upkeep are a calendar month's.
        /// <para>The timetable drawn is a busy day's (<see cref="FlightPlans.FlyingHoursPerDay"/> busy hours). A year has fewer
        /// busy hours than 365 such days (<see cref="AirportCapacity.PassengersPerYear"/> over an hour's), so a landing
        /// is charged for that part: a year's charges are then for the passengers a year the airport's card shows.</para>
        /// <para>A night wave comes every night. A scheduled freighter on a freighter stand comes only for goods that are there,
        /// a calendar's goods already: it stands for no more flights than they fill.</para>
        /// </summary>
        public static long RealFlightsMilli(AirportBook book, Aircraft plane)
        {
            Airport airport = book == null || plane == null || plane.AirfieldId <= 0 || plane.AirfieldId > int.MaxValue ? null : book.Find((int)plane.AirfieldId);
            if (airport == null || plane.Type == null) return OneFlight;
            long standsFor = Math.Max(1, plane.Cargo.StandsFor);
            if (plane.Cargo.Class == MovementClass.NightWave) return standsFor * OneFlight;
            if (plane.Type.Design.Freighter && AirportCargo.IsFreighterStand(airport.Plan?.Find(plane.Stand)))
            {
                long hold = AirportCargo.HoldKg(plane.Type.Design);
                if (hold <= 0) return OneFlight;
                long outbound = AirFreight.Current.Waiting(airport.Number, false, AirCargoOffer.Freighter)?.TotalKg ?? 0;
                long kg = Math.Max(plane.Cargo.Load.TotalKg, outbound);
                return Math.Max(1, Math.Min(standsFor, (kg + hold - 1) / hold)) * OneFlight;
            }

            AirportCapacity capacity = airport.Capacity;
            if (capacity.PassengersPerHour <= 0) return standsFor * OneFlight;
            double busyHours = capacity.PassengersPerYear / (double)capacity.PassengersPerHour;
            double drawnHours = FlightPlans.FlyingHoursPerDay * 365;
            return Math.Max(1, (long)Math.Round(standsFor * OneFlight * Math.Min(1, busyHours / drawnHours)));
        }

        /// <summary>
        /// Books a landing's charges at the city's airport it landed at; nothing for an airfield that is none of the book's.
        /// They are for <paramref name="flightsMilli"/> thousandths of real flights: one, or what the drawn plane stands
        /// for (<see cref="RealFlightsMilli"/>).
        /// </summary>
        public static void Book(AirportBook book, MunicipalBudget budget, Aircraft plane, long flightsMilli = OneFlight)
        {
            if (book == null || budget == null || plane?.Type == null || plane.AirfieldId <= 0 || plane.AirfieldId > int.MaxValue) return;
            Airport airport = book.Find((int)plane.AirfieldId);
            if (airport == null) return;
            // A freighter pays by the tonne it can carry and brings no passengers (issue #1421).
            bool freighter = plane.Type.Design.Freighter;
            int seats = freighter ? 0 : Airports.AircraftOfLength(plane.Type.Length)?.Seats ?? 0;
            (long landing, long passengers) = freighter ? (FreighterLandingCents(plane.Type.Design), 0L) : Airports.LandingCharges(airport.Type, seats);
            (long retail, long parking) = Takings(airport, seats);
            if (airport.Plan != null && airport.Plan.Ownership == AirportOwnership.Concession)
            {
                // The operator keeps the charges (and the shops' and car parks' takings) and pays the city its fee on them.
                budget.Receive(ConcessionLine, ForFlights((landing + passengers + retail + parking) * AerodromeRules.Current.ConcessionFeeBp / 10_000, flightsMilli));
            }
            else
            {
                budget.Receive(LandingLine, ForFlights(landing, flightsMilli));
                if (!freighter) budget.Receive(PassengerLine, ForFlights(passengers, flightsMilli));
                BookAtc(airport, budget, flightsMilli);
                if (retail > 0) budget.Receive(RetailLine, ForFlights(retail, flightsMilli));
                if (parking > 0) budget.Receive(ParkingLine, ForFlights(parking, flightsMilli));
            }

            BookFuel(airport, budget, plane.Type, flightsMilli);
            AirportHandling.Book(airport, budget, plane, null, flightsMilli);
        }

        /// <summary>What a freighter pays to land, cents: by the tonnes it can carry (<see cref="AirCargoRules.FreighterLandingEurT"/>).</summary>
        public static long FreighterLandingCents(AircraftDesign d, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            return (long)Math.Round(AirportCargo.HoldKg(d, r) / 1_000.0 * r.Cargo.FreighterLandingEurT * 100);
        }

        /// <summary>The state air navigation service's fee for each landing (issue #1418, AC6), paid by the operator.</summary>
        public const string AtcLine = "airport_atc";

        /// <summary>
        /// The air navigation service's fee for a landing at an airport of parts
        /// the city runs (decision AC6): the state's service charges
        /// <see cref="AtcRules.AnspFeeCentsPerLanding"/> unless the city pays a
        /// contract tower's posts instead (<see cref="AirportPlan.ContractTower"/>).
        /// Only where something controls the traffic: an AFIS unit, a tower or a
        /// remote tower. An old airport pays none (its staff are its type's). Cents paid, for <paramref name="flightsMilli"/> thousandths of landings.
        /// </summary>
        public static long BookAtc(Airport airport, MunicipalBudget budget, long flightsMilli = OneFlight)
        {
            if (airport?.Plan == null || airport.Plan.ContractTower || airport.Plan.Ownership != AirportOwnership.City) return 0;
            if (AtcSiting.ViewPoint(airport.Plan, airport.Today) == null) return 0;
            long fee = ForFlights(AerodromeRules.Current.Atc.AnspFeeCentsPerLanding, flightsMilli);
            if (fee > 0) budget?.Pay(AtcLine, fee);
            return fee;
        }

        /// <summary>
        /// What the passengers leaving on a landed plane of <paramref name="seats"/>
        /// (at the load factor) bring in the shops and car parks of an airport with a
        /// terminal of parts (issue #1416, <see cref="AirportTerminals.EarningsPerDeparting"/>), cents.
        /// </summary>
        public static (long retail, long parking) Takings(Airport airport, int seats)
        {
            if (airport?.Plan == null || !AirportTerminals.HasHall(airport.Plan) || seats <= 0) return (0, 0);
            int leaving = seats * Airports.LoadFactorPct / 100;
            (long retail, long parking) each = AirportTerminals.EarningsPerDeparting(airport.Plan, airport.Today, airport.Capacity);
            return (each.retail * leaving, each.parking * leaving);
        }

        /// <summary>
        /// The fuel a plane that landed takes on before it leaves (issue #1420
        /// version 1, <see cref="Turnaround.FuelUplift"/>), where the city is the
        /// airport's fuel supplier (it owns the airport and it has a fuel farm or a
        /// bowser bay): the city buys it at the region's price and sells it for that
        /// and the into-plane fee. Jet fuel, or avgas for a piston plane. Nothing at
        /// an old airport (its fuel was never counted) or a concession's. With a
        /// fuel farm the litres come out of its stock (<see cref="AirportFuel.Draw"/>):
        /// only what the farm gave is bought and sold, the airlines' own fuel is not.
        /// The money is for the <paramref name="flightsMilli"/> thousandths of flights the plane stands for (#1782). The
        /// stock gives one plane's litres: at a month an hour a drawn plane's flights are weeks of a small tank's fuel at once.
        /// </summary>
        public static (long bought, long sold) BookFuel(Airport airport, MunicipalBudget budget, AircraftType type, long flightsMilli = OneFlight)
        {
            if (airport?.Plan == null || type == null) return (0, 0);
            bool farm = AirportFuel.HasFarm(airport.Plan, airport.Today), supplier = farm;
            foreach (AirportPart p in airport.Plan.Parts)
            {
                if (p.Kind == AirportPartKind.BowserBay && p.IsOpenOn(airport.Today)) supplier = true;
            }

            if (!supplier) return (0, 0);
            AerodromeRules r = AerodromeRules.Current;
            AircraftDesign d = type.Design;
            double litres = Turnaround.FuelUplift(d, r);
            // The stock is drawn whoever runs the airport; the money is the city's only when it does.
            if (farm) litres = AirportFuel.Draw(airport.Plan, airport.Today, (long)Math.Round(litres), r);
            if (airport.Plan.Ownership != AirportOwnership.City) return (0, 0);
            long price = d.Avgas ? r.AvgasCentsPerLitre : r.JetFuelCentsPerLitre;
            long bought = ForFlights((long)Math.Round(litres * price), flightsMilli);
            long sold = ForFlights((long)Math.Round(litres * (price + r.IntoPlaneFeeCentsPerLitre)), flightsMilli);
            budget?.Pay(FuelPurchaseLine, bought);
            budget?.Receive(FuelSaleLine, sold);
            return (bought, sold);
        }

        /// <summary>Every open airport's posts (<see cref="PostId"/>), at its terminal; none for one still being built.</summary>
        public static void AddPosts(AirportBook book, List<PublicPost> into)
        {
            if (book == null) return;
            foreach (Airport a in book.Open)
            {
                AirportType type = a.Type;
                if (type == null) continue;
                if (a.Plan != null)
                {
                    (int city, int other) = Jobs(a);
                    MapPoint at = a.ToSite().Position;
                    if (city > 0) into.Add(new PublicPost { Id = PostId(a.Number), Position = at, Posts = Split(city, Airports.StaffSkillsMilli) });
                    if (other > 0) into.Add(new PublicPost { Id = OtherPostId(a.Number), Position = at, Posts = Split(other, Airports.StaffSkillsMilli) });
                    continue;
                }

                if (type.Jobs <= 0) continue;
                into.Add(new PublicPost { Id = PostId(a.Number), Position = a.ToSite().Position, Posts = Split(type.Jobs, Airports.StaffSkillsMilli) });
            }
        }

        /// <summary>An airport of parts' jobs (decision AC4): those the city pays and the rest (a concession's, the shops', the state's tower), from its open parts.</summary>
        public static (int city, int other) Jobs(Airport a)
        {
            if (a?.Plan == null) return (a?.Type?.Jobs ?? 0, 0);
            var by = new Dictionary<AirportEmployer, int>();
            foreach (AirportPart p in a.Plan.Parts)
            {
                if (p.IsOpenOn(a.Today)) AirportPartCatalog.AddPosts(p, by);
            }

            int city = 0, other = 0;
            foreach (KeyValuePair<AirportEmployer, int> kv in by)
            {
                // Sums only, so the dictionary's order does not matter.
                if (AirportPartCatalog.CityPays(kv.Key, a.Plan)) city += kv.Value;
                else other += kv.Value;
            }

            // A cargo building that does not work hires nobody, nor does a sort hub without its firm (issue #1421; the cargo firms' posts are never the city's).
            other -= Math.Min(other, AirportCargo.IdlePosts(a));

            // Licensed handlers employ their own (decision AC7, #1417 follow-up).
            if (AirportPartCatalog.CityPays(AirportEmployer.Handler, a.Plan))
            {
                int licensed = Math.Min(city, AirportHandling.LicensedPosts(a));
                city -= licensed;
                other += licensed;
            }

            return (city, other);
        }

        /// <summary>An airport's yearly upkeep the city pays, cents: an old one's by its type; one of parts each open part's (none for a concession: the operator pays it).</summary>
        public static long UpkeepCentsPerYear(Airport a)
        {
            if (a == null) return 0;
            if (a.Plan == null) return Airports.UpkeepCentsPerYear(a.Type, a.CostCents > 0 ? a.CostCents : Airports.BuildCostCents(a.Type, (int)a.Runway.LengthM));
            if (a.Plan.Ownership == AirportOwnership.Concession) return 0;
            long yearly = 0;
            foreach (AirportPart p in a.Plan.Parts)
            {
                if (p.IsOpenOn(a.Today)) yearly += AirportPartCatalog.UpkeepCentsPerYear(p);
            }

            // The airport company's ground vehicles (#1417 follow-up): leased, kept up and fuelled.
            return yearly + AirportHandling.FleetCentsPerYear(a);
        }

        /// <summary>Splits <paramref name="jobs"/> by a skill mix in milli: the whole parts, then the largest remainders (the lower skill on a tie).</summary>
        public static int[] Split(int jobs, int[] mixMilli)
        {
            var posts = new int[GoodDef.SkillCount];
            if (jobs <= 0 || mixMilli == null) return posts;
            long total = 0;
            for (int s = 0; s < posts.Length && s < mixMilli.Length; s++) total += Math.Max(0, mixMilli[s]);
            if (total <= 0)
            {
                posts[0] = jobs;
                return posts;
            }

            var remainder = new long[posts.Length];
            int given = 0;
            for (int s = 0; s < posts.Length && s < mixMilli.Length; s++)
            {
                long exact = (long)jobs * Math.Max(0, mixMilli[s]);
                posts[s] = (int)(exact / total);
                remainder[s] = exact % total;
                given += posts[s];
            }

            for (int left = jobs - given; left > 0; left--)
            {
                int best = 0;
                for (int s = 1; s < posts.Length; s++)
                {
                    if (remainder[s] > remainder[best]) best = s;
                }

                posts[best]++;
                remainder[best] = -1;
            }

            return posts;
        }

        /// <summary>
        /// The airports' monthly cost, cents: each open airport's upkeep
        /// (<see cref="Airports.UpkeepCentsPerYear"/>) and the wages of the
        /// staff it employs (<paramref name="wages"/>, by post id; null: none known).
        /// </summary>
        public static long MonthlyCents(AirportBook book, Func<int, long> wages)
        {
            long yearly = 0, monthlyWages = 0;
            if (book == null) return 0;
            foreach (Airport a in book.Open)
            {
                yearly += UpkeepCentsPerYear(a);
                if (wages != null) monthlyWages += wages(PostId(a.Number));
            }

            return yearly / 12 + monthlyWages;
        }
    }
}
