using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;

namespace OpenSquare.Tests
{
    /// <summary>River flow from the rain over each catchment, passed downstream (issue #393).</summary>
    public class RiverFlowTests
    {
        const float Side = 4000f;

        // A valley along z = 2000 falling towards +x.
        static float Ground(float x, float z) => 0.01f * (Side - x) + 0.02f * Math.Abs(z - 2000f) + 1f;

        static RiverLine Line(float width, float x0, float z0, float x1, float z1)
        {
            float length = (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
            int points = Math.Max(2, (int)(length / 100f) + 1);
            var xs = new float[points];
            var zs = new float[points];
            for (int p = 0; p < points; p++)
            {
                float t = p / (float)(points - 1);
                xs[p] = x0 + (x1 - x0) * t;
                zs[p] = z0 + (z1 - z0) * t;
            }

            return new RiverLine(width, xs, zs);
        }

        // A main river rising on the map, and a stream joining it from the side.
        static RiverFlow Valley(float mainStartX = 400f) => new RiverFlow(
            new List<RiverLine> { Line(25f, mainStartX, 2000f, Side, 2000f), Line(3f, 2000f, 3800f, 2000f, 2000f) },
            0f, 0f, Side, Side, -100f, Ground);

        static RiverWeather Weather(double hours, double mmPerHour, double temperatureC)
        {
            var w = new RiverWeather();
            w.Add(hours, mmPerHour, temperatureC);
            return w;
        }

        static void Run(RiverFlow flow, int steps, double mmPerHour, double temperatureC, IReadOnlyList<RiverExchange> exchanges = null)
        {
            for (int i = 0; i < steps; i++)
            {
                flow.Step(Weather(3d, mmPerHour, temperatureC), 1000, exchanges, 2030);
            }
        }

        [Test]
        public void ARiverIntoALakeCarriesOnDownTheRiverThatLeavesIt()
        {
            // A lake 600 m across round (2000, 2000): a stream from the north edge ends at its north shore; the outlet leaves from its east shore.
            static int LakeAt(float x, float z) => (x - 2000f) * (x - 2000f) + (z - 2000f) * (z - 2000f) <= 300f * 300f ? 0 : -1;
            var lines = new List<RiverLine> { Line(8f, 2000f, Side, 2000f, 2250f), Line(12f, 2250f, 2000f, Side, 2000f) };
            var apart = new RiverFlow(lines, 0f, 0f, Side, Side, -100f, Ground);
            var joined = new RiverFlow(lines, 0f, 0f, Side, Side, -100f, Ground, null, LakeAt);

            int inflowLast = -1, outletFirst = -1;
            foreach (RiverReach r in joined.Reaches)
            {
                if (r.Line == 0) inflowLast = r.Index;
                if (r.Line == 1 && outletFirst < 0) outletFirst = r.Index;
            }

            Assert.That(apart.Reach(inflowLast).Down, Is.EqualTo(-1), "without its lakes the stream ends in the lake");
            Assert.That(joined.Reach(inflowLast).Down, Is.EqualTo(outletFirst), "through the lake into its outlet");
            Assert.That(joined.Reach(outletFirst).EdgeMeanM3s, Is.EqualTo(0d), "the outlet brings no river in from beyond the map");
            Assert.That(joined.Reach(outletFirst).UpstreamM2, Is.GreaterThan(apart.Reach(outletFirst).UpstreamM2), "the outlet drains the stream's land too");
            Assert.That(joined.Signature, Is.Not.EqualTo(apart.Signature));

            // The stream's water reaches the outlet.
            Run(apart, 200, 2d, 12d);
            Run(joined, 200, 2d, 12d);
            Assert.That(joined.Reach(outletFirst).FlowM3s, Is.GreaterThan(apart.Reach(outletFirst).FlowM3s));
        }

        [Test]
        public void ADryBedRunsAfterAStormOnly()
        {
            // Issue #961: a wadi, from the map's edge; the same line as a river has water from beyond the map and from the ground.
            static RiverFlow Bed(bool dry)
            {
                RiverLine l = Line(25f, 0f, 2000f, Side, 2000f);
                return new RiverFlow(new List<RiverLine> { new RiverLine(l.Width, l.Xs, l.Zs, dry) }, 0f, 0f, Side, Side, -100f, Ground);
            }

            RiverFlow wadi = Bed(true), river = Bed(false);
            Assert.That(wadi.Reach(0).Dry, Is.True);
            Assert.That(river.Reach(0).Dry, Is.False);
            Assert.That(wadi.Reach(0).EdgeMeanM3s, Is.EqualTo(0d), "nothing comes from beyond the map");
            Assert.That(river.Reach(0).EdgeMeanM3s, Is.GreaterThan(0d));

            Run(wadi, 20, 0d, 30d);
            Run(river, 20, 0d, 30d);
            int last = wadi.Count - 1;
            Assert.That(wadi.Reach(last).FlowM3s, Is.LessThan(1e-3), "dry in dry weather");
            Assert.That(river.Reach(last).FlowM3s, Is.GreaterThan(0.01));

            Run(wadi, 1, 25d, 25d);
            double peak = 0d;
            for (int k = 0; k < 8; k++)
            {
                Run(wadi, 1, 0d, 25d);
                peak = Math.Max(peak, wadi.Reach(last).FlowM3s);
            }

            Assert.That(peak, Is.GreaterThan(1d), "a storm runs off the crusted land");
            Run(wadi, 200, 0d, 30d);
            Assert.That(wadi.Reach(last).FlowM3s, Is.LessThan(1e-3), "and is gone");
        }

        [Test]
        public void TheNetworkFollowsTheLinesAndSharesOutTheLand()
        {
            RiverFlow flow = Valley();
            Assert.That(flow.Count, Is.EqualTo(3), "the main river in two stretches, the stream in one");
            RiverReach main0 = flow.Reach(0), main1 = flow.Reach(1), stream = flow.Reach(2);
            Assert.That(main0.Down, Is.EqualTo(1));
            Assert.That(main1.Down, Is.EqualTo(-1), "leaves the map");
            Assert.That(stream.Down, Is.EqualTo(0), "joins the stretch it ends on");
            var order = new List<int>(flow.UpstreamFirst);
            Assert.That(order.IndexOf(2), Is.LessThan(order.IndexOf(0)));
            Assert.That(order.IndexOf(0), Is.LessThan(order.IndexOf(1)));

            double total = 0d;
            foreach (RiverReach r in flow.Reaches)
            {
                Assert.That(r.CatchmentM2, Is.GreaterThan(0d));
                total += r.CatchmentM2;
            }

            Assert.That(total, Is.LessThanOrEqualTo(Side * Side * 1.01));
            Assert.That(main1.UpstreamM2, Is.EqualTo(total).Within(1e-6).Percent, "the last stretch drains everything");
            Assert.That(flow.DrainsTo(2000f, 3000f), Is.EqualTo(2).Or.EqualTo(0), "the slope by the stream drains to the stream or the river it joins");
            Assert.That(main0.EdgeMeanM3s, Is.EqualTo(0d), "rises on the map");
        }

        [Test]
        public void DrainedRainIsAddedUpByTheStretchItsLandDrainsTo()
        {
            RiverFlow flow = Valley();
            int north = flow.DrainsTo(2000f, 3000f), east = flow.DrainsTo(3500f, 2000f);
            Assert.That(north, Is.GreaterThanOrEqualTo(0));
            Assert.That(east, Is.GreaterThanOrEqualTo(0).And.Not.EqualTo(north));
            var drained = new OpenSquare.Core.Utilities.DrainedLand();
            drained.Add(flow, 2000f, 3000f, 300);
            drained.Add(flow, 2000f, 3000f, 200);
            drained.Add(flow, 3500f, 2000f, 40);
            drained.Add(flow, 2000f, 3000f, 0);
            drained.Add(flow, -9000f, 0f, 70);   // off the map
            drained.Add(null, 2000f, 3000f, 70);
            Assert.That(drained.MlPerS.Count, Is.EqualTo(2));
            Assert.That(drained.MlPerS[north], Is.EqualTo(500));
            Assert.That(drained.MlPerS[east], Is.EqualTo(40));
        }

        [Test]
        public void FlowsAddUpDownstream()
        {
            RiverFlow flow = Valley();
            Run(flow, 80, 0.2, 10);
            RiverReach main0 = flow.Reach(0), main1 = flow.Reach(1), stream = flow.Reach(2);
            Assert.That(stream.FlowM3s, Is.GreaterThan(0d));
            Assert.That(main0.InflowM3s, Is.GreaterThanOrEqualTo(stream.FlowM3s));
            Assert.That(main1.FlowM3s, Is.GreaterThan(main0.FlowM3s * 0.99));
            Assert.That(main1.FlowM3s, Is.GreaterThan(stream.FlowM3s));
        }

        [Test]
        public void RainRaisesTheFlowLaterAndItFallsBackSlowly()
        {
            RiverFlow flow = Valley();
            Run(flow, 40, 0, 12);
            RiverReach last = flow.Reach(1);
            double before = last.FlowM3s;

            flow.Step(Weather(6d, 8d, 12d), 1000, null, 2030);
            double during = last.FlowM3s;
            Run(flow, 2, 0, 12);
            double after = last.FlowM3s;
            Run(flow, 40, 0, 12);
            double later = last.FlowM3s;

            Assert.That(during, Is.GreaterThan(before));
            Assert.That(Math.Max(during, after), Is.GreaterThan(before * 1.5), "a storm shows in the river");
            Assert.That(later, Is.LessThan(Math.Max(during, after)), "and passes");
            Assert.That(later, Is.GreaterThan(before * 0.5), "groundwater keeps it up");
        }

        [Test]
        public void GroundwaterKeepsRiversRunningInADrySpell()
        {
            RiverFlow flow = Valley();
            double start = flow.Reach(1).FlowM3s;
            Run(flow, 8 * 90, 0, 25);
            Assert.That(flow.Reach(1).FlowM3s, Is.GreaterThan(0d));
            Assert.That(flow.Reach(1).FlowM3s, Is.LessThan(start));
            Assert.That(flow.Reach(1).LowestM3s, Is.LessThanOrEqualTo(flow.Reach(1).FlowM3s));
        }

        [Test]
        public void ARiverFromBeyondTheMapBringsItsFlow()
        {
            RiverFlow wide = Valley(mainStartX: 0f);
            Assert.That(wide.Reach(0).EdgeMeanM3s, Is.EqualTo(RiverFlow.EdgeMeanFromWidth(25f)));
            Assert.That(RiverFlow.EdgeMeanFromWidth(25f), Is.EqualTo(30.9).Within(0.1));
            Assert.That(RiverFlow.EdgeMeanFromWidth(3f), Is.LessThan(1d));
            Assert.That(wide.Reach(2).EdgeMeanM3s, Is.EqualTo(0d), "the stream rises on the map");

            Run(wide, 10, 0, 10);
            Assert.That(wide.Reach(0).FlowM3s, Is.GreaterThan(RiverFlow.EdgeMeanFromWidth(25f) * 0.99));

            wide.SetEdgeMean(0, 100d);
            Run(wide, 10, 0, 10);
            Assert.That(wide.Reach(1).FlowM3s, Is.GreaterThan(100d));
        }

        [Test]
        public void IntakesTakeOutAndOutfallsPutIn()
        {
            RiverFlow a = Valley(), b = Valley();
            Run(a, 20, 0.1, 10);
            Run(b, 20, 0.1, 10, new[] { new RiverExchange(0, -0.01) });
            Assert.That(b.Reach(1).FlowM3s, Is.LessThan(a.Reach(1).FlowM3s));
            Assert.That(b.Reach(0).TakenM3s, Is.EqualTo(0.01).Within(1e-9));

            RiverFlow c = Valley();
            Run(c, 20, 0, 10, new[] { new RiverExchange(0, -1000d) });
            Assert.That(c.Reach(0).FlowM3s, Is.EqualTo(0d).Within(1e-9), "no more than there is");
            Assert.That(c.Reach(0).TakenM3s, Is.LessThan(1000d));

            RiverFlow d = Valley();
            Run(d, 20, 0.1, 10, new[] { new RiverExchange(2, 0.5) });
            Assert.That(d.Reach(1).FlowM3s, Is.GreaterThan(a.Reach(1).FlowM3s + 0.4));
        }

        [Test]
        public void ADamSetsWhatAStretchLetsOut()
        {
            RiverFlow flow = Valley();
            flow.SetRelease(0, 0.123);
            Run(flow, 4, 0.5, 10);
            Assert.That(flow.Reach(0).Regulated, Is.True);
            Assert.That(flow.Reach(0).FlowM3s, Is.EqualTo(0.123));
            Assert.That(flow.Reach(0).InflowM3s, Is.GreaterThan(0d), "what reaches the reservoir");
            Assert.That(flow.Reach(1).InflowM3s, Is.GreaterThanOrEqualTo(0.123));

            flow.ClearRelease(0);
            Run(flow, 1, 0.5, 10);
            Assert.That(flow.Reach(0).Regulated, Is.False);
        }

        [Test]
        public void SealedGroundRunsOffMore()
        {
            RiverFlow green = Valley(), paved = Valley();
            green.RefreshCover((x, z) => (0f, 1f));
            paved.RefreshCover((x, z) => (1f, 0f));
            Assert.That(paved.Reach(1).SealedShare, Is.EqualTo(1f));
            paved.Step(Weather(6d, 6d, 12d), 1000, null, 2030);
            green.Step(Weather(6d, 6d, 12d), 1000, null, 2030);
            Assert.That(paved.Reach(1).FlowM3s, Is.GreaterThan(green.Reach(1).FlowM3s * 1.5));
        }

        [Test]
        public void SavedRiversCarryOnExactly()
        {
            RiverFlow a = Valley();
            for (int i = 0; i < 30; i++) a.Step(Weather(3d, i % 7 == 0 ? 4d : 0d, 8 + i % 5), 900, null, 2030 + i / 20);

            var stream = new MemoryStream();
            a.Write(new BinaryWriter(stream));
            byte[] saved = stream.ToArray();

            RiverFlow b = Valley();
            Assert.That(b.Read(new BinaryReader(new MemoryStream(saved))), Is.True);
            for (int i = 0; i < 10; i++)
            {
                a.Step(Weather(3d, i % 3, 10), 800, null, 2031);
                b.Step(Weather(3d, i % 3, 10), 800, null, 2031);
            }

            for (int r = 0; r < a.Count; r++)
            {
                Assert.That(b.Reach(r).FlowM3s, Is.EqualTo(a.Reach(r).FlowM3s));
                Assert.That(b.Reach(r).YearlyMeanM3s, Is.EqualTo(a.Reach(r).YearlyMeanM3s));
            }

            // Other rivers: not read, and the data is passed over.
            var other = new RiverFlow(new List<RiverLine> { Line(10f, 100f, 1000f, 3900f, 1000f) }, 0f, 0f, Side, Side, -100f, Ground);
            var reader = new BinaryReader(new MemoryStream(saved));
            Assert.That(other.Read(reader), Is.False);
            Assert.That(reader.BaseStream.Position, Is.EqualTo(saved.Length));

            var skipper = new BinaryReader(new MemoryStream(saved));
            RiverFlow.Skip(skipper);
            Assert.That(skipper.BaseStream.Position, Is.EqualTo(saved.Length));
        }

        [Test]
        public void TheSameWeatherGivesTheSameRivers()
        {
            byte[] Once()
            {
                RiverFlow f = Valley();
                f.RefreshCover((x, z) => (x > 2000f ? 0.5f : 0f, 0.2f));
                for (int i = 0; i < 50; i++) f.Step(Weather(3d, i % 4 == 0 ? 3d : 0d, 15), 700, new[] { new RiverExchange(0, -0.001) }, 2030);
                var s = new MemoryStream();
                f.Write(new BinaryWriter(s));
                return s.ToArray();
            }

            Assert.That(Once(), Is.EqualTo(Once()));
        }

        [Test]
        public void AYearOfLisbonWeatherRunsOffASensibleShare()
        {
            RiverFlow flow = Valley();
            long start = GameCalendar.ToMilliseconds(2030, 1, 1);
            double rain = 0d, runoff = 0d, area = 0d;
            foreach (RiverReach r in flow.Reaches) area += r.CatchmentM2;
            double february = 0d, august = 0d;
            for (int step = 0; step < 365 * 8; step++)
            {
                var w = new RiverWeather();
                for (int h = 0; h < 3; h++)
                {
                    WeatherSample s = StandInClimate.Sample(7u, start + (step * 3 + h) * GameCalendar.MsPerHour);
                    w.Add(1d, s.RainMmPerHour, s.TemperatureC);
                }

                flow.Step(w, 1000, null, 2030);
                rain += w.WaterMm;
                foreach (RiverReach r in flow.Reaches) runoff += r.LocalM3s * 3d * 3600d;
                int month = GameCalendar.ToDate(start + step * 3 * GameCalendar.MsPerHour).Month;
                if (month == 2) february += flow.Reach(1).FlowM3s;
                if (month == 8) august += flow.Reach(1).FlowM3s;
            }

            double ratio = runoff / (rain / 1000d * area);
            Assert.That(rain, Is.GreaterThan(400d), "a year of Lisbon rain");
            Assert.That(ratio, Is.InRange(0.08, 0.6));
            Assert.That(august, Is.LessThan(february / 2), "low in late summer");
        }

        [Test]
        public void AStreamCannotSupplyWhatARiverDoes()
        {
            FacilityType works = UtilityCatalog.Facility("water.river_works");
            FacilityType hydro = UtilityCatalog.Facility("power.small_hydro");
            int Water(double m3s) => RiverIntakes.SharePermille(RiverIntakes.AllowedMlPerS(m3s, 0d, 100), RiverIntakes.NeedMlPerS(works, 0d));
            int Power(double m3s, double head) => RiverIntakes.SharePermille(RiverIntakes.DivertedMlPerS(m3s), RiverIntakes.NeedMlPerS(hydro, head));
            Assert.That(Water(30d), Is.EqualTo(1000));
            Assert.That(Water(0.2), Is.EqualTo(300));
            Assert.That(Water(0d), Is.EqualTo(0));
            Assert.That(Power(30d, 15d), Is.EqualTo(1000));
            Assert.That(Power(1d, 15d), Is.LessThan(100));
            Assert.That(Power(30d, 3d), Is.InRange(200, 300), "a flat river gives a fifth of what a steep one does");
            Assert.That(Power(30d, 0.5d), Is.EqualTo(0), "no fall to speak of, no power");
        }

        [Test]
        public void DrainedRainReachesTheRiverOnce()
        {
            // A town seals a third of the land; 30 mm of rain in three hours, then twenty dry days.
            (double local, double total, double peak) Storm(Func<int, long> putLitres, long drainedLitres)
            {
                RiverFlow flow = Valley();
                flow.RefreshCover((x, z) => (0.33f, 0f));
                double localM3 = 0, outM3 = 0, top = 0;
                int reach = flow.ReachAt(3000f, 2000f, 100f);
                for (int step = 0; step < 160; step++)
                {
                    var put = new long[flow.Count];
                    var drained = new long[flow.Count];
                    put[reach] = putLitres(step);
                    if (step == 0) drained[reach] = drainedLitres;
                    flow.Step(Weather(3d, step == 0 ? 10d : 0d, 0d), 0, null, 2030, put, drained);
                    localM3 += flow.Reach(reach).LocalM3s * 3d * 3600d;
                    outM3 += flow.Reach(reach).InflowM3s * 3d * 3600d;
                    top = Math.Max(top, flow.Reach(reach).InflowM3s);
                }

                return (localM3, outM3, top);
            }

            const long caught = 40_000_000;   // 40 000 m³ into the storm drains
            (double local, double total, double peak) none = Storm(_ => 0L, 0L);
            (double local, double total, double peak) outfall = Storm(step => step == 0 ? caught : 0L, caught);
            (double local, double total, double peak) basin = Storm(step => step < 40 ? caught / 40 : 0L, caught);
            Assert.That(none.local, Is.GreaterThan(caught / 1000d), "there is that much to catch");
            Assert.That(none.local - outfall.local, Is.EqualTo(caught / 1000d).Within(caught / 1000d * 0.001), "what the drains took does not run off as well");
            Assert.That(outfall.total, Is.EqualTo(none.total).Within(none.total * 0.001), "the same water in and out, sooner");
            Assert.That(basin.total, Is.EqualTo(none.total).Within(none.total * 0.001), "and with a basin, later");
            Assert.That(basin.peak, Is.LessThan(none.peak * 0.8), "a basin lowers the flood");
            Assert.That(basin.peak, Is.LessThan(outfall.peak * 0.8));

            RiverFlow dry = Valley();
            dry.Step(Weather(3d, 0d, 0d), 1000, null, 2030, null, new long[] { caught, caught, caught });
            foreach (RiverReach r in dry.Reaches) Assert.That(r.LocalM3s, Is.GreaterThanOrEqualTo(0d), "never below nothing");
        }

        [Test]
        public void ManyIntakesOnAStretchShareWhatMayBeTaken()
        {
            FacilityType works = UtilityCatalog.Facility("water.river_works"), raw = UtilityCatalog.Facility("water.river_intake");
            long need = 4 * works.Capacity + raw.Capacity;   // 1.1 m³/s
            foreach (double river in new[] { 0.3d, 1d, 2.5d, 40d })
            {
                long allowed = RiverIntakes.AllowedMlPerS(river, 1d, 100);
                int share = RiverIntakes.SharePermille(allowed, need);
                long given = 4 * (works.Capacity * share / 1000) + raw.Capacity * share / 1000;
                Assert.That(given, Is.LessThanOrEqualTo(allowed), "five intakes give no more than the river may lose");
                Assert.That(river * 1e6 - given, Is.GreaterThanOrEqualTo(100_000d), "the minimum flow, a tenth of the mean, stays");
            }

            Assert.That(RiverIntakes.AllowedMlPerS(0.1, 1d, 100), Is.EqualTo(0L), "at the minimum flow nothing may be taken");
            Assert.That(RiverIntakes.AllowedMlPerS(0.11, 1d, 100), Is.EqualTo(10_000L).Within(1L), "just above it, only what is over");
            Assert.That(RiverIntakes.SharePermille(RiverIntakes.AllowedMlPerS(40d, 1d, 100), need), Is.EqualTo(1000));
        }

        [Test]
        public void IntakesDoNotChaseTheirOwnTakeDown()
        {
            // An intake that takes what it may, step after step: the river it reads stays the same.
            RiverFlow flow = Valley(0f);
            Run(flow, 40, 0d, 15d);
            FacilityType raw = UtilityCatalog.Facility("water.river_intake");
            long need = 20 * raw.Capacity;
            int reach = flow.ReachAt(3000f, 2000f, 100f);
            double first = double.NaN;
            for (int step = 0; step < 20; step++)
            {
                RiverReach r = flow.Reach(reach);
                double take = RiverIntakes.SharePermille(RiverIntakes.AllowedMlPerS(r.InflowM3s + r.TakenM3s, r.YearlyMeanM3s, 100), need) * need / 1000 / 1e6d;
                if (step == 0) first = take;
                Assert.That(take, Is.EqualTo(first).Within(first * 0.05), "step " + step);
                Run(flow, 1, 0d, 15d, new[] { new RiverExchange(reach, -take) });
            }

            Assert.That(first, Is.GreaterThan(0d));
        }

        [Test]
        public void ASmallHydroPlantGetsTheRiversRealFall()
        {
            // The valley falls 10 m a kilometre along the river.
            RiverFlow flow = Valley(0f);
            int reach = flow.ReachAt(3000f, 2000f, 100f);
            Assert.That(RiverFall.FallM(flow, reach, 3000f, 2040f, 1000d, Ground), Is.EqualTo(10d).Within(0.05));
            Assert.That(RiverFall.HeadM(flow, reach, 3000f, 2040f, Ground), Is.EqualTo(10d + RiverFall.WeirM).Within(0.05));
            Assert.That(RiverFall.HeadM(flow, reach, 3000f, 2040f, (x, z) => 3f), Is.EqualTo(RiverFall.WeirM).Within(1e-6), "a level river: only the weir");
            Assert.That(RiverFall.FallM(flow, flow.ReachAt(300f, 2000f, 50f), 300f, 2000f, 1000d, Ground), Is.EqualTo(3d).Within(0.05), "only from where the river enters the map");
            Assert.That(RiverFall.FallM(flow, reach, 3000f, 2000f, 1000d, (x, z) => x), Is.EqualTo(0d), "never uphill");
        }
    }
}
