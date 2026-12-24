using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using Lanes = OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Buses calling at a drawn tram island in the game (#1558, C2): the street stop command for trams and buses on the
    /// tram avenue, the stop serving both (bus lines may call there), the lane network letting buses use the track along it,
    /// and both kept through a save; a trams-only island beside it stays the trams'. The plan and the lane rules are tested
    /// in .NET (<c>StreetStopBusesTests</c>).
    /// </summary>
    public class BusesAtTramStopsTests
    {
        [SetUp]
        [TearDown]
        public void Reset() => PlatformRules.Current = null;

        /// <summary>Along +x the street's right is −z: an island right of the forward track, 4.5 m right of the centre line.</summary>
        const float Island = 4.5f;

        /// <summary>The avenue runs from x = −500: <paramref name="from"/> and <paramref name="to"/> are metres along it (each new crossing splits it further on, so the piece a stop is drawn on still starts there).</summary>
        const float Start = -500f;

        static Entity Draw(TrafficTestWorld w, float from, float to, StreetStopServes serves, float across = Island)
        {
            var command = new DrawStreetStopCommand(new float3(Start + (from + to) * 0.5f, 0f, -across), from, to, across, serves, true, true, true, false);
            Assert.That(command.Validate(), Is.Null);
            w.Apply(command);
            Assert.That(command.Reason, Is.Null, "drawn " + serves);
            return command.Stop;
        }

        static List<Lane> BusTracks(TrafficTestWorld w)
        {
            LaneNetworkSingleton lanes = LaneNetworkSystem.Rebuild(w.Em);
            TrafficNetwork network = Lanes.TrafficNetworkAdapter.Build(lanes.Network).Network;
            var tracks = new List<Lane>();
            foreach (Lane lane in network.Lanes)
            {
                if (lane.TakesBuses) tracks.Add(lane);
            }

            return tracks;
        }

        [Test]
        public void BusesCallAtATramIslandInTheTrackLaneAndItIsSaved()
        {
            using var w = new TrafficTestWorld("Buses at tram islands");
            w.Apply(new BuildRoadCommand(Bezier3.Line(new float3(Start, 0, 0), new float3(500, 0, 0)), Lanes.RoadPresets.Get(Lanes.RoadPresets.TramAvenue)));
            Entity segment = TransportEditor.StreetStopRoadAt(w.Em, new float3(-100f, 0f, -Island), true, out float along, out float _);
            Assert.That(segment, Is.Not.EqualTo(Entity.Null));

            Entity trams = Draw(w, along + 200f, along + 240f, StreetStopServes.Trams);
            Assert.That(TransportEditor.BusesCallAt(w.Em, trams), Is.False, "a tram island only trams call at");
            Assert.That(BusTracks(w), Is.Empty, "the track is the trams' alone");

            Entity shared = Draw(w, along - 20f, along + 20f, StreetStopServes.Trams | StreetStopServes.Buses);
            StreetStop stop = w.Em.GetComponentData<StreetStop>(shared);
            Assert.That(stop.Layout, Is.EqualTo(StreetStopLayout.Island));
            Assert.That(stop.Serves, Is.EqualTo(StreetStopServes.Trams | StreetStopServes.Buses));
            Assert.That(TransportEditor.BusesCallAt(w.Em, shared), Is.True, "bus lines may call there");
            Assert.That(TransportEditor.BesideTramTrack(w.Em, shared), Is.True, "and tram lines");
            Assert.That(stop.Boarding.BusesToo, Is.True, "a bus boards there by a bus's rules");

            Dictionary<Entity, List<BusTrack>> bySegment = TransportEditor.BusTracksBySegment(w.Em);
            Assert.That(bySegment.ContainsKey(stop.Segment), Is.True);
            Assert.That(bySegment[stop.Segment][0].Strip, Is.EqualTo((int)stop.Strip));
            List<Lane> tracks = BusTracks(w);
            Assert.That(tracks.Count, Is.EqualTo(1), "the island's track takes buses");
            Assert.That(TrafficNetwork.Allows(tracks[0], TravelMode.Bus), Is.True);
            Assert.That(tracks[0].LeftLane >= 0 || tracks[0].RightLane >= 0, Is.True, "buses change onto it from the lane beside the island");

            ulong id = PersistentIds.Of(w.Em, shared);
            using TrafficTestWorld loaded = TrafficTestWorld.Load(w.Save(), "Buses at tram islands, loaded");
            Entity back = Entity.Null;
            foreach ((Entity e, TransportFacility _) in TransportEditor.Facilities(loaded.Em))
            {
                if (PersistentIds.Of(loaded.Em, e) == id) back = e;
            }

            Assert.That(TransportEditor.IsDrawnStreetStop(loaded.Em, back), Is.True);
            Assert.That(loaded.Em.GetComponentData<StreetStop>(back).Serves, Is.EqualTo(StreetStopServes.Trams | StreetStopServes.Buses), "who calls came back");
            Assert.That(TransportEditor.BusesCallAt(loaded.Em, back), Is.True);
            Assert.That(BusTracks(loaded).Count, Is.EqualTo(1), "and the lanes are built round it again");
        }
    }
}
