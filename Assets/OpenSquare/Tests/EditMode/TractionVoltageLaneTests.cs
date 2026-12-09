using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using Unity.Mathematics;
using LaneKind = OpenSquare.Core.Traffic.LaneKind;
using TrafficNetwork = OpenSquare.Core.Traffic.TrafficNetwork;

namespace OpenSquare.Tests
{
    /// <summary>Voltages (#823) in traffic: a railway's lanes carry its power system, and a line's lane filter asks for it.</summary>
    public class TractionVoltageLaneTests
    {
        static TransitVehicleType Train(string id, EnergySource energy, params PowerSystem[] systems) =>
            new TransitVehicleType { Id = id, Mode = TransitMode.HeavyRail, Energy = energy, GaugeMm = 1435, Spec = new VehicleSpec { PowerSystems = systems } };

        [Test]
        public void ARailwaysLanesCarryItsPowerSystem()
        {
            RailRules rules = RailRules.Current;
            string id = RailPresets.IdOf(RailKind.Heavy, 1, Electrification.Overhead, PowerSystem.Dc3kV, RailPresets.GaugeWord(1435, 0, rules));
            Assert.That(RoadPresets.Get(id), Is.Not.Null, id);
            var input = new NetworkInput();
            input.Nodes.Add(new NetworkInput.Node { Position = new float3(-200, 0, 0) });
            input.Nodes.Add(new NetworkInput.Node { Position = new float3(200, 0, 0) });
            input.Segments.Add(new NetworkInput.Segment
            {
                Key = 1, Start = 0, End = 1, Curve = Bezier3.Line(new float3(-200, 0, 0), new float3(200, 0, 0)), Section = RoadPresets.Get(id),
            });
            input.ShapeJunctions();
            TrafficNetwork network = TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(input)).Network;

            var rail = network.Lanes.Where(l => l.Kind == LaneKind.Rail).ToList();
            Assert.That(rail, Is.Not.Empty);
            foreach (Core.Traffic.Lane lane in rail)
            {
                Assert.That(lane.Power, Is.EqualTo(PowerSystem.Dc3kV));
                Assert.That(lane.Wired, Is.True);
                TransitVehicleType ac = Train("test.ac", EnergySource.OverheadWire, PowerSystem.Ac25kV50Hz);
                Assert.That(TrainRoutes.CanRun(ac, 1435, lane.RailKind, lane.GaugeMm, lane.Wired, lane.ThirdRail, lane.GaugeChanger, lane.Power), Is.False, "as a line's lane filter asks");
            }
        }

    }
}
