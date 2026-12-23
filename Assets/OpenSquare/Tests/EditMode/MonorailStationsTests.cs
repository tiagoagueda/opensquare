using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Monorail stations as platforms (#1400): a line's stations become stations with a platform beside each beam, which
    /// its calls name; an old save's lines get legacy, exempt ones; a platform a monorail calls at is not removed nor its
    /// built shape changed; the stations go with the line; the station tool finds the beam. The lines are made as the
    /// monorail editor and the save make them (an entity with its beam), on flat ground.
    /// </summary>
    public class MonorailStationsTests
    {
        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp() => m_World = new World("monorail stations");

        [TearDown]
        public void TearDown() => m_World.Dispose();

        static MonorailType Straddle => MonorailCatalog.Type(MonorailCatalog.Straddle);

        /// <summary>A straddle line of three stations along +z, 1 km apart, laid out on flat ground; no stations made for it yet.</summary>
        Entity Line(int number = 1)
        {
            MonorailLayout layout = MonorailLayout.Plan(Straddle, new[]
            {
                new MonorailWaypoint(0f, 0f, true), new MonorailWaypoint(0f, 1000f, true), new MonorailWaypoint(0f, 2000f, true),
            }, (x, z) => 0f);
            Assert.That(layout.Ok, Is.True, layout.Problem);
            Entity e = Em.CreateEntity(typeof(MonorailLine));
            PersistentIds.Assign(Em, e);
            Em.SetComponentData(e, new MonorailLine { Number = number, Type = new FixedString32Bytes(Straddle.Id), Trains = 4 });
            DynamicBuffer<MonorailBeamPoint> beam = Em.AddBuffer<MonorailBeamPoint>(e);
            foreach (MonorailSupport s in layout.Supports) beam.Add(new MonorailBeamPoint { Position = new float3(s.X, s.Y, s.Z), Station = s.Station, Pier = s.Pier });
            return e;
        }

        [Test]
        public void ANewLinesStationsArePlatformsBesideBothBeamsThatItsCallsName()
        {
            Entity line = Line();
            Assert.That(MonorailStations.Make(Em, line, legacy: false), Is.EqualTo(3));
            List<Entity> beams = MonorailStations.BeamsOf(Em, line);
            Assert.That(beams.Count, Is.EqualTo(3));
            DynamicBuffer<LineCall> calls = Em.GetBuffer<LineCall>(line, true);
            Assert.That(calls.Length, Is.EqualTo(3));
            for (int k = 0; k < 3; k++)
            {
                LineCall c = calls[k];
                Assert.That(Em.HasComponent<Station>(c.Stop), Is.True);
                Assert.That(c.Platform, Is.Not.EqualTo(c.PlatformBack));
                foreach (Entity p in new[] { c.Platform, c.PlatformBack })
                {
                    Platform data = Em.GetComponentData<Platform>(p);
                    Assert.That(data.Kind, Is.EqualTo(PlatformKind.Monorail));
                    Assert.That(data.Legacy || data.Exempt, Is.False, "a new line's stations keep to the rules");
                    Assert.That(data.Station, Is.EqualTo(c.Stop));
                    Assert.That(data.Segment, Is.EqualTo(beams[k]));
                    Assert.That(MonorailStations.IsBuiltWithStation(Em, p), Is.True);
                    PlatformPlan plan = StationQueries.Plan(Em, p);
                    Assert.That(plan.Allowed, Is.True, plan.Reason);
                    Assert.That(data.Length, Is.GreaterThanOrEqualTo(Straddle.TrainLengthM));
                }

                // Going out (+z) the trains keep right: the platform out is on the right of the beam's way.
                Assert.That(Em.GetComponentData<Platform>(c.Platform).Side, Is.EqualTo(1));
                Assert.That(StationQueries.Extent(Em, c.Platform).Middle.z, Is.EqualTo(1000f * k).Within(0.5f));
            }

            // Made once only.
            Assert.That(MonorailStations.Make(Em, line, legacy: false), Is.EqualTo(0));
            Assert.That(MonorailStations.AdoptAll(Em), Is.EqualTo(0));
        }

        /// <summary>#1576: a monorail's station has a card of its own, so neither its platforms nor its parts open a stop's.</summary>
        [Test]
        public void AClickOnAMonorailStationIsNotTheStopCards()
        {
            Entity line = Line();
            MonorailStations.Make(Em, line, legacy: false);
            Entity station = Em.GetBuffer<LineCall>(line, true)[1].Stop;
            StationEditor.AddPart(Em, new StationPart { Kind = StationPartKind.Building, Station = station, Position = new float3(40f, 0f, 1000f), Length = 20f, Width = 20f });
            var down = new UnityEngine.Ray(new UnityEngine.Vector3(40f, 100f, 1000f), UnityEngine.Vector3.down);
            Assert.That(UI.StationCard.TryPick(Em, down, 100f, out _, out _), Is.False);
        }

        [Test]
        public void AnOldSavesLineGetsLegacyExemptPlatformsAndKeepsCallingAtThem()
        {
            Entity line = Line();
            Assert.That(Em.HasBuffer<LineCall>(line), Is.False, "as read from a save before version 5");
            Assert.That(MonorailStations.AdoptAll(Em), Is.EqualTo(3));
            foreach (LineCall c in Em.GetBuffer<LineCall>(line, true))
            {
                Platform p = Em.GetComponentData<Platform>(c.Platform);
                Assert.That(p.Legacy && p.Exempt, Is.True);
            }

            Assert.That(MonorailStations.AdoptAll(Em), Is.EqualTo(0));
        }

        [Test]
        public void APlatformAMonorailCallsAtStaysAndGoesWithTheLine()
        {
            Entity line = Line(7);
            MonorailStations.Make(Em, line, legacy: false);
            Entity platform = Em.GetBuffer<LineCall>(line, true)[1].Platform;
            Assert.That(LinePlatforms.RemovalRefusal(Em, platform), Is.Not.Null);
            Assert.That(MonorailStations.LinesAt(Em, platform), Is.EqualTo(new[] { 7 }));
            Assert.That(MonorailStations.ReshapeRefusal(Em, platform), Is.Not.Null);

            // The station tool finds the beam by its platforms (no track here).
            float3 at = StationQueries.Extent(Em, platform).Start;
            Assert.That(PlatformBuilds.FindTrack(Em, at, 5f), Is.EqualTo(Em.GetComponentData<Platform>(platform).Segment));

            MonorailStations.LineRemoved(Em, line);
            Assert.That(StationQueries.Platforms(Em), Is.Empty);
            Assert.That(StationQueries.Stations(Em), Is.Empty);
            Assert.That(MonorailStations.Beams(Em), Is.Empty);
        }
    }
}
