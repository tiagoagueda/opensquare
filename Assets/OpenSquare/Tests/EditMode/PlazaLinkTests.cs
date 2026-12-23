using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Surfaces;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>Plazas in the walking network (issue #701): people walk straight across from street to street.</summary>
    public class PlazaLinkTests
    {
        // Two streets along x at z = 0 and z = 60 that meet nowhere, 100 m long each.
        static NetworkInput TwoStreets()
        {
            var input = new NetworkInput();
            Street(input, new float3(0, 0, 0), new float3(100, 0, 0), RoadPresets.LocalStreet);
            Street(input, new float3(0, 0, 60), new float3(100, 0, 60), RoadPresets.LocalStreet);
            return input;
        }

        static void Street(NetworkInput input, float3 a, float3 b, string preset)
        {
            int at = input.Nodes.Count;
            input.Nodes.Add(new NetworkInput.Node { Position = a });
            input.Nodes.Add(new NetworkInput.Node { Position = b });
            input.Segments.Add(new NetworkInput.Segment
            {
                Key = (ulong)(input.Segments.Count + 1), Start = at, End = at + 1, Curve = Bezier3.Line(a, b), Section = RoadPresets.Get(preset).Clone(),
            });
        }

        static LaneNetwork Lanes(NetworkInput input)
        {
            input.ShapeJunctions();
            return LaneNetworkBuilder.Build(input);
        }

        static SurfaceItem Plaza(uint id, params float2[] corners) =>
            new SurfaceItem { Id = id, Kind = SurfaceKind.Plaza, Material = SurfaceMaterials.Setts, Points = corners, World = corners };

        // Beside both streets' west ends, clear of their pavements.
        static SurfaceItem Square(uint id = 3) => Plaza(id, new float2(-20, 8), new float2(10, 8), new float2(10, 52), new float2(-20, 52));

        static List<Lane> Links(LaneNetwork lanes, params SurfaceItem[] plazas) =>
            TrafficNetworkAdapter.Build(lanes, plazas: plazas).Network.Lanes.Where(PlazaLinks.IsPlaza).ToList();

        [Test]
        public void APlazaJoinsTheStreetsAtItsEdge()
        {
            LaneNetwork lanes = Lanes(TwoStreets());
            TrafficNetwork without = TrafficNetworkAdapter.Build(lanes).Network;
            TrafficNetwork with = TrafficNetworkAdapter.Build(lanes, plazas: new[] { Square() }).Network;
            Assert.That(with.Lanes.Count, Is.EqualTo(without.Lanes.Count + 1));
            Lane across = with.Lanes[with.Lanes.Count - 1];
            Assert.That(PlazaLinks.IsPlaza(across), Is.True);
            Assert.That(across.Kind, Is.EqualTo(LaneKind.Sidewalk));
            Assert.That(across.OnSurface, Is.True, "people are drawn on the ground");
            Assert.That(across.TurnsAtStart.Count, Is.GreaterThan(0));
            Assert.That(across.Path.Length, Is.EqualTo(60f).Within(5f));

            int Walk(TrafficNetwork network, float z) => Enumerable.Range(0, network.Lanes.Count).First(i =>
                network.Lanes[i].Kind == LaneKind.Sidewalk && !PlazaLinks.IsPlaza(network.Lanes[i]) && math.abs(network.Lanes[i].Path.PointAt(50f).z - z) < 8f);
            Assert.That(new Pathfinder(without).Find(TravelMode.Walk, 1.4f, Walk(without, 0f), 50f, Walk(without, 60f), 50f), Is.Null);
            Assert.That(new Pathfinder(with).Find(TravelMode.Walk, 1.4f, Walk(with, 0f), 50f, Walk(with, 60f), 50f), Is.Not.Null);
        }

        [Test]
        public void ItsWalkwayKeepsItsKeyWhateverElseIsBuilt()
        {
            long before = Links(Lanes(TwoStreets()), Square()).Single().RoadId;
            NetworkInput more = new NetworkInput();
            Street(more, new float3(500, 0, 500), new float3(600, 0, 500), RoadPresets.LocalStreet);
            Street(more, new float3(0, 0, 0), new float3(100, 0, 0), RoadPresets.LocalStreet);
            Street(more, new float3(0, 0, 60), new float3(100, 0, 60), RoadPresets.LocalStreet);
            Assert.That(Links(Lanes(more), Square()).Single().RoadId, Is.EqualTo(before));
            Assert.That(Links(Lanes(TwoStreets()), Square(4)).Single().RoadId, Is.Not.EqualTo(before), "another plaza's has its own");
        }

        [Test]
        public void ACarriagewayLaidAcrossSinceStopsItAndAFootpathDoesNot()
        {
            NetworkInput street = TwoStreets();
            Street(street, new float3(-60, 0, 30), new float3(60, 0, 30), RoadPresets.LocalStreet);
            Assert.That(Links(Lanes(street), Square()), Is.Empty);

            NetworkInput path = TwoStreets();
            Street(path, new float3(-60, 0, 30), new float3(60, 0, 30), RoadPresets.Footpath);
            Assert.That(Links(Lanes(path), Square()).Count, Is.EqualTo(1));
        }

        [Test]
        public void AWalkwayGoesRoundTheInnerCorner()
        {
            SurfaceItem corner = Plaza(6, new float2(-40, 4), new float2(-2, 4), new float2(-2, 12), new float2(-30, 12), new float2(-30, 48), new float2(-2, 48), new float2(-2, 56), new float2(-40, 56));
            Lane round = Links(Lanes(TwoStreets()), corner).Single();
            Assert.That(round.Path.Length, Is.GreaterThan(85f), "a C-shaped plaza is walked round, not cut across");
        }

        [Test]
        public void ABusyPlazaTakesTheTwelveNearestCorners()
        {
            var input = new NetworkInput();
            for (int i = 0; i < 16; i++)
            {
                float s = math.sin(2f * math.PI * i / 16f), c = math.cos(2f * math.PI * i / 16f);
                var outward = new float3(c, 0f, s);
                float from = i < 12 ? 84f : 90f; // four stand back a little further
                Street(input, outward * from, outward * 160f, RoadPresets.Footpath);
            }

            var ring = new float2[16];
            for (int i = 0; i < ring.Length; i++)
            {
                float s = math.sin(2f * math.PI * i / 16f), c = math.cos(2f * math.PI * i / 16f);
                ring[i] = new float2(c, s) * 80f;
            }

            List<Lane> links = Links(Lanes(input), Plaza(9, ring));
            Assert.That(links.Count, Is.EqualTo(PlazaLinks.MaxEntrances * (PlazaLinks.MaxEntrances - 1) / 2));
            Assert.That(links.Select(l => l.RoadId).Distinct().Count(), Is.EqualTo(links.Count));
        }
    }
}
