using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Station staff in a world (#1377, #1394): a drawn station's posts and jobs from its parts and the lines calling, its
    /// staffed, unstaffed and closed state on the station, and the posts for the labour market. The arithmetic is
    /// <c>StationStaffingTests</c> (.NET).
    /// </summary>
    public class StationStaffTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("station-staff");
            StationStaffRules.Current = null;
            StationPartCosts.Current = null;
            StationStaffBook.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            StationStaffBook.Clear();
            StationStaffRules.Current = null;
            StationPartCosts.Current = null;
            m_World.Dispose();
        }

        Entity Line()
        {
            Entity line = Em.CreateEntity();
            Em.AddComponentData(line, new BusLine { Number = 1 });
            Em.AddBuffer<BusLineStop>(line);
            return line;
        }

        Entity MakeStation(Entity line, bool underground = false, bool staffPoint = false)
        {
            Entity station = StationEditor.CreateStation(Em);
            if (line != Entity.Null) Em.GetBuffer<StationLineFare>(station).Add(new StationLineFare { Line = line, Mode = StationFare.Gates });
            if (staffPoint) StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.StaffPoint, Station = station, Length = 3f, Width = 2f });
            if (underground) StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.StationBox, Station = station, Level = -1, Length = 100f, Width = 20f });
            return station;
        }

        StationStaffState StateOf(Entity station)
        {
            StationStaffSystem.Refresh(Em, null);
            Assert.That((StationStaffState)Em.GetComponentData<Station>(station).Staffing, Is.EqualTo(StationStaffBook.StateOf(station)));
            return StationStaffBook.StateOf(station);
        }

        [Test]
        public void AStationNoLineCallsAtHasNoState()
        {
            Entity station = MakeStation(Entity.Null, staffPoint: true);
            Assert.That(StateOf(station), Is.EqualTo(StationStaffState.None));
            Assert.That(StationStaffBook.Of(station).Jobs, Is.EqualTo(0), "never open, nobody hired");
        }

        [Test]
        public void AStaffPointStaffsAStationAndItsJobsFollowTheLinesHours()
        {
            Entity line = Line();
            Entity staffed = MakeStation(line, staffPoint: true);
            Entity bare = MakeStation(line);
            Assert.That(StateOf(staffed), Is.EqualTo(StationStaffState.Staffed));
            Assert.That(StateOf(bare), Is.EqualTo(StationStaffState.Unstaffed), "a surface station stays open without staff");
            Assert.That(StationStaffBook.Of(staffed).Jobs, Is.GreaterThan(0));
            Assert.That(StationStaffBook.Of(staffed).Opening.WeekdayOpen, Is.EqualTo(5 * 60 + 30), "30 minutes before the 6:00 first departure");
        }

        [Test]
        public void AnUndergroundStationWithoutStaffIsClosed()
        {
            Entity line = Line();
            Entity closed = MakeStation(line, underground: true);
            Entity open = MakeStation(line, underground: true, staffPoint: true);
            Assert.That(StateOf(closed), Is.EqualTo(StationStaffState.Closed));
            Assert.That(StateOf(open), Is.EqualTo(StationStaffState.Staffed));
        }

        [Test]
        public void TheStationsPostsGoToTheLabourMarket()
        {
            Entity line = Line();
            MakeStation(line, staffPoint: true);
            StationStaffSystem.Refresh(Em, null);
            var posts = new System.Collections.Generic.List<PublicPost>();
            StationStaffBook.AddPosts(posts);
            Assert.That(posts.Count, Is.EqualTo(1));
            Assert.That(posts[0].Id, Is.GreaterThanOrEqualTo(StationBudget.PostIdBase));
            int total = 0;
            foreach (int n in posts[0].Posts) total += n;
            Assert.That(total, Is.EqualTo(StationStaffBook.Entries[0].Jobs));
        }

        /// <summary>#1549: a loaded city builds its lines before the staff book is worked out: the gates go by the state saved on the station.</summary>
        [Test]
        public void GatesOfAnUnstaffedStationStandOpenBeforeTheBookIsWorkedOut()
        {
            Entity line = Line();
            Entity station = MakeStation(line);
            StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.TicketGate, Station = station, Length = 2f, Width = 2f });
            Assert.That(LineFares.Equipment(Em, station, line).GatesChecked, Is.True, "not known yet");
            Station s = Em.GetComponentData<Station>(station);
            s.Staffing = (byte)StationStaffState.Unstaffed;
            Em.SetComponentData(station, s);
            StationStaffBook.Clear();
            Assert.That(LineFares.Equipment(Em, station, line).GatesChecked, Is.False);
        }

        /// <summary>#1549: the lines panel names the stations whose riders go unchecked.</summary>
        [Test]
        public void TheStationsLackingALinesGatesAreFound()
        {
            Entity line = Line();
            Entity fitted = MakeStation(line), bare = MakeStation(line);
            StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.TicketGate, Station = fitted, Length = 2f, Width = 2f });
            DynamicBuffer<BusLineStop> stops = Em.GetBuffer<BusLineStop>(line);
            stops.Add(new BusLineStop { Stop = fitted });
            stops.Add(new BusLineStop { Stop = bare });
            Assert.That(LineFares.UncheckedStops(Em, line), Is.Empty, "no check set: as before");

            LineFares.Set(Em, line, LineFareCheck.Gates);
            var found = LineFares.UncheckedStops(Em, line);
            Assert.That(found.Count, Is.EqualTo(1));
            Assert.That(found[0].index, Is.EqualTo(1));
            Assert.That(found[0].station, Is.EqualTo(bare));
        }

        [Test]
        public void TheRevisionChangesOnlyWhenThePostsDo()
        {
            Entity line = Line();
            Entity station = MakeStation(line, staffPoint: true);
            StationStaffSystem.Refresh(Em, null);
            uint first = StationStaffBook.Revision;
            StationStaffSystem.Refresh(Em, null);
            Assert.That(StationStaffBook.Revision, Is.EqualTo(first));
            StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.ControlRoom, Station = station, Length = 4f, Width = 4f });
            StationStaffSystem.Refresh(Em, null);
            Assert.That(StationStaffBook.Revision, Is.Not.EqualTo(first));
        }

        /// <summary>#1519: cleaning given to a contractor is paid with the upkeep, at the labour market's basic wage; without a labour market there is no wage to go by.</summary>
        [Test]
        public void ContractCleaningIsBookedWithTheUpkeep()
        {
            StationStaffRules.Current = new StationStaffRules { ContractCleaning = true, CleaningM2PerPostOpen = 10, CleaningM2PerPostEnclosed = 10 };
            Entity station = MakeStation(Line(), staffPoint: true);
            StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.Concourse, Station = station, Length = 40f, Width = 20f });
            StationStaffSystem.Refresh(Em, null);
            StationStaffEntry without = StationStaffBook.Of(station);
            Assert.That(without.Plan.ContractPosts, Is.GreaterThan(0f));
            Assert.That(without.MonthlyCents(null), Is.GreaterThanOrEqualTo(0));
            Assert.That(without.ContractCentsPerYear, Is.EqualTo(0));
            Assert.That(without.RidersPerDay, Is.EqualTo(0), "nobody counted yet");

            var economy = new EconomyWorld(new GoodsCatalog(), new FixedFiscalRules(), new EconomyServices(), 7, 0);
            economy.Labour[(int)SkillLevel.Basic].WageCents = 150_000;
            StationStaffSystem.Refresh(Em, economy);
            StationStaffEntry with = StationStaffBook.Of(station);
            long year = StationStaffing.ContractCleaningCents(with.Plan, StationStaffing.CleaningPostCentsPerYear(with.Opening, 150_000));
            Assert.That(year, Is.GreaterThan(0));
            Assert.That(with.ContractCentsPerYear, Is.EqualTo(year));
            Assert.That(with.MonthlyCents(null) - without.MonthlyCents(null), Is.EqualTo(year / 12).Within(1));
        }
    }
}
