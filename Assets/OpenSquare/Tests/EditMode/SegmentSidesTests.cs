using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Territory;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The sides of the road per area and per segment (issue #1729): roads laid out for the area they are built in, cut where
    /// two areas meet, painted, split, saved and undone. The map keeps to the right; east of x = 0 lies another municipality.
    /// </summary>
    public class SegmentSidesTests
    {
        World m_World;
        GameSetup m_Setup;
        TerrainMap m_Map;
        double m_Roads, m_State, m_Ground;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
            m_Roads = GameSession.RoadSpent;
            m_State = GameSession.StateRoadSpent;
            m_Ground = GameSession.TerraformSpent;
            m_World = new World("Segment Sides Test World");
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, GameCalendar.DefaultStartMs));
            m_Map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(5f)) { Territory = TwoAreas() };
            MapSession.Open(m_Map, "Two areas");
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            m_World.Dispose();
            GameSession.RoadSpent = m_Roads;
            GameSession.StateRoadSpent = m_State;
            GameSession.TerraformSpent = m_Ground;
            GameSetup.Current = m_Setup;
        }

        static TerritorySet TwoAreas()
        {
            var set = new TerritorySet { Kind = TerritoryKind.Imported, Country = "PT", AdminLevel = 7 };
            var west = new Municipality { Number = TerritorySet.Governed, Name = "West", AdminLevel = 7 };
            west.AddRing(new[] { new BoundaryPoint(-1100, -1100), new BoundaryPoint(0, -1100), new BoundaryPoint(0, 1100), new BoundaryPoint(-1100, 1100) });
            var east = new Municipality { Number = 2, Name = "East", AdminLevel = 7 };
            east.AddRing(new[] { new BoundaryPoint(0, -1100), new BoundaryPoint(1100, -1100), new BoundaryPoint(1100, 1100), new BoundaryPoint(0, 1100) });
            set.Add(west);
            set.Add(east);
            return set;
        }

        void EastKeepsLeft() => m_Map.Territory.Find(2).Sides = DrivingSides.All(DrivingSide.Left);

        BuildRoadCommand Build(float3 a, float3 b, string preset = RoadPresets.LocalStreet)
        {
            var build = new BuildRoadCommand(Bezier3.Line(a, b), TerraformContext.Game, RoadPresets.Get(preset, GameSetup.Current.TrafficSides));
            build.Apply(Em, 0);
            Assert.That(build.SegmentsCreated, Is.GreaterThan(0), build.Reason);
            return build;
        }

        static float3 P(float x, float z = 0f) => new float3(x, 5f, z);

        Entity At(float x, float z = 0f)
        {
            Entity e = RoadNetworkEditor.FindSegment(Em, P(x, z), 5f, out _);
            Assert.That(e, Is.Not.EqualTo(Entity.Null), $"a road at {x}, {z}");
            return e;
        }

        TrafficSide RoadSide(Entity segment) => SegmentSides.Of(Em, segment).Road;

        /// <summary>The way of the leftmost driving lane, seen along the segment: backward in right-hand traffic.</summary>
        LaneDirection Leftmost(Entity segment) =>
            SegmentCrossSection.Read(Em, segment).Lanes.Find(l => l.Type == LaneType.Driving).Direction;

        int Count<T>() where T : unmanaged, IComponentData
        {
            using EntityQuery q = Em.CreateEntityQuery(typeof(T));
            return q.CalculateEntityCount();
        }

        static readonly SaveSection[] s_Sections = { new RoadSaveSection(), new SegmentSidesSaveSection(), new AreaSidesSaveSection() };

        [Test]
        public void WithNoAreaFlagsARoadOverTheBoundaryIsAsBefore()
        {
            BuildRoadCommand build = Build(P(-200f), P(200f));
            Assert.That(At(-100f), Is.EqualTo(At(100f)), "one piece");
            Assert.That(build.SegmentsCreated, Is.EqualTo(1));
            Assert.That(Count<SegmentSides>(), Is.EqualTo(0));
            List<SaveChunk> saved = WorldSaver.Capture(Em, s_Sections, new List<string>());
            Assert.That(saved.ConvertAll(c => c.Id), Is.EquivalentTo(new[] { WorldSaver.EntitiesChunk, "core.roads" }), "nothing new in the save");
        }

        [Test]
        public void ARoadIsCutWhereTheSidesChange()
        {
            EastKeepsLeft();
            BuildRoadCommand build = Build(P(-200f), P(200f));
            Entity west = At(-100f), east = At(100f);
            Assert.That(west, Is.Not.EqualTo(east));
            Assert.That(build.SegmentsCreated, Is.EqualTo(2));
            Assert.That(RoadSide(west), Is.EqualTo(TrafficSide.Right));
            Assert.That(RoadSide(east), Is.EqualTo(TrafficSide.Left));
            Assert.That(Leftmost(west), Is.EqualTo(LaneDirection.Backward));
            Assert.That(Leftmost(east), Is.EqualTo(LaneDirection.Forward));
            RoadSegment a = Em.GetComponentData<RoadSegment>(west), b = Em.GetComponentData<RoadSegment>(east);
            Assert.That(a.End, Is.EqualTo(b.Start), "joined at the change-over");
            Assert.That(Em.GetComponentData<RoadNode>(a.End).Position.x, Is.EqualTo(0f).Within(TerritorySet.CellFactor * 8f), "at the boundary, to its cell");
        }

        [Test]
        public void AFootpathGoesOn()
        {
            EastKeepsLeft();
            Build(P(-200f), P(200f), RoadPresets.Footpath);
            Assert.That(At(-100f), Is.EqualTo(At(100f)));
        }

        [Test]
        public void UndoOfARoadOverTheBoundaryGivesAllBack()
        {
            EastKeepsLeft();
            BuildRoadCommand build = Build(P(-200f), P(200f));
            Assert.That(build.UndoSplits, Is.Empty, "the change-over is its own joint");
            using EntityQuery q = Em.CreateEntityQuery(typeof(SimClock));
            UndoBuildCommand undo = UndoBuildCommand.ForRoads(UndoKind.Road, q.GetSingleton<SimClock>().CalendarMs, 100, build.UndoPoints, build.UndoSplits);
            undo.Apply(Em, 101);
            Assert.That(undo.Undone, Is.EqualTo(build.SegmentsCreated), undo.Reason);
            Assert.That(undo.RefundCents, Is.EqualTo(build.CostCents), "the full price");
            Assert.That(Count<RoadSegment>(), Is.EqualTo(0));
        }

        [Test]
        public void SetSidesMirrorsAStreetAndGivesItBack()
        {
            Build(P(-300f), P(-100f));
            Entity street = At(-200f);
            CrossSection before = SegmentCrossSection.Read(Em, street);

            Assert.That(RoadNetworkEditor.SetSides(Em, new[] { street }, DrivingSide.Right), Is.EqualTo(0), "already");
            Assert.That(RoadNetworkEditor.SetSides(Em, new[] { street, street }, DrivingSide.Reverse), Is.EqualTo(1));
            Assert.That(SegmentSides.Of(Em, street).Tram, Is.EqualTo(TrafficSide.Left), "its trams go with it");
            Assert.That(SegmentSides.Of(Em, street).HeavyRail, Is.EqualTo(SegmentSides.OfMap.HeavyRail));
            Assert.That(Leftmost(street), Is.EqualTo(LaneDirection.Forward));

            // Reverse is the other side than the area's, not than the road's: a second stroke changes nothing.
            Assert.That(RoadNetworkEditor.SetSides(Em, new[] { street }, DrivingSide.Reverse), Is.EqualTo(0));

            Assert.That(RoadNetworkEditor.SetSides(Em, new[] { street }, SegmentSides.OfMap), Is.EqualTo(1));
            Assert.That(Em.HasComponent<SegmentSides>(street), Is.False, "the map's again");
            CrossSection after = SegmentCrossSection.Read(Em, street);
            Assert.That(after.Lanes, Is.EqualTo(before.Lanes));

            // Exactly the sides asked for, trams on another side than the road (as an undo may).
            TrafficSides apart = SegmentSides.OfMap;
            apart.Tram = TrafficSide.Left;
            uint version = RoadNetworkEditor.GetVersion(Em);
            Assert.That(RoadNetworkEditor.SetSides(Em, new[] { street }, apart), Is.EqualTo(1));
            Assert.That(SegmentSides.Of(Em, street), Is.EqualTo(apart));
            Assert.That(Leftmost(street), Is.EqualTo(LaneDirection.Backward), "laid out as its road");
            Assert.That(RoadNetworkEditor.GetVersion(Em), Is.Not.EqualTo(version), "drawn again");
        }

        [Test]
        public void TheDefaultAndItsReverseGoByTheAreaTheRoadIsIn()
        {
            Build(P(-300f), P(-100f));
            Build(P(100f), P(300f));
            Entity west = At(-200f), east = At(200f);
            EastKeepsLeft();
            Assert.That(RoadSide(east), Is.EqualTo(TrafficSide.Right), "what stands stays");

            var both = new[] { west, east };
            Assert.That(RoadNetworkEditor.SetSides(Em, both, DrivingSide.Default), Is.EqualTo(1));
            Assert.That(RoadSide(west), Is.EqualTo(TrafficSide.Right));
            Assert.That(RoadSide(east), Is.EqualTo(TrafficSide.Left), "its area's, not the map's");

            Assert.That(RoadNetworkEditor.SetSides(Em, both, DrivingSide.Reverse), Is.EqualTo(2));
            Assert.That(RoadSide(west), Is.EqualTo(TrafficSide.Left));
            Assert.That(RoadSide(east), Is.EqualTo(TrafficSide.Right));
        }

        [Test]
        public void ALaneControlStaysOnItsLane()
        {
            Build(P(-300f), P(-100f));
            Entity street = At(-200f);
            int strip = SegmentCrossSection.Read(Em, street).Lanes.FindIndex(l => l.Type == LaneType.Driving && l.Direction == LaneDirection.Forward);
            LaneControlEditor.Write(Em, street, new List<LaneControlEntry> { new LaneControlEntry { Strip = (byte)strip, Applied = LaneDirection.Forward } });
            RoadNetworkEditor.SetSides(Em, new[] { street }, DrivingSide.Left);
            CrossSection section = SegmentCrossSection.Read(Em, street);
            int now = Em.GetBuffer<LaneControlEntry>(street)[0].Strip;
            Assert.That(now, Is.EqualTo(section.Lanes.Count - 1 - strip));
            Assert.That(section.Lanes[now].Direction, Is.EqualTo(LaneDirection.Forward));
        }

        [Test]
        public void BothHalvesOfASplitKeepTheSide()
        {
            Build(P(-400f), P(-100f));
            RoadNetworkEditor.SetSides(Em, new[] { At(-250f) }, DrivingSide.Left);
            Build(P(-250f, -100f), P(-250f, 100f));
            Entity one = At(-350f), other = At(-150f);
            Assert.That(one, Is.Not.EqualTo(other));
            Assert.That(RoadSide(one), Is.EqualTo(TrafficSide.Left));
            Assert.That(RoadSide(other), Is.EqualTo(TrafficSide.Left));
            Assert.That(Leftmost(other), Is.EqualTo(LaneDirection.Forward));
            Assert.That(RoadSide(At(-250f, 50f)), Is.EqualTo(TrafficSide.Right), "the road across keeps its area's");
        }

        [Test]
        public void ARoadLaidAgainKeepsItsSidesAndOneOnOneSideIsNotCut()
        {
            EastKeepsLeft();
            TrafficSides left = DrivingSides.All(DrivingSide.Left).Over(SegmentSides.OfMap);
            CrossSection drawn = RoadPresets.Get(RoadPresets.LocalStreet, left);
            RoadNetworkEditor.WithSides(left, () => RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(P(-300f), P(-100f)), drawn, TerraformContext.ScenarioEditor, out _));
            Assert.That(RoadSide(At(-200f)), Is.EqualTo(TrafficSide.Left), "though its area keeps right");
            Assert.That(Leftmost(At(-200f)), Is.EqualTo(LaneDirection.Forward), "laid out as given");

            RoadNetworkEditor.OnOneSide(() => RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(P(-100f, 200f), P(300f, 200f)),
                RoadPresets.Get(RoadPresets.LocalStreet), TerraformContext.ScenarioEditor, out _));
            Assert.That(At(-50f, 200f), Is.EqualTo(At(250f, 200f)));
            Assert.That(RoadSide(At(250f, 200f)), Is.EqualTo(TrafficSide.Left), "where most of it lies");
        }

        [Test]
        public void SidesOfSegmentsAndAreasAreSavedAndLoaded()
        {
            EastKeepsLeft();
            Build(P(-200f), P(200f));
            List<SaveChunk> saved = WorldSaver.Capture(Em, s_Sections, new List<string>());
            Assert.That(saved.ConvertAll(c => c.Id), Is.SupersetOf(new[] { "core.segment-sides", "core.area-sides" }));

            m_Map.Territory.Find(2).Sides = default;
            using var other = new World("Segment Sides Load World");
            var warnings = new List<string>();
            WorldSaver.Restore(other.EntityManager, saved, s_Sections, warnings);
            Assert.That(warnings, Is.Empty);
            Assert.That(m_Map.Territory.Find(2).Sides, Is.EqualTo(DrivingSides.All(DrivingSide.Left)));
            Entity east = RoadNetworkEditor.FindSegment(other.EntityManager, P(100f), 5f, out _);
            Entity west = RoadNetworkEditor.FindSegment(other.EntityManager, P(-100f), 5f, out _);
            Assert.That(SegmentSides.Of(other.EntityManager, east).Road, Is.EqualTo(TrafficSide.Left));
            Assert.That(SegmentSides.Of(other.EntityManager, west).Road, Is.EqualTo(TrafficSide.Right));

            // A game from before either: the map's own flags, not those of the game played before it.
            saved.RemoveAll(c => c.Id == "core.segment-sides" || c.Id == "core.area-sides");
            using var older = new World("Older Load World");
            WorldSaver.Restore(older.EntityManager, saved, s_Sections, warnings);
            Assert.That(m_Map.Territory.AnySides, Is.False);
        }

        [Test]
        public void EverySideFitsItsBitInTheSave()
        {
            for (int bits = 0; bits < 32; bits++)
            {
                Assert.That(SegmentSidesSaveSection.Pack(SegmentSidesSaveSection.Unpack((byte)bits)), Is.EqualTo(bits));
            }
        }

        [Test]
        public void AreaFlagsAreStoredWithTheMap()
        {
            string folder = Path.Combine(Path.GetTempPath(), "os-sides-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                MapDefinition d = MapDefinition.Create(2048f, 2048f, 8f);
                MapStorage.WriteProcedural(folder, "Sides", d, ProceduralSettings.Default(3));
                TerritorySet set = TwoAreas();
                set.Find(2).Sides = new DrivingSides { Road = DrivingSide.Left, Metro = DrivingSide.Reverse };
                MapStorage.WriteTerritory(folder, d, set);
                TerritorySet read = MapStorage.Load(folder, out _).Territory;
                Assert.That(read.Find(2).Sides, Is.EqualTo(set.Find(2).Sides));
                Assert.That(read.Find(2).MapSides, Is.EqualTo(set.Find(2).Sides));
                Assert.That(read.Find(1).Sides.IsDefault, Is.True);
                Assert.That(read.SidesChanged, Is.False);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
