using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Utility lines chosen one by one for a tunnel, and laid in or taken out of one that stands (#1745), which is works
    /// that close it, on a real (in-memory) map.
    /// </summary>
    public class TunnelLineCommandTests
    {
        /// <summary>Flat ground with a hill 40 m high in the middle.</summary>
        sealed class Hill : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 p = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = 20f + 40f * math.exp(-math.lengthsq(p) / (120f * 120f));
                }
            }

            public void Dispose()
            {
            }
        }

        World m_World;
        EntityManager Em => m_World.EntityManager;

        static readonly Bezier3 ThroughTheHill = Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0));
        static readonly long Start = GameCalendar.ToMilliseconds(2027, 3, 10, 0);

        /// <summary>Gives the city a calendar, so that works take their days.</summary>
        Entity Clock()
        {
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Start));
            return clock;
        }

        /// <summary>Moves the calendar on to a time and lets the road works that are over end.</summary>
        void PassTo(Entity clock, long ms)
        {
            SimClock c = Em.GetComponentData<SimClock>(clock);
            c.CalendarMs = ms;
            Em.SetComponentData(clock, c);
            RoadWorksSystem.Run(Em, ms);
        }

        /// <summary>Metres of the whole tunnel, and the most days of works any of its segments still has.</summary>
        float Length(TunnelOperationsSystem.Tunnel tunnel)
        {
            float length = 0f;
            foreach (Entity e in (tunnel.Whole ?? tunnel).Segments) length += Em.GetComponentData<RoadSegment>(e).Length;
            return length;
        }

        int DaysLeft(TunnelOperationsSystem.Tunnel tunnel, long now)
        {
            int left = 0;
            foreach (Entity e in (tunnel.Whole ?? tunnel).Segments)
            {
                if (Em.HasComponent<RoadWorks>(e)) left = math.max(left, Em.GetComponentData<RoadWorks>(e).DaysLeft(now));
            }

            return left;
        }

        [SetUp]
        public void SetUp()
        {
            m_World = new World("Tunnel Lines Test World");
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Hill()), "Hill");
        }

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            GroundModel.Current = null;
            RoadEngineering.Reset();
            m_World.Dispose();
        }

        /// <summary>Builds the default street through the hill, finished at once, and returns the middle of its tunnel.</summary>
        float3 BuildTunnel(CrossSection section, out TunnelOperationsSystem.Tunnel tunnel)
        {
            RoadNetworkEditor.BuildRoad(Em, ThroughTheHill, section, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor, out _, out _);
            using EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment), typeof(RoadTunnel));
            using NativeArray<Entity> segments = q.ToEntityArray(Allocator.Temp);
            Assert.That(segments.Length, Is.GreaterThan(0), "a tunnel was built");
            float3 at = Em.GetComponentData<RoadSegment>(segments[0]).Curve.Position(0.5f);
            tunnel = TunnelOperationsSystem.FindTunnel(Em, at, 12f);
            Assert.That(tunnel, Is.Not.Null);
            return at;
        }

        bool Everywhere(TunnelOperationsSystem.Tunnel tunnel, BoreLine line)
        {
            foreach (Entity e in (tunnel.Whole ?? tunnel).Segments)
            {
                if (!BoreLines.Of(SegmentCrossSection.Read(Em, e)).Has(line)) return false;
            }

            return true;
        }

        [Test]
        public void ALineIsLaidThroughAStandingTunnelAndTakenOutAgain()
        {
            float3 at = BuildTunnel(RoadPresets.Get(RoadPresets.Default), out TunnelOperationsSystem.Tunnel tunnel);
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel), Is.EqualTo(BoreLineSet.None), "a bare street carries nothing");

            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Fibre, true, TunnelRules.Current, out long cents, out int days), Is.Null);
            Assert.That(cents, Is.GreaterThan(0));
            Assert.That(days, Is.GreaterThan(0), "the days the card shows");
            var lay = new SetTunnelLineCommand(at, BoreLine.Fibre, true);
            lay.Apply(Em, 1);
            Assert.That(lay.Applied, Is.True, lay.Refusal);
            Assert.That(lay.CostCents, Is.EqualTo(cents), "the price the card showed");
            // This city has no calendar, so works take no time: laid at once, and nothing closes.
            Assert.That(Everywhere(tunnel, BoreLine.Fibre), Is.True, "from end to end");
            Assert.That(TunnelOperationsSystem.LinesBeingLaid(Em, tunnel), Is.EqualTo(BoreLineSet.None));
            Assert.That(DaysLeft(tunnel, Start), Is.EqualTo(0));
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel), Is.EqualTo(BoreLineSet.Fibre));

            var again = new SetTunnelLineCommand(at, BoreLine.Fibre, true);
            again.Apply(Em, 2);
            Assert.That(again.Applied, Is.False);
            Assert.That(again.Refusal, Is.Not.Null);

            // A second voltage lies beside the first: neither replaces the other.
            new SetTunnelLineCommand(at, BoreLine.LowVoltage, true).Apply(Em, 3);
            new SetTunnelLineCommand(at, BoreLine.MediumVoltage, true).Apply(Em, 4);
            Assert.That(Everywhere(tunnel, BoreLine.LowVoltage) && Everywhere(tunnel, BoreLine.MediumVoltage), Is.True);

            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Fibre, false, TunnelRules.Current, out long removal, out _), Is.Null);
            Assert.That(removal, Is.GreaterThan(0).And.LessThan(cents), "taking it out costs less than laying it");
            var take = new SetTunnelLineCommand(at, BoreLine.Fibre, false);
            take.Apply(Em, 5);
            Assert.That(take.Applied, Is.True, take.Refusal);
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel).Has(BoreLine.Fibre), Is.False);
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel).Has(BoreLine.MediumVoltage), Is.True, "the others stay");
        }

        [Test]
        public void LayingALineInAStandingTunnelIsWorksThatCloseItAndTheLineCarriesNothingUntilTheyEnd()
        {
            float3 at = BuildTunnel(RoadPresets.Get(RoadPresets.Default), out TunnelOperationsSystem.Tunnel tunnel);
            Entity clock = Clock();
            TunnelRules rules = TunnelRules.Current;
            float length = Length(tunnel);

            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Fibre, true, rules, out long cents, out int days), Is.Null);
            Assert.That(days, Is.EqualTo(BoreLines.ChangeDays(BoreLine.Fibre, true, length, rules.Lines)), "by the tunnel's length");
            Assert.That(days, Is.GreaterThanOrEqualTo(1));
            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Water, true, rules, out _, out int pipeDays), Is.Null);
            Assert.That(pipeDays, Is.GreaterThanOrEqualTo(days), "a pipe is laid no faster than a cable is pulled");

            var lay = new SetTunnelLineCommand(at, BoreLine.Fibre, true);
            lay.Apply(Em, 1);
            Assert.That(lay.Applied, Is.True, lay.Refusal);
            Assert.That(lay.CostCents, Is.EqualTo(cents));
            Assert.That(lay.Days, Is.EqualTo(days), "the days the card showed");
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel).Has(BoreLine.Fibre), Is.False, "it carries nothing until the works end");
            Assert.That(TunnelOperationsSystem.LinesBeingLaid(Em, tunnel), Is.EqualTo(BoreLineSet.Fibre));

            // The whole tunnel is closed, as for its sidewalks' works.
            Dictionary<Entity, bool[]> closed = RoadWorksSystem.Closures(Em);
            foreach (Entity e in (tunnel.Whole ?? tunnel).Segments)
            {
                Assert.That(Em.HasComponent<RoadWorks>(e), Is.True);
                RoadWorks works = Em.GetComponentData<RoadWorks>(e);
                Assert.That(works.Kind, Is.EqualTo(RoadWorksKind.TunnelMaintenance));
                Assert.That(works.Days, Is.EqualTo(days));
                Assert.That(closed.ContainsKey(e), Is.True, "closed to traffic");
            }

            // Not twice, and not out again before it is in.
            var again = new SetTunnelLineCommand(at, BoreLine.Fibre, true);
            again.Apply(Em, 2);
            Assert.That(again.Applied, Is.False);
            Assert.That(again.Refusal, Does.Contain("being laid"));
            var tooSoon = new SetTunnelLineCommand(at, BoreLine.Fibre, false);
            tooSoon.Apply(Em, 3);
            Assert.That(tooSoon.Applied, Is.False);
            Assert.That(tooSoon.Refusal, Does.Contain("still being laid"));

            // A second line follows the first in the same closure: its days are added.
            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.MediumVoltage, true, rules, out _, out int more), Is.Null);
            var second = new SetTunnelLineCommand(at, BoreLine.MediumVoltage, true);
            second.Apply(Em, 4);
            Assert.That(second.Applied, Is.True, second.Refusal);
            Assert.That(DaysLeft(tunnel, Start), Is.EqualTo(days + more));
            Assert.That(TunnelOperationsSystem.LinesBeingLaid(Em, tunnel), Is.EqualTo(BoreLineSet.Fibre | BoreLineSet.MediumVoltage));

            // When the first alone would have been done the tunnel is still closed, and nothing is laid.
            PassTo(clock, Start + days * GameCalendar.MsPerDay);
            Assert.That(TunnelOperationsSystem.FinishLines(Em, Start + days * GameCalendar.MsPerDay), Is.EqualTo(0));
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel), Is.EqualTo(BoreLineSet.None));
            Assert.That(TunnelOperationsSystem.LineDaysLeft(Em, tunnel, BoreLine.Fibre, Start + days * GameCalendar.MsPerDay), Is.EqualTo(more), "the card's days left");
            Assert.That(DaysLeft(tunnel, Start + days * GameCalendar.MsPerDay), Is.EqualTo(more));

            // The works end: the tunnel opens and both lines run from end to end.
            PassTo(clock, Start + (days + more) * GameCalendar.MsPerDay);
            Assert.That(DaysLeft(tunnel, Start + (days + more) * GameCalendar.MsPerDay), Is.EqualTo(0));
            long end = Start + (days + more) * GameCalendar.MsPerDay;
            Assert.That(TunnelOperationsSystem.FinishLines(Em, end), Is.GreaterThan(0));
            Assert.That(Everywhere(tunnel, BoreLine.Fibre) && Everywhere(tunnel, BoreLine.MediumVoltage), Is.True);
            Assert.That(TunnelOperationsSystem.LinesBeingLaid(Em, tunnel), Is.EqualTo(BoreLineSet.None));
            Assert.That(TunnelOperationsSystem.FinishLines(Em, end), Is.EqualTo(0), "once");
        }

        [Test]
        public void TakingALineOutStopsItAtOnceAndClosesTheTunnelForFewerDays()
        {
            float3 at = BuildTunnel(RoadPresets.Get(RoadPresets.Default), out TunnelOperationsSystem.Tunnel tunnel);
            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, BoreLine.Water, true, 0, TerraformContext.ScenarioEditor), Is.True, "built with it");
            Entity clock = Clock();
            TunnelRules rules = TunnelRules.Current;
            int laying = BoreLines.ChangeDays(BoreLine.Water, true, Length(tunnel), rules.Lines);
            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Water, false, rules, out long cents, out int days), Is.Null);
            Assert.That(cents, Is.GreaterThan(0));
            Assert.That(days, Is.InRange(1, laying), "about a third of laying it, a day at least");

            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, BoreLine.Water, false, days, TerraformContext.Game), Is.True);
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel).Has(BoreLine.Water), Is.False, "it stops carrying at once");
            Assert.That(DaysLeft(tunnel, Start), Is.EqualTo(days), "and the tunnel is closed while it is pulled out");
            PassTo(clock, Start + days * GameCalendar.MsPerDay);
            Assert.That(DaysLeft(tunnel, Start + days * GameCalendar.MsPerDay), Is.EqualTo(0));
            Assert.That(TunnelOperationsSystem.FinishLines(Em, Start + days * GameCalendar.MsPerDay), Is.EqualTo(0), "nothing was being laid");
        }

        /// <summary>Gives every segment of the tunnel a service bore, as if it had been built with one, and finds the tunnel again.</summary>
        TunnelOperationsSystem.Tunnel WithServiceBore(float3 at)
        {
            using (EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment), typeof(RoadTunnel)))
            using (NativeArray<Entity> segments = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in segments)
                {
                    RoadTunnel how = Em.GetComponentData<RoadTunnel>(e);
                    how.Form = TunnelForm.ServiceBore;
                    Em.SetComponentData(e, how);
                }
            }

            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.FindTunnel(Em, at, 12f);
            Assert.That(BoreLines.Room(TunnelOperationsSystem.LineSite(Em, tunnel), TunnelRules.Current.Lines).Apart, Is.True, "it has a space apart from the traffic");
            return tunnel;
        }

        [Test]
        public void ALineInTheServiceBoreIsLaidWithoutClosingTheTunnel()
        {
            float3 at = BuildTunnel(RoadPresets.Get(RoadPresets.Default), out _);
            TunnelOperationsSystem.Tunnel tunnel = WithServiceBore(at);
            Clock();
            TunnelRules rules = TunnelRules.Current;

            // A gas main may not lie beside the traffic: it goes in the service bore, and its works are there.
            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Gas, true, rules, out long cents, out int days, out BoreLineWorks works), Is.Null);
            Assert.That(works, Is.EqualTo(BoreLineWorks.Apart));
            Assert.That(days, Is.GreaterThanOrEqualTo(1), "it still takes its days");
            Assert.That(cents, Is.GreaterThan(0));
            var lay = new SetTunnelLineCommand(at, BoreLine.Gas, true);
            lay.Apply(Em, 1);
            Assert.That(lay.Applied, Is.True, lay.Refusal);
            Assert.That(lay.Works, Is.EqualTo(BoreLineWorks.Apart));
            Assert.That(lay.Days, Is.EqualTo(days));
            foreach (Entity e in (tunnel.Whole ?? tunnel).Segments) Assert.That(Em.HasComponent<RoadWorks>(e), Is.False, "nothing closes");
            Assert.That(RoadWorksSystem.Closures(Em), Is.Empty);
            Assert.That(TunnelOperationsSystem.LinesBeingLaid(Em, tunnel), Is.EqualTo(BoreLineSet.Gas));
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel).Has(BoreLine.Gas), Is.False, "it carries nothing until its days are over");
            Assert.That(TunnelOperationsSystem.LineDaysLeft(Em, tunnel, BoreLine.Gas, Start), Is.EqualTo(days));

            // Not out again before it is in, as beside the traffic.
            var tooSoon = new SetTunnelLineCommand(at, BoreLine.Gas, false);
            tooSoon.Apply(Em, 2);
            Assert.That(tooSoon.Applied, Is.False);

            // The grid's cable follows it in the service bore: its days are added there, and still nothing closes.
            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Transmission, true, rules, out _, out int more, out BoreLineWorks second), Is.Null);
            Assert.That(second, Is.EqualTo(BoreLineWorks.Apart));
            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, BoreLine.Transmission, true, more, TerraformContext.Game), Is.True);
            Assert.That(TunnelOperationsSystem.LineDaysLeft(Em, tunnel, BoreLine.Transmission, Start), Is.EqualTo(days + more));
            Assert.That(RoadWorksSystem.Closures(Em), Is.Empty);

            // A line beside the traffic is other works: they close the tunnel, and the service bore's neither wait for them nor lengthen them.
            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Water, true, rules, out _, out int water, out BoreLineWorks beside), Is.Null);
            Assert.That(beside, Is.Not.EqualTo(BoreLineWorks.Apart));
            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, BoreLine.Water, true, water, TerraformContext.Game), Is.True);
            Assert.That(DaysLeft(tunnel, Start), Is.EqualTo(water), "only its own days");
            Assert.That(TunnelOperationsSystem.LineDaysLeft(Em, tunnel, BoreLine.Transmission, Start), Is.EqualTo(days + more), "as before");

            // A day short of the service bore's works nothing is laid there; when they end both lines run, whatever the closure does.
            long end = Start + (days + more) * GameCalendar.MsPerDay;
            TunnelOperationsSystem.FinishLines(Em, end - GameCalendar.MsPerDay);
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel) & (BoreLineSet.Gas | BoreLineSet.Transmission), Is.EqualTo(BoreLineSet.None));
            Assert.That(TunnelOperationsSystem.FinishLines(Em, end), Is.GreaterThan(0));
            Assert.That(Everywhere(tunnel, BoreLine.Gas) && Everywhere(tunnel, BoreLine.Transmission), Is.True);
            Assert.That(Everywhere(tunnel, BoreLine.Water), Is.False, "the water main waits for its own works");
            Assert.That(TunnelOperationsSystem.LinesBeingLaid(Em, tunnel), Is.EqualTo(BoreLineSet.Water));

            // Taking the gas main out of the service bore stops it at once, takes its days there and closes nothing more.
            int closedFor = DaysLeft(tunnel, end);
            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Gas, false, rules, out _, out int removal, out BoreLineWorks takingOut), Is.Null);
            Assert.That(takingOut, Is.EqualTo(BoreLineWorks.Apart));
            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, BoreLine.Gas, false, removal, TerraformContext.Game), Is.True);
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel).Has(BoreLine.Gas), Is.False);
            Assert.That(DaysLeft(tunnel, end), Is.EqualTo(closedFor));
        }

        bool Closed(TunnelOperationsSystem.Tunnel tunnel)
        {
            Dictionary<Entity, bool[]> closed = RoadWorksSystem.Closures(Em);
            foreach (Entity e in (tunnel.Whole ?? tunnel).Segments)
            {
                if (closed.ContainsKey(e)) return true;
            }

            return false;
        }

        [Test]
        public void InATunnelWithAServiceBoreALineBesideTheTrafficIsLaidAtNightAndTheTunnelIsOpenByDay()
        {
            float3 at = BuildTunnel(RoadPresets.Get(RoadPresets.Default), out TunnelOperationsSystem.Tunnel plain);
            TunnelRules rules = TunnelRules.Current;
            float length = Length(plain);
            Assert.That(TunnelOperationsSystem.PriceLine(Em, plain, BoreLine.Fibre, true, rules, out _, out int byDay, out BoreLineWorks asBuilt), Is.Null);
            Assert.That(asBuilt, Is.EqualTo(BoreLineWorks.Closed), "one bore and no service bore: closed for the days");

            TunnelOperationsSystem.Tunnel tunnel = WithServiceBore(at);
            Entity clock = Clock(); // midnight
            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Fibre, true, rules, out long cents, out int days, out BoreLineWorks works), Is.Null);
            Assert.That(works, Is.EqualTo(BoreLineWorks.Night));
            Assert.That(days, Is.EqualTo(BoreLines.ChangeDays(BoreLine.Fibre, true, length, rules.Lines, BoreLineWorks.Night)));
            Assert.That(days, Is.GreaterThanOrEqualTo(byDay), "night works take longer");

            var lay = new SetTunnelLineCommand(at, BoreLine.Fibre, true);
            lay.Apply(Em, 1);
            Assert.That(lay.Applied, Is.True, lay.Refusal);
            Assert.That(lay.Works, Is.EqualTo(BoreLineWorks.Night));
            Assert.That(lay.Days, Is.EqualTo(days));
            Assert.That(lay.CostCents, Is.EqualTo(cents));
            foreach (Entity e in (tunnel.Whole ?? tunnel).Segments)
            {
                RoadWorks under = Em.GetComponentData<RoadWorks>(e);
                Assert.That(under.Night, Is.True);
                Assert.That(under.NightFrom, Is.EqualTo(rules.Lines.NightWorksFromMinute));
                Assert.That(under.NightTo, Is.EqualTo(rules.Lines.NightWorksToMinute));
                Assert.That(under.Days, Is.EqualTo(days));
                Assert.That(under.Open, Is.False, "it is midnight");
            }

            Assert.That(Closed(tunnel), Is.True, "closed at night");
            Assert.That(TunnelOperationsSystem.LinesBeingLaid(Em, tunnel), Is.EqualTo(BoreLineSet.Fibre));

            // Six in the morning: open to traffic, the works still under way and the line carrying nothing.
            long day = GameCalendar.MsPerDay, hour = GameCalendar.MsPerHour;
            PassTo(clock, Start + 6 * hour);
            Assert.That(Closed(tunnel), Is.False, "open by day");
            Assert.That(DaysLeft(tunnel, Start + 6 * hour), Is.EqualTo(days));
            Assert.That(TunnelOperationsSystem.FinishLines(Em, Start + 6 * hour), Is.EqualTo(0));
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel).Has(BoreLine.Fibre), Is.False);
            PassTo(clock, Start + 21 * hour);
            Assert.That(Closed(tunnel), Is.False);
            // Ten at night: closed again.
            PassTo(clock, Start + 22 * hour);
            Assert.That(Closed(tunnel), Is.True);

            // A second line ordered by day follows in the same night works, and the tunnel stays open until the night.
            PassTo(clock, Start + day + 12 * hour);
            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.MediumVoltage, true, rules, out _, out int more, out BoreLineWorks second), Is.Null);
            Assert.That(second, Is.EqualTo(BoreLineWorks.Night));
            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, BoreLine.MediumVoltage, true, more, TerraformContext.Game), Is.True);
            Assert.That(Closed(tunnel), Is.False, "still by day");
            int left = DaysLeft(tunnel, Start + day + 12 * hour);
            Assert.That(left, Is.InRange(days - 1 + more, days + more), "the whole days left, and its own");

            // The works end: both lines run, and nothing closes any more.
            long end = Start + (days + more + 1) * day;
            PassTo(clock, end);
            Assert.That(DaysLeft(tunnel, end), Is.EqualTo(0));
            Assert.That(TunnelOperationsSystem.FinishLines(Em, end), Is.GreaterThan(0));
            Assert.That(Everywhere(tunnel, BoreLine.Fibre) && Everywhere(tunnel, BoreLine.MediumVoltage), Is.True);
            Assert.That(Closed(tunnel), Is.False);
        }

        [Test]
        public void WhereADayLastsAFewMinutesNightWorksCloseNothing()
        {
            float3 at = BuildTunnel(RoadPresets.Get(RoadPresets.Default), out _);
            TunnelOperationsSystem.Tunnel tunnel = WithServiceBore(at);
            Entity clock = Em.CreateEntity(typeof(SimClock));
            Em.SetComponentData(clock, SimClock.Create(7, Start, CalendarPace.MonthPerHour)); // midnight, a day in two minutes
            Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Fibre, true, TunnelRules.Current, out _, out int days, out BoreLineWorks works), Is.Null);
            Assert.That(works, Is.EqualTo(BoreLineWorks.Night));
            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, BoreLine.Fibre, true, days, TerraformContext.Game), Is.True);
            Assert.That(DaysLeft(tunnel, Start), Is.EqualTo(days), "the works take their days");
            Assert.That(Closed(tunnel), Is.False, "the streets have no night at this pace");
            RoadWorksSystem.Run(Em, Start + 23 * GameCalendar.MsPerHour, RoadWorksSystem.Nights(Em));
            Assert.That(Closed(tunnel), Is.False);
        }

        [Test]
        public void TheDaysOfLineWorksFollowTheConstructionSpeedAndTheCheatLaysAtOnce()
        {
            GameSetup before = GameSetup.Current;
            try
            {
                GameSetup.Current = new GameSetup();
                float3 at = BuildTunnel(RoadPresets.Get(RoadPresets.Default), out TunnelOperationsSystem.Tunnel tunnel);
                Clock();
                TunnelRules rules = TunnelRules.Current;
                int realistic = BoreLines.ChangeDays(BoreLine.Water, true, Length(tunnel), rules.Lines);
                Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Water, true, rules, out long cents, out int days), Is.Null);
                Assert.That(days, Is.EqualTo(realistic), "at realistic construction speed");

                // Faster building: fewer days, the same price; the command and the closure take the days shown.
                GameSetup.Current.ConstructionSpeed = ConstructionSpeed.Brisk;
                Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Water, true, rules, out long briskCents, out int brisk), Is.Null);
                Assert.That(briskCents, Is.EqualTo(cents), "the price does not follow it");
                Assert.That(brisk, Is.EqualTo(ConstructionSpeeds.Days(realistic, ConstructionSpeed.Brisk)));
                Assert.That(brisk, Is.LessThanOrEqualTo(realistic));
                Assert.That(SetTunnelLineCommand.Check(Em, tunnel, BoreLine.Water, true, false, false, out _, out int shown), Is.Null);
                Assert.That(shown, Is.EqualTo(brisk), "the card and the console show the same days");
                var lay = new SetTunnelLineCommand(at, BoreLine.Water, true);
                lay.Apply(Em, 1);
                Assert.That(lay.Applied, Is.True, lay.Refusal);
                Assert.That(lay.Days, Is.EqualTo(brisk));
                Assert.That(DaysLeft(tunnel, Start), Is.EqualTo(brisk));
                Assert.That(TunnelOperationsSystem.LinesBeingLaid(Em, tunnel), Is.EqualTo(BoreLineSet.Water));

                // The instant-construction cheat: no days, the line runs at once and nothing more closes.
                GameSetup.Current.Cheats = Cheats.InstantConstruction;
                Assert.That(TunnelOperationsSystem.PriceLine(Em, tunnel, BoreLine.Fibre, true, rules, out _, out int none), Is.Null);
                Assert.That(none, Is.EqualTo(0));
                var atOnce = new SetTunnelLineCommand(at, BoreLine.Fibre, true);
                atOnce.Apply(Em, 2);
                Assert.That(atOnce.Applied, Is.True, atOnce.Refusal);
                Assert.That(atOnce.Days, Is.EqualTo(0));
                Assert.That(Everywhere(tunnel, BoreLine.Fibre), Is.True);
                Assert.That(TunnelOperationsSystem.LinesBeingLaid(Em, tunnel), Is.EqualTo(BoreLineSet.Water), "only the first is still works");
            }
            finally
            {
                GameSetup.Current = before;
            }
        }

        [Test]
        public void LinesBeingLaidAreSavedWithTheTunnel()
        {
            BuildTunnel(RoadPresets.Get(RoadPresets.Default), out TunnelOperationsSystem.Tunnel tunnel);
            Clock();
            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, BoreLine.Fibre, true, 4, TerraformContext.Game), Is.True);
            Assert.That(TunnelOperationsSystem.SetLine(Em, tunnel, BoreLine.Water, true, 9, TerraformContext.Game), Is.True);
            // And one in a service bore, with the time its works there end.
            foreach (Entity e in (tunnel.Whole ?? tunnel).Segments)
            {
                RoadTunnel how = Em.GetComponentData<RoadTunnel>(e);
                how.LinesPending |= BoreLineSet.Gas;
                how.LinesPendingApart = BoreLineSet.Gas;
                how.LinesApartDoneMs = Start + 12 * GameCalendar.MsPerDay;
                Em.SetComponentData(e, how);
            }

            int segments = (tunnel.Whole ?? tunnel).Segments.Count;
            var sections = new Core.Saving.SaveSection[] { new RoadSaveSection(), new TunnelSaveSection() };
            using var other = new World("Tunnel Lines Load World");
            Core.Saving.WorldSaver.Restore(other.EntityManager, Core.Saving.WorldSaver.Capture(Em, sections, new List<string>()), sections, new List<string>());
            using EntityQuery loaded = other.EntityManager.CreateEntityQuery(typeof(RoadTunnel));
            using NativeArray<RoadTunnel> after = loaded.ToComponentDataArray<RoadTunnel>(Allocator.Temp);
            Assert.That(after.Length, Is.EqualTo(segments));
            foreach (RoadTunnel how in after)
            {
                Assert.That(how.LinesPending, Is.EqualTo(BoreLineSet.Fibre | BoreLineSet.Water | BoreLineSet.Gas));
                Assert.That(how.LinesPendingApart, Is.EqualTo(BoreLineSet.Gas));
                Assert.That(how.LinesApartDoneMs, Is.EqualTo(Start + 12 * GameCalendar.MsPerDay));
            }
        }

        [Test]
        public void AStandingTunnelRefusesWhatItsBoresCannotCarry()
        {
            float3 at = BuildTunnel(RoadPresets.Get(RoadPresets.Default), out TunnelOperationsSystem.Tunnel tunnel);
            BoreLineSite site = TunnelOperationsSystem.LineSite(Em, tunnel);
            foreach (BoreLine line in new[] { BoreLine.Gas, BoreLine.Transmission })
            {
                string rule = BoreLines.RefusalToAdd(BoreLineSet.None, line, site, TunnelRules.Current.Lines);
                var command = new SetTunnelLineCommand(at, line, true);
                command.Apply(Em, 1);
                // The command says what the rules say of these bores (a plain bore has no place apart from the traffic).
                if (rule != null)
                {
                    Assert.That(command.Applied, Is.False, line.ToString());
                    Assert.That(command.Refusal, Is.Not.Null, line.ToString());
                    Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel).Has(line), Is.False, line.ToString());
                }
            }

            var nowhere = new SetTunnelLineCommand(new float3(900f, 0f, 900f), BoreLine.Water, true);
            nowhere.Apply(Em, 2);
            Assert.That(nowhere.Applied, Is.False);
            Assert.That(nowhere.Refusal, Is.Not.Null);
        }

        [Test]
        public void ADirectCurrentLinkIsLaidBesideTheTrainsAndASecondOneNeedsABoreMore()
        {
            CrossSection railway = RailSections.FromRail(RailPresets.Compose(RailKind.Heavy, 2, Electrification.Overhead, RailRules.Current, 1435));
            float3 at = BuildTunnel(railway, out TunnelOperationsSystem.Tunnel tunnel);
            var second = new SetTunnelLineCommand(at, BoreLine.SecondDirectCurrent, true);
            second.Apply(Em, 1);
            Assert.That(second.Applied, Is.False, "the first must lie there");
            Assert.That(second.Refusal, Is.EqualTo("The tunnel's first direct-current cable must lie there before a second one."));

            var first = new SetTunnelLineCommand(at, BoreLine.DirectCurrent, true);
            first.Apply(Em, 2);
            Assert.That(first.Applied, Is.True, first.Refusal);
            Assert.That(Everywhere(tunnel, BoreLine.DirectCurrent), Is.True, "from end to end");
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel).Has(BoreLine.Transmission), Is.False, "no alternating-current cable");

            BoreLineSite site = TunnelOperationsSystem.LineSite(Em, tunnel);
            string rule = BoreLines.RefusalToAdd(BoreLineSet.DirectCurrent, BoreLine.SecondDirectCurrent, site, TunnelRules.Current.Lines);
            var again = new SetTunnelLineCommand(at, BoreLine.SecondDirectCurrent, true);
            again.Apply(Em, 3);
            Assert.That(again.Applied, Is.EqualTo(rule == null), "one link a bore");
            if (rule != null)
            {
                tunnel = WithServiceBore(at);
                again = new SetTunnelLineCommand(at, BoreLine.SecondDirectCurrent, true);
                again.Apply(Em, 4);
                Assert.That(again.Applied, Is.True, again.Refusal);
            }

            Assert.That(Everywhere(tunnel, BoreLine.SecondDirectCurrent), Is.True);
            var firstOut = new SetTunnelLineCommand(at, BoreLine.DirectCurrent, false);
            firstOut.Apply(Em, 5);
            Assert.That(firstOut.Applied, Is.False, "the second is taken out first");
            new SetTunnelLineCommand(at, BoreLine.SecondDirectCurrent, false).Apply(Em, 6);
            Assert.That(TunnelOperationsSystem.LinesOf(Em, tunnel) & (BoreLineSet.DirectCurrent | BoreLineSet.SecondDirectCurrent), Is.EqualTo(BoreLineSet.DirectCurrent));
        }

        [Test]
        public void ATunnelIsPlannedWithTheLinesItsBoresCanCarryOnly()
        {
            CrossSection street = RoadPresets.Get(RoadPresets.Default);
            CrossSection light = BoreLines.Apply(street, BoreLineSet.Water | BoreLineSet.Fibre | BoreLineSet.MediumVoltage);
            RoadPlan fine = RoadNetworkEditor.Plan(Em, ThroughTheHill, light, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game);
            Assert.That(fine.Valid, Is.True, fine.Tunnel.Problem);
            Assert.That(TunnelOperationsSystem.LinesRefusal(fine, light), Is.Null);

            // What the plan says of a gas main is what the rules say of its bores: refused beside the traffic.
            CrossSection gas = BoreLines.Apply(street, BoreLineSet.Gas);
            RoadPlan plan = RoadNetworkEditor.Plan(Em, ThroughTheHill, gas, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.Game);
            string rule = TunnelOperationsSystem.LinesRefusal(plan, gas);
            if (rule != null)
            {
                Assert.That(plan.Valid, Is.False);
                Assert.That(plan.Issue, Is.EqualTo(RoadPlan.Problem.Tunnel));
                Assert.That(plan.Tunnel.Problem, Is.EqualTo(rule));
                var build = new BuildRoadCommand(ThroughTheHill, TerraformContext.ScenarioEditor, gas, RoadVerticalMode.ConstantSlopeTunnel);
                build.Apply(Em, 1);
                Assert.That(build.SegmentsCreated, Is.EqualTo(0), "the command refuses what the tool says it cannot build");
                Assert.That(build.Reason, Is.Not.Null);
            }

            // Out of a tunnel the same street is built: the rules are the bore's.
            Assert.That(RoadNetworkEditor.Plan(Em, Bezier3.Line(new float3(-900, 0, 700), new float3(-600, 0, 700)), gas, RoadVerticalMode.FollowTerrain, TerraformContext.Game).Valid, Is.True);
        }
    }
}
