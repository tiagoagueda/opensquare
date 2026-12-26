using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Commands.Net;
using OpenSquare.Core;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Territory;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Roads;
using OpenSquare.UI;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>The driving-side brush and an area's sides (issue #1729): refused in a normal game, working in the scenario editor and in god mode, and undone.</summary>
    public class DrivingSideCommandsTests
    {
        World m_World;
        Cheats m_Cheats;
        bool m_Editor;
        TrafficSides m_Sides;

        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp()
        {
            m_World = new World("driving sides");
            m_Cheats = GameSetup.Current.Cheats;
            m_Editor = GameSession.IsScenarioEditor;
            m_Sides = GameSetup.Current.TrafficSides;
            GameSetup.Current.Cheats = Cheats.None;
            GameSetup.Current.TrafficSides = TrafficSides.Default;
            GameSession.IsScenarioEditor = false;
        }

        [TearDown]
        public void TearDown()
        {
            GameSetup.Current.Cheats = m_Cheats;
            GameSetup.Current.TrafficSides = m_Sides;
            GameSession.IsScenarioEditor = m_Editor;
            MapSession.Close();
            m_World.Dispose();
        }

        static TerrainMap OpenMap()
        {
            MapDefinition d = MapDefinition.Create(2048f, 2048f, 8f);
            var map = new TerrainMap(d, new FlatHeightSource(5f)) { Territory = TerritorySet.Default(d.Width, d.Length) };
            MapSession.Open(map, "driving sides");
            return map;
        }

        Entity Road(string preset, float z)
        {
            RoadNetworkEditor.BuildRoad(Em, Bezier3.Line(new float3(-60f, 0f, z), new float3(60f, 0f, z)), RoadPresets.Get(preset), TerraformContext.ScenarioEditor, out _);
            return RoadNetworkEditor.FindSegment(Em, new float3(0f, 0f, z), 5f, out _);
        }

        TrafficSide RoadSide(Entity segment) => SegmentSides.Of(Em, segment).Road;

        static TrafficSide Other(TrafficSide side) => side == TrafficSide.Left ? TrafficSide.Right : TrafficSide.Left;

        [Test]
        public void ANormalGameRefusesTheBrushTheAreasSidesAndTheirUndo()
        {
            TerrainMap map = OpenMap();
            Entity street = Road(RoadPresets.LocalStreet, 0f);
            TrafficSide before = RoadSide(street);

            var paint = new PaintDrivingSideCommand(float2.zero, 100f, DrivingSide.Reverse);
            paint.Apply(Em, 0);
            Assert.That(paint.Changed, Is.EqualTo(-1));
            Assert.That(paint.Reason, Is.EqualTo(DrivingSideUndo.NotAllowed));
            Assert.That(BuildUndo.EntryOf(paint, 0, 0, 0.0), Is.Null);
            Assert.That(RoadSide(street), Is.EqualTo(before));

            var area = new SetAreaSidesCommand(TerritorySet.Governed, DrivingSides.All(DrivingSide.Reverse));
            area.Apply(Em, 0);
            Assert.That(area.Done, Is.False);
            Assert.That(area.Reason, Is.EqualTo(DrivingSideUndo.NotAllowed));
            Assert.That(map.Territory.AnySides, Is.False);

            var edit = new SidesEdit(float3.zero, DrivingSides.All(DrivingSide.Reverse).Over(SegmentSides.OfMap), SegmentSides.OfMap);
            UndoDrivingSidesCommand undo = UndoDrivingSidesCommand.For(0, new[] { edit }, false);
            undo.Apply(Em, 1);
            Assert.That(undo.Undone, Is.EqualTo(0));
            Assert.That(undo.Reason, Is.EqualTo(DrivingSideUndo.NotAllowed));
            Assert.That(RoadSide(street), Is.EqualTo(before));
        }

        [Test]
        public void APeersCopySaysNothingOfTheEditor()
        {
            var sent = new PaintDrivingSideCommand(new float2(10f, 20f), 90f, DrivingSide.Left, inScenarioEditor: true);
            var received = (PaintDrivingSideCommand)CommandCodec.Decode(CommandCodec.Encode(sent));
            Assert.That(received.InScenarioEditor, Is.False);
            Assert.That(received.Side, Is.EqualTo(DrivingSide.Left));
            Assert.That(received.Radius, Is.EqualTo(90f));

            DrivingSides sides = DrivingSideEdits.With(default, SideNetwork.Metro, DrivingSide.Left);
            var area = (SetAreaSidesCommand)CommandCodec.Decode(CommandCodec.Encode(new SetAreaSidesCommand(3, sides, inScenarioEditor: true)));
            Assert.That(area.InScenarioEditor, Is.False);
            Assert.That(area.Area, Is.EqualTo(3));
            Assert.That(area.Sides, Is.EqualTo(sides));

            var undo = (UndoDrivingSidesCommand)CommandCodec.Decode(CommandCodec.Encode(
                UndoDrivingSidesCommand.For(7, new[] { new SidesEdit(new float3(1f, 2f, 3f), sides.Over(TrafficSides.Default), TrafficSides.Default) }, true)));
            Assert.That(undo.InScenarioEditor, Is.False);
            Assert.That(UndoDrivingSidesCommand.SidesOf(undo.Was[0]), Is.EqualTo(sides.Over(TrafficSides.Default)));
            Assert.That(UndoDrivingSidesCommand.SidesOf(undo.Became[0]), Is.EqualTo(TrafficSides.Default));
        }

        [Test]
        public void AFriendGivesThemOnlyWithGodMode()
        {
            var commands = new ISimCommand[]
            {
                new PaintDrivingSideCommand(float2.zero, 50f, DrivingSide.Left),
                new SetAreaSidesCommand(TerritorySet.Governed, default),
                UndoDrivingSidesCommand.For(0, new List<SidesEdit>(), false),
            };
            foreach (ISimCommand command in commands)
            {
                string name = command.GetType().Name;
                Assert.That(CommandPermissions.Ungoverned, Has.Member(name));
                Assert.That(CommandPermissions.ChangesRules[name], Is.EqualTo(Cheats.GodModeGovernment), name);
            }
        }

        [Test]
        public void AnAreasSidesAreSetInTheEditorAndInGodMode()
        {
            TerrainMap map = OpenMap();
            DrivingSides sides = DrivingSideEdits.With(default, SideNetwork.Road, DrivingSide.Reverse);
            var editor = new SetAreaSidesCommand(3, sides, inScenarioEditor: true);
            editor.Apply(Em, 0);
            Assert.That(editor.Done, Is.True);
            Assert.That(TerritoryLayer.SidesAt(map, new float2(1000f, 0f)).Road, Is.EqualTo(Other(TrafficSides.Default.Road)), "the neighbour in the east");
            Assert.That(TerritoryLayer.SidesAt(map, new float2(1000f, 0f)).Tram, Is.EqualTo(TrafficSides.Default.Tram), "roads only");
            Assert.That(TerritoryLayer.SidesAt(map, float2.zero), Is.EqualTo(TrafficSides.Default), "not the governed one");

            GameSetup.Current.Cheats = Cheats.GodModeGovernment;
            var god = new SetAreaSidesCommand(3, default);
            god.Apply(Em, 0);
            Assert.That(god.Done, Is.True);
            Assert.That(map.Territory.AnySides, Is.False);

            var nowhere = new SetAreaSidesCommand(200, sides);
            nowhere.Apply(Em, 0);
            Assert.That(nowhere.Done, Is.False);
            Assert.That(nowhere.Reason, Is.Not.Null);
        }

        [Test]
        public void ValuesNoneOfTheFourDoNotPass()
        {
            Assert.That(new PaintDrivingSideCommand(float2.zero, 50f, (DrivingSide)9).Validate(), Is.Not.Null);
            Assert.That(new PaintDrivingSideCommand(float2.zero, 50f, DrivingSide.Reverse).Validate(), Is.Null);
            Assert.That(new SetAreaSidesCommand(1, DrivingSideEdits.With(default, SideNetwork.Tram, (DrivingSide)4)).Validate(), Is.Not.Null);
            Assert.That(new SetAreaSidesCommand(0, default).Validate(), Is.Not.Null, "land in no municipality has no sides");
            Assert.That(new SetAreaSidesCommand(1, DrivingSides.All(DrivingSide.Left)).Validate(), Is.Null);
        }

        [Test]
        public void TheBrushTakesTheRoadsItWouldChangeAndNoFootpath()
        {
            Entity street = Road(RoadPresets.LocalStreet, 0f);
            Road(RoadPresets.LocalStreet, 400f);
            string path = RoadPresets.Ids.First(id => RoadPresets.Get(id).Class == RoadClass.Footway);
            Road(path, 40f);

            var found = new List<Entity>();
            PaintDrivingSideCommand.Find(Em, float2.zero, 100f, DrivingSide.Reverse, found, out int kept);
            Assert.That(found, Is.EquivalentTo(new[] { street }));
            Assert.That(kept, Is.EqualTo(0));
            PaintDrivingSideCommand.Find(Em, float2.zero, 100f, DrivingSide.Default, found, out _);
            Assert.That(found, Is.Empty, "it keeps the default side already");
        }

        [Test]
        public void GodModePaintsAStreetsSideAndTakesItBack()
        {
            GameSetup.Current.Cheats = Cheats.GodModeGovernment;
            Entity street = Road(RoadPresets.LocalStreet, 0f);
            TrafficSide before = RoadSide(street);
            var paint = new PaintDrivingSideCommand(float2.zero, 100f, DrivingSide.Reverse);
            paint.Apply(Em, 5);
            Assert.That(paint.Changed, Is.EqualTo(1));
            Assert.That(paint.Reason, Is.Null);
            Assert.That(RoadSide(street), Is.EqualTo(Other(before)));

            var again = new PaintDrivingSideCommand(float2.zero, 100f, DrivingSide.Reverse);
            again.Apply(Em, 6);
            Assert.That(again.Changed, Is.EqualTo(0), "the other side than the area's, not than its own");
            Assert.That(BuildUndo.EntryOf(again, 0, 6, 0.0), Is.Null);

            UndoEntry<ISimCommand> entry = BuildUndo.EntryOf(paint, 0, 5, 0.0);
            Assert.That(entry.Kind, Is.EqualTo(UndoKind.DrivingSides));
            Assert.That(entry.Count, Is.EqualTo(1));
            entry.Inverse.Apply(Em, 7);
            Assert.That(((UndoDrivingSidesCommand)entry.Inverse).Undone, Is.EqualTo(1));
            Assert.That(RoadSide(street), Is.EqualTo(before));
            Assert.That(Em.HasComponent<SegmentSides>(street), Is.False, "as a road never painted");

            entry.Inverse.Apply(Em, 8);
            Assert.That(((UndoDrivingSidesCommand)entry.Inverse).Undone, Is.EqualTo(0), "once");
        }

        [Test]
        public void TheConsoleRefusesInANormalGame()
        {
            OpenMap();
            int sent = CommandQueue.PendingCount;
            Assert.That(ConsoleCommands.Execute("drivingside left 0 0"), Is.EqualTo(DrivingSideUndo.NotAllowed));
            Assert.That(ConsoleCommands.Execute("territory sides 1 road left"), Is.EqualTo(DrivingSideUndo.NotAllowed));
            Assert.That(CommandQueue.PendingCount, Is.EqualTo(sent));
            Assert.That(ConsoleCommands.Execute("territory sides 1"), Does.Contain("road: default"), "looking is free");
        }
    }
}
