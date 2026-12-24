using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;

namespace OpenSquare.Tests
{
    /// <summary>Who supports and who objects to a proposal, by area and on the map (issue #757).</summary>
    public class ConsultationAreaTests
    {
        static readonly long Start = GameCalendar.ToMilliseconds(2026, 1, 1);

        sealed class Places : IPoliticalAreas
        {
            /// <summary>West, East, and the south outside every district.</summary>
            public int DistrictAt(MapPoint at) => at.Z < 1_000 ? 0 : at.X < 2_000 ? 1 : 2;
            public string DistrictName(int district) => district == 1 ? "West" : "East";
            public void MainStreets(IReadOnlyList<MapPoint> centres, int reachM, string[] names) { }
        }

        static PoliticsWorld World(IPoliticalAreas places)
        {
            var services = new PoliticsServices { Voters = new StubVoters { Count = () => 1_200, Seed = 5 }, Areas = places };
            var w = new PoliticsWorld(new SimpleRules(), services, 5, Start, new PoliticsSetup());
            w.StepDay(Start);
            return w;
        }

        static Proposal Landfill(PoliticsWorld w, int x, int z)
        {
            Proposal p = w.Submit(ContestedProjects.Request(w.PlayerPartyId, "service:garbage.landfill", "Landfill", 1_000_000_00, x, z, 1_000, null));
            w.StepDay((w.Day + 1) * GameCalendar.MsPerDay);
            return p;
        }

        static void AddsUp(PoliticsWorld w, Proposal p, ConsultationAreas areas)
        {
            Assert.That(areas.Town.For, Is.EqualTo(p.CityFor), "as the consultation counts it");
            Assert.That(areas.Town.Against, Is.EqualTo(p.CityAgainst));
            Assert.That(areas.Town.Electors, Is.EqualTo(w.Electorate.Electors));
            Assert.That(areas.Areas.Sum(a => a.For), Is.EqualTo(areas.Town.For));
            Assert.That(areas.Areas.Sum(a => a.Against), Is.EqualTo(areas.Town.Against));
            Assert.That(areas.Areas.Sum(a => a.Undecided), Is.EqualTo(areas.Town.Undecided));
        }

        [Test]
        public void DistrictsAreListedTheMostOpposedFirst()
        {
            PoliticsWorld w = World(new Places());
            Proposal p = Landfill(w, 700, 2_500);
            ConsultationAreas areas = ConsultationAreas.Of(w, p);
            AddsUp(w, p, areas);
            Assert.That(areas.Rings, Is.False);
            Assert.That(areas.Areas.Count, Is.EqualTo(3));
            Assert.That(areas.Areas[0].Name, Is.EqualTo("West"), "the landfill is there");
            Assert.That(areas.Areas.Select(a => a.NetBp), Is.Ordered);
            Assert.That(areas.Areas.Single(a => a.District == 0).Name, Is.Empty, "outside every district");
            Assert.That(areas.Near.Electors, Is.EqualTo(p.LocalElectors));
            Assert.That(areas.Near.Against, Is.EqualTo(p.LocalOpposed));
        }

        [Test]
        public void WithoutDistrictsTheAreasAreRingsAroundTheProposal()
        {
            PoliticsWorld w = World(null);
            Proposal p = Landfill(w, 2_000, 2_000);
            ConsultationAreas areas = ConsultationAreas.Of(w, p);
            AddsUp(w, p, areas);
            Assert.That(areas.Rings, Is.True);
            Assert.That(areas.Areas.Select(a => (a.FromM, a.ToM)), Is.EqualTo(new[] { (0, 1_000), (1_000, 2_000), (2_000, 4_000) }), "outwards; nobody lives further");
            Assert.That(areas.Areas[0].Against, Is.EqualTo(p.LocalOpposed), "the first ring is its reach");
            Assert.That(areas.Areas[0].NetBp, Is.LessThan(areas.Areas[2].NetBp));
        }

        [Test]
        public void AProposalWithNoPlaceIsReadAroundTheMiddleOfTheTown()
        {
            PoliticsWorld w = World(null);
            Proposal p = w.Submit(new ProposalRequest { Kind = Decisions.TaxRate, Title = "Raise it", SponsorParty = w.PlayerPartyId, Stance = new Ideology(-50, 0, 0, 0) });
            w.StepDay((w.Day + 1) * GameCalendar.MsPerDay);
            ConsultationAreas areas = ConsultationAreas.Of(w, p);
            AddsUp(w, p, areas);
            Assert.That(areas.Near, Is.Null);
            Assert.That(areas.Areas[0].ToM, Is.EqualTo(1_000));
        }

        [Test]
        public void NobodyLivingHereIsNoArea()
        {
            ConsultationAreas areas = ConsultationAreas.Of(new List<VoterHousehold>(), new List<HouseholdOpinion>(), new Proposal(), null);
            Assert.That(areas.Areas, Is.Empty);
            Assert.That(areas.Town.NetBp, Is.Zero);
        }

        [Test]
        public void TheMapShowsTheObjectorsAroundIt()
        {
            PoliticsWorld w = World(null);
            Proposal p = Landfill(w, 600, 600);
            OpinionMap map = OpinionMap.ForProposal(w.Electorate, p);
            Assert.That(map.Measure, Is.EqualTo(OpinionMap.OfProposal));
            Assert.That(map.Households, Is.EqualTo(w.Electorate.Voters.Count));
            Assert.That(map.TrySample(600, 600, out double here), Is.True);
            Assert.That(map.TrySample(3_400, 3_400, out double there), Is.True);
            Assert.That(here, Is.LessThan(-0.25));
            Assert.That(here, Is.LessThan(there));
            Assert.That(OpinionMap.ValueOfStance(-20_000), Is.EqualTo(-1));
            Assert.That(OpinionMap.ForProposal(null, p).Households, Is.Zero);
        }
    }
}
