using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Commands report the owner of the line, vehicle or facility they touch
    /// (issue #1410, <see cref="IOwnedCommand"/>): a line's transit operator, the
    /// operator a purchase stocks, a utility layer's concessionaire while one
    /// runs it. On a real ECS world.
    /// </summary>
    public class OwnedCommandsTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Owned commands test world");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, GameCalendar.ToMilliseconds(2027, 4, 14, 12)));
            UtilityRules.Current = null;
            UtilityStatus.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            EconomySession.Reset();
            UtilityRules.Current = null;
            m_World.Dispose();
        }

        Entity Line(int number, string operatorId)
        {
            Entity e = Em.CreateEntity(typeof(BusLine));
            Em.SetComponentData(e, new BusLine { Number = number, Buses = 2, Operator = new FixedString32Bytes(operatorId ?? string.Empty) });
            return e;
        }

        [Test]
        public void ALineCommandNamesTheLinesOperator()
        {
            Line(4, "concession");
            Line(5, null);
            string concession = Owners.TransitOperator("concession");

            Assert.That(new SetBusLineBusesCommand(4, 1).OwnersIn(Em), Is.EqualTo(new[] { concession }));
            Assert.That(new SetBusLineTimetableCommand(4, Timetable.Every(600)).OwnersIn(Em), Is.EqualTo(new[] { concession }));
            Assert.That(new SetBusLineStopsCommand(5, new[] { float3.zero, new float3(100, 0, 0) }).OwnersIn(Em), Is.EqualTo(new[] { Owners.TransitOperator(TransitOperator.MunicipalId) }));
            Assert.That(new SetLineHeadwayHoldingCommand(4, false).OwnersIn(Em), Is.EqualTo(new[] { concession }));
            Assert.That(new SetLineTopSpeedCommand(4, 80).OwnersIn(Em), Is.EqualTo(new[] { concession }));
            Assert.That(new SetShuttleFaresCommand(4).OwnersIn(Em), Is.EqualTo(new[] { concession }));
            Assert.That(new RemoveBusLineCommand(5).OwnersIn(Em), Is.EqualTo(new[] { Owners.TransitOperator(TransitOperator.MunicipalId) }));
            Assert.That(new SetBusLineBusesCommand(5, 1).OwnersIn(Em), Is.EqualTo(new[] { Owners.TransitOperator(TransitOperator.MunicipalId) }),
                "no operator: the rules' default for buses, the municipal company");
            Assert.That(new SetBusLineBusesCommand(9, 1).OwnersIn(Em), Is.Empty, "no such line");
        }

        [Test]
        public void ShuttleFaresNeedACarShuttleAndTheLinesPermission()
        {
            // Issue #1414.
            Line(4, "concession");
            var fares = new ShuttleFares(1_000, 2_000, 3_000, 1_500, 2_500, 3_500);
            var set = new SetShuttleFaresCommand(4, fares);
            Assert.That(set.Fares, Is.EqualTo(fares));
            Assert.That(set.Validate(), Is.Null);
            Assert.That(new SetShuttleFaresCommand(4, new ShuttleFares(-1, 0, 0, 0, 0, 0)).Validate(), Is.Not.Null);
            Assert.That(new SetShuttleFaresCommand(4, new ShuttleFares(0, 0, 0, 0, 0, ShuttleFares.MaxCents + 1)).Validate(), Is.Not.Null);
            Assert.That(CommandPermissions.For(set), Is.EqualTo(Permissions.TransportLines));
            set.Apply(Em, 0);
            Assert.That(set.Reason, Is.EqualTo("That line is no car shuttle."));

            CarShuttleSystem shuttles = m_World.GetOrCreateSystemManaged<CarShuttleSystem>();
            ShuttleLine line = shuttles.Shuttles.Keep(4, null, 0f, 0f, 1_000f, 0f, 60f, 60f, 600, 0);
            set.Apply(Em, 0);
            Assert.That(set.Reason, Is.Null);
            Assert.That(line.Fares, Is.EqualTo((ShuttleFares?)fares));
            new SetShuttleFaresCommand(4).Apply(Em, 0);
            Assert.That(line.Fares, Is.Null, "the ruleset's again");
        }

        [Test]
        public void AConcessionsRouteIsTheTowns()
        {
            Line(4, "concession");
            Assert.That(new SetBusLineStopsCommand(4, new[] { float3.zero, new float3(100, 0, 0) }).OwnersIn(Em), Is.Empty, "it was contracted to run this route (issue #1412)");
            Assert.That(new SetBusLineServiceCommand(4, shape: LineShape.Loop).OwnersIn(Em), Is.Empty);
            Assert.That(new RemoveBusLineCommand(4).OwnersIn(Em), Is.Empty);
        }

        [Test]
        public void HandingALineToAnotherOperatorIsTheTowns()
        {
            Line(4, "concession");
            Assert.That(new SetBusLineServiceCommand(4, peakMinutes: 6).OwnersIn(Em), Is.EqualTo(new[] { Owners.TransitOperator("concession") }));
            Assert.That(new SetBusLineServiceCommand(4, operatorId: "concession", peakMinutes: 6).OwnersIn(Em),
                Is.EqualTo(new[] { Owners.TransitOperator("concession") }), "the same operator: no change of hands");
            Assert.That(new SetBusLineServiceCommand(4, operatorId: TransitOperator.MunicipalId).OwnersIn(Em), Is.Empty,
                "a change of operator is the town's tender, so only the town's offices make it");
        }

        [Test]
        public void APurchaseNamesTheFleetItStocks()
        {
            Assert.That(new BuyTransitVehiclesCommand("bus", 2).OwnersIn(Em), Is.EqualTo(new[] { Owners.TransitOperator(TransitOperator.MunicipalId) }));
            Assert.That(new BuyTransitVehiclesCommand("bus", 2, "concession").OwnersIn(Em), Is.EqualTo(new[] { Owners.TransitOperator("concession") }));
            Assert.That(new SellTransitVehiclesCommand(new[] { 1, 2 }).OwnersIn(Em), Is.Empty, "no transport system, no fleet: nothing owned");
            Assert.That(new SetFleetRenewalCommand("bus", "bus").OwnersIn(Em), Is.EqualTo(new[] { Owners.TransitOperator(TransitOperator.MunicipalId) }),
                "with no operator, the municipal company's fleet");
            Assert.That(new SetFleetRenewalCommand("bus", "bus", "concession").OwnersIn(Em), Is.EqualTo(new[] { Owners.TransitOperator("concession") }));
        }

        [Test]
        public void UtilityWorkNamesTheConcessionaireWhileOneRunsTheLayer()
        {
            FacilityType tower = UtilityCatalog.Facility("water.tower");
            Assert.That(tower, Is.Not.Null);
            var place = new PlaceUtilityFacilityCommand("water.tower", new float3(300, 0, 300), 0f, editor: false);
            Assert.That(place.OwnersIn(Em), Is.Empty, "the town runs the layer");

            EconomySession.Prepare(new GoodsCatalog(), new FixedFiscalRules());
            EconomySession.Start(42, GameCalendar.DefaultStartMs, false);
            new SetUtilityOperatorCommand(tower.Layer, UtilityOperator.Concession, editor: false).Apply(Em, 0);
            Assert.That(UtilityEditor.OperatorOf(Em, tower.Layer), Is.EqualTo(UtilityOperator.Concession));
            string key = Owners.UtilityConcession(CommandOwners.LayerKey(tower.Layer));
            Assert.That(place.OwnersIn(Em), Is.EqualTo(new[] { key }));
            Assert.That(key, Does.StartWith("utility_concession:water"));
            Assert.That(Owners.IsWellFormed(key), Is.True);
            Assert.That(new RemoveUtilityCommand(new float3(5000, 0, 5000)).OwnersIn(Em), Is.Empty, "nothing there");
        }
    }
}
